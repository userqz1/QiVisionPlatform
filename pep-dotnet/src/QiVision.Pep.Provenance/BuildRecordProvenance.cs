using System.Globalization;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Provenance;

public enum ProvenanceFailure
{
    DraftNotFound,
    DraftConflict,
    RecordFinalized,
    FactConflict,
    InvalidFact,
    InvalidFinalRecord,
    FinalizationConflict
}

public sealed class ProvenanceException(ProvenanceFailure failure, string message) : InvalidOperationException(message)
{
    public ProvenanceFailure Failure { get; } = failure;
}

public sealed record BuildRecordFact(
    string FactId,
    string RecordJsonPointer,
    ReadOnlyMemory<byte> ValueJson);

public sealed record FinalizedBuildRecord(
    BuildRecordId BuildRecordId,
    string Outcome,
    Sha256Digest RecordHash,
    ReadOnlyMemory<byte> CanonicalBytes);

public sealed record RecoveredBuildRecordFact(
    string FactId,
    string RecordJsonPointer,
    ReadOnlyMemory<byte> CanonicalValueJson);

public sealed record BuildRecordRecoverySnapshot(
    BuildRecordId BuildRecordId,
    string RecordState,
    string? Outcome,
    IReadOnlyList<RecoveredBuildRecordFact> Facts,
    ReadOnlyMemory<byte> CanonicalRecordBytes);

public sealed class BuildRecordProvenance(IRecordStore recordStore)
{
    private const string InitializationFactId = "provenance.initialization";
    private const string RecordFactKind = "record";
    private const string InitializationFactKind = "initialization";

    private static readonly HashSet<string> FinalizationProperties = new(StringComparer.Ordinal)
    {
        "_mock_notice",
        "schema_hint",
        "record_projection",
        "build_record_id",
        "record_state",
        "outcome",
        "finalized_utc",
        "record_hash"
    };

    private static readonly HashSet<string> DerivationStages = new(StringComparer.Ordinal)
    {
        "initialize",
        "validate",
        "resolve",
        "materialize",
        "build",
        "conformance",
        "package",
        "seal_candidate",
        "finalize_record"
    };

    public async ValueTask CreateDraftAsync(
        BuildRecordId buildRecordId,
        OperationId operationId,
        string requestDigest,
        CancellationToken cancellationToken = default)
    {
        ValidateBuildRecordId(buildRecordId);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestDigest);

        var created = await recordStore.CreateDraftIfAbsentAsync(
            buildRecordId,
            operationId,
            requestDigest,
            cancellationToken);

        var initialization = CanonicalJson.Serialize(new
        {
            kind = InitializationFactKind,
            operation_id = operationId.ToString(),
            request_digest = requestDigest
        });
        var initializationJson = Encoding.UTF8.GetString(initialization);
        if (created)
        {
            if (!await recordStore.AppendFactOnceAsync(
                    buildRecordId,
                    InitializationFactId,
                    initializationJson,
                    cancellationToken))
            {
                throw new ProvenanceException(
                    ProvenanceFailure.DraftConflict,
                    $"Build Record '{buildRecordId}' could not persist its initialization fact.");
            }

            return;
        }

        var existing = await recordStore.GetAsync(buildRecordId, cancellationToken);
        if (existing is null)
        {
            throw new ProvenanceException(ProvenanceFailure.DraftNotFound, $"Build Record '{buildRecordId}' does not exist.");
        }

        using var document = ParseJson(existing, ProvenanceFailure.DraftConflict, "Stored Build Record is not valid JSON.");
        if (IsFinalized(document.RootElement))
        {
            throw new ProvenanceException(ProvenanceFailure.RecordFinalized, $"Build Record '{buildRecordId}' is already finalized.");
        }

        using var initializationDocument = JsonDocument.Parse(initialization);
        if (document.RootElement.TryGetProperty("facts", out var facts) &&
            facts.ValueKind == JsonValueKind.Object &&
            facts.TryGetProperty(InitializationFactId, out var storedInitialization) &&
            CanonicalEquals(storedInitialization, initializationDocument.RootElement))
        {
            return;
        }

        throw new ProvenanceException(
            ProvenanceFailure.DraftConflict,
            $"Build Record '{buildRecordId}' belongs to another operation or request.");
    }

    public async ValueTask<BuildRecordRecoverySnapshot?> ReadRecoverySnapshotAsync(
        BuildRecordId buildRecordId,
        CancellationToken cancellationToken = default)
    {
        ValidateBuildRecordId(buildRecordId);
        var stored = await recordStore.GetAsync(buildRecordId, cancellationToken).ConfigureAwait(false);
        if (stored is null)
        {
            return null;
        }

        using var document = ParseJson(
            stored,
            ProvenanceFailure.InvalidFinalRecord,
            "Stored Build Record is not valid JSON.");
        var root = document.RootElement;
        if (IsFinalized(root))
        {
            var outcome = ReadRequiredString(root, "outcome");
            if (outcome is not ("succeeded" or "failed" or "canceled"))
            {
                throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Finalized Build Record has an unknown outcome.");
            }
            ValidateTerminalEnvelope(root, buildRecordId, outcome);
            var canonical = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(stored));
            var declaredHash = ReadDigest(root, "record_hash");
            if (PepIdentityProjection.ComputeBuildRecordHash(canonical) != declaredHash)
            {
                throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Finalized Build Record hash is invalid during recovery.");
            }

            return new BuildRecordRecoverySnapshot(
                buildRecordId,
                "finalized",
                outcome,
                [],
                canonical);
        }

        if (ReadRequiredString(root, "record_state") != "draft" ||
            !root.TryGetProperty("facts", out var facts) ||
            facts.ValueKind != JsonValueKind.Object)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Stored Build Record is neither a valid draft nor a finalized Record.");
        }
        RequireExactProperties(root, ["record_state", "facts"], "draft Record");

        var recovered = new List<RecoveredBuildRecordFact>();
        var initializationCount = 0;
        foreach (var property in facts.EnumerateObject())
        {
            if (string.Equals(property.Name, InitializationFactId, StringComparison.Ordinal))
            {
                initializationCount++;
                RequireExactProperties(property.Value, ["kind", "operation_id", "request_digest"], "initialization fact");
                ValidateInitializationFact(property.Value);
                continue;
            }

            var envelope = property.Value;
            RequireExactProperties(envelope, ["kind", "record_json_pointer", "value"], $"fact '{property.Name}'");
            if (ReadRequiredString(envelope, "kind") != RecordFactKind)
            {
                throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Fact '{property.Name}' has an invalid kind.");
            }
            var pointer = ReadRequiredString(envelope, "record_json_pointer");
            _ = ParsePointer(pointer);
            if (!envelope.TryGetProperty("value", out var value))
            {
                throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Fact '{property.Name}' has no value.");
            }
            recovered.Add(new RecoveredBuildRecordFact(
                property.Name,
                pointer,
                CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(value.GetRawText()))));
        }
        if (initializationCount != 1)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Draft Build Record must contain exactly one initialization fact.");
        }

        return new BuildRecordRecoverySnapshot(
            buildRecordId,
            "draft",
            null,
            recovered.OrderBy(fact => fact.FactId, StringComparer.Ordinal).ToArray(),
            CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(stored)));
    }

    public async ValueTask AppendFactAsync(
        BuildRecordId buildRecordId,
        BuildRecordFact fact,
        CancellationToken cancellationToken = default)
    {
        ValidateBuildRecordId(buildRecordId);
        ArgumentNullException.ThrowIfNull(fact);
        ArgumentException.ThrowIfNullOrWhiteSpace(fact.FactId);
        if (string.Equals(fact.FactId, InitializationFactId, StringComparison.Ordinal))
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFact, "The initialization fact ID is reserved.");
        }

        var pointer = ParsePointer(fact.RecordJsonPointer);
        if (pointer.Count == 0 || FinalizationProperties.Contains(pointer[0]))
        {
            throw new ProvenanceException(
                ProvenanceFailure.InvalidFact,
                "A stage fact must target a non-terminal Build Record property.");
        }

        JsonNode value;
        try
        {
            var canonicalValue = CanonicalJson.Canonicalize(fact.ValueJson.Span);
            value = JsonNode.Parse(canonicalValue)
                ?? throw new ProvenanceException(ProvenanceFailure.InvalidFact, "A Build Record fact cannot be empty.");
        }
        catch (ProvenanceException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or PepCanonicalizationException)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFact, $"Build Record fact is invalid: {exception.Message}");
        }

        var envelope = new JsonObject
        {
            ["kind"] = RecordFactKind,
            ["record_json_pointer"] = fact.RecordJsonPointer,
            ["value"] = value
        };
        var canonicalEnvelope = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(envelope.ToJsonString()));
        if (await recordStore.AppendFactOnceAsync(
                buildRecordId,
                fact.FactId,
                Encoding.UTF8.GetString(canonicalEnvelope),
                cancellationToken))
        {
            return;
        }

        await ThrowAppendFailureAsync(buildRecordId, fact.FactId, cancellationToken);
    }

    public ValueTask<FinalizedBuildRecord> FinalizeSucceededAsync(
        BuildRecordId buildRecordId,
        ReadOnlyMemory<byte> finalizedRecordJson,
        CandidateSnapshot sealedCandidate,
        CancellationToken cancellationToken = default) =>
        FinalizeAsync(buildRecordId, "succeeded", finalizedRecordJson, sealedCandidate, cancellationToken);

    public ValueTask<FinalizedBuildRecord> FinalizeFailedAsync(
        BuildRecordId buildRecordId,
        ReadOnlyMemory<byte> finalizedRecordJson,
        CancellationToken cancellationToken = default) =>
        FinalizeAsync(buildRecordId, "failed", finalizedRecordJson, sealedCandidate: null, cancellationToken);

    public ValueTask<FinalizedBuildRecord> FinalizeCanceledAsync(
        BuildRecordId buildRecordId,
        ReadOnlyMemory<byte> finalizedRecordJson,
        CancellationToken cancellationToken = default) =>
        FinalizeAsync(buildRecordId, "canceled", finalizedRecordJson, sealedCandidate: null, cancellationToken);

    private async ValueTask<FinalizedBuildRecord> FinalizeAsync(
        BuildRecordId buildRecordId,
        string explicitOutcome,
        ReadOnlyMemory<byte> finalizedRecordJson,
        CandidateSnapshot? sealedCandidate,
        CancellationToken cancellationToken)
    {
        ValidateBuildRecordId(buildRecordId);
        var canonicalBytes = CanonicalizeFinalRecord(finalizedRecordJson.Span);
        using var finalDocument = ParseJson(
            Encoding.UTF8.GetString(canonicalBytes),
            ProvenanceFailure.InvalidFinalRecord,
            "Final Build Record is not valid JSON.");
        var root = finalDocument.RootElement;
        ValidateTerminalEnvelope(root, buildRecordId, explicitOutcome);

        var draft = await recordStore.GetAsync(buildRecordId, cancellationToken);
        if (draft is null)
        {
            throw new ProvenanceException(ProvenanceFailure.DraftNotFound, $"Build Record '{buildRecordId}' has no draft.");
        }

        using var draftDocument = ParseJson(draft, ProvenanceFailure.InvalidFinalRecord, "Stored Build Record is not valid JSON.");
        if (!IsFinalized(draftDocument.RootElement))
        {
            ValidateAccumulatedFacts(draftDocument.RootElement, root);
        }

        switch (explicitOutcome)
        {
            case "succeeded":
                ValidateSucceeded(root, buildRecordId, sealedCandidate
                    ?? throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Succeeded finalization requires a sealed Candidate snapshot."));
                break;
            case "failed":
                ValidateFailed(root);
                break;
            case "canceled":
                ValidateCanceled(root);
                break;
            default:
                throw new UnreachableException();
        }

        var declaredHash = ReadDigest(root, "record_hash");
        var computedHash = PepIdentityProjection.ComputeBuildRecordHash(canonicalBytes);
        if (declaredHash != computedHash)
        {
            throw new ProvenanceException(
                ProvenanceFailure.InvalidFinalRecord,
                $"Build Record hash mismatch: declared {declaredHash.Tagged}, computed {computedHash.Tagged}.");
        }

        var canonicalJson = Encoding.UTF8.GetString(canonicalBytes);
        if (!await recordStore.FinalizeOnceAsync(buildRecordId, explicitOutcome, canonicalJson, cancellationToken))
        {
            var stored = await recordStore.GetAsync(buildRecordId, cancellationToken);
            if (stored is null)
            {
                throw new ProvenanceException(ProvenanceFailure.DraftNotFound, $"Build Record '{buildRecordId}' disappeared before finalization.");
            }

            throw new ProvenanceException(
                ProvenanceFailure.FinalizationConflict,
                $"Build Record '{buildRecordId}' is already finalized with different content or outcome.");
        }

        return new FinalizedBuildRecord(buildRecordId, explicitOutcome, computedHash, canonicalBytes);
    }

    private static byte[] CanonicalizeFinalRecord(ReadOnlySpan<byte> json)
    {
        try
        {
            return CanonicalJson.Canonicalize(json);
        }
        catch (Exception exception) when (exception is JsonException or PepCanonicalizationException)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Final Build Record is invalid: {exception.Message}");
        }
    }

    private async ValueTask ThrowAppendFailureAsync(
        BuildRecordId buildRecordId,
        string factId,
        CancellationToken cancellationToken)
    {
        var stored = await recordStore.GetAsync(buildRecordId, cancellationToken);
        if (stored is null)
        {
            throw new ProvenanceException(ProvenanceFailure.DraftNotFound, $"Build Record '{buildRecordId}' has no draft.");
        }

        using var document = ParseJson(stored, ProvenanceFailure.FactConflict, "Stored Build Record is not valid JSON.");
        if (IsFinalized(document.RootElement))
        {
            throw new ProvenanceException(ProvenanceFailure.RecordFinalized, $"Build Record '{buildRecordId}' is already finalized.");
        }

        throw new ProvenanceException(ProvenanceFailure.FactConflict, $"Fact '{factId}' already has different content.");
    }

    private static void ValidateAccumulatedFacts(JsonElement draft, JsonElement finalRecord)
    {
        if (ReadRequiredString(draft, "record_state") != "draft" ||
            !draft.TryGetProperty("facts", out var facts) ||
            facts.ValueKind != JsonValueKind.Object)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "RecordStore did not return a valid draft snapshot.");
        }

        var pointers = new List<IReadOnlyList<string>>();
        foreach (var property in facts.EnumerateObject())
        {
            if (string.Equals(property.Name, InitializationFactId, StringComparison.Ordinal))
            {
                ValidateInitializationFact(property.Value);
                continue;
            }

            var envelope = property.Value;
            if (envelope.ValueKind != JsonValueKind.Object ||
                ReadRequiredString(envelope, "kind") != RecordFactKind)
            {
                throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Fact '{property.Name}' has an invalid envelope.");
            }

            var pointerText = ReadRequiredString(envelope, "record_json_pointer");
            var pointer = ParsePointer(pointerText);
            if (!envelope.TryGetProperty("value", out var expectedValue) || !TryResolvePointer(finalRecord, pointer, out var actualValue))
            {
                throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Fact '{property.Name}' does not resolve in the final Record.");
            }

            if (!CanonicalEquals(expectedValue, actualValue))
            {
                throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Fact '{property.Name}' differs from the final Record.");
            }

            pointers.Add(pointer);
        }

        foreach (var property in finalRecord.EnumerateObject())
        {
            if (!FinalizationProperties.Contains(property.Name))
            {
                EnsureCovered(property.Value, [property.Name], pointers);
            }
        }
    }

    private static void EnsureCovered(
        JsonElement value,
        IReadOnlyList<string> path,
        IReadOnlyList<IReadOnlyList<string>> factPointers)
    {
        if (factPointers.Any(pointer => IsPrefix(pointer, path)))
        {
            return;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                {
                    var properties = value.EnumerateObject().ToArray();
                    if (properties.Length == 0)
                    {
                        throw Uncovered(path);
                    }

                    foreach (var property in properties)
                    {
                        EnsureCovered(property.Value, [.. path, property.Name], factPointers);
                    }

                    return;
                }
            case JsonValueKind.Array:
                {
                    var items = value.EnumerateArray().ToArray();
                    if (items.Length == 0)
                    {
                        throw Uncovered(path);
                    }

                    for (var index = 0; index < items.Length; index++)
                    {
                        EnsureCovered(items[index], [.. path, index.ToString(CultureInfo.InvariantCulture)], factPointers);
                    }

                    return;
                }
            default:
                throw Uncovered(path);
        }
    }

    private static ProvenanceException Uncovered(IReadOnlyList<string> path) =>
        new(ProvenanceFailure.InvalidFinalRecord, $"Final Record value '{FormatPointer(path)}' was not backed by an appended fact.");

    private static bool IsPrefix(IReadOnlyList<string> prefix, IReadOnlyList<string> value)
    {
        if (prefix.Count > value.Count)
        {
            return false;
        }

        for (var index = 0; index < prefix.Count; index++)
        {
            if (!string.Equals(prefix[index], value[index], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static void ValidateInitializationFact(JsonElement envelope)
    {
        if (envelope.ValueKind != JsonValueKind.Object ||
            ReadRequiredString(envelope, "kind") != InitializationFactKind ||
            string.IsNullOrWhiteSpace(ReadRequiredString(envelope, "operation_id")) ||
            string.IsNullOrWhiteSpace(ReadRequiredString(envelope, "request_digest")))
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Draft initialization fact is invalid.");
        }
    }

    private static void RequireExactProperties(
        JsonElement element,
        IReadOnlyCollection<string> expected,
        string description)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Stored {description} is not an object.");
        }
        var actual = element.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        if (actual.Count != expected.Count || expected.Any(name => !actual.Contains(name)))
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Stored {description} has an unexpected shape.");
        }
    }

    private static void ValidateTerminalEnvelope(JsonElement root, BuildRecordId buildRecordId, string explicitOutcome)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            ReadRequiredString(root, "record_projection") != ProjectionVersions.BuildRecord ||
            ReadRequiredString(root, "build_record_id") != buildRecordId.Value ||
            ReadRequiredString(root, "record_state") != "finalized" ||
            ReadRequiredString(root, "outcome") != explicitOutcome)
        {
            throw new ProvenanceException(
                ProvenanceFailure.InvalidFinalRecord,
                "Final Build Record identity, projection, state, or explicit outcome does not match the command.");
        }

        var finalizedUtc = ReadRequiredString(root, "finalized_utc");
        if (!DateTimeOffset.TryParse(finalizedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Final Build Record requires a valid finalized_utc timestamp.");
        }
    }

    private static void ValidateSucceeded(JsonElement root, BuildRecordId recordId, CandidateSnapshot candidate)
    {
        if (candidate.StorageState != CandidateStorageState.Sealed || candidate.BuildRecordId != recordId)
        {
            throw new ProvenanceException(
                ProvenanceFailure.InvalidFinalRecord,
                "Succeeded finalization requires a sealed Candidate bound to this Build Record.");
        }

        if (root.TryGetProperty("failure", out _) || root.TryGetProperty("cancellation", out _))
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Succeeded Build Record cannot contain terminal failure or cancellation facts.");
        }

        ValidatePlanReference(ReadRequiredObject(root, "resolved_product_plan"));

        var candidateRecord = ReadRequiredObject(root, "candidate_distribution");
        RequireEqual(ReadRequiredString(candidateRecord, "candidate_projection"), ProjectionVersions.Candidate, "candidate_projection");
        RequireEqual(ReadRequiredString(candidateRecord, "candidate_id"), candidate.CandidateId.Value, "candidate_id");
        RequireEqual(ReadRequiredString(candidateRecord, "distribution_id"), candidate.DistributionId.Value, "distribution_id");
        RequireEqual(ReadRequiredString(candidateRecord, "unsigned_manifest_digest"), candidate.UnsignedManifestDigest.Tagged, "unsigned_manifest_digest");
        RequireEqual(ReadRequiredString(candidateRecord, "payload_manifest_digest"), candidate.PayloadManifestDigest.Tagged, "payload_manifest_digest");

        var candidateRef = ReadRequiredString(candidateRecord, "candidate_ref");
        var expectedRef = CandidateReference(candidate.CandidateId);
        RequireEqual(candidateRef, expectedRef, "candidate_ref");

        var sealedUtcText = ReadRequiredString(candidateRecord, "sealed_utc");
        if (!DateTimeOffset.TryParse(sealedUtcText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var sealedUtc) ||
            sealedUtc.ToUniversalTime() != candidate.SealedUtc.ToUniversalTime())
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Candidate sealed_utc does not match the sealed snapshot.");
        }

        var packageStages = ReadRequiredArray(root, "stages")
            .EnumerateArray()
            .Where(stage =>
                stage.ValueKind == JsonValueKind.Object &&
                stage.TryGetProperty("stage", out var stageName) &&
                stageName.GetString() == "package")
            .ToArray();
        if (packageStages.Length != 1 || ReadRequiredString(packageStages[0], "outcome") != "PASS")
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Succeeded Build Record requires one passing package stage.");
        }

        var package = packageStages[0];
        var packageFacts = ReadRequiredObject(package, "facts");
        RequireEqual(ReadRequiredString(packageFacts, "distribution_id"), candidate.DistributionId.Value, "package distribution_id");
        RequireEqual(ReadRequiredString(packageFacts, "payload_manifest_digest"), candidate.PayloadManifestDigest.Tagged, "package payload_manifest_digest");
        _ = ReadRequiredString(packageFacts, "manifest_signature");

        var hasManifestOutput = ReadRequiredArray(root, "outputs")
            .EnumerateArray()
            .Any(output =>
                output.ValueKind == JsonValueKind.Object &&
                output.TryGetProperty("path", out var path) &&
                path.GetString() == "distribution-manifest.json" &&
                output.TryGetProperty("hash", out var hash) &&
                !string.IsNullOrWhiteSpace(hash.GetString()));
        if (!hasManifestOutput)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Succeeded Build Record requires the signed Distribution Manifest output fact.");
        }
    }

    private static void ValidateFailed(JsonElement root)
    {
        var failure = ReadRequiredObject(root, "failure");
        var code = ReadRequiredString(failure, "code");
        var stage = ReadRequiredString(failure, "stage");
        _ = ReadRequiredString(failure, "message");

        ValidateTerminalPlanState(root, failure, stage);

        if (!string.Equals(code, "process_lost", StringComparison.Ordinal))
        {
            return;
        }

        var recovery = ReadRequiredObject(root, "recovery");
        if (!ReadRequiredBoolean(recovery, "owner_lease_expired") ||
            !ReadRequiredBoolean(recovery, "executor_absence_confirmed") ||
            ReadRequiredString(recovery, "staging_disposition") != "quarantined")
        {
            throw new ProvenanceException(
                ProvenanceFailure.InvalidFinalRecord,
                "process_lost requires expired-owner, confirmed-executor-absence, and quarantined-staging facts.");
        }
    }

    private static void ValidateCanceled(JsonElement root)
    {
        if (root.TryGetProperty("failure", out _))
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Canceled Build Record cannot contain a failure terminal fact.");
        }

        var cancellation = ReadRequiredObject(root, "cancellation");
        _ = ReadRequiredString(cancellation, "code");
        var stage = ReadRequiredString(cancellation, "stage");
        ValidateTerminalPlanState(root, cancellation, stage);
        if (!ReadRequiredBoolean(cancellation, "executor_exit_confirmed"))
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Canceled finalization requires confirmed executor exit.");
        }
    }

    private static void ValidateTerminalPlanState(JsonElement root, JsonElement terminalFact, string stage)
    {
        if (!DerivationStages.Contains(stage))
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Unknown terminal stage '{stage}'.");
        }

        var hasPlan = root.TryGetProperty("resolved_product_plan", out var plan);
        if (hasPlan)
        {
            ValidatePlanReference(plan);
        }

        var afterResolve = stage is "materialize" or "build" or "conformance" or "package" or "seal_candidate" or "finalize_record";
        if (afterResolve && !hasPlan)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Terminal stage '{stage}' requires a closed Plan Blob reference.");
        }

        if (terminalFact.TryGetProperty("plan_created", out var planCreated))
        {
            if (planCreated.ValueKind is not (JsonValueKind.True or JsonValueKind.False) || planCreated.GetBoolean() != hasPlan)
            {
                throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "plan_created must agree with the presence of resolved_product_plan.");
            }

            return;
        }

        if (!hasPlan)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "A terminal Record without a Plan must state plan_created=false.");
        }
    }

    private static void ValidatePlanReference(JsonElement plan)
    {
        if (plan.ValueKind != JsonValueKind.Object || ReadRequiredString(plan, "plan_projection") != ProjectionVersions.PlanCore)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Resolved Plan reference must use pep.plan-core/v1.");
        }

        Sha256Digest digest;
        try
        {
            digest = new Sha256Digest(ReadRequiredString(plan, "plan_digest"));
        }
        catch (ArgumentException exception)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Resolved Plan digest is invalid: {exception.Message}");
        }

        var expectedVariant = $"variant-sha256-{digest.Hex}";
        var expectedReference = $"pep://plan-blobs/{ProjectionVersions.PlanCore}/sha256/{digest.Hex}";
        if (ReadRequiredString(plan, "variant_id") != expectedVariant ||
            ReadRequiredString(plan, "plan_blob_ref") != expectedReference)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Resolved Plan digest, variant ID, and Blob reference are inconsistent.");
        }
    }

    private static string CandidateReference(CandidateId candidateId)
    {
        const string prefix = "candidate-sha256-";
        if (!candidateId.Value.StartsWith(prefix, StringComparison.Ordinal) ||
            candidateId.Value.Length != prefix.Length + 64 ||
            candidateId.Value[prefix.Length..].Any(character => !Uri.IsHexDigit(character)))
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, "Candidate ID is not a pep.candidate/v1 SHA-256 identity.");
        }

        return $"pep://candidate-distributions/{ProjectionVersions.Candidate}/sha256/{candidateId.Value[prefix.Length..].ToLowerInvariant()}";
    }

    private static void RequireEqual(string actual, string expected, string field)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Candidate {field} does not match the sealed snapshot.");
        }
    }

    private static bool CanonicalEquals(JsonElement left, JsonElement right) =>
        CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(left.GetRawText()))
            .AsSpan()
            .SequenceEqual(CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(right.GetRawText())));

    private static bool TryResolvePointer(JsonElement root, IReadOnlyList<string> pointer, out JsonElement value)
    {
        value = root;
        foreach (var segment in pointer)
        {
            if (value.ValueKind == JsonValueKind.Object)
            {
                if (!value.TryGetProperty(segment, out value))
                {
                    return false;
                }

                continue;
            }

            if (value.ValueKind == JsonValueKind.Array &&
                int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out var index) &&
                index >= 0 &&
                index < value.GetArrayLength())
            {
                value = value[index];
                continue;
            }

            return false;
        }

        return true;
    }

    private static IReadOnlyList<string> ParsePointer(string pointer)
    {
        ArgumentNullException.ThrowIfNull(pointer);
        if (pointer.Length == 0)
        {
            return [];
        }

        if (pointer[0] != '/')
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFact, "Record JSON Pointer must be empty or start with '/'.");
        }

        return pointer.Split('/')[1..].Select(DecodePointerSegment).ToArray();
    }

    private static string DecodePointerSegment(string segment)
    {
        var result = new StringBuilder(segment.Length);
        for (var index = 0; index < segment.Length; index++)
        {
            if (segment[index] != '~')
            {
                result.Append(segment[index]);
                continue;
            }

            if (++index >= segment.Length || segment[index] is not ('0' or '1'))
            {
                throw new ProvenanceException(ProvenanceFailure.InvalidFact, "Record JSON Pointer contains an invalid escape.");
            }

            result.Append(segment[index] == '0' ? '~' : '/');
        }

        return result.ToString();
    }

    private static string FormatPointer(IReadOnlyList<string> segments) =>
        "/" + string.Join('/', segments.Select(segment => segment.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal)));

    private static bool IsFinalized(JsonElement record) =>
        record.ValueKind == JsonValueKind.Object &&
        record.TryGetProperty("record_state", out var state) &&
        state.ValueKind == JsonValueKind.String &&
        state.GetString() == "finalized";

    private static JsonElement ReadRequiredObject(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.Object)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Build Record requires object '{property}'.");
        }

        return value;
    }

    private static JsonElement ReadRequiredArray(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Build Record requires array '{property}'.");
        }

        return value;
    }

    private static string ReadRequiredString(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Build Record requires non-empty string '{property}'.");
        }

        return value.GetString()!;
    }

    private static bool ReadRequiredBoolean(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var value) || value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Build Record requires boolean '{property}'.");
        }

        return value.GetBoolean();
    }

    private static Sha256Digest ReadDigest(JsonElement parent, string property)
    {
        try
        {
            return new Sha256Digest(ReadRequiredString(parent, property));
        }
        catch (ArgumentException exception)
        {
            throw new ProvenanceException(ProvenanceFailure.InvalidFinalRecord, $"Build Record {property} is invalid: {exception.Message}");
        }
    }

    private static JsonDocument ParseJson(string json, ProvenanceFailure failure, string message)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new ProvenanceException(failure, $"{message} {exception.Message}");
        }
    }

    private static void ValidateBuildRecordId(BuildRecordId buildRecordId)
    {
        if (string.IsNullOrWhiteSpace(buildRecordId.Value))
        {
            throw new ArgumentException("Build Record ID is required.", nameof(buildRecordId));
        }
    }
}
