using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Provenance;
using QiVision.Pep.Testing;

var scenarios = new (string Name, Func<Task> Run)[]
{
    ("four_terminal_goldens_finalize_with_frozen_hashes", FourTerminalGoldensFinalizeWithFrozenHashesAsync),
    ("draft_and_fact_replays_are_idempotent", DraftAndFactReplaysAreIdempotentAsync),
    ("finalized_record_replay_is_idempotent_but_changes_are_rejected", FinalizedRecordReplayIsIdempotentAsync),
    ("succeeded_finalization_requires_matching_sealed_candidate", SucceededRequiresMatchingSealedCandidateAsync),
    ("terminal_fact_requirements_are_enforced", TerminalFactRequirementsAreEnforcedAsync),
    ("final_record_must_be_backed_by_accumulated_facts", FinalRecordMustBeBackedByFactsAsync),
    ("incomplete_create_window_is_not_stolen_and_can_be_recovered", IncompleteCreateWindowCanBeRecoveredAsync),
    ("missing_draft_and_invalid_fact_are_rejected", MissingDraftAndInvalidFactAreRejectedAsync),
    ("draft_recovery_projection_is_strict_and_stable", DraftRecoveryProjectionIsStrictAndStableAsync),
    ("finalized_recovery_projection_verifies_frozen_hash", FinalizedRecoveryProjectionVerifiesFrozenHashAsync)
};

var failures = new List<string>();
foreach (var scenario in scenarios)
{
    try
    {
        await scenario.Run();
        Console.WriteLine($"PASS {scenario.Name}");
    }
    catch (Exception exception)
    {
        failures.Add($"FAIL {scenario.Name}: {exception.GetType().Name}: {exception.Message}");
        Console.Error.WriteLine(failures[^1]);
    }
}

Console.WriteLine($"RESULT {scenarios.Length - failures.Count}/{scenarios.Length} PASS");
return failures.Count == 0 ? 0 : 1;

static async Task FourTerminalGoldensFinalizeWithFrozenHashesAsync()
{
    var cases = new[]
    {
        new GoldenCase("build-record.example.json", "succeeded", "6972cb99f97a93bae54302081fec91fb1004ce7563c42aad23abd1a8f363b709"),
        new GoldenCase("build-record.failed.example.json", "failed", "7d25be5ad04280e324bc6f1d0c0f3daf1b002f97a54f43dd256bb2703742b195"),
        new GoldenCase("build-record.canceled.example.json", "canceled", "5ca853841e8da65ba64e6b23ea9463dc58fc16e33ba8f4228c9a8b66ccb2e184"),
        new GoldenCase("build-record.process-lost.example.json", "failed", "fdb0fb0459c5be2e84284160ddb31253c90f480637828b5b7b4760ab0272b01e")
    };

    foreach (var item in cases)
    {
        var json = await ReadGoldenAsync(item.FileName);
        using var document = JsonDocument.Parse(json);
        var recordId = new BuildRecordId(document.RootElement.GetProperty("build_record_id").GetString()!);
        var store = new InMemoryRecordStore();
        var provenance = new BuildRecordProvenance(store);
        await provenance.CreateDraftAsync(recordId, OperationId.New(), "request-golden");
        await AppendGoldenFactsAsync(provenance, recordId, document.RootElement);

        var result = item.Outcome switch
        {
            "succeeded" => await provenance.FinalizeSucceededAsync(recordId, json, CandidateFromGolden(document.RootElement, recordId)),
            "failed" => await provenance.FinalizeFailedAsync(recordId, json),
            "canceled" => await provenance.FinalizeCanceledAsync(recordId, json),
            _ => throw new InvalidOperationException("Unexpected Golden outcome.")
        };

        Equal(item.ExpectedHash, result.RecordHash.Hex, $"{item.FileName} returned hash");
        Equal(item.ExpectedHash, PepIdentityProjection.ComputeBuildRecordHash(result.CanonicalBytes.Span).Hex, $"{item.FileName} recomputed hash");
        var stored = await store.GetAsync(recordId, default) ?? throw new InvalidOperationException("Finalized Record was not stored.");
        Equal(item.ExpectedHash, PepIdentityProjection.ComputeBuildRecordHash(Encoding.UTF8.GetBytes(stored)).Hex, $"{item.FileName} stored hash");
    }
}

static async Task DraftAndFactReplaysAreIdempotentAsync()
{
    var store = new InMemoryRecordStore();
    var provenance = new BuildRecordProvenance(store);
    var recordId = new BuildRecordId("br-replay");
    var operationId = OperationId.New();

    await provenance.CreateDraftAsync(recordId, operationId, "request-a");
    await provenance.CreateDraftAsync(recordId, operationId, "request-a");
    await ExpectAsync(ProvenanceFailure.DraftConflict, () =>
        provenance.CreateDraftAsync(recordId, OperationId.New(), "request-b").AsTask());

    await provenance.AppendFactAsync(recordId, Fact("derivation", "/derivation", "{\"target\":\"windows-x64\",\"product_id\":\"mock\"}"));
    await provenance.AppendFactAsync(recordId, Fact("derivation", "/derivation", "{ \"product_id\": \"mock\", \"target\": \"windows-x64\" }"));
    await ExpectAsync(ProvenanceFailure.FactConflict, () =>
        provenance.AppendFactAsync(recordId, Fact("derivation", "/derivation", "{\"product_id\":\"other\"}")).AsTask());

    var draft = await store.GetAsync(recordId, default) ?? throw new InvalidOperationException("Draft missing.");
    using var document = JsonDocument.Parse(draft);
    Equal("draft", document.RootElement.GetProperty("record_state").GetString(), "draft state");
    True(document.RootElement.GetProperty("facts").TryGetProperty("provenance.initialization", out _), "initialization fact missing");
}

static async Task FinalizedRecordReplayIsIdempotentAsync()
{
    var json = await ReadGoldenAsync("build-record.failed.example.json");
    using var document = JsonDocument.Parse(json);
    var recordId = new BuildRecordId(document.RootElement.GetProperty("build_record_id").GetString()!);
    var store = new InMemoryRecordStore();
    var provenance = new BuildRecordProvenance(store);
    await provenance.CreateDraftAsync(recordId, OperationId.New(), "request-finalize");
    await AppendGoldenFactsAsync(provenance, recordId, document.RootElement);

    var first = await provenance.FinalizeFailedAsync(recordId, json);
    var replay = await provenance.FinalizeFailedAsync(recordId, CanonicalJson.Canonicalize(json));
    Equal(first.RecordHash, replay.RecordHash, "same finalization replay hash");

    await ExpectAsync(ProvenanceFailure.RecordFinalized, () =>
        provenance.AppendFactAsync(recordId, Fact("late", "/late", "true")).AsTask());

    var changed = JsonNode.Parse(json)!.AsObject();
    changed["failure"]!["message"] = "different failure";
    var changedJson = RewriteHash(changed);
    await ExpectAsync(ProvenanceFailure.FinalizationConflict, () =>
        provenance.FinalizeFailedAsync(recordId, changedJson).AsTask());
}

static async Task SucceededRequiresMatchingSealedCandidateAsync()
{
    var json = await ReadGoldenAsync("build-record.example.json");
    using var document = JsonDocument.Parse(json);
    var recordId = new BuildRecordId(document.RootElement.GetProperty("build_record_id").GetString()!);
    var candidate = CandidateFromGolden(document.RootElement, recordId);

    await AssertRejectedAsync(candidate with { StorageState = CandidateStorageState.Staging });
    await AssertRejectedAsync(candidate with { DistributionId = new DistributionId("distribution-sha256-" + new string('0', 64)) });
    await AssertRejectedAsync(candidate with { BuildRecordId = new BuildRecordId("br-other") });

    async Task AssertRejectedAsync(CandidateSnapshot invalidCandidate)
    {
        var store = new InMemoryRecordStore();
        var provenance = new BuildRecordProvenance(store);
        await provenance.CreateDraftAsync(recordId, OperationId.New(), "request-candidate-negative");
        await AppendGoldenFactsAsync(provenance, recordId, document.RootElement);
        await ExpectAsync(ProvenanceFailure.InvalidFinalRecord, () =>
            provenance.FinalizeSucceededAsync(recordId, json, invalidCandidate).AsTask());
        using var draft = JsonDocument.Parse(await store.GetAsync(recordId, default) ?? throw new InvalidOperationException("Draft disappeared."));
        Equal("draft", draft.RootElement.GetProperty("record_state").GetString(), "rejected success keeps draft");
    }
}

static async Task TerminalFactRequirementsAreEnforcedAsync()
{
    await AssertInvalidAsync("build-record.failed.example.json", node => node.Remove("failure"), "failed");
    await AssertInvalidAsync("build-record.failed.example.json", node => node.Remove("resolved_product_plan"), "failed");
    await AssertInvalidAsync("build-record.failed.example.json", node => node["failure"]!["stage"] = "unknown", "failed");
    await AssertInvalidAsync("build-record.process-lost.example.json", node => node["recovery"]!["executor_absence_confirmed"] = false, "failed");
    await AssertInvalidAsync("build-record.canceled.example.json", node => node["cancellation"]!["executor_exit_confirmed"] = false, "canceled");
    await AssertInvalidAsync("build-record.canceled.example.json", node => node["cancellation"]!["plan_created"] = true, "canceled");

    var canceled = await ReadGoldenAsync("build-record.canceled.example.json");
    using var canceledDocument = JsonDocument.Parse(canceled);
    var canceledId = new BuildRecordId(canceledDocument.RootElement.GetProperty("build_record_id").GetString()!);
    var store = new InMemoryRecordStore();
    var provenance = new BuildRecordProvenance(store);
    await provenance.CreateDraftAsync(canceledId, OperationId.New(), "request-explicit-outcome");
    await AppendGoldenFactsAsync(provenance, canceledId, canceledDocument.RootElement);
    await ExpectAsync(ProvenanceFailure.InvalidFinalRecord, () => provenance.FinalizeFailedAsync(canceledId, canceled).AsTask());

    static async Task AssertInvalidAsync(string fileName, Action<JsonObject> mutate, string outcome)
    {
        var original = await ReadGoldenAsync(fileName);
        var node = JsonNode.Parse(original)!.AsObject();
        mutate(node);
        var changed = RewriteHash(node);
        using var document = JsonDocument.Parse(changed);
        var recordId = new BuildRecordId(document.RootElement.GetProperty("build_record_id").GetString()!);
        var store = new InMemoryRecordStore();
        var provenance = new BuildRecordProvenance(store);
        await provenance.CreateDraftAsync(recordId, OperationId.New(), "request-terminal-negative");
        await AppendGoldenFactsAsync(provenance, recordId, document.RootElement);
        await ExpectAsync(ProvenanceFailure.InvalidFinalRecord, () =>
            (outcome == "failed"
                ? provenance.FinalizeFailedAsync(recordId, changed)
                : provenance.FinalizeCanceledAsync(recordId, changed)).AsTask());
    }
}

static async Task FinalRecordMustBeBackedByFactsAsync()
{
    var json = await ReadGoldenAsync("build-record.failed.example.json");
    using var document = JsonDocument.Parse(json);
    var recordId = new BuildRecordId(document.RootElement.GetProperty("build_record_id").GetString()!);
    var store = new InMemoryRecordStore();
    var provenance = new BuildRecordProvenance(store);
    await provenance.CreateDraftAsync(recordId, OperationId.New(), "request-incomplete-facts");
    await provenance.AppendFactAsync(recordId, Fact(
        "derivation",
        "/derivation",
        document.RootElement.GetProperty("derivation").GetRawText()));

    await ExpectAsync(ProvenanceFailure.InvalidFinalRecord, () => provenance.FinalizeFailedAsync(recordId, json).AsTask());
    using var draft = JsonDocument.Parse(await store.GetAsync(recordId, default) ?? throw new InvalidOperationException("Draft disappeared."));
    Equal("draft", draft.RootElement.GetProperty("record_state").GetString(), "incomplete facts keep draft");
}

static async Task IncompleteCreateWindowCanBeRecoveredAsync()
{
    var json = await ReadGoldenAsync("build-record.process-lost.example.json");
    using var document = JsonDocument.Parse(json);
    var recordId = new BuildRecordId(document.RootElement.GetProperty("build_record_id").GetString()!);
    var store = new InMemoryRecordStore();
    var originalOperation = OperationId.New();
    True(await store.CreateDraftIfAbsentAsync(recordId, originalOperation, "request-before-crash", default), "raw draft setup");
    var provenance = new BuildRecordProvenance(store);

    await ExpectAsync(ProvenanceFailure.DraftConflict, () =>
        provenance.CreateDraftAsync(recordId, OperationId.New(), "request-must-not-steal").AsTask());
    using (var untouched = JsonDocument.Parse(await store.GetAsync(recordId, default) ?? throw new InvalidOperationException("Draft disappeared.")))
    {
        True(!untouched.RootElement.GetProperty("facts").TryGetProperty("provenance.initialization", out _), "conflicting creator stole initialization");
    }

    await AppendGoldenFactsAsync(provenance, recordId, document.RootElement);
    var finalized = await provenance.FinalizeFailedAsync(recordId, json);
    Equal("fdb0fb0459c5be2e84284160ddb31253c90f480637828b5b7b4760ab0272b01e", finalized.RecordHash.Hex, "orphan recovery Golden hash");
}

static async Task MissingDraftAndInvalidFactAreRejectedAsync()
{
    var provenance = new BuildRecordProvenance(new InMemoryRecordStore());
    var missingId = new BuildRecordId("br-missing");
    await ExpectAsync(ProvenanceFailure.DraftNotFound, () =>
        provenance.AppendFactAsync(missingId, Fact("fact", "/value", "1")).AsTask());

    var failed = await ReadGoldenAsync("build-record.failed.example.json");
    using var failedDocument = JsonDocument.Parse(failed);
    var missingGoldenId = new BuildRecordId(failedDocument.RootElement.GetProperty("build_record_id").GetString()!);
    await ExpectAsync(ProvenanceFailure.DraftNotFound, () => provenance.FinalizeFailedAsync(missingGoldenId, failed).AsTask());

    var recordId = new BuildRecordId("br-invalid-fact");
    await provenance.CreateDraftAsync(recordId, OperationId.New(), "request-invalid-fact");
    await ExpectAsync(ProvenanceFailure.InvalidFact, () =>
        provenance.AppendFactAsync(recordId, Fact("terminal", "/record_hash", "\"forbidden\"")).AsTask());
    await ExpectAsync(ProvenanceFailure.InvalidFact, () =>
        provenance.AppendFactAsync(recordId, Fact("pointer", "not-a-pointer", "true")).AsTask());
}

static async Task DraftRecoveryProjectionIsStrictAndStableAsync()
{
    var store = new InMemoryRecordStore();
    var recordId = new BuildRecordId("br-recovery-draft");
    var provenance = new BuildRecordProvenance(store);
    await provenance.CreateDraftAsync(recordId, OperationId.New(), "request-recovery");
    await provenance.AppendFactAsync(recordId, Fact(
        "recovery.plan",
        "/resolved_product_plan",
        "{\"plan_blob_ref\":\"pep://plan-blobs/one\",\"plan_digest\":\"sha256:" + new string('1', 64) + "\"}"));
    await provenance.AppendFactAsync(recordId, Fact(
        "recovery.execution",
        "/stages/4/facts/execution",
        "{\"execution_id\":\"execution-1\",\"process_identity\":\"pid:42;start:2026-08-16T04:00:00Z\"}"));
    await provenance.AppendFactAsync(recordId, Fact(
        "recovery.candidate",
        "/candidate_distribution",
        "{\"candidate_id\":\"candidate-one\",\"distribution_id\":\"distribution-one\"}"));

    var recovered = await new BuildRecordProvenance(store).ReadRecoverySnapshotAsync(recordId)
        ?? throw new InvalidOperationException("Draft recovery projection returned no Record.");
    Equal("draft", recovered.RecordState, "recovery state");
    True(recovered.Outcome is null, "draft recovery invented an outcome");
    True(recovered.Facts.Select(fact => fact.FactId).SequenceEqual(
        ["recovery.candidate", "recovery.execution", "recovery.plan"]), "recovery facts are not stably sorted");
    Equal(
        "{\"execution_id\":\"execution-1\",\"process_identity\":\"pid:42;start:2026-08-16T04:00:00Z\"}",
        Encoding.UTF8.GetString(recovered.Facts.Single(fact => fact.FactId == "recovery.execution").CanonicalValueJson.Span),
        "execution recovery bytes");

    var corruptStore = new InMemoryRecordStore();
    var corruptId = new BuildRecordId("br-recovery-corrupt");
    await corruptStore.CreateDraftIfAbsentAsync(corruptId, OperationId.New(), "request-corrupt", default);
    await corruptStore.AppendFactOnceAsync(
        corruptId,
        "provenance.initialization",
        "{\"kind\":\"initialization\",\"operation_id\":\"op-corrupt\",\"request_digest\":\"request-corrupt\",\"unexpected\":true}",
        default);
    await ExpectAsync(ProvenanceFailure.InvalidFinalRecord, () =>
        new BuildRecordProvenance(corruptStore).ReadRecoverySnapshotAsync(corruptId).AsTask());
}

static async Task FinalizedRecoveryProjectionVerifiesFrozenHashAsync()
{
    var json = await ReadGoldenAsync("build-record.failed.example.json");
    using var document = JsonDocument.Parse(json);
    var recordId = new BuildRecordId(document.RootElement.GetProperty("build_record_id").GetString()!);
    var store = new InMemoryRecordStore();
    var provenance = new BuildRecordProvenance(store);
    await provenance.CreateDraftAsync(recordId, OperationId.New(), "request-final-recovery");
    await AppendGoldenFactsAsync(provenance, recordId, document.RootElement);
    var finalized = await provenance.FinalizeFailedAsync(recordId, json);
    var recovered = await new BuildRecordProvenance(store).ReadRecoverySnapshotAsync(recordId)
        ?? throw new InvalidOperationException("Finalized recovery projection returned no Record.");
    Equal("finalized", recovered.RecordState, "final recovery state");
    Equal("failed", recovered.Outcome, "final recovery outcome");
    Equal(finalized.RecordHash, PepIdentityProjection.ComputeBuildRecordHash(recovered.CanonicalRecordBytes.Span), "final recovery hash");
    True(recovered.Facts.Count == 0, "Finalized recovery exposed mutable draft facts.");

    var tampered = JsonNode.Parse(json)!.AsObject();
    tampered["record_hash"] = "sha256:" + new string('0', 64);
    var corruptStore = new InMemoryRecordStore();
    await corruptStore.CreateDraftIfAbsentAsync(recordId, OperationId.New(), "request-corrupt-final", default);
    await corruptStore.FinalizeOnceAsync(recordId, "failed", tampered.ToJsonString(), default);
    await ExpectAsync(ProvenanceFailure.InvalidFinalRecord, () =>
        new BuildRecordProvenance(corruptStore).ReadRecoverySnapshotAsync(recordId).AsTask());
}

static async Task AppendGoldenFactsAsync(BuildRecordProvenance provenance, BuildRecordId recordId, JsonElement root)
{
    var terminal = new HashSet<string>(StringComparer.Ordinal)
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

    foreach (var property in root.EnumerateObject())
    {
        if (terminal.Contains(property.Name))
        {
            continue;
        }

        if (property.Name == "stages")
        {
            var index = 0;
            foreach (var stage in property.Value.EnumerateArray())
            {
                await provenance.AppendFactAsync(
                    recordId,
                    Fact($"stage.{index:D4}", $"/stages/{index}", stage.GetRawText()));
                index++;
            }

            continue;
        }

        await provenance.AppendFactAsync(
            recordId,
            Fact($"root.{property.Name}", $"/{EscapePointer(property.Name)}", property.Value.GetRawText()));
    }
}

static CandidateSnapshot CandidateFromGolden(JsonElement root, BuildRecordId recordId)
{
    var candidate = root.GetProperty("candidate_distribution");
    return new CandidateSnapshot(
        new CandidateId(candidate.GetProperty("candidate_id").GetString()!),
        new DistributionId(candidate.GetProperty("distribution_id").GetString()!),
        CandidateStorageState.Sealed,
        recordId,
        new Sha256Digest(candidate.GetProperty("unsigned_manifest_digest").GetString()!),
        new Sha256Digest(candidate.GetProperty("payload_manifest_digest").GetString()!),
        DateTimeOffset.Parse(candidate.GetProperty("sealed_utc").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
}

static BuildRecordFact Fact(string id, string pointer, string json) =>
    new(id, pointer, Encoding.UTF8.GetBytes(json));

static byte[] RewriteHash(JsonObject record)
{
    record["record_hash"] = "sha256:" + new string('0', 64);
    var placeholder = Encoding.UTF8.GetBytes(record.ToJsonString());
    record["record_hash"] = PepIdentityProjection.ComputeBuildRecordHash(placeholder).Tagged;
    return Encoding.UTF8.GetBytes(record.ToJsonString());
}

static string EscapePointer(string value) =>
    value.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);

static Task<byte[]> ReadGoldenAsync(string fileName) =>
    File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "goldens", fileName));

static async Task ExpectAsync(ProvenanceFailure expected, Func<Task> action)
{
    try
    {
        await action();
    }
    catch (ProvenanceException exception) when (exception.Failure == expected)
    {
        return;
    }

    throw new InvalidOperationException($"Expected ProvenanceFailure.{expected}.");
}

static void Equal<T>(T expected, T actual, string label)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"{label}: expected '{expected}', actual '{actual}'");
    }
}

static void True(bool condition, string label)
{
    if (!condition)
    {
        throw new InvalidOperationException(label);
    }
}

internal sealed record GoldenCase(string FileName, string Outcome, string ExpectedHash);
