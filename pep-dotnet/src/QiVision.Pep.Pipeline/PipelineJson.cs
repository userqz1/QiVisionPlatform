using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Provenance;

namespace QiVision.Pep.Pipeline;

internal static class PipelineJson
{
    public static string ComputeStartRequestDigest(StartDerivationCommand command, BuildExecutionContractBinding? binding) =>
        Sha256Digest.Compute(CanonicalJson.Serialize(new
        {
            product_id = command.Identity.ProductId,
            product_version = command.Identity.ProductVersion,
            expected_source_revision = command.ExpectedSourceRevision.Tagged,
            target = command.Target,
            build_execution_binding = binding is null ? null : new
            {
                build_input_digest = binding.BuildInputDigest.Tagged,
                build_profile_digest = binding.BuildProfileDigest.Tagged,
                expected_adapter_digest = binding.ExpectedAdapterDigest.Tagged,
                expected_toolchain_closure_digest = binding.ExpectedToolchainClosureDigest.Tagged
            }
        })).Tagged;

    public static string ComputeCancelRequestDigest(CancelDerivationCommand command) =>
        Sha256Digest.Compute(CanonicalJson.Serialize(new
        {
            operation_id = command.OperationId.ToString()
        })).Tagged;

    public static string SerializeCancelResult(DerivationCancelRequestResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var versioned = result.Operation
            ?? throw new PipelineException(PipelineErrorCodes.InvalidRequest, "A persisted cancellation result must identify an Operation.");
        var operation = versioned.Value;
        return Encoding.UTF8.GetString(CanonicalJson.Serialize(new
        {
            outcome = CancelOutcomeName(result.Outcome),
            operation = new
            {
                operation_id = operation.OperationId.ToString(),
                build_record_id = operation.BuildRecordId.Value,
                state = StateName(operation.State),
                stage = StageName(operation.Stage),
                request_digest = operation.RequestDigest,
                cancel_requested = operation.CancelRequested,
                next_event_sequence = operation.NextEventSequence,
                updated_utc = operation.UpdatedUtc.UtcDateTime.ToString("O"),
                version = versioned.Version
            }
        }));
    }

    public static DerivationCancelRequestResult ReadCancelResult(string responseJson)
    {
        if (string.IsNullOrWhiteSpace(responseJson))
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Completed cancellation idempotency entry has no response.");
        }

        try
        {
            var canonical = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(responseJson));
            if (!canonical.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(responseJson)))
            {
                throw new PipelineException(PipelineErrorCodes.StoreConflict, "Completed cancellation response is not canonical JSON.");
            }

            using var document = JsonDocument.Parse(canonical);
            var root = document.RootElement;
            var operation = root.GetProperty("operation");
            var operationId = ParseOperationId(Required(operation, "operation_id"));
            var snapshot = new DerivationOperationSnapshot(
                operationId,
                new BuildRecordId(Required(operation, "build_record_id")),
                ParseState(Required(operation, "state")),
                ParseStage(Required(operation, "stage")),
                Required(operation, "request_digest"),
                operation.GetProperty("cancel_requested").GetBoolean(),
                operation.GetProperty("next_event_sequence").GetInt64(),
                DateTimeOffset.Parse(
                    Required(operation, "updated_utc"),
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind));
            var version = operation.GetProperty("version").GetInt64();
            if (version < 0 || snapshot.NextEventSequence < 1 || snapshot.UpdatedUtc.Offset != TimeSpan.Zero)
            {
                throw new PipelineException(PipelineErrorCodes.StoreConflict, "Completed cancellation response contains an invalid version, sequence, or timestamp.");
            }
            var result = new DerivationCancelRequestResult(
                ParseCancelOutcome(Required(root, "outcome")),
                new Versioned<DerivationOperationSnapshot>(snapshot, version));
            if (!string.Equals(SerializeCancelResult(result), responseJson, StringComparison.Ordinal))
            {
                throw new PipelineException(PipelineErrorCodes.StoreConflict, "Completed cancellation response contains an unknown or non-canonical field shape.");
            }
            return result;
        }
        catch (PipelineException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Completed cancellation response is invalid.", exception);
        }
    }

    public static BuildRecordId DeriveBuildRecordId(OperationId operationId, string requestDigest) =>
        new("br-sha256-" + Sha256Digest.Compute(CanonicalJson.Serialize(new
        {
            operation_id = operationId.ToString(),
            request_digest = requestDigest
        })).Hex);

    public static string SerializeAccepted(DerivationAccepted accepted) =>
        Encoding.UTF8.GetString(CanonicalJson.Serialize(new
        {
            outcome = "accepted",
            operation_id = accepted.OperationId.ToString(),
            build_record_id = accepted.BuildRecordId.Value
        }));

    public static DerivationAccepted ReadAccepted(string responseJson)
    {
        if (string.IsNullOrWhiteSpace(responseJson))
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Completed derivation idempotency entry has no response.");
        }
        try
        {
            var bytes = Encoding.UTF8.GetBytes(responseJson);
            var canonical = CanonicalJson.Canonicalize(bytes);
            if (!canonical.AsSpan().SequenceEqual(bytes))
            {
                throw new PipelineException(PipelineErrorCodes.StoreConflict, "Completed derivation response is not canonical JSON.");
            }
            using var document = JsonDocument.Parse(canonical);
            var root = document.RootElement;
            if (!string.Equals(Required(root, "outcome"), "accepted", StringComparison.Ordinal))
            {
                throw new PipelineException(PipelineErrorCodes.StoreConflict, "Completed derivation response has an invalid outcome.");
            }
            var result = new DerivationAccepted(
                ParseOperationId(Required(root, "operation_id")),
                new BuildRecordId(Required(root, "build_record_id")));
            if (!string.Equals(SerializeAccepted(result), responseJson, StringComparison.Ordinal))
            {
                throw new PipelineException(PipelineErrorCodes.StoreConflict, "Completed derivation response contains an unknown or non-canonical field shape.");
            }
            return result;
        }
        catch (PipelineException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Completed derivation response is invalid.", exception);
        }
    }

    public static PipelinePlan ReadPlan(CanonicalDocument plan)
    {
        if (plan.Projection != ProjectionVersions.PlanCore ||
            Sha256Digest.Compute(plan.CanonicalBytes.Span) != plan.Digest ||
            !CanonicalJson.Canonicalize(plan.CanonicalBytes.Span).AsSpan().SequenceEqual(plan.CanonicalBytes.Span))
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Plan Core is not a canonical, digest-bound v1 document.");
        }

        try
        {
            using var document = JsonDocument.Parse(plan.CanonicalBytes);
            var root = document.RootElement;
            var definition = root.GetProperty("definition");
            return new PipelinePlan(
                Required(definition, "product_id"),
                Required(definition, "product_version"),
                Required(root, "platform_release_id"),
                ReadIdentities(root, "resolved_capabilities", "capability_id", "version"),
                ReadIdentities(root, "extensions", "extension_id", "version"));
        }
        catch (PipelineException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Plan Core cannot be projected for pipeline consumption.", exception);
        }
    }

    public static ReadOnlyMemory<byte> JsonValue(object value) => CanonicalJson.Serialize(value);

    public static BuildRecordFact Fact(string id, string pointer, object value) =>
        new(id, pointer, JsonValue(value));

    public static JsonNode ParseNode(ReadOnlySpan<byte> bytes) =>
        JsonNode.Parse(bytes) ?? throw new PipelineException(PipelineErrorCodes.StoreConflict, "Persisted pipeline fact is empty JSON.");

    public static JsonNode? FindFact(BuildRecordRecoverySnapshot snapshot, string pointer) =>
        snapshot.Facts
            .Where(fact => string.Equals(fact.RecordJsonPointer, pointer, StringComparison.Ordinal))
            .Select(fact => ParseNode(fact.CanonicalValueJson.Span))
            .SingleOrDefault();

    public static byte[] CreateFinalRecord(
        BuildRecordRecoverySnapshot snapshot,
        string outcome,
        DateTimeOffset finalizedUtc)
    {
        var root = new JsonObject
        {
            ["record_projection"] = ProjectionVersions.BuildRecord,
            ["build_record_id"] = snapshot.BuildRecordId.Value,
            ["record_state"] = "finalized",
            ["outcome"] = outcome,
            ["finalized_utc"] = finalizedUtc.UtcDateTime.ToString("O"),
            ["record_hash"] = "sha256:" + new string('0', 64)
        };

        foreach (var fact in snapshot.Facts)
        {
            SetPointer(root, fact.RecordJsonPointer, ParseNode(fact.CanonicalValueJson.Span));
        }

        var first = CanonicalJson.Serialize(root);
        root["record_hash"] = PepIdentityProjection.ComputeBuildRecordHash(first).Tagged;
        return CanonicalJson.Serialize(root);
    }

    public static string BuildExecutionRequest(
        OperationId operationId,
        BuildRecordId buildRecordId,
        PlanBlobRef plan,
        string target,
        BuildExecutionContractBinding? binding = null) =>
        binding is null
            ? Encoding.UTF8.GetString(CanonicalJson.Serialize(new
            {
                schema = "pep.build-execution-request/v1",
                operation_id = operationId.ToString(),
                build_record_id = buildRecordId.Value,
                // build-execution-request/v1 carries its own logical locator shape;
                // it is not the PlanBlobStore physical/reference URI.
                plan_ref = new { uri = $"pep://plans/{plan.Digest.Tagged}", projection = plan.Projection, digest = plan.Digest.Tagged },
                target,
                staging_scope_id = operationId.ToString(),
                executor_profile_id = "mock.fixed-fixture",
                executor_profile_version = "1"
            }))
            : Encoding.UTF8.GetString(CanonicalJson.Serialize(new
            {
                schema = "qivision.build-execution-request/v2",
                operation_id = operationId.ToString(),
                build_record_id = buildRecordId.Value,
                plan_ref = new { uri = $"pep://plans/{plan.Digest.Tagged}", projection = plan.Projection, digest = plan.Digest.Tagged },
                target,
                staging_scope_id = operationId.ToString(),
                build_input_ref = new
                {
                    uri = $"pep://build-inputs/{binding.BuildInputDigest.Tagged}",
                    projection = "qivision.build-input/v1",
                    digest = binding.BuildInputDigest.Tagged
                },
                build_profile_ref = new
                {
                    uri = $"pep://build-profiles/{binding.BuildProfileDigest.Tagged}",
                    projection = "qivision.build-profile/v1",
                    digest = binding.BuildProfileDigest.Tagged
                }
            }));

    private static IReadOnlyList<string> ReadIdentities(
        JsonElement root,
        string property,
        string idProperty,
        string versionProperty)
    {
        var values = root.GetProperty(property).EnumerateArray()
            .Select(item => $"{Required(item, idProperty)}@{Required(item, versionProperty)}")
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (values.Distinct(StringComparer.Ordinal).Count() != values.Length)
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, $"Plan Core contains duplicate {property} identities.");
        }
        return values;
    }

    private static string Required(JsonElement element, string property)
    {
        var value = element.GetProperty(property).GetString();
        return !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new PipelineException(PipelineErrorCodes.StoreConflict, $"Plan field '{property}' is empty.");
    }

    private static OperationId ParseOperationId(string value)
    {
        const string prefix = "op-";
        if (!value.StartsWith(prefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(value[prefix.Length..], "D", out var parsed))
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Cancellation response contains an invalid Operation identity.");
        }
        return new OperationId(parsed);
    }

    private static string CancelOutcomeName(DerivationCancelRequestOutcome outcome) => outcome switch
    {
        DerivationCancelRequestOutcome.Requested => "requested",
        DerivationCancelRequestOutcome.AlreadyRequested => "already_requested",
        DerivationCancelRequestOutcome.SuccessCommitStarted => "success_commit_started",
        DerivationCancelRequestOutcome.AlreadyTerminal => "already_terminal",
        DerivationCancelRequestOutcome.OperationNotFound => "operation_not_found",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown cancellation outcome.")
    };

    private static DerivationCancelRequestOutcome ParseCancelOutcome(string value) => value switch
    {
        "requested" => DerivationCancelRequestOutcome.Requested,
        "already_requested" => DerivationCancelRequestOutcome.AlreadyRequested,
        "success_commit_started" => DerivationCancelRequestOutcome.SuccessCommitStarted,
        "already_terminal" => DerivationCancelRequestOutcome.AlreadyTerminal,
        "operation_not_found" => DerivationCancelRequestOutcome.OperationNotFound,
        _ => throw new PipelineException(PipelineErrorCodes.StoreConflict, "Cancellation response contains an unknown outcome.")
    };

    private static string StateName(DerivationState state) => state switch
    {
        DerivationState.Initializing => "initializing",
        DerivationState.Queued => "queued",
        DerivationState.Running => "running",
        DerivationState.CancelRequested => "cancel_requested",
        DerivationState.Succeeded => "succeeded",
        DerivationState.Failed => "failed",
        DerivationState.Canceled => "canceled",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown derivation state.")
    };

    private static DerivationState ParseState(string value) => value switch
    {
        "initializing" => DerivationState.Initializing,
        "queued" => DerivationState.Queued,
        "running" => DerivationState.Running,
        "cancel_requested" => DerivationState.CancelRequested,
        "succeeded" => DerivationState.Succeeded,
        "failed" => DerivationState.Failed,
        "canceled" => DerivationState.Canceled,
        _ => throw new PipelineException(PipelineErrorCodes.StoreConflict, "Cancellation response contains an unknown derivation state.")
    };

    private static string StageName(DerivationStage stage) => stage switch
    {
        DerivationStage.Initialize => "initialize",
        DerivationStage.Validate => "validate",
        DerivationStage.Resolve => "resolve",
        DerivationStage.Materialize => "materialize",
        DerivationStage.Build => "build",
        DerivationStage.Conformance => "conformance",
        DerivationStage.Package => "package",
        DerivationStage.SealCandidate => "seal_candidate",
        DerivationStage.FinalizeRecord => "finalize_record",
        _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "Unknown derivation stage.")
    };

    private static DerivationStage ParseStage(string value) => value switch
    {
        "initialize" => DerivationStage.Initialize,
        "validate" => DerivationStage.Validate,
        "resolve" => DerivationStage.Resolve,
        "materialize" => DerivationStage.Materialize,
        "build" => DerivationStage.Build,
        "conformance" => DerivationStage.Conformance,
        "package" => DerivationStage.Package,
        "seal_candidate" => DerivationStage.SealCandidate,
        "finalize_record" => DerivationStage.FinalizeRecord,
        _ => throw new PipelineException(PipelineErrorCodes.StoreConflict, "Cancellation response contains an unknown derivation stage.")
    };

    private static void SetPointer(JsonObject root, string pointer, JsonNode value)
    {
        if (string.IsNullOrEmpty(pointer) || pointer[0] != '/')
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, $"Recovery fact pointer '{pointer}' is invalid.");
        }
        var segments = pointer[1..].Split('/').Select(Unescape).ToArray();
        JsonNode current = root;
        for (var index = 0; index < segments.Length - 1; index++)
        {
            var nextIsArray = int.TryParse(segments[index + 1], out _);
            current = current switch
            {
                JsonObject obj => obj[segments[index]] ??= nextIsArray ? new JsonArray() : new JsonObject(),
                JsonArray array => EnsureArrayItem(array, ParseIndex(segments[index]), nextIsArray),
                _ => throw new PipelineException(PipelineErrorCodes.StoreConflict, "Recovery facts contain overlapping scalar pointers.")
            };
        }

        var last = segments[^1];
        switch (current)
        {
            case JsonObject obj when !obj.ContainsKey(last):
                obj[last] = value;
                break;
            case JsonArray array:
                var itemIndex = ParseIndex(last);
                while (array.Count <= itemIndex) array.Add(null);
                if (array[itemIndex] is not null)
                {
                    throw new PipelineException(PipelineErrorCodes.StoreConflict, $"Recovery fact pointer '{pointer}' appears more than once.");
                }
                array[itemIndex] = value;
                break;
            default:
                throw new PipelineException(PipelineErrorCodes.StoreConflict, $"Recovery fact pointer '{pointer}' overlaps another fact.");
        }
    }

    private static JsonNode EnsureArrayItem(JsonArray array, int index, bool nextIsArray)
    {
        while (array.Count <= index) array.Add(null);
        return array[index] ??= nextIsArray ? new JsonArray() : new JsonObject();
    }

    private static int ParseIndex(string value) =>
        int.TryParse(value, out var index) && index >= 0
            ? index
            : throw new PipelineException(PipelineErrorCodes.StoreConflict, $"Recovery fact array index '{value}' is invalid.");

    private static string Unescape(string value) => value.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
}
