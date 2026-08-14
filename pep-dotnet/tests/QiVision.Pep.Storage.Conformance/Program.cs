using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Storage;

var tests = new (string Name, Func<Task> Run)[]
{
    ("plan_blob_is_content_addressed_across_restart", PlanBlobIsContentAddressedAcrossRestart),
    ("record_is_append_once_and_finalize_once_across_restart", RecordIsAppendOnceAndFinalizeOnceAcrossRestart),
    ("candidate_seal_is_atomic_and_quarantine_persists", CandidateSealIsAtomicAndQuarantinePersists),
    ("candidate_sealed_content_is_verified_across_restart", CandidateSealedContentIsVerifiedAcrossRestart),
    ("operation_outbox_survives_restart", OperationOutboxSurvivesRestart),
    ("expired_owner_requires_attested_takeover_after_restart", ExpiredOwnerRequiresAttestedTakeoverAfterRestart),
    ("concurrent_takeover_has_one_winner_and_fences_old_owner", ConcurrentTakeoverHasOneWinnerAndFencesOldOwner),
    ("process_lost_closes_candidate_record_and_operation", ProcessLostClosesCandidateRecordAndOperation)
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

static async Task PlanBlobIsContentAddressedAcrossRestart()
{
    await InTemporaryRoot(async root =>
    {
        var bytes = CanonicalJson.Canonicalize("{\"plan\":1}"u8);
        var digest = Sha256Digest.Compute(bytes);
        var document = new CanonicalDocument(ProjectionVersions.PlanCore, digest, bytes);
        var reference = await new FilePlanBlobStore(root).PutIfAbsentAsync(document, default);
        var reopened = new FilePlanBlobStore(root);
        Assert(await reopened.VerifyAsync(reference, default), "Plan blob did not verify after restart.");
        var read = await reopened.GetAsync(reference, default);
        Assert(read is not null && read.CanonicalBytes.Span.SequenceEqual(bytes), "Plan bytes changed after restart.");
    });
}

static async Task RecordIsAppendOnceAndFinalizeOnceAcrossRestart()
{
    await InTemporaryRoot(async root =>
    {
        var recordId = new BuildRecordId("record-storage-1");
        var store = new FileRecordStore(root);
        Assert(await store.CreateDraftIfAbsentAsync(recordId, OperationId.New(), "request-a", default), "Draft create failed.");
        Assert(await store.AppendFactOnceAsync(recordId, "/facts/plan", "{\"plan_ref\":\"one\"}", default), "Fact append failed.");
        Assert(!await store.AppendFactOnceAsync(recordId, "/facts/plan", "{\"plan_ref\":\"two\"}", default), "Fact was overwritten.");
        var reopened = new FileRecordStore(root);
        Assert((await reopened.GetAsync(recordId, default))?.Contains("one", StringComparison.Ordinal) == true, "Draft fact was not recoverable.");
        const string final = "{\"record_state\":\"finalized\",\"outcome\":\"failed\"}";
        Assert(await reopened.FinalizeOnceAsync(recordId, "failed", final, default), "Record finalization failed.");
        Assert(await new FileRecordStore(root).FinalizeOnceAsync(recordId, "failed", final, default), "Identical finalize replay was not idempotent.");
        Assert(!await reopened.FinalizeOnceAsync(recordId, "canceled", "{\"outcome\":\"canceled\"}", default), "Finalized Record was rewritten.");
    });
}

static async Task CandidateSealIsAtomicAndQuarantinePersists()
{
    await InTemporaryRoot(async root =>
    {
        var candidate = new CandidateSnapshot(
            new CandidateId("candidate-storage-1"),
            new DistributionId("distribution-storage-1"),
            CandidateStorageState.Sealed,
            new BuildRecordId("record-storage-1"),
            Sha256Digest.ComputeUtf8("manifest"),
            Sha256Digest.ComputeUtf8("payload"),
            new DateTimeOffset(2026, 8, 14, 8, 0, 0, TimeSpan.Zero));
        var store = new FileCandidateStore(root);
        await store.SealAsync(candidate, "distribution-bytes"u8.ToArray(), default);
        var reopened = new FileCandidateStore(root);
        Assert(await reopened.GetAsync(candidate.CandidateId, default) == candidate, "Sealed Candidate was not recoverable.");
        var available = await reopened.ReadSealedContentAsync(candidate.CandidateId, default);
        Assert(available.Outcome == CandidateContentReadOutcome.Available
            && available.Content is not null
            && available.Content.DistributionBytes.Span.SequenceEqual("distribution-bytes"u8), "Sealed Candidate content was not recoverable.");
        Assert(await reopened.QuarantineAsync(candidate.CandidateId, "process_lost", default), "Candidate quarantine failed.");
        Assert((await new FileCandidateStore(root).GetAsync(candidate.CandidateId, default))?.StorageState == CandidateStorageState.Quarantined, "Quarantine did not persist.");
        var quarantined = await new FileCandidateStore(root).ReadSealedContentAsync(candidate.CandidateId, default);
        Assert(quarantined.Outcome == CandidateContentReadOutcome.NotSealed && quarantined.Content is null, "Quarantined Candidate exposed sealed bytes.");
        await ExpectAsync<InvalidOperationException>(() => reopened.SealAsync(candidate, "different"u8.ToArray(), default).AsTask());
    });
}

static async Task CandidateSealedContentIsVerifiedAcrossRestart()
{
    await InTemporaryRoot(async root =>
    {
        var candidate = new CandidateSnapshot(
            new CandidateId("candidate-content-1"),
            new DistributionId("distribution-content-1"),
            CandidateStorageState.Sealed,
            new BuildRecordId("record-content-1"),
            Sha256Digest.ComputeUtf8("manifest"),
            Sha256Digest.ComputeUtf8("payload"),
            new DateTimeOffset(2026, 8, 14, 8, 0, 0, TimeSpan.Zero));
        await new FileCandidateStore(root).SealAsync(candidate, "verified-distribution"u8.ToArray(), default);

        var reopened = new FileCandidateStore(root);
        var available = await reopened.ReadSealedContentAsync(candidate.CandidateId, default);
        Assert(available.Outcome == CandidateContentReadOutcome.Available
            && available.Content is not null
            && available.Content.Snapshot == candidate
            && available.Content.DistributionBytes.Span.SequenceEqual("verified-distribution"u8), "Restarted Store did not return exact sealed bytes.");

        var missing = await reopened.ReadSealedContentAsync(new CandidateId("candidate-missing"), default);
        Assert(missing.Outcome == CandidateContentReadOutcome.NotFound && missing.Content is null, "Missing Candidate was not distinguishable.");

        var payloadPath = Directory.GetFiles(root, "distribution.bin", SearchOption.AllDirectories).Single();
        await File.WriteAllBytesAsync(payloadPath, "tampered-distribution"u8.ToArray());
        var damaged = await new FileCandidateStore(root).ReadSealedContentAsync(candidate.CandidateId, default);
        Assert(damaged.Outcome == CandidateContentReadOutcome.IntegrityFailure && damaged.Content is null, "Tampered sealed bytes were not reported as an integrity failure.");
    });
}

static async Task OperationOutboxSurvivesRestart()
{
    await InTemporaryRoot(async root =>
    {
        var operation = CreateOperation(DerivationState.Queued, DerivationStage.Resolve);
        var store = new FileOperationStore(root);
        await store.CreateIfAbsentAsync(operation, default);
        var lease = await store.TryAcquireOwnerAsync(operation.OperationId, "host-a", default)
            ?? throw new InvalidOperationException("Owner acquire failed.");
        var replacement = operation with { State = DerivationState.Running, Stage = DerivationStage.Materialize, NextEventSequence = 2 };
        var outbox = CreateOutbox(operation.OperationId, 1, "operation.running");
        Assert(await store.CompareExchangeWithOutboxAsync(operation.OperationId, 0, replacement, outbox, OwnerFence.FromLease(lease), default), "Operation CAS failed.");
        var reopened = new FileOperationStore(root);
        Assert((await reopened.GetAsync(operation.OperationId, default))?.Version == 1, "Operation version did not persist.");
        Assert((await reopened.ReadPendingOutboxAsync(operation.OperationId, default)).Single().EventId == outbox.EventId, "Outbox did not persist.");
        Assert(await reopened.AcknowledgeOutboxAsync(operation.OperationId, outbox.EventId, default), "Outbox ack failed.");
        Assert((await new FileOperationStore(root).ReadPendingOutboxAsync(operation.OperationId, default)).Count == 0, "Outbox ack did not persist.");
    });
}

static async Task ExpiredOwnerRequiresAttestedTakeoverAfterRestart()
{
    await InTemporaryRoot(async root =>
    {
        var now = new DateTimeOffset(2026, 8, 14, 8, 0, 0, TimeSpan.Zero);
        var operation = CreateOperation(DerivationState.Running, DerivationStage.Build);
        var store = new FileOperationStore(root, () => now, TimeSpan.FromSeconds(30));
        await store.CreateIfAbsentAsync(operation, default);
        var oldLease = await store.TryAcquireOwnerAsync(operation.OperationId, "host-a", default)
            ?? throw new InvalidOperationException("Owner acquire failed.");
        now = now.AddMinutes(1);
        var reopened = new FileOperationStore(root, () => now, TimeSpan.FromSeconds(30));
        Assert(await reopened.TryAcquireOwnerAsync(operation.OperationId, "host-b", default) is null, "Ordinary acquire stole expired owner after restart.");
        Assert(await reopened.TryTakeoverExpiredOwnerAsync(operation.OperationId, oldLease.Epoch, "host-b", new PreBuildNoExecutorAttestation(0), default) is null, "Build-stage takeover accepted no-executor guess.");
        var attestation = new ExecutorConfirmedExitedAttestation(
            0,
            new BuildExecutionHandle("execution-1", "pid:42;start:2026-08-14T08:00:00Z"),
            now,
            "evidence://executor-exit/execution-1");
        var newLease = await reopened.TryTakeoverExpiredOwnerAsync(operation.OperationId, oldLease.Epoch, "host-b", attestation, default);
        Assert(newLease is not null && newLease.Epoch == oldLease.Epoch + 1, "Attested takeover did not persist a newer epoch.");
    });
}

static async Task ConcurrentTakeoverHasOneWinnerAndFencesOldOwner()
{
    await InTemporaryRoot(async root =>
    {
        var now = new DateTimeOffset(2026, 8, 14, 8, 0, 0, TimeSpan.Zero);
        var operation = CreateOperation(DerivationState.Queued, DerivationStage.Resolve);
        var first = new FileOperationStore(root, () => now, TimeSpan.FromSeconds(30));
        await first.CreateIfAbsentAsync(operation, default);
        var oldLease = await first.TryAcquireOwnerAsync(operation.OperationId, "host-a", default)
            ?? throw new InvalidOperationException("Owner acquire failed.");
        now = now.AddMinutes(1);
        var second = new FileOperationStore(root, () => now, TimeSpan.FromSeconds(30));
        var third = new FileOperationStore(root, () => now, TimeSpan.FromSeconds(30));
        var attestation = new PreBuildNoExecutorAttestation(0);
        var attempts = await Task.WhenAll(
            second.TryTakeoverExpiredOwnerAsync(operation.OperationId, oldLease.Epoch, "host-b", attestation, default).AsTask(),
            third.TryTakeoverExpiredOwnerAsync(operation.OperationId, oldLease.Epoch, "host-c", attestation, default).AsTask());
        var newLease = attempts.Single(item => item is not null)!;
        Assert(attempts.Count(item => item is not null) == 1, "Concurrent file takeover did not elect exactly one owner.");
        var failed = operation with { State = DerivationState.Failed, NextEventSequence = 2 };
        var outbox = CreateOutbox(operation.OperationId, 1, "operation.failed");
        Assert(!await first.CompareExchangeWithOutboxAsync(operation.OperationId, 0, failed, outbox, OwnerFence.FromLease(oldLease), default), "Old file-store owner wrote after takeover.");
        Assert((await first.ReadPendingOutboxAsync(operation.OperationId, default)).Count == 0, "Fenced-out file write leaked outbox state.");
        Assert(await second.CompareExchangeWithOutboxAsync(operation.OperationId, 0, failed, outbox, OwnerFence.FromLease(newLease), default), "New file-store owner could not close process_lost.");
    });
}

static async Task ProcessLostClosesCandidateRecordAndOperation()
{
    await InTemporaryRoot(async root =>
    {
        var now = new DateTimeOffset(2026, 8, 14, 8, 0, 0, TimeSpan.Zero);
        var operationStore = new FileOperationStore(Path.Combine(root, "operations"), () => now, TimeSpan.FromSeconds(30));
        var recordStore = new FileRecordStore(Path.Combine(root, "records"));
        var candidateStore = new FileCandidateStore(Path.Combine(root, "candidates"));
        var operation = CreateOperation(DerivationState.Running, DerivationStage.Build);
        await operationStore.CreateIfAbsentAsync(operation, default);
        await recordStore.CreateDraftIfAbsentAsync(operation.BuildRecordId, operation.OperationId, operation.RequestDigest, default);
        var candidate = new CandidateSnapshot(
            new CandidateId("candidate-process-lost"),
            new DistributionId("distribution-process-lost"),
            CandidateStorageState.Sealed,
            operation.BuildRecordId,
            Sha256Digest.ComputeUtf8("manifest"),
            Sha256Digest.ComputeUtf8("payload"),
            now);
        await candidateStore.SealAsync(candidate, "distribution"u8.ToArray(), default);
        var oldLease = await operationStore.TryAcquireOwnerAsync(operation.OperationId, "host-a", default)
            ?? throw new InvalidOperationException("Owner acquire failed.");
        now = now.AddMinutes(1);
        var attestation = new ExecutorConfirmedExitedAttestation(
            0,
            new BuildExecutionHandle("execution-lost", "pid:42;start:2026-08-14T08:00:00Z"),
            now,
            "evidence://executor-exit/execution-lost");
        var recoveryLease = await operationStore.TryTakeoverExpiredOwnerAsync(operation.OperationId, oldLease.Epoch, "recovery-host", attestation, default)
            ?? throw new InvalidOperationException("Recovery takeover failed.");

        Assert(await candidateStore.QuarantineAsync(candidate.CandidateId, "process_lost", default), "Candidate quarantine failed.");
        const string finalRecord = "{\"record_state\":\"finalized\",\"outcome\":\"failed\",\"failure\":{\"code\":\"process_lost\"}}";
        Assert(await recordStore.FinalizeOnceAsync(operation.BuildRecordId, "failed", finalRecord, default), "process_lost Record finalization failed.");
        var failed = operation with { State = DerivationState.Failed, NextEventSequence = 2 };
        Assert(await operationStore.CompareExchangeWithOutboxAsync(
            operation.OperationId,
            0,
            failed,
            CreateOutbox(operation.OperationId, 1, "operation.failed"),
            OwnerFence.FromLease(recoveryLease),
            default), "process_lost Operation closure failed.");

        Assert((await new FileCandidateStore(Path.Combine(root, "candidates")).GetAsync(candidate.CandidateId, default))?.StorageState == CandidateStorageState.Quarantined, "Quarantine was not recoverable.");
        Assert((await new FileRecordStore(Path.Combine(root, "records")).GetAsync(operation.BuildRecordId, default)) == finalRecord, "Failed Record was not recoverable.");
        Assert((await new FileOperationStore(Path.Combine(root, "operations"), () => now).GetAsync(operation.OperationId, default))?.Value.State == DerivationState.Failed, "Failed Operation was not recoverable.");
    });
}

static DerivationOperationSnapshot CreateOperation(DerivationState state, DerivationStage stage)
{
    var operationId = OperationId.New();
    return new DerivationOperationSnapshot(operationId, new BuildRecordId($"record-{operationId}"), state, stage, "request", false, 1, DateTimeOffset.UtcNow);
}

static OutboxEvent CreateOutbox(OperationId operationId, long sequence, string eventType) => new(
    new OperationEvent(EventId.New(), OperationKind.Derivation, operationId.ToString(), sequence, eventType, DateTimeOffset.UtcNow, null, null, null, null, [], null));

static async Task InTemporaryRoot(Func<string, Task> action)
{
    var root = Path.Combine(Path.GetTempPath(), "qivision-pep-storage-conformance", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    try
    {
        await action(root);
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

static async Task ExpectAsync<TException>(Func<Task> action) where TException : Exception
{
    try
    {
        await action();
    }
    catch (TException)
    {
        return;
    }
    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
