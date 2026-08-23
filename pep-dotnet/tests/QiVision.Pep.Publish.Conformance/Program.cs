using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Package;
using QiVision.Pep.Publish;
using QiVision.Pep.Testing;
using static TestSupport;

var tests = new (string Name, Func<Task> Run)[]
{
    ("sealed_candidate_and_succeeded_record_publish_once", SealedCandidateAndSucceededRecordPublishOnce),
    ("same_idempotency_request_returns_identical_receipt", SameIdempotencyRequestReturnsIdenticalReceipt),
    ("concurrent_same_request_converges_on_one_publication", ConcurrentSameRequestConvergesOnOnePublication),
    ("same_key_with_different_request_is_rejected", SameKeyWithDifferentRequestIsRejected),
    ("candidate_or_record_identity_drift_is_rejected_before_binding", CandidateOrRecordIdentityDriftIsRejectedBeforeBinding),
    ("tampered_distribution_is_never_published", TamperedDistributionIsNeverPublished),
    ("binding_visible_crash_recovers_same_receipt", BindingVisibleCrashRecoversSameReceipt),
    ("active_writer_is_not_stolen_but_expired_writer_is_explicitly_taken_over", ActiveWriterIsNotStolenButExpiredWriterIsExplicitlyTakenOver),
    ("release_key_cannot_bind_a_second_candidate", ReleaseKeyCannotBindASecondCandidate),
    ("outbox_replay_is_idempotent_and_event_ordered", OutboxReplayIsIdempotentAndEventOrdered),
    ("failed_operation_recovers_the_idempotency_completion_window", FailedOperationRecoversTheIdempotencyCompletionWindow),
    ("invalid_release_key_is_rejected_without_durable_state", InvalidReleaseKeyIsRejectedWithoutDurableState)
};

var passed = 0;
foreach (var test in tests)
{
    try
    {
        await test.Run();
        Console.WriteLine($"PASS {test.Name}");
        passed++;
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"FAIL {test.Name}: {exception}");
    }
}
Console.WriteLine($"RESULT {passed}/{tests.Length} PASS");
return passed == tests.Length ? 0 : 1;

static async Task SealedCandidateAndSucceededRecordPublishOnce()
{
    var fixture = await Fixture.CreateAsync();
    var result = await fixture.ExecuteAsync();
    Equal(PublishAttemptOutcome.Succeeded, result.Outcome, "publish outcome");
    NotNull(result.Receipt, "receipt");
    var binding = await fixture.Releases.ReadBindingAsync(fixture.Request.ReleaseKey, default);
    Equal(result.Receipt, PublicationReceipt.FromBinding(NotNull(binding, "binding")), "binding receipt");
    Equal(PublishState.Succeeded, result.Operation.State, "operation state");
    Equal(result.Receipt, PublicationReceipt.FromBinding(NotNull(result.Operation.CommittedBinding, "operation binding")), "operation receipt");
}

static async Task SameIdempotencyRequestReturnsIdenticalReceipt()
{
    var fixture = await Fixture.CreateAsync();
    var first = await fixture.ExecuteAsync();
    var second = await fixture.ExecuteAsync();
    Equal(first.Operation.OperationId, second.Operation.OperationId, "operation id");
    Equal(first.Operation.PublicationId, second.Operation.PublicationId, "publication id");
    Equal(first.Receipt, second.Receipt, "receipt");
    var bindings = await fixture.Releases.ListAsync(null, null, default);
    Equal(1, bindings.Items.Count, "binding count");
}

static async Task ConcurrentSameRequestConvergesOnOnePublication()
{
    var fixture = await Fixture.CreateAsync();
    var concurrent = await Task.WhenAll(fixture.ExecuteAsync(), fixture.ExecuteAsync());
    var settled = new List<PublishAttemptResult>();
    foreach (var attempt in concurrent)
    {
        settled.Add(attempt.Outcome == PublishAttemptOutcome.Succeeded ? attempt : await fixture.ExecuteAsync());
    }
    True(settled.All(item => item.Outcome == PublishAttemptOutcome.Succeeded), "all callers settle succeeded");
    Equal(settled[0].Operation.OperationId, settled[1].Operation.OperationId, "operation id");
    Equal(settled[0].Receipt, settled[1].Receipt, "receipt");
    Equal(1, (await fixture.Releases.ListAsync(null, null, default)).Items.Count, "binding count");
}

static async Task SameKeyWithDifferentRequestIsRejected()
{
    var fixture = await Fixture.CreateAsync();
    _ = await fixture.ExecuteAsync();
    var changed = fixture.Request with { ReleaseKey = "stable-next" };
    var failure = await ThrowsAsync<PublishException>(() => fixture.Publisher.ExecuteAsync(changed).AsTask());
    Equal(PublishErrorCodes.IdempotencyConflict, failure.Code, "error code");
    Null(await fixture.Releases.ReadBindingAsync("stable-next", default), "changed binding");
}

static async Task CandidateOrRecordIdentityDriftIsRejectedBeforeBinding()
{
    var fixture = await Fixture.CreateAsync(recordMutation: root =>
        root["candidate_distribution"]!["payload_manifest_digest"] = Sha256Digest.Compute("drift"u8).Tagged);
    var result = await fixture.ExecuteAsync();
    Equal(PublishAttemptOutcome.Failed, result.Outcome, "outcome");
    Equal(PublishErrorCodes.RecordMismatch, result.ErrorCode, "error code");
    Null(await fixture.Releases.ReadBindingAsync(fixture.Request.ReleaseKey, default), "binding");
    var replay = await fixture.ExecuteAsync();
    Equal(result.ErrorCode, replay.ErrorCode, "replayed error code");
    Equal(result.ErrorMessage, replay.ErrorMessage, "replayed error message");
}

static async Task TamperedDistributionIsNeverPublished()
{
    var fixture = await Fixture.CreateAsync(tamperDistribution: true);
    var result = await fixture.ExecuteAsync();
    Equal(PublishAttemptOutcome.Failed, result.Outcome, "outcome");
    Equal(PublishErrorCodes.CandidateIntegrity, result.ErrorCode, "error code");
    Null(await fixture.Releases.ReadBindingAsync(fixture.Request.ReleaseKey, default), "binding");
}

static async Task BindingVisibleCrashRecoversSameReceipt()
{
    var crash = new CrashAfterBindingReleaseRepository(new InMemoryReleaseRepository());
    var fixture = await Fixture.CreateAsync(releases: crash);
    await ThrowsAsync<SimulatedCrashException>(() => fixture.ExecuteAsync());
    var visible = NotNull(await crash.ReadBindingAsync(fixture.Request.ReleaseKey, default), "visible binding");
    var recovered = await fixture.ExecuteAsync();
    Equal(PublishAttemptOutcome.Succeeded, recovered.Outcome, "recovered outcome");
    Equal(PublicationReceipt.FromBinding(visible), recovered.Receipt, "recovered receipt");
    Equal(1, (await crash.ListAsync(null, null, default)).Items.Count, "binding count");
}

static async Task ActiveWriterIsNotStolenButExpiredWriterIsExplicitlyTakenOver()
{
    var clock = new ManualClock(DateTimeOffset.Parse("2026-08-14T12:00:00Z"));
    var releases = new InMemoryReleaseRepository(() => clock.UtcNow, TimeSpan.FromMinutes(1));
    var old = NotNull(await releases.TryAcquireWriterAsync("old-host", default), "old writer");
    var fixture = await Fixture.CreateAsync(releases: releases, clock: clock);
    var pending = await fixture.ExecuteAsync();
    Equal(PublishAttemptOutcome.PendingWriter, pending.Outcome, "active writer outcome");
    Equal(old.Epoch, (await releases.GetWriterAsync(default))!.Epoch, "writer epoch before expiry");
    clock.Advance(TimeSpan.FromMinutes(2));
    var recovered = await fixture.ExecuteAsync();
    Equal(PublishAttemptOutcome.Succeeded, recovered.Outcome, "takeover outcome");
    Null(await releases.GetWriterAsync(default), "writer released");
}

static async Task ReleaseKeyCannotBindASecondCandidate()
{
    var releases = new InMemoryReleaseRepository();
    var first = await Fixture.CreateAsync(releases: releases, seed: 1, releaseKey: "stable");
    var second = await Fixture.CreateAsync(releases: releases, seed: 2, releaseKey: "stable");
    Equal(PublishAttemptOutcome.Succeeded, (await first.ExecuteAsync()).Outcome, "first outcome");
    var rejected = await second.ExecuteAsync();
    Equal(PublishAttemptOutcome.Failed, rejected.Outcome, "second outcome");
    Equal(PublishErrorCodes.ReleaseConflict, rejected.ErrorCode, "second error");
    var binding = NotNull(await releases.ReadBindingAsync("stable", default), "stable binding");
    Equal(first.Candidate.CandidateId, binding.CandidateId, "bound candidate");
}

static async Task OutboxReplayIsIdempotentAndEventOrdered()
{
    var operations = new AcknowledgeFailOncePublishOperationStore(new InMemoryPublishOperationStore());
    var fixture = await Fixture.CreateAsync(operations: operations);
    var first = await fixture.ExecuteAsync();
    Equal(PublishAttemptOutcome.Succeeded, first.Outcome, "first outcome");
    True((await operations.ReadPendingOutboxAsync(first.Operation.OperationId, default)).Count > 0, "outbox retained after injected ack failure");
    var second = await fixture.ExecuteAsync();
    Equal(PublishAttemptOutcome.Succeeded, second.Outcome, "second outcome");
    Equal(0, (await operations.ReadPendingOutboxAsync(first.Operation.OperationId, default)).Count, "outbox drained");
    var page = await fixture.Events.ReadAfterAsync(OperationKind.Publish, first.Operation.OperationId.ToString(), 0, 20, default);
    Equal(new long[] { 1, 2, 3 }, page.Items.Select(item => item.Sequence).ToArray(), "event sequence");
}

static async Task InvalidReleaseKeyIsRejectedWithoutDurableState()
{
    var fixture = await Fixture.CreateAsync();
    var failure = await ThrowsAsync<PublishException>(() => fixture.Publisher.ExecuteAsync(
        fixture.Request with { ReleaseKey = "../escape" }).AsTask());
    Equal(PublishErrorCodes.InvalidRequest, failure.Code, "error code");
    Equal(0, (await fixture.Releases.ListAsync(null, null, default)).Items.Count, "binding count");
}

static async Task FailedOperationRecoversTheIdempotencyCompletionWindow()
{
    var idempotency = new CompleteFailOnceIdempotencyStore(new InMemoryIdempotencyStore());
    var fixture = await Fixture.CreateAsync(
        idempotency: idempotency,
        recordMutation: root => root["candidate_distribution"]!["distribution_id"] = "distribution-sha256-" + new string('f', 64));
    await ThrowsAsync<PublishException>(() => fixture.ExecuteAsync());
    var recovered = await fixture.ExecuteAsync();
    Equal(PublishAttemptOutcome.Failed, recovered.Outcome, "recovered outcome");
    Equal(PublishErrorCodes.RecordMismatch, recovered.ErrorCode, "recovered error");
    var entry = NotNull(await idempotency.GetAsync(OperationKind.Publish, fixture.Request.IdempotencyKey, default), "idempotency entry");
    Equal(IdempotencyState.Completed, entry.State, "idempotency state");
    var events = await fixture.Events.ReadAfterAsync(OperationKind.Publish, recovered.Operation.OperationId.ToString(), 0, 20, default);
    var terminal = NotNull(events.Items.LastOrDefault(item => item.State == "failed"), "failed event");
    Equal("PEP.INTEGRITY.DIGEST_MISMATCH", terminal.Error!.Code, "registered event error code");
    Equal(PublishErrorCodes.RecordMismatch, terminal.Error.RuleId, "module failure rule");
}

sealed class Fixture
{
    private Fixture(
        CandidatePublisher publisher,
        PublishCandidateRequest request,
        CandidateSnapshot candidate,
        IReleaseRepository releases,
        IEventStore events)
    {
        Publisher = publisher;
        Request = request;
        Candidate = candidate;
        Releases = releases;
        Events = events;
    }

    public CandidatePublisher Publisher { get; }
    public PublishCandidateRequest Request { get; }
    public CandidateSnapshot Candidate { get; }
    public IReleaseRepository Releases { get; }
    public IEventStore Events { get; }

    public Task<PublishAttemptResult> ExecuteAsync() => Publisher.ExecuteAsync(Request).AsTask();

    public static async Task<Fixture> CreateAsync(
        IReleaseRepository? releases = null,
        IPublishOperationStore? operations = null,
        IUtcClock? clock = null,
        int seed = 1,
        string releaseKey = "stable",
        bool tamperDistribution = false,
        Action<JsonObject>? recordMutation = null,
        IIdempotencyStore? idempotency = null)
    {
        clock ??= new ManualClock(DateTimeOffset.Parse("2026-08-14T12:00:00Z"));
        releases ??= new InMemoryReleaseRepository(() => clock.UtcNow, TimeSpan.FromMinutes(1));
        operations ??= new InMemoryPublishOperationStore();
        var staging = new InMemoryStagingArtifactStore();
        var operationId = new OperationId(GuidFromSeed(seed, 1));
        var recordId = new BuildRecordId($"br-publish-{seed}");
        var payloadBytes = Encoding.UTF8.GetBytes($"payload-{seed}");
        var payloadPath = new CanonicalRelativePath("bin/product.exe");
        var artifact = new ArtifactRef($"artifact-{seed}", "application/octet-stream", Sha256Digest.Compute(payloadBytes));
        _ = await staging.PutImmutableAsync(operationId, new BuildOutputRef(payloadPath, artifact), payloadBytes, default);

        var packager = new DistributionPackager(staging, new MockSha256Signer());
        var packaged = await packager.PackageAsync(
            new PackageRequest(
                operationId,
                recordId,
                "mock.product",
                "1.0.0",
                "stable",
                "variant-sha256-" + new string((char)('0' + seed), 64),
                "pep-release-1.0.0",
                "windows-x64",
                "mock-directory",
                "1",
                ["cap.core@1.0.0"],
                [],
                [new PackagePayloadSelection(payloadPath, "product-binary")],
                clock.UtcNow),
            default);

        var distributionBytes = packaged.DistributionBytes.ToArray();
        if (tamperDistribution)
        {
            distributionBytes[^2] ^= 1;
        }
        var candidates = new InMemoryCandidateStore();
        var sealedCandidate = await candidates.SealAsync(packaged.Candidate, distributionBytes, default);
        var records = new InMemoryRecordStore();
        _ = await records.CreateDraftIfAbsentAsync(recordId, operationId, "request", default);
        var record = CreateSucceededRecord(packaged, recordMutation);
        _ = await records.FinalizeOnceAsync(recordId, "succeeded", Encoding.UTF8.GetString(record), default);

        var events = new InMemoryEventStore();
        idempotency ??= new InMemoryIdempotencyStore();
        var publisher = new CandidatePublisher(
            candidates,
            records,
            releases,
            operations,
            idempotency,
            events,
            clock,
            new PublishIdentifierSource(
                () => new PublishOperationId(GuidFromSeed(seed, 2)),
                new SequentialEventIds(seed).Next));
        return new Fixture(
            publisher,
            new PublishCandidateRequest(sealedCandidate.CandidateId, releaseKey, $"idem-{seed}", $"host-{seed}"),
            sealedCandidate,
            releases,
            events);
    }

    private static byte[] CreateSucceededRecord(PackageResult packaged, Action<JsonObject>? mutate)
    {
        var candidate = packaged.Candidate;
        var candidateRef = $"pep://candidate-distributions/{ProjectionVersions.Candidate}/sha256/{candidate.CandidateId.Value["candidate-sha256-".Length..]}";
        using var manifest = JsonDocument.Parse(packaged.DistributionManifest.CanonicalBytes);
        var signature = manifest.RootElement.GetProperty("signature").GetString();
        var root = new JsonObject
        {
            ["record_projection"] = ProjectionVersions.BuildRecord,
            ["build_record_id"] = candidate.BuildRecordId.Value,
            ["record_state"] = "finalized",
            ["outcome"] = "succeeded",
            ["candidate_distribution"] = new JsonObject
            {
                ["candidate_projection"] = ProjectionVersions.Candidate,
                ["candidate_id"] = candidate.CandidateId.Value,
                ["candidate_ref"] = candidateRef,
                ["distribution_id"] = candidate.DistributionId.Value,
                ["unsigned_manifest_digest"] = candidate.UnsignedManifestDigest.Tagged,
                ["payload_manifest_digest"] = candidate.PayloadManifestDigest.Tagged,
                ["sealed_utc"] = candidate.SealedUtc.UtcDateTime.ToString("O")
            },
            ["stages"] = new JsonArray
            {
                new JsonObject
                {
                    ["stage"] = "package",
                    ["outcome"] = "PASS",
                    ["facts"] = new JsonObject
                    {
                        ["distribution_id"] = candidate.DistributionId.Value,
                        ["payload_manifest_digest"] = candidate.PayloadManifestDigest.Tagged,
                        ["manifest_signature"] = signature
                    }
                }
            },
            ["outputs"] = new JsonArray
            {
                new JsonObject
                {
                    ["path"] = "distribution-manifest.json",
                    ["hash"] = packaged.DistributionManifest.Digest.Tagged,
                    ["source"] = "F-PACKAGE"
                }
            },
            ["finalized_utc"] = candidate.SealedUtc.AddSeconds(1).UtcDateTime.ToString("O"),
            ["record_hash"] = "sha256:" + new string('0', 64)
        };
        mutate?.Invoke(root);
        var withPlaceholder = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(root.ToJsonString()));
        root["record_hash"] = PepIdentityProjection.ComputeBuildRecordHash(withPlaceholder).Tagged;
        return CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(root.ToJsonString()));
    }
}

sealed class ManualClock(DateTimeOffset utcNow) : IUtcClock
{
    public DateTimeOffset UtcNow { get; private set; } = utcNow;
    public long MonotonicTimestamp => UtcNow.UtcTicks;
    public void Advance(TimeSpan delta) => UtcNow = UtcNow.Add(delta);
}

sealed class SequentialEventIds(int seed)
{
    private int _next;
    public EventId Next() => new(GuidFromSeed(seed, 100 + Interlocked.Increment(ref _next)));
}

sealed class CrashAfterBindingReleaseRepository(IReleaseRepository inner) : IReleaseRepository
{
    private bool _crash = true;
    public ValueTask<OwnerLease?> TryAcquireWriterAsync(string ownerIdentity, CancellationToken cancellationToken) => inner.TryAcquireWriterAsync(ownerIdentity, cancellationToken);
    public ValueTask<OwnerLeaseObservation?> GetWriterAsync(CancellationToken cancellationToken) => inner.GetWriterAsync(cancellationToken);
    public ValueTask<OwnerLease?> TryTakeoverExpiredWriterAsync(long expectedWriterEpoch, string newOwnerIdentity, CancellationToken cancellationToken) => inner.TryTakeoverExpiredWriterAsync(expectedWriterEpoch, newOwnerIdentity, cancellationToken);
    public ValueTask<ReleaseWriterLeaseChangeResult> RenewWriterAsync(OwnerFence writerFence, CancellationToken cancellationToken) => inner.RenewWriterAsync(writerFence, cancellationToken);
    public ValueTask<ReleaseWriterLeaseChangeResult> ReleaseWriterAsync(OwnerFence writerFence, CancellationToken cancellationToken) => inner.ReleaseWriterAsync(writerFence, cancellationToken);
    public ValueTask<PublicationBinding?> ReadBindingAsync(string releaseKey, CancellationToken cancellationToken) => inner.ReadBindingAsync(releaseKey, cancellationToken);
    public async ValueTask<PublicationBinding> CommitBindingAsync(OwnerFence writerFence, PublicationBindingRequest request, CancellationToken cancellationToken)
    {
        var binding = await inner.CommitBindingAsync(writerFence, request, cancellationToken);
        if (_crash)
        {
            _crash = false;
            throw new SimulatedCrashException();
        }
        return binding;
    }
    public ValueTask<Page<PublicationBinding>> ListAsync(string? filter, string? cursor, CancellationToken cancellationToken) => inner.ListAsync(filter, cursor, cancellationToken);
}

sealed class AcknowledgeFailOncePublishOperationStore(IPublishOperationStore inner) : IPublishOperationStore
{
    private bool _failed;
    public ValueTask<bool> CreateIfAbsentAsync(PublishOperationSnapshot operation, CancellationToken cancellationToken) => inner.CreateIfAbsentAsync(operation, cancellationToken);
    public ValueTask<Versioned<PublishOperationSnapshot>?> GetAsync(PublishOperationId operationId, CancellationToken cancellationToken) => inner.GetAsync(operationId, cancellationToken);
    public ValueTask<Page<Versioned<PublishOperationSnapshot>>> ListAsync(string? cursor, int pageSize, CancellationToken cancellationToken) => inner.ListAsync(cursor, pageSize, cancellationToken);
    public ValueTask<Page<Versioned<PublishOperationSnapshot>>> ListNonTerminalAsync(string? cursor, int pageSize, CancellationToken cancellationToken) => inner.ListNonTerminalAsync(cursor, pageSize, cancellationToken);
    public ValueTask<bool> CompareExchangeWithOutboxAsync(PublishOperationId operationId, long expectedVersion, PublishOperationSnapshot replacement, OutboxEvent outboxEvent, CancellationToken cancellationToken) => inner.CompareExchangeWithOutboxAsync(operationId, expectedVersion, replacement, outboxEvent, cancellationToken);
    public ValueTask<IReadOnlyList<OutboxEvent>> ReadPendingOutboxAsync(PublishOperationId operationId, CancellationToken cancellationToken) => inner.ReadPendingOutboxAsync(operationId, cancellationToken);
    public ValueTask<bool> AcknowledgeOutboxAsync(PublishOperationId operationId, EventId eventId, CancellationToken cancellationToken)
    {
        if (!_failed)
        {
            _failed = true;
            return ValueTask.FromResult(false);
        }
        return inner.AcknowledgeOutboxAsync(operationId, eventId, cancellationToken);
    }
}

sealed class CompleteFailOnceIdempotencyStore(IIdempotencyStore inner) : IIdempotencyStore
{
    private bool _failed;
    public ValueTask<IdempotencyBeginResult> BeginAsync(IdempotencyEntry pendingEntry, CancellationToken cancellationToken) => inner.BeginAsync(pendingEntry, cancellationToken);
    public ValueTask<IdempotencyEntry?> GetAsync(OperationKind operationKind, string key, CancellationToken cancellationToken) => inner.GetAsync(operationKind, key, cancellationToken);
    public ValueTask<bool> CompleteAsync(OperationKind operationKind, string key, string requestDigest, string finalResponseJson, CancellationToken cancellationToken)
    {
        if (!_failed)
        {
            _failed = true;
            return ValueTask.FromResult(false);
        }
        return inner.CompleteAsync(operationKind, key, requestDigest, finalResponseJson, cancellationToken);
    }
}

sealed class SimulatedCrashException : Exception;

static class TestSupport
{
    public static Guid GuidFromSeed(int seed, int discriminator)
    {
        var bytes = new byte[16];
        BitConverter.GetBytes(seed).CopyTo(bytes, 0);
        BitConverter.GetBytes(discriminator).CopyTo(bytes, 4);
        bytes[15] = 1;
        return new Guid(bytes);
    }

    public static async Task<T> ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try
        {
            await action();
        }
        catch (T exception)
        {
            return exception;
        }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    public static T NotNull<T>(T? value, string name) where T : class =>
        value ?? throw new InvalidOperationException($"{name} was null.");

    public static void Null(object? value, string name)
    {
        if (value is not null)
        {
            throw new InvalidOperationException($"{name} should be null.");
        }
    }

    public static void True(bool condition, string name)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Assertion failed: {name}.");
        }
    }

    public static void Equal<T>(T expected, T actual, string name)
    {
        if (expected is Array expectedArray && actual is Array actualArray)
        {
            if (!expectedArray.Cast<object?>().SequenceEqual(actualArray.Cast<object?>()))
            {
                throw new InvalidOperationException($"{name}: sequences differ.");
            }
            return;
        }
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"{name}: expected '{expected}', got '{actual}'.");
        }
    }
}
