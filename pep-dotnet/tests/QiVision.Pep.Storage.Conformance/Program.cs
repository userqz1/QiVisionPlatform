using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Contracts.Serialization;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Storage;

var tests = new (string Name, Func<Task> Run)[]
{
    ("plan_blob_is_content_addressed_across_restart", PlanBlobIsContentAddressedAcrossRestart),
    ("plan_view_metadata_is_immutable_verified_and_durable", PlanViewMetadataIsImmutableVerifiedAndDurable),
    ("record_is_append_once_and_finalize_once_across_restart", RecordIsAppendOnceAndFinalizeOnceAcrossRestart),
    ("candidate_seal_is_atomic_and_quarantine_persists", CandidateSealIsAtomicAndQuarantinePersists),
    ("candidate_sealed_content_is_verified_across_restart", CandidateSealedContentIsVerifiedAcrossRestart),
    ("staging_artifacts_are_durable_immutable_and_quarantinable", StagingArtifactsAreDurableImmutableAndQuarantinable),
    ("idempotency_is_partitioned_and_durable", IdempotencyIsPartitionedAndDurable),
    ("event_stream_is_append_once_and_sequence_ordered", EventStreamIsAppendOnceAndSequenceOrdered),
    ("event_artifact_digest_round_trips_and_legacy_shape_is_recovered", EventArtifactDigestRoundTripsAndLegacyShapeIsRecovered),
    ("publish_operation_outbox_survives_restart", PublishOperationOutboxSurvivesRestart),
    ("publish_operation_nonterminal_scan_is_stable", PublishOperationNonterminalScanIsStable),
    ("release_writer_fence_and_binding_survive_restart", ReleaseWriterFenceAndBindingSurviveRestart),
    ("concurrent_file_infrastructure_has_single_winners", ConcurrentFileInfrastructureHasSingleWinners),
    ("operation_outbox_survives_restart", OperationOutboxSurvivesRestart),
    ("atomic_replace_retries_transient_windows_sharing_conflicts", AtomicReplaceRetriesTransientWindowsSharingConflicts),
    ("lock_acquisition_retries_only_true_contention_and_honors_cancellation", LockAcquisitionRetriesOnlyTrueContentionAndHonorsCancellation),
    ("derivation_stage_progress_and_cancel_survive_restart", DerivationStageProgressAndCancelSurviveRestart),
    ("cancel_and_owner_progress_race_preserves_cancellation", CancelAndOwnerProgressRacePreservesCancellation),
    ("success_commit_and_cancellation_have_one_durable_winner", SuccessCommitAndCancellationHaveOneDurableWinner),
    ("nonterminal_operation_scan_is_stable_across_restart", NonterminalOperationScanIsStableAcrossRestart),
    ("expired_owner_requires_attested_takeover_after_restart", ExpiredOwnerRequiresAttestedTakeoverAfterRestart),
    ("concurrent_takeover_has_one_winner_and_fences_old_owner", ConcurrentTakeoverHasOneWinnerAndFencesOldOwner),
    ("process_lost_closes_candidate_record_and_operation", ProcessLostClosesCandidateRecordAndOperation)
};

static async Task LockAcquisitionRetriesOnlyTrueContentionAndHonorsCancellation()
{
    await InTemporaryRoot(async root =>
    {
        var lockPath = Path.Combine(root, "controlled.lock");
        var permanentAttempts = 0;
        await ExpectAsync<IOException>(() => FileStoreOperations.AcquireLockAsync(
            lockPath,
            default,
            _ =>
            {
                permanentAttempts++;
                throw new NativeIOException(5, "permanent access failure");
            }).AsTask());
        Assert(permanentAttempts == 1, "Permanent I/O failure was retried instead of failing immediately.");

        var contentionAttempts = 0;
        await using (var acquired = await FileStoreOperations.AcquireLockAsync(
            lockPath,
            default,
            path =>
            {
                contentionAttempts++;
                if (contentionAttempts < 3)
                {
                    throw new NativeIOException(32, "sharing violation");
                }
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }))
        {
            Assert(contentionAttempts == 3, "True sharing contention did not retry to acquisition.");
        }

        await using var owner = await FileStoreOperations.AcquireLockAsync(lockPath, default);
        using var canceled = new CancellationTokenSource(TimeSpan.FromMilliseconds(75));
        await ExpectAsync<OperationCanceledException>(() =>
            FileStoreOperations.AcquireLockAsync(lockPath, canceled.Token).AsTask());
    });
}

static async Task PlanViewMetadataIsImmutableVerifiedAndDurable()
{
    await InTemporaryRoot(async root =>
    {
        var digest = Sha256Digest.Compute("plan-view"u8);
        var semantic = Sha256Digest.Compute("definition"u8);
        var store = new FileResolvedPlanViewMetadataStore(root);
        var metadata = new ResolvedPlanViewMetadata(digest, semantic, ["cap.z", "cap.a"]);
        Assert(await store.PutIfAbsentAsync(metadata, default), "Plan view metadata create failed.");
        var reopened = await new FileResolvedPlanViewMetadataStore(root).GetAsync(digest, default);
        Assert(reopened is not null && reopened.ExplicitCapabilityIds.SequenceEqual(["cap.a", "cap.z"]),
            "Plan view metadata did not normalize and survive restart.");
        Assert(!await store.PutIfAbsentAsync(metadata, default), "Identical metadata replay was not idempotent.");
        await ExpectAsync<InvalidDataException>(() => store.PutIfAbsentAsync(
            metadata with { DefinitionSemanticDigest = Sha256Digest.Compute("changed"u8) }, default).AsTask());

        var path = Path.Combine(root, digest.Hex + ".json");
        File.WriteAllText(path, File.ReadAllText(path).Replace("cap.a", "cap.x", StringComparison.Ordinal));
        await ExpectAsync<InvalidDataException>(() =>
            new FileResolvedPlanViewMetadataStore(root).GetAsync(digest, default).AsTask());
    });
}

static async Task PublishOperationNonterminalScanIsStable()
{
    await InTemporaryRoot(async root =>
    {
        var first = CreatePublishOperation();
        var second = CreatePublishOperation();
        var store = new FilePublishOperationStore(root);
        Assert(await store.CreateIfAbsentAsync(first, default) && await store.CreateIfAbsentAsync(second, default),
            "Publish Operations could not be seeded.");
        var failed = first with { State = PublishState.Failed, NextEventSequence = 2 };
        Assert(await store.CompareExchangeWithOutboxAsync(first.OperationId, 0, failed,
            CreatePublishOutbox(first.OperationId, 1, "publish.failed"), default), "Terminal Publish transition failed.");
        var page = await new FilePublishOperationStore(root).ListNonTerminalAsync(null, 1, default);
        Assert(page.Items.Count == 1 && page.Items[0].Value.OperationId == second.OperationId,
            "Nonterminal scan returned a terminal or omitted the live Publish Operation.");
    });
}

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

static async Task StagingArtifactsAreDurableImmutableAndQuarantinable()
{
    await InTemporaryRoot(async root =>
    {
        var operationId = OperationId.New();
        var bytes = "staged-binary"u8.ToArray();
        var reference = new BuildOutputRef(
            new CanonicalRelativePath("bin/mock-product.exe"),
            new ArtifactRef("artifact-staged-binary", "application/octet-stream", Sha256Digest.Compute(bytes)));
        var store = new FileStagingArtifactStore(root);
        Assert(await store.PutImmutableAsync(operationId, reference, bytes, default), "First staging write was not created.");
        Assert(!await store.PutImmutableAsync(operationId, reference, bytes, default), "Identical staging replay was not idempotent.");

        var reopened = new FileStagingArtifactStore(root);
        var content = await reopened.ReadVerifiedAsync(operationId, reference.RelativePath, default);
        Assert(content is not null && content.Reference == reference && content.Bytes.Span.SequenceEqual(bytes), "Staging artifact did not survive restart.");
        Assert((await reopened.ListAsync(operationId, default)).SequenceEqual([reference]), "Staging list was not stable across restart.");

        var different = "different-binary"u8.ToArray();
        var conflicting = new BuildOutputRef(
            reference.RelativePath,
            reference.Artifact with { Digest = Sha256Digest.Compute(different) });
        await ExpectAsync<InvalidOperationException>(() => reopened.PutImmutableAsync(operationId, conflicting, different, default).AsTask());

        var payloadPath = Directory.GetFiles(root, "artifact.bin", SearchOption.AllDirectories).Single();
        await File.WriteAllBytesAsync(payloadPath, "tampered-binary"u8.ToArray());
        await ExpectAsync<InvalidDataException>(() => new FileStagingArtifactStore(root).ReadVerifiedAsync(operationId, reference.RelativePath, default).AsTask());

        var quarantineOperation = OperationId.New();
        var quarantineStore = new FileStagingArtifactStore(root);
        Assert(await quarantineStore.PutImmutableAsync(quarantineOperation, reference, bytes, default), "Quarantine fixture write failed.");
        Assert(await quarantineStore.QuarantineAsync(quarantineOperation, "process_lost", default), "Staging quarantine failed.");
        Assert(await new FileStagingArtifactStore(root).QuarantineAsync(quarantineOperation, "process_lost", default), "Staging quarantine replay was not idempotent.");
        Assert(!await quarantineStore.QuarantineAsync(quarantineOperation, "another_reason", default), "Staging quarantine reason was overwritten.");
        await ExpectAsync<InvalidOperationException>(() => new FileStagingArtifactStore(root).ReadVerifiedAsync(quarantineOperation, reference.RelativePath, default).AsTask());
        await ExpectAsync<InvalidOperationException>(() => new FileStagingArtifactStore(root).ListAsync(quarantineOperation, default).AsTask());
        await ExpectAsync<InvalidOperationException>(() => new FileStagingArtifactStore(root).PutImmutableAsync(quarantineOperation, reference, bytes, default).AsTask());
    });
}

static async Task IdempotencyIsPartitionedAndDurable()
{
    await InTemporaryRoot(async root =>
    {
        const string key = "request-key";
        var derivation = new IdempotencyEntry(OperationKind.Derivation, key, "digest-a", IdempotencyState.Pending, OperationId.New().ToString(), null);
        var publish = new IdempotencyEntry(OperationKind.Publish, key, "digest-p", IdempotencyState.Pending, PublishOperationId.New().ToString(), null);
        var store = new FileIdempotencyStore(root);
        Assert((await store.BeginAsync(derivation, default)).Status == IdempotencyBeginStatus.Created, "Derivation idempotency entry was not created.");
        Assert((await store.BeginAsync(derivation, default)).Status == IdempotencyBeginStatus.ExistingSameRequest, "Same derivation request was not recognized.");
        Assert((await store.BeginAsync(derivation with { RequestDigest = "digest-other" }, default)).Status == IdempotencyBeginStatus.Conflict, "Changed derivation request did not conflict.");
        Assert((await store.BeginAsync(publish, default)).Status == IdempotencyBeginStatus.Created, "Operation kind did not partition idempotency keys.");

        var reopened = new FileIdempotencyStore(root);
        Assert(await reopened.CompleteAsync(OperationKind.Derivation, key, "digest-a", "{\"status\":\"done\"}", default), "Idempotency completion failed after restart.");
        Assert(await reopened.CompleteAsync(OperationKind.Derivation, key, "digest-a", "{\"status\":\"done\"}", default), "Identical completion replay failed.");
        Assert(!await reopened.CompleteAsync(OperationKind.Derivation, key, "digest-a", "{\"status\":\"changed\"}", default), "Completed response was overwritten.");
        Assert(!await reopened.CompleteAsync(OperationKind.Derivation, key, "wrong-digest", "{\"status\":\"done\"}", default), "Wrong request digest completed an entry.");
        var completed = await new FileIdempotencyStore(root).GetAsync(OperationKind.Derivation, key, default);
        Assert(completed?.State == IdempotencyState.Completed && completed.FinalResponseJson == "{\"status\":\"done\"}", "Completed idempotency response did not survive restart.");
    });
}

static async Task EventStreamIsAppendOnceAndSequenceOrdered()
{
    await InTemporaryRoot(async root =>
    {
        var operationId = OperationId.New();
        var first = CreateOutbox(operationId, 1, "operation.started").Payload;
        var second = CreateOutbox(operationId, 2, "operation.succeeded").Payload;
        var store = new FileEventStore(root);
        Assert(await store.AppendIfAbsentAsync(first, default), "First event append failed.");
        Assert(!await store.AppendIfAbsentAsync(first, default), "Identical Event replay was not idempotent.");
        await ExpectAsync<InvalidOperationException>(() => store.AppendIfAbsentAsync(first with { EventType = "operation.changed" }, default).AsTask());
        await ExpectAsync<InvalidOperationException>(() => store.AppendIfAbsentAsync(second with { Sequence = 3 }, default).AsTask());
        Assert(await store.AppendIfAbsentAsync(second, default), "Second event append failed.");

        var reopened = new FileEventStore(root);
        var firstPage = await reopened.ReadAfterAsync(OperationKind.Derivation, operationId.ToString(), 0, 1, default);
        Assert(firstPage.Items.Count == 1 && firstPage.Items[0].EventId == first.EventId && firstPage.NextCursor == "1", "Event first page or cursor changed after restart.");
        var secondPage = await reopened.ReadAfterAsync(OperationKind.Derivation, operationId.ToString(), 1, 10, default);
        Assert(secondPage.Items.Count == 1 && secondPage.Items[0].EventId == second.EventId && secondPage.NextCursor is null, "Event reconnect did not continue by sequence.");
    });
}

static async Task EventArtifactDigestRoundTripsAndLegacyShapeIsRecovered()
{
    await InTemporaryRoot(async root =>
    {
        var operationId = OperationId.New();
        var digest = Sha256Digest.ComputeUtf8("event-artifact-payload");
        var operationEvent = CreateOutbox(operationId, 1, "operation.artifact").Payload with
        {
            ArtifactRefs = [new ArtifactRef("artifact-sha256-" + digest.Hex, "application/octet-stream", digest)]
        };
        var store = new FileEventStore(root);
        Assert(await store.AppendIfAbsentAsync(operationEvent, default), "Artifact event append failed.");

        var reopened = new FileEventStore(root);
        var page = await reopened.ReadAfterAsync(OperationKind.Derivation, operationId.ToString(), 0, 10, default);
        var restored = page.Items.Single().ArtifactRefs.Single();
        Assert(restored.Digest == digest, "Artifact digest became a default value after Event Store restart.");
        var publicBytes = JsonSerializer.SerializeToUtf8Bytes(restored, PepContractJson.Options);
        var publicRoundTrip = JsonSerializer.Deserialize<ArtifactRef>(publicBytes, PepContractJson.Options);
        Assert(publicRoundTrip?.Digest == digest, "Public ArtifactRef JSON no longer round-trips after persistence.");

        var eventPath = Path.Combine(root, "events", "events.json");
        var storedJson = await File.ReadAllTextAsync(eventPath);
        var currentShape = $"\"digest\":\"{digest.Tagged}\"";
        Assert(storedJson.Contains(currentShape, StringComparison.Ordinal), "Event Store did not use the durable tagged digest shape.");
        var legacyShape = $"\"digest\":{{\"hex\":\"{digest.Hex}\",\"tagged\":\"{digest.Tagged}\"}}";
        await File.WriteAllTextAsync(eventPath, storedJson.Replace(currentShape, legacyShape, StringComparison.Ordinal));
        var legacyPage = await new FileEventStore(root).ReadAfterAsync(
            OperationKind.Derivation,
            operationId.ToString(),
            0,
            10,
            default);
        Assert(legacyPage.Items.Single().ArtifactRefs.Single().Digest == digest,
            "Legacy Event Store digest shape was not recovered without identity drift.");

        var invalid = operationEvent with
        {
            EventId = EventId.New(),
            Sequence = 2,
            ArtifactRefs = [new ArtifactRef("artifact-invalid", "application/octet-stream", default)]
        };
        await ExpectAsync<ArgumentException>(() =>
            new FileEventStore(root).AppendIfAbsentAsync(invalid, default).AsTask());
    });
}

static async Task PublishOperationOutboxSurvivesRestart()
{
    await InTemporaryRoot(async root =>
    {
        var operation = CreatePublishOperation();
        var store = new FilePublishOperationStore(root);
        Assert(await store.CreateIfAbsentAsync(operation, default), "Publish Operation create failed.");
        var validating = operation with { State = PublishState.Validating, NextEventSequence = 2 };
        var firstEvent = CreatePublishOutbox(operation.OperationId, 1, "publish.validating");
        Assert(await store.CompareExchangeWithOutboxAsync(operation.OperationId, 0, validating, firstEvent, default), "Publish validating CAS failed.");

        var reopened = new FilePublishOperationStore(root);
        Assert((await reopened.GetAsync(operation.OperationId, default))?.Version == 1, "Publish Operation version did not survive restart.");
        Assert((await reopened.ReadPendingOutboxAsync(operation.OperationId, default)).Single().EventId == firstEvent.EventId, "Publish outbox did not survive restart.");
        Assert(await reopened.AcknowledgeOutboxAsync(operation.OperationId, firstEvent.EventId, default), "Publish outbox acknowledgement failed.");

        var committing = validating with { State = PublishState.Committing, NextEventSequence = 3 };
        Assert(await reopened.CompareExchangeWithOutboxAsync(
            operation.OperationId,
            1,
            committing,
            CreatePublishOutbox(operation.OperationId, 2, "publish.committing"),
            default), "Publish committing CAS failed.");
        var binding = CreatePublicationBinding(operation);
        var invalidFailed = committing with { State = PublishState.Failed, NextEventSequence = 4, CommittedBinding = binding };
        Assert(!await reopened.CompareExchangeWithOutboxAsync(
            operation.OperationId,
            2,
            invalidFailed,
            CreatePublishOutbox(operation.OperationId, 3, "publish.failed"),
            default), "Publish Operation became failed after binding visibility.");
        var succeeded = committing with { State = PublishState.Succeeded, NextEventSequence = 4, CommittedBinding = binding };
        Assert(await reopened.CompareExchangeWithOutboxAsync(
            operation.OperationId,
            2,
            succeeded,
            CreatePublishOutbox(operation.OperationId, 3, "publish.succeeded"),
            default), "Publish succeeded CAS failed after binding visibility.");
        Assert((await new FilePublishOperationStore(root).GetAsync(operation.OperationId, default))?.Value == succeeded, "Succeeded Publish Operation did not survive restart.");
    });
}

static async Task ReleaseWriterFenceAndBindingSurviveRestart()
{
    await InTemporaryRoot(async root =>
    {
        var now = new DateTimeOffset(2026, 8, 14, 12, 0, 0, TimeSpan.Zero);
        var first = new FileReleaseRepository(root, () => now, TimeSpan.FromSeconds(30));
        var oldLease = await first.TryAcquireWriterAsync("host-a", default)
            ?? throw new InvalidOperationException("Release writer acquire failed.");
        var observation = await new FileReleaseRepository(root, () => now, TimeSpan.FromSeconds(30)).GetWriterAsync(default);
        Assert(observation?.Epoch == oldLease.Epoch && observation.OwnerIdentity == "host-a", "Release writer observation did not survive restart.");

        now = now.AddMinutes(1);
        var second = new FileReleaseRepository(root, () => now, TimeSpan.FromSeconds(30));
        var third = new FileReleaseRepository(root, () => now, TimeSpan.FromSeconds(30));
        Assert(await second.TryAcquireWriterAsync("host-b", default) is null, "Ordinary acquire stole an expired Release writer.");
        var attempts = await Task.WhenAll(
            second.TryTakeoverExpiredWriterAsync(oldLease.Epoch, "host-b", default).AsTask(),
            third.TryTakeoverExpiredWriterAsync(oldLease.Epoch, "host-c", default).AsTask());
        var newLease = attempts.Single(item => item is not null)!;
        Assert(attempts.Count(item => item is not null) == 1 && newLease.Epoch == oldLease.Epoch + 1, "Release writer takeover did not elect one newer epoch.");

        var request = new PublicationBindingRequest(
            "stable",
            new CandidateId("candidate-release-storage"),
            new DistributionId("distribution-release-storage"),
            new PublicationId("publication-release-storage"));
        await ExpectAsync<InvalidOperationException>(() => first.CommitBindingAsync(OwnerFence.FromLease(oldLease), request, default).AsTask());
        Assert(await first.ReadBindingAsync("stable", default) is null, "Old writer changed Release binding state.");

        var binding = await second.CommitBindingAsync(OwnerFence.FromLease(newLease), request, default);
        var reopened = new FileReleaseRepository(root, () => now, TimeSpan.FromSeconds(30));
        var recovered = await reopened.ReadBindingAsync("stable", default);
        Assert(recovered == binding && PublicationReceipt.FromBinding(recovered!) == PublicationReceipt.FromBinding(binding), "Release binding or Receipt changed after restart.");
        Assert(await reopened.CommitBindingAsync(OwnerFence.FromLease(newLease), request, default) == binding, "Identical binding replay changed publication facts.");
        await ExpectAsync<InvalidOperationException>(() => reopened.CommitBindingAsync(
            OwnerFence.FromLease(newLease),
            request with { CandidateId = new CandidateId("candidate-conflict") },
            default).AsTask());

        Assert((await reopened.ReleaseWriterAsync(OwnerFence.FromLease(newLease), default)).Outcome == ReleaseWriterLeaseChangeOutcome.Succeeded, "Release writer clean release failed.");
        var nextLease = await new FileReleaseRepository(root, () => now, TimeSpan.FromSeconds(30)).TryAcquireWriterAsync("host-d", default)
            ?? throw new InvalidOperationException("Release writer reacquire failed.");
        Assert(nextLease.Epoch == newLease.Epoch + 1, "Release writer epoch was reused after restart and clean release.");
    });
}

static async Task ConcurrentFileInfrastructureHasSingleWinners()
{
    await InTemporaryRoot(async root =>
    {
        var operationId = OperationId.New();
        var bytes = "concurrent-artifact"u8.ToArray();
        var reference = new BuildOutputRef(
            new CanonicalRelativePath("bin/concurrent.bin"),
            new ArtifactRef("artifact-concurrent", "application/octet-stream", Sha256Digest.Compute(bytes)));
        var stagingResults = await Task.WhenAll(
            new FileStagingArtifactStore(Path.Combine(root, "staging")).PutImmutableAsync(operationId, reference, bytes, default).AsTask(),
            new FileStagingArtifactStore(Path.Combine(root, "staging")).PutImmutableAsync(operationId, reference, bytes, default).AsTask());
        Assert(stagingResults.Count(result => result) == 1, "Concurrent staging replay did not have exactly one creator.");

        var idempotencyEntry = new IdempotencyEntry(
            OperationKind.Derivation,
            "concurrent-key",
            "concurrent-digest",
            IdempotencyState.Pending,
            operationId.ToString(),
            null);
        var idempotencyResults = await Task.WhenAll(
            new FileIdempotencyStore(Path.Combine(root, "idempotency")).BeginAsync(idempotencyEntry, default).AsTask(),
            new FileIdempotencyStore(Path.Combine(root, "idempotency")).BeginAsync(idempotencyEntry, default).AsTask());
        Assert(idempotencyResults.Count(result => result.Status == IdempotencyBeginStatus.Created) == 1 &&
               idempotencyResults.Count(result => result.Status == IdempotencyBeginStatus.ExistingSameRequest) == 1,
            "Concurrent idempotency begin did not elect one creator and one replay.");

        var eventPayload = CreateOutbox(operationId, 1, "operation.concurrent").Payload;
        var eventResults = await Task.WhenAll(
            new FileEventStore(Path.Combine(root, "events")).AppendIfAbsentAsync(eventPayload, default).AsTask(),
            new FileEventStore(Path.Combine(root, "events")).AppendIfAbsentAsync(eventPayload, default).AsTask());
        Assert(eventResults.Count(result => result) == 1, "Concurrent Event replay produced more than one append.");

        var publishOperation = CreatePublishOperation();
        var publishRoot = Path.Combine(root, "publish-operations");
        var publishStore = new FilePublishOperationStore(publishRoot);
        await publishStore.CreateIfAbsentAsync(publishOperation, default);
        var validating = publishOperation with { State = PublishState.Validating, NextEventSequence = 2 };
        var publishResults = await Task.WhenAll(
            new FilePublishOperationStore(publishRoot).CompareExchangeWithOutboxAsync(
                publishOperation.OperationId,
                0,
                validating,
                CreatePublishOutbox(publishOperation.OperationId, 1, "publish.validating"),
                default).AsTask(),
            new FilePublishOperationStore(publishRoot).CompareExchangeWithOutboxAsync(
                publishOperation.OperationId,
                0,
                validating,
                CreatePublishOutbox(publishOperation.OperationId, 1, "publish.validating"),
                default).AsTask());
        Assert(publishResults.Count(result => result) == 1, "Concurrent Publish Operation CAS did not have exactly one winner.");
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

static async Task AtomicReplaceRetriesTransientWindowsSharingConflicts()
{
    await InTemporaryRoot(async root =>
    {
        var operation = CreateOperation(DerivationState.Queued, DerivationStage.Resolve);
        var store = new FileOperationStore(root);
        await store.CreateIfAbsentAsync(operation, default);
        var lease = await store.TryAcquireOwnerAsync(operation.OperationId, "host-a", default)
            ?? throw new InvalidOperationException("Owner acquire failed.");
        var path = Path.Combine(root, "operations", operation.OperationId.Value.ToString("D") + ".json");

        Task<OwnerLeaseChangeResult> renew;
        using (var blocker = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            renew = store.RenewOwnerAsync(operation.OperationId, OwnerFence.FromLease(lease), default).AsTask();
            await Task.Delay(50);
            if (OperatingSystem.IsWindows())
            {
                Assert(!renew.IsCompleted, "Windows atomic replace did not encounter the controlled sharing conflict.");
            }
        }

        var renewed = await renew;
        Assert(renewed.Outcome == OwnerLeaseChangeOutcome.Succeeded,
            "Atomic replace did not recover after the transient sharing conflict cleared.");
    });
}

static async Task DerivationStageProgressAndCancelSurviveRestart()
{
    await InTemporaryRoot(async root =>
    {
        var now = new DateTimeOffset(2026, 8, 16, 4, 15, 0, TimeSpan.Zero);
        var operation = CreateOperation(DerivationState.Running, DerivationStage.Validate) with { UpdatedUtc = now };
        var store = new FileOperationStore(root, () => now);
        await store.CreateIfAbsentAsync(operation, default);
        var lease = await store.TryAcquireOwnerAsync(operation.OperationId, "host-a", default)
            ?? throw new InvalidOperationException("Owner acquire failed.");
        var resolve = operation with { Stage = DerivationStage.Resolve, NextEventSequence = 2 };
        Assert(await store.CompareExchangeWithOutboxAsync(
            operation.OperationId,
            0,
            resolve,
            CreateOutbox(operation.OperationId, 1, "stage.resolve"),
            OwnerFence.FromLease(lease),
            default), "Running stage progress was rejected.");

        var auditTime = now.AddMinutes(-10);
        var eventId = EventId.New();
        var canceled = await new FileOperationStore(root, () => now).RequestCancellationAsync(
            operation.OperationId,
            eventId,
            auditTime,
            default);
        Assert(canceled.Outcome == DerivationCancelRequestOutcome.Requested &&
               canceled.Operation?.Value.State == DerivationState.CancelRequested &&
               canceled.Operation.Value.Stage == DerivationStage.Resolve &&
               canceled.Operation.Value.UpdatedUtc == now,
            "Cross-instance cancellation did not preserve stage or Store time.");
        var reopened = new FileOperationStore(root, () => now);
        var stored = await reopened.GetAsync(operation.OperationId, default);
        var outbox = await reopened.ReadPendingOutboxAsync(operation.OperationId, default);
        Assert(stored?.Value.State == DerivationState.CancelRequested && stored.Version == 2,
            "Cancellation did not survive restart.");
        Assert(outbox.Count == 2 && outbox[1].EventId == eventId && outbox[1].Payload.OccurredUtc == auditTime,
            "Cancellation audit event did not survive restart.");
        var replay = await reopened.RequestCancellationAsync(operation.OperationId, EventId.New(), now, default);
        Assert(replay.Outcome == DerivationCancelRequestOutcome.AlreadyRequested && replay.Operation?.Version == 2,
            "Cancellation replay changed durable state.");
    });
}

static async Task NonterminalOperationScanIsStableAcrossRestart()
{
    await InTemporaryRoot(async root =>
    {
        var store = new FileOperationStore(root);
        var first = CreateOperation(DerivationState.Queued, DerivationStage.Initialize) with
        {
            OperationId = new OperationId(Guid.Parse("00000000-0000-0000-0000-000000000001")),
            BuildRecordId = new BuildRecordId("record-scan-1")
        };
        var second = first with
        {
            OperationId = new OperationId(Guid.Parse("00000000-0000-0000-0000-000000000002")),
            BuildRecordId = new BuildRecordId("record-scan-2")
        };
        var terminal = first with
        {
            OperationId = new OperationId(Guid.Parse("00000000-0000-0000-0000-000000000003")),
            BuildRecordId = new BuildRecordId("record-scan-3"),
            State = DerivationState.Failed
        };
        await store.CreateIfAbsentAsync(second, default);
        await store.CreateIfAbsentAsync(terminal, default);
        await store.CreateIfAbsentAsync(first, default);

        var reopened = new FileOperationStore(root);
        var page1 = await reopened.ListNonTerminalAsync(null, 1, default);
        var page2 = await new FileOperationStore(root).ListNonTerminalAsync(page1.NextCursor, 1, default);
        Assert(page1.Items.Single().Value.OperationId == first.OperationId && page1.NextCursor == first.OperationId.ToString(),
            "First recovery scan page is unstable.");
        Assert(page2.Items.Single().Value.OperationId == second.OperationId && page2.NextCursor is null,
            "Recovery scan repeated, skipped or included terminal state.");
        Assert(await reopened.GetOwnerAsync(first.OperationId, default) is null &&
               await reopened.GetOwnerAsync(second.OperationId, default) is null,
            "Recovery scan acquired an owner.");
        var operationsDirectory = Path.Combine(root, "operations");
        File.Copy(
            Path.Combine(operationsDirectory, first.OperationId.Value.ToString("D") + ".json"),
            Path.Combine(operationsDirectory, "00000000-0000-0000-0000-000000000004.json"));
        await ExpectAsync<InvalidDataException>(() =>
            new FileOperationStore(root).ListNonTerminalAsync(null, 10, default).AsTask());
    });
}

static async Task CancelAndOwnerProgressRacePreservesCancellation()
{
    await InTemporaryRoot(async root =>
    {
        for (var iteration = 0; iteration < 8; iteration++)
        {
            var operationRoot = Path.Combine(root, iteration.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var now = new DateTimeOffset(2026, 8, 16, 4, 30, iteration, TimeSpan.Zero);
            var operation = CreateOperation(DerivationState.Running, DerivationStage.Validate) with { UpdatedUtc = now };
            var ownerStore = new FileOperationStore(operationRoot, () => now);
            var apiStore = new FileOperationStore(operationRoot, () => now);
            await ownerStore.CreateIfAbsentAsync(operation, default);
            var lease = await ownerStore.TryAcquireOwnerAsync(operation.OperationId, "owner-host", default)
                ?? throw new InvalidOperationException("Owner acquire failed.");
            var progress = operation with { Stage = DerivationStage.Resolve, NextEventSequence = 2, UpdatedUtc = now };
            var progressEvent = CreateOutbox(operation.OperationId, 1, "stage.resolve");
            var cancelEventId = EventId.New();
            var progressTask = ownerStore.CompareExchangeWithOutboxAsync(
                operation.OperationId,
                0,
                progress,
                progressEvent,
                OwnerFence.FromLease(lease),
                default).AsTask();
            var cancelTask = apiStore.RequestCancellationAsync(
                operation.OperationId,
                cancelEventId,
                now,
                default).AsTask();
            await Task.WhenAll(progressTask, cancelTask);
            var progressWon = await progressTask;
            var cancel = await cancelTask;
            var recovered = await new FileOperationStore(operationRoot, () => now).GetAsync(operation.OperationId, default)
                ?? throw new InvalidOperationException("Raced Operation disappeared.");
            var outbox = await ownerStore.ReadPendingOutboxAsync(operation.OperationId, default);
            Assert(cancel.Outcome == DerivationCancelRequestOutcome.Requested && recovered.Value.State == DerivationState.CancelRequested,
                "Owner progress race lost the durable cancellation request.");
            Assert(recovered.Value.Stage == (progressWon ? DerivationStage.Resolve : DerivationStage.Validate),
                "Cancellation race changed stage outside the serialized winner order.");
            Assert(outbox.Count == (progressWon ? 2 : 1) && outbox.Select(item => item.Sequence).SequenceEqual(Enumerable.Range(1, outbox.Count).Select(value => (long)value)),
                "Cancellation race produced a gap, duplicate or leaked outbox event.");
        }
    });
}

static async Task SuccessCommitAndCancellationHaveOneDurableWinner()
{
    await InTemporaryRoot(async root =>
    {
        for (var iteration = 0; iteration < 12; iteration++)
        {
            var operationRoot = Path.Combine(root, iteration.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var now = new DateTimeOffset(2026, 8, 16, 7, 50, iteration, TimeSpan.Zero);
            var operation = CreateOperation(DerivationState.Running, DerivationStage.SealCandidate) with { UpdatedUtc = now };
            var ownerStore = new FileOperationStore(operationRoot, () => now);
            var apiStore = new FileOperationStore(operationRoot, () => now);
            await ownerStore.CreateIfAbsentAsync(operation, default);
            var lease = await ownerStore.TryAcquireOwnerAsync(operation.OperationId, "owner-host", default)
                ?? throw new InvalidOperationException("Owner acquire failed.");
            var finalizing = operation with
            {
                Stage = DerivationStage.FinalizeRecord,
                NextEventSequence = 2,
                UpdatedUtc = now.AddSeconds(1)
            };
            var commitTask = ownerStore.CompareExchangeWithOutboxAsync(
                operation.OperationId,
                0,
                finalizing,
                CreateOutbox(operation.OperationId, 1, "success.commit.started"),
                OwnerFence.FromLease(lease),
                default).AsTask();
            var cancelTask = apiStore.RequestCancellationAsync(
                operation.OperationId,
                EventId.New(),
                now.AddYears(-1),
                default).AsTask();
            await Task.WhenAll(commitTask, cancelTask);

            var commitWon = await commitTask;
            var cancel = await cancelTask;
            var reopened = new FileOperationStore(operationRoot, () => now);
            var recovered = await reopened.GetAsync(operation.OperationId, default)
                ?? throw new InvalidOperationException("Raced Operation disappeared.");
            var outbox = await reopened.ReadPendingOutboxAsync(operation.OperationId, default);
            Assert(outbox.Count == 1 && recovered.Version == 1 && recovered.Value.NextEventSequence == 2,
                "Linearization race produced duplicate writes, versions or outbox events.");
            if (commitWon)
            {
                Assert(cancel.Outcome == DerivationCancelRequestOutcome.SuccessCommitStarted &&
                       recovered.Value.State == DerivationState.Running &&
                       recovered.Value.Stage == DerivationStage.FinalizeRecord &&
                       !recovered.Value.CancelRequested &&
                       outbox[0].Payload.EventType == "success.commit.started",
                    "Commit-first race did not return a zero-write SuccessCommitStarted result.");
            }
            else
            {
                Assert(cancel.Outcome == DerivationCancelRequestOutcome.Requested &&
                       recovered.Value.State == DerivationState.CancelRequested &&
                       recovered.Value.Stage == DerivationStage.SealCandidate &&
                       recovered.Value.CancelRequested &&
                       outbox[0].Payload.EventType == "operation.cancel_requested",
                    "Cancel-first race did not fence out success commit intent.");
            }
        }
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

static PublishOperationSnapshot CreatePublishOperation()
{
    var operationId = PublishOperationId.New();
    return new PublishOperationSnapshot(
        operationId,
        new PublicationId($"publication-{operationId}"),
        PublishState.Initializing,
        new CandidateId($"candidate-{operationId}"),
        "stable",
        "publish-request",
        1,
        DateTimeOffset.UtcNow);
}

static PublicationBinding CreatePublicationBinding(PublishOperationSnapshot operation) => new(
    operation.ReleaseKey,
    operation.CandidateId,
    new DistributionId($"distribution-{operation.OperationId}"),
    operation.PublicationId,
    new DateTimeOffset(2026, 8, 14, 12, 0, 0, TimeSpan.Zero),
    1);

static OutboxEvent CreatePublishOutbox(PublishOperationId operationId, long sequence, string eventType) => new(
    new OperationEvent(EventId.New(), OperationKind.Publish, operationId.ToString(), sequence, eventType, DateTimeOffset.UtcNow, null, null, null, null, [], null));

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

file sealed class NativeIOException : IOException
{
    public NativeIOException(int nativeCode, string message) : base(message)
    {
        HResult = unchecked((int)0x80070000) | nativeCode;
    }
}
