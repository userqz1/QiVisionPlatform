using System.Globalization;
using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Provenance;

/// <summary>
/// Projects a validated <see cref="BuildRecordRecoverySnapshot"/> into the public typed
/// <see cref="BuildRecordView"/> (DR-PEP-009). Parsing responsibility stays inside F-PROVENANCE:
/// callers never touch the Record Store envelope or private JSON. The projection consumes only
/// snapshots produced by <see cref="BuildRecordProvenance.ReadRecoverySnapshotAsync"/>, which
/// already fails closed on corrupted drafts and on finalized Records whose hash does not verify;
/// any structural surprise here is likewise a hard <see cref="ProvenanceException"/>, never a
/// partial view.
/// </summary>
public static class BuildRecordViewProjection
{
    public static BuildRecordView Project(BuildRecordRecoverySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return snapshot.RecordState switch
        {
            "finalized" => ProjectFinalized(snapshot),
            "draft" => ProjectDraft(snapshot),
            _ => throw new ProvenanceException(
                ProvenanceFailure.InvalidFinalRecord,
                $"Build Record '{snapshot.BuildRecordId}' has an unknown record state '{snapshot.RecordState}'.")
        };
    }

    private static BuildRecordView ProjectFinalized(BuildRecordRecoverySnapshot snapshot)
    {
        using var document = ParseDocument(snapshot.CanonicalRecordBytes, "finalized Build Record");
        var root = document.RootElement;
        if (!string.Equals(ReadString(root, "build_record_id"), snapshot.BuildRecordId.Value, StringComparison.Ordinal))
        {
            throw new ProvenanceException(
                ProvenanceFailure.InvalidFinalRecord,
                "Finalized Build Record identity does not match the requested Record.");
        }

        var outcome = ReadString(root, "outcome");
        var finalizedUtc = ReadUtc(root, "finalized_utc");
        var recordHash = ReadDigest(root, "record_hash");
        return new BuildRecordView(
            snapshot.BuildRecordId,
            BuildRecordViewState.Finalized,
            outcome,
            recordHash,
            finalizedUtc,
            TryNode(root, "derivation", ParseDerivation),
            TryNode(root, "resolved_product_plan", ParsePlan),
            TryNode(root, "execution", ParseExecution),
            ParseStages(TryElement(root, "stages")),
            ParseOutputs(TryElement(root, "outputs")),
            TryNode(root, "candidate_distribution", element => ParseCandidate(element, snapshot.BuildRecordId)),
            TryNode(root, "failure", ParseFailure),
            TryNode(root, "cancellation", ParseCancellation));
    }

    private static BuildRecordView ProjectDraft(BuildRecordRecoverySnapshot snapshot)
    {
        var stageFacts = new SortedDictionary<int, BuildRecordStageView>();
        BuildRecordDerivationView? derivation = null;
        BuildRecordPlanView? plan = null;
        BuildRecordExecutionView? execution = null;
        IReadOnlyList<BuildRecordOutputView> outputs = [];
        BuildRecordCandidateView? candidate = null;
        BuildRecordFailureView? failure = null;
        BuildRecordCancellationView? cancellation = null;

        foreach (var fact in snapshot.Facts)
        {
            using var document = ParseDocument(fact.CanonicalValueJson, $"fact '{fact.FactId}'");
            var value = document.RootElement;
            switch (fact.RecordJsonPointer)
            {
                case "/derivation":
                    derivation = ParseDerivation(value);
                    break;
                case "/resolved_product_plan":
                    plan = ParsePlan(value);
                    break;
                case "/execution":
                    execution = ParseExecution(value);
                    break;
                case "/outputs":
                    outputs = ParseOutputs(value);
                    break;
                case "/candidate_distribution":
                    candidate = ParseCandidate(value, snapshot.BuildRecordId);
                    break;
                case "/failure":
                    failure = ParseFailure(value);
                    break;
                case "/cancellation":
                    cancellation = ParseCancellation(value);
                    break;
                case var pointer when pointer.StartsWith("/stages/", StringComparison.Ordinal):
                    var index = ParseStageIndex(pointer);
                    if (!stageFacts.TryAdd(index, ParseStage(value)))
                    {
                        throw new ProvenanceException(
                            ProvenanceFailure.InvalidFact,
                            $"Draft Build Record repeats stage pointer '{pointer}'.");
                    }
                    break;
                default:
                    // Recovery/audit facts (for example /recovery) are provenance-internal and
                    // carry no stable public view contract; they stay out of the typed view.
                    break;
            }
        }

        return new BuildRecordView(
            snapshot.BuildRecordId,
            BuildRecordViewState.Draft,
            Outcome: null,
            RecordHash: null,
            FinalizedUtc: null,
            derivation,
            plan,
            execution,
            [.. stageFacts.Values],
            outputs,
            candidate,
            failure,
            cancellation);
    }

    private static JsonDocument ParseDocument(ReadOnlyMemory<byte> bytes, string what)
    {
        try
        {
            return JsonDocument.Parse(bytes);
        }
        catch (JsonException exception)
        {
            throw new ProvenanceException(
                ProvenanceFailure.InvalidFinalRecord,
                $"Build Record {what} is not valid JSON: {exception.Message}");
        }
    }

    private static BuildRecordDerivationView ParseDerivation(JsonElement element) => new(
        ReadString(element, "product_id"),
        ReadString(element, "product_version"),
        ReadDigest(element, "definition_semantic_digest"),
        ReadDigest(element, "definition_source_revision"),
        ReadString(element, "target"),
        ReadString(element, "actor"),
        ReadUtc(element, "started_utc"));

    private static BuildRecordPlanView ParsePlan(JsonElement element) => new(
        ReadString(element, "plan_projection"),
        ReadString(element, "variant_id"),
        ReadDigest(element, "plan_digest"),
        ReadString(element, "plan_blob_ref"));

    private static BuildRecordExecutionView ParseExecution(JsonElement element) => new(
        ReadString(element, "execution_id"),
        ReadString(element, "process_identity"));

    private static BuildRecordStageView ParseStage(JsonElement element) => new(
        ReadString(element, "stage"),
        ReadString(element, "outcome"),
        ReadString(element, "finished_utc"));

    private static IReadOnlyList<BuildRecordStageView> ParseStages(JsonElement? element)
    {
        if (element is null)
        {
            return [];
        }
        if (element.Value.ValueKind != JsonValueKind.Array)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Build Record stages must be an array.");
        }
        return [.. element.Value.EnumerateArray().Select(ParseStage)];
    }

    private static IReadOnlyList<BuildRecordOutputView> ParseOutputs(JsonElement? element)
    {
        if (element is null)
        {
            return [];
        }
        return ParseOutputs(element.Value);
    }

    private static IReadOnlyList<BuildRecordOutputView> ParseOutputs(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Build Record outputs must be an array.");
        }
        return [.. element.EnumerateArray().Select(item => new BuildRecordOutputView(
            ReadString(item, "path"),
            ReadDigest(item, "hash"),
            ReadString(item, "source")))];
    }

    private static BuildRecordCandidateView ParseCandidate(JsonElement element, BuildRecordId recordId)
    {
        if (!string.Equals(ReadString(element, "build_record_id"), recordId.Value, StringComparison.Ordinal))
        {
            throw new ProvenanceException(
                ProvenanceFailure.InvalidFinalRecord,
                "Build Record candidate fact references a different Build Record identity.");
        }
        try
        {
            return new BuildRecordCandidateView(
                new CandidateId(ReadString(element, "candidate_id")),
                new DistributionId(ReadString(element, "distribution_id")),
                ReadDigest(element, "unsigned_manifest_digest"),
                ReadDigest(element, "payload_manifest_digest"),
                ReadUtc(element, "sealed_utc"));
        }
        catch (ArgumentException exception)
        {
            throw new ProvenanceException(
                ProvenanceFailure.InvalidFinalRecord,
                $"Build Record candidate fact carries an invalid identity: {exception.Message}");
        }
    }

    private static BuildRecordFailureView ParseFailure(JsonElement element) => new(
        ReadString(element, "code"),
        ReadString(element, "stage"),
        ReadString(element, "message"),
        ReadBool(element, "plan_created"));

    private static BuildRecordCancellationView ParseCancellation(JsonElement element) => new(
        ReadString(element, "code"),
        ReadString(element, "stage"),
        ReadBool(element, "plan_created"),
        ReadBool(element, "executor_exit_confirmed"));

    private static int ParseStageIndex(string pointer)
    {
        var text = pointer["/stages/".Length..];
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            ? index
            : throw new ProvenanceException(ProvenanceFailure.InvalidFact, $"Stage pointer '{pointer}' is not indexable.");
    }

    private static T? TryNode<T>(JsonElement root, string property, Func<JsonElement, T> parse) where T : class =>
        root.TryGetProperty(property, out var value) ? parse(value) : null;

    private static JsonElement? TryElement(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) ? value : null;

    private static string ReadString(JsonElement element, string property)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(property, out var value) ||
            value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { Length: > 0 } text)
        {
            throw new ProvenanceException(
                ProvenanceFailure.InvalidFinalRecord,
                $"Build Record view field '{property}' is missing or empty.");
        }
        return text;
    }

    private static bool ReadBool(JsonElement element, string property)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(property, out var value) ||
            value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new ProvenanceException(
                ProvenanceFailure.InvalidFinalRecord,
                $"Build Record view field '{property}' is not a boolean.");
        }
        return value.GetBoolean();
    }

    private static Sha256Digest ReadDigest(JsonElement element, string property)
    {
        try
        {
            return new Sha256Digest(ReadString(element, property));
        }
        catch (ArgumentException exception)
        {
            throw new ProvenanceException(
                ProvenanceFailure.InvalidFinalRecord,
                $"Build Record view field '{property}' is not a tagged sha256 digest: {exception.Message}");
        }
    }

    private static DateTimeOffset ReadUtc(JsonElement element, string property)
    {
        var text = ReadString(element, property);
        if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value) ||
            value.Offset != TimeSpan.Zero)
        {
            throw new ProvenanceException(
                ProvenanceFailure.InvalidFinalRecord,
                $"Build Record view field '{property}' is not a UTC round-trip timestamp.");
        }
        return value;
    }
}
