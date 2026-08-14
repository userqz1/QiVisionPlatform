using System.Text;
using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Testing;

var tests = new (string Name, Func<Task> Run)[]
{
    ("canonical_object_order_and_nfc", CanonicalObjectOrderAndNfc),
    ("canonical_duplicate_key_after_nfc_rejected", CanonicalDuplicateKeyRejected),
    ("canonical_floating_number_rejected", CanonicalFloatingNumberRejected),
    ("definition_source_revision_normalizes_bom_and_line_endings", DefinitionSourceRevisionNormalizes),
    ("canonical_relative_path_rules", CanonicalRelativePathRules),
    ("product_definition_valid_vector", ProductDefinitionValidVector),
    ("product_definition_unknown_field_rejected", ProductDefinitionUnknownFieldRejected),
    ("product_definition_missing_required_rejected", ProductDefinitionMissingRequiredRejected),
    ("product_definition_duplicate_key_rejected", ProductDefinitionDuplicateKeyRejected),
    ("projection_registry_matches_code", ProjectionRegistryMatchesCode),
    ("error_registry_is_unique", ErrorRegistryIsUnique),
    ("derivation_terminal_state_is_irreversible", DerivationTerminalStateIsIrreversible),
    ("publish_committing_cannot_fail", PublishCommittingCannotFail),
    ("candidate_published_is_not_mutable_storage_state", CandidatePublishedIsNotMutableStorageState),
    ("outbox_replays_after_state_cas_before_event_append", OutboxReplaysAfterStateCas),
    ("outbox_replay_after_event_append_is_idempotent", OutboxReplayAfterEventAppendIsIdempotent)
};

var failures = new List<string>();
foreach (var (name, run) in tests)
{
    try
    {
        await run();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception exception)
    {
        failures.Add($"FAIL {name}: {exception.GetType().Name}: {exception.Message}");
        Console.Error.WriteLine(failures[^1]);
    }
}

Console.WriteLine($"TOTAL={tests.Length} PASSED={tests.Length - failures.Count} FAILED={failures.Count}");
return failures.Count == 0 ? 0 : 1;

static Task CanonicalObjectOrderAndNfc()
{
    var a = ReadFixture("canonicalization/equivalent-a.json");
    var b = ReadFixture("canonicalization/equivalent-b.json");
    var canonicalA = CanonicalJson.Canonicalize(a);
    var canonicalB = CanonicalJson.Canonicalize(b);
    Assert(canonicalA.AsSpan().SequenceEqual(canonicalB), "Equivalent documents produced different canonical bytes.");
    Assert(Encoding.UTF8.GetString(canonicalA) == "{\"a\":1,\"b\":\"é\"}", "Unexpected canonical encoding.");
    Assert(Sha256Digest.Compute(canonicalA) == Sha256Digest.Compute(canonicalB), "Equivalent documents produced different digests.");
    return Task.CompletedTask;
}

static Task CanonicalDuplicateKeyRejected()
{
    Expect<PepCanonicalizationException>(() => CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes("{\"é\":1,\"é\":2}")));
    return Task.CompletedTask;
}

static Task CanonicalFloatingNumberRejected()
{
    Expect<PepCanonicalizationException>(() => CanonicalJson.Canonicalize("{\"value\":1.5}"u8));
    return Task.CompletedTask;
}

static Task DefinitionSourceRevisionNormalizes()
{
    var lf = Encoding.UTF8.GetBytes("a\nb\n");
    var crlfWithBom = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("a\r\nb\r\n")).ToArray();
    Assert(DefinitionRevision.ComputeSourceRevision(lf) == DefinitionRevision.ComputeSourceRevision(crlfWithBom), "Source revision did not normalize BOM/CRLF.");
    return Task.CompletedTask;
}

static Task CanonicalRelativePathRules()
{
    Assert(new CanonicalRelativePath("bin/product.exe").Value == "bin/product.exe", "Valid path rejected.");
    Expect<ArgumentException>(() => _ = new CanonicalRelativePath("../product.exe"));
    Expect<ArgumentException>(() => _ = new CanonicalRelativePath("C:/product.exe"));
    Expect<ArgumentException>(() => _ = new CanonicalRelativePath("bin\\product.exe"));
    return Task.CompletedTask;
}

static Task ProductDefinitionValidVector()
{
    var definition = ProductDefinitionParser.Parse(ReadContract("product-definition/v0.1/vectors/valid/minimal.json"));
    var digest = ProductDefinitionParser.ComputeSemanticDigest(definition);
    Assert(digest.Hex.Length == 64, "Semantic digest is not SHA-256.");
    return Task.CompletedTask;
}

static Task ProductDefinitionUnknownFieldRejected()
{
    Expect<PepCanonicalizationException>(() => ProductDefinitionParser.Parse(ReadContract("product-definition/v0.1/vectors/invalid/unknown-field.json")));
    return Task.CompletedTask;
}

static Task ProductDefinitionMissingRequiredRejected()
{
    Expect<PepCanonicalizationException>(() => ProductDefinitionParser.Parse(ReadContract("product-definition/v0.1/vectors/invalid/missing-product-id.json")));
    return Task.CompletedTask;
}

static Task ProductDefinitionDuplicateKeyRejected()
{
    var source = ReadContract("product-definition/v0.1/vectors/valid/minimal.json");
    var json = Encoding.UTF8.GetString(source).Replace(
        "\"product_id\": \"mock.camera-viewer\"",
        "\"product_id\": \"mock.camera-viewer\", \"product_id\": \"mock.other\"",
        StringComparison.Ordinal);
    Expect<PepCanonicalizationException>(() => ProductDefinitionParser.Parse(Encoding.UTF8.GetBytes(json)));
    return Task.CompletedTask;
}

static Task ProjectionRegistryMatchesCode()
{
    using var document = JsonDocument.Parse(ReadContract("registries/projection-registry.json"));
    var registered = document.RootElement.GetProperty("projections").EnumerateArray()
        .Select(item => item.GetString()!)
        .Order(StringComparer.Ordinal)
        .ToArray();
    var code = ProjectionVersions.All.Order(StringComparer.Ordinal).ToArray();
    Assert(registered.SequenceEqual(code, StringComparer.Ordinal), "Projection registry differs from code constants.");
    return Task.CompletedTask;
}

static Task ErrorRegistryIsUnique()
{
    using var document = JsonDocument.Parse(ReadContract("registries/error-registry.json"));
    var errors = document.RootElement.GetProperty("errors").EnumerateArray().ToArray();
    var codes = errors.Select(item => item.GetProperty("code").GetString()!).ToArray();
    Assert(codes.Length == codes.Distinct(StringComparer.Ordinal).Count(), "Error registry contains duplicate codes.");
    var categories = new HashSet<string>(["validation", "conflict", "concurrency", "not_found", "integrity", "execution", "canceled", "publication", "internal"], StringComparer.Ordinal);
    Assert(errors.All(item => categories.Contains(item.GetProperty("category").GetString()!)), "Error registry contains an unknown category.");
    return Task.CompletedTask;
}

static Task DerivationTerminalStateIsIrreversible()
{
    Assert(OperationStateMachine.CanTransition(DerivationState.Running, DerivationState.Succeeded), "Expected running -> succeeded.");
    Assert(!OperationStateMachine.CanTransition(DerivationState.Succeeded, DerivationState.Running), "Terminal state regressed.");
    Assert(!OperationStateMachine.CanTransition(DerivationState.Failed, DerivationState.Queued), "Terminal state retried in place.");
    return Task.CompletedTask;
}

static Task PublishCommittingCannotFail()
{
    Assert(OperationStateMachine.CanTransition(PublishState.Validating, PublishState.Failed), "Pre-binding validation failure must be expressible.");
    Assert(OperationStateMachine.CanTransition(PublishState.Committing, PublishState.Succeeded), "Committing must close to succeeded after binding visibility.");
    Assert(!OperationStateMachine.CanTransition(PublishState.Committing, PublishState.Failed), "Binding-visible operation could report failed.");
    return Task.CompletedTask;
}

static Task CandidatePublishedIsNotMutableStorageState()
{
    Assert(Enum.GetNames<CandidateStorageState>().SequenceEqual(["Staging", "Sealed", "Quarantined"]), "Candidate storage state invented mutable Published state.");
    Assert(!OperationStateMachine.CanTransition(CandidateStorageState.Quarantined, CandidateStorageState.Sealed), "Quarantined candidate became sealed again.");
    return Task.CompletedTask;
}

static async Task OutboxReplaysAfterStateCas()
{
    var operationStore = new InMemoryOperationStore();
    var eventStore = new InMemoryEventStore();
    var (initial, running, outbox, operationEvent) = CreateOperationTransition();
    Assert(await operationStore.CreateIfAbsentAsync(initial, default), "Operation create failed.");
    Assert(await operationStore.CompareExchangeWithOutboxAsync(initial.OperationId, 0, running, outbox, default), "CAS with outbox failed.");

    // Crash window: state CAS is durable, EventStore append has not happened.
    var pending = await operationStore.ReadPendingOutboxAsync(initial.OperationId, default);
    Assert(pending.Count == 1, "State transition lost its durable outbox event.");
    Assert(await eventStore.AppendIfAbsentAsync(operationEvent, default), "Recovery append failed.");
    Assert(await operationStore.AcknowledgeOutboxAsync(initial.OperationId, outbox.EventId, default), "Outbox ack failed.");
    var page = await eventStore.ReadAfterAsync(OperationKind.Derivation, initial.OperationId.ToString(), 0, 10, default);
    Assert(page.Items.Count == 1, "Recovered event is not readable.");
}

static async Task OutboxReplayAfterEventAppendIsIdempotent()
{
    var operationStore = new InMemoryOperationStore();
    var eventStore = new InMemoryEventStore();
    var (initial, running, outbox, operationEvent) = CreateOperationTransition();
    Assert(await operationStore.CreateIfAbsentAsync(initial, default), "Operation create failed.");
    Assert(await operationStore.CompareExchangeWithOutboxAsync(initial.OperationId, 0, running, outbox, default), "CAS with outbox failed.");
    Assert(await eventStore.AppendIfAbsentAsync(operationEvent, default), "First append failed.");

    // Crash window: append succeeded, outbox ack did not.
    Assert(!await eventStore.AppendIfAbsentAsync(operationEvent, default), "Replay created a duplicate event.");
    Assert(await operationStore.AcknowledgeOutboxAsync(initial.OperationId, outbox.EventId, default), "Outbox ack failed.");
    var page = await eventStore.ReadAfterAsync(OperationKind.Derivation, initial.OperationId.ToString(), 0, 10, default);
    Assert(page.Items.Count == 1 && page.Items[0].Sequence == 1, "Replay changed sequence or event count.");
}

static (DerivationOperationSnapshot Initial, DerivationOperationSnapshot Running, OutboxEvent Outbox, OperationEvent Event) CreateOperationTransition()
{
    var operationId = OperationId.New();
    var recordId = new BuildRecordId("br-test-0001");
    var now = DateTimeOffset.UtcNow;
    var initial = new DerivationOperationSnapshot(operationId, recordId, DerivationState.Queued, DerivationStage.Initialize, "digest", false, 1, now);
    var running = initial with { State = DerivationState.Running, Stage = DerivationStage.Validate, NextEventSequence = 2, UpdatedUtc = now.AddSeconds(1) };
    var eventId = EventId.New();
    var outbox = new OutboxEvent(eventId, OperationKind.Derivation, operationId.ToString(), 1, "operation.running", now.AddSeconds(1), "{}");
    var operationEvent = new OperationEvent(eventId, OperationKind.Derivation, operationId.ToString(), 1, "operation.running", now.AddSeconds(1), DerivationStage.Validate, "running", null, null, [], null);
    return (initial, running, outbox, operationEvent);
}

static byte[] ReadContract(string relativePath) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "contracts", relativePath.Replace('/', Path.DirectorySeparatorChar)));
static byte[] ReadFixture(string relativePath) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", relativePath.Replace('/', Path.DirectorySeparatorChar)));

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

static void Expect<TException>(Action action) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}
