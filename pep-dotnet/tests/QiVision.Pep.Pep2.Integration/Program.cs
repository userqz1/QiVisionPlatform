using System.Text;
using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Materializer;
using QiVision.Pep.Provenance;
using QiVision.Pep.Storage;

var scenarios = new (string Name, Func<Task> Run)[]
{
    ("approved_plan_materializes_and_finalizes_across_restart", ApprovedPlanMaterializesAndFinalizesAcrossRestartAsync),
    ("attested_takeover_finalizes_process_lost_across_restart", AttestedTakeoverFinalizesProcessLostAcrossRestartAsync)
};

var failures = 0;
foreach (var scenario in scenarios)
{
    try
    {
        await scenario.Run();
        Console.WriteLine($"PASS {scenario.Name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {scenario.Name}: {exception}");
    }
}

Console.WriteLine($"PEP-2 integration: {scenarios.Length - failures}/{scenarios.Length} PASS");
return failures == 0 ? 0 : 1;

static async Task ApprovedPlanMaterializesAndFinalizesAcrossRestartAsync()
{
    await InTemporaryRoot(async root =>
    {
        var now = DateTimeOffset.Parse("2026-08-13T02:05:40Z", System.Globalization.CultureInfo.InvariantCulture);
        var plan = ReadPlan();
        var recordBytes = ReadFixture("build-record.example.json");
        using var recordDocument = JsonDocument.Parse(recordBytes);
        var recordId = new BuildRecordId(recordDocument.RootElement.GetProperty("build_record_id").GetString()!);
        var operationId = OperationId.New();
        const string requestDigest = "request-pep2-success";

        var planStore = new FilePlanBlobStore(Path.Combine(root, "plans"));
        var recordStore = new FileRecordStore(Path.Combine(root, "records"));
        var candidateStore = new FileCandidateStore(Path.Combine(root, "candidates"));
        var operationStore = new FileOperationStore(Path.Combine(root, "operations"), () => now, TimeSpan.FromMinutes(1));
        var provenance = new BuildRecordProvenance(recordStore);

        var operation = new DerivationOperationSnapshot(
            operationId,
            recordId,
            DerivationState.Running,
            DerivationStage.Materialize,
            requestDigest,
            false,
            1,
            now);
        Assert(await operationStore.CreateIfAbsentAsync(operation, default), "Operation was not created.");
        var lease = await operationStore.TryAcquireOwnerAsync(operationId, "pep2-e-host", default)
            ?? throw new InvalidOperationException("Operation owner was not acquired.");

        var planReference = await planStore.PutIfAbsentAsync(plan, default);
        Assert(planReference.Digest.Tagged == "sha256:070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e", "Frozen Plan digest changed.");
        var composition = new CompositionMaterializer().Materialize(new MaterializationRequest(plan, CreateMaterializationInputs()));
        Assert(composition.Artifacts.Count == 5, "Materializer did not produce the closed five-artifact set.");

        var goldenPaths = recordDocument.RootElement.GetProperty("stages").EnumerateArray()
            .Single(stage => stage.GetProperty("stage").GetString() == "materialize")
            .GetProperty("facts").GetProperty("outputs").EnumerateArray()
            .Select(item => item.GetProperty("path").GetString()!)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert(composition.Artifacts.Select(item => item.Path.Value).SequenceEqual(goldenPaths), "Materializer paths diverged from the approved Build Record fixture.");

        var distributionBytes = CanonicalJson.Serialize(new
        {
            plan_digest = composition.PlanDigest.Tagged,
            artifacts = composition.Artifacts.Select(item => new { path = item.Path.Value, digest = item.Digest.Tagged }).ToArray()
        });
        var candidate = CandidateFromGolden(recordDocument.RootElement, recordId);
        await candidateStore.SealAsync(candidate, distributionBytes, default);

        await provenance.CreateDraftAsync(recordId, operationId, requestDigest);
        await AppendGoldenFactsAsync(provenance, recordId, recordDocument.RootElement);
        var finalized = await provenance.FinalizeSucceededAsync(recordId, recordBytes, candidate);
        Assert(finalized.RecordHash.Tagged == "sha256:6972cb99f97a93bae54302081fec91fb1004ce7563c42aad23abd1a8f363b709", "Succeeded Build Record Golden changed.");

        var succeeded = operation with
        {
            State = DerivationState.Succeeded,
            Stage = DerivationStage.FinalizeRecord,
            NextEventSequence = 2,
            UpdatedUtc = now.AddSeconds(5)
        };
        Assert(await operationStore.CompareExchangeWithOutboxAsync(
            operationId,
            0,
            succeeded,
            Event(operationId, 1, "operation.succeeded", now.AddSeconds(5)),
            OwnerFence.FromLease(lease),
            default), "Succeeded Operation and outbox were not committed atomically.");

        Assert(await new FilePlanBlobStore(Path.Combine(root, "plans")).VerifyAsync(planReference, default), "Plan Blob was not recoverable.");
        Assert(await new FileCandidateStore(Path.Combine(root, "candidates")).GetAsync(candidate.CandidateId, default) == candidate, "Sealed Candidate was not recoverable.");
        var storedRecord = await new FileRecordStore(Path.Combine(root, "records")).GetAsync(recordId, default)
            ?? throw new InvalidOperationException("Finalized Build Record was not recoverable.");
        Assert(PepIdentityProjection.ComputeBuildRecordHash(Encoding.UTF8.GetBytes(storedRecord)) == finalized.RecordHash, "Recovered Build Record hash changed.");
        var recoveredOperation = await new FileOperationStore(Path.Combine(root, "operations"), () => now).GetAsync(operationId, default);
        Assert(recoveredOperation?.Value.State == DerivationState.Succeeded, "Succeeded Operation was not recoverable.");
        Assert((await new FileOperationStore(Path.Combine(root, "operations"), () => now).ReadPendingOutboxAsync(operationId, default)).Single().Payload.EventType == "operation.succeeded", "Terminal outbox was not recoverable.");
    });
}

static async Task AttestedTakeoverFinalizesProcessLostAcrossRestartAsync()
{
    await InTemporaryRoot(async root =>
    {
        var now = DateTimeOffset.Parse("2026-08-13T05:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var plan = ReadPlan();
        var recordBytes = ReadFixture("build-record.process-lost.example.json");
        using var recordDocument = JsonDocument.Parse(recordBytes);
        var recordId = new BuildRecordId(recordDocument.RootElement.GetProperty("build_record_id").GetString()!);
        var operationId = OperationId.New();
        const string requestDigest = "request-pep2-process-lost";
        var operationRoot = Path.Combine(root, "operations");
        var recordRoot = Path.Combine(root, "records");

        var operation = new DerivationOperationSnapshot(operationId, recordId, DerivationState.Running, DerivationStage.Build, requestDigest, false, 1, now);
        var originalStore = new FileOperationStore(operationRoot, () => now, TimeSpan.FromSeconds(30));
        Assert(await originalStore.CreateIfAbsentAsync(operation, default), "Recovery Operation was not created.");
        var oldLease = await originalStore.TryAcquireOwnerAsync(operationId, "lost-host", default)
            ?? throw new InvalidOperationException("Original owner was not acquired.");
        var planReference = await new FilePlanBlobStore(Path.Combine(root, "plans")).PutIfAbsentAsync(plan, default);
        var provenance = new BuildRecordProvenance(new FileRecordStore(recordRoot));
        await provenance.CreateDraftAsync(recordId, operationId, requestDigest);
        await AppendGoldenFactsAsync(provenance, recordId, recordDocument.RootElement);

        now = now.AddMinutes(2);
        var recoveryStore = new FileOperationStore(operationRoot, () => now, TimeSpan.FromSeconds(30));
        Assert(await recoveryStore.TryAcquireOwnerAsync(operationId, "recovery-host", default) is null, "Ordinary acquire stole an expired owner.");
        var recoveryLease = await recoveryStore.TryTakeoverExpiredOwnerAsync(
            operationId,
            oldLease.Epoch,
            "recovery-host",
            new ExecutorConfirmedExitedAttestation(
                0,
                new BuildExecutionHandle("execution-pep2-e", "pid:42;start:2026-08-13T05:00:00Z"),
                now,
                "evidence://pep2-e/executor-exited"),
            default) ?? throw new InvalidOperationException("Attested recovery takeover failed.");

        var finalized = await provenance.FinalizeFailedAsync(recordId, recordBytes);
        Assert(finalized.RecordHash.Tagged == "sha256:fdb0fb0459c5be2e84284160ddb31253c90f480637828b5b7b4760ab0272b01e", "process_lost Build Record Golden changed.");
        var failed = operation with { State = DerivationState.Failed, Stage = DerivationStage.FinalizeRecord, NextEventSequence = 2, UpdatedUtc = now };
        Assert(await recoveryStore.CompareExchangeWithOutboxAsync(
            operationId,
            0,
            failed,
            Event(operationId, 1, "operation.failed", now),
            OwnerFence.FromLease(recoveryLease),
            default), "Recovered owner did not close Operation and outbox.");
        Assert(!await originalStore.CompareExchangeWithOutboxAsync(
            operationId,
            0,
            failed,
            Event(operationId, 1, "operation.invalid-old-owner", now),
            OwnerFence.FromLease(oldLease),
            default), "Old owner wrote after attested takeover.");

        Assert(await new FilePlanBlobStore(Path.Combine(root, "plans")).VerifyAsync(planReference, default), "Recovery lost the referenced Plan Blob.");
        Assert((await new FileOperationStore(operationRoot, () => now).GetAsync(operationId, default))?.Value.State == DerivationState.Failed, "Recovered failed Operation did not persist.");
        var storedRecord = await new FileRecordStore(recordRoot).GetAsync(recordId, default)
            ?? throw new InvalidOperationException("process_lost Build Record did not persist.");
        Assert(PepIdentityProjection.ComputeBuildRecordHash(Encoding.UTF8.GetBytes(storedRecord)) == finalized.RecordHash, "Recovered process_lost Record hash changed.");
    });
}

static CanonicalDocument ReadPlan()
{
    var bytes = TrimFinalLineEnding(ReadFixture("plan-core.canonical.json"));
    return new CanonicalDocument(ProjectionVersions.PlanCore, Sha256Digest.Compute(bytes), bytes);
}

static IReadOnlyList<VerifiedMaterializationAsset> CreateMaterializationInputs()
{
    var workspace = CanonicalJson.Serialize(new
    {
        schema = "pep.materializer-template/v1",
        template_id = "tpl.mock.viewer-workspace",
        version = "1.0.0",
        template_kind = "workspace",
        artifact_type = MaterializedArtifactTypes.DefaultWorkspace,
        workspace = new { layout_id = "workspace.mock.default", panels = Array.Empty<object>() },
        brand = (object?)null
    });
    var brand = CanonicalJson.Serialize(new
    {
        schema = "pep.materializer-template/v1",
        template_id = "brand.mock.default",
        version = "1.0.0",
        template_kind = "brand",
        artifact_type = MaterializedArtifactTypes.BrandIndex,
        workspace = (object?)null,
        brand = new
        {
            display_name = "QiVision Mock Camera Viewer",
            resources = new[] { new { resource_id = "logo", path = "branding/mock-logo.svg", media_type = "image/svg+xml", sha256 = "sha256:" + new string('0', 64) } }
        }
    });
    return
    [
        new(new("tpl.mock.viewer-workspace", "1.0.0", "workspace", "mock-sha256-tpl-viewerws-1000"), Sha256Digest.Compute(workspace), workspace),
        new(new("brand.mock.default", "1.0.0", "brand", "mock-sha256-brand-default-0001"), Sha256Digest.Compute(brand), brand)
    ];
}

static async Task AppendGoldenFactsAsync(BuildRecordProvenance provenance, BuildRecordId recordId, JsonElement root)
{
    var terminal = new HashSet<string>(StringComparer.Ordinal)
    {
        "_mock_notice", "schema_hint", "record_projection", "build_record_id", "record_state", "outcome", "finalized_utc", "record_hash"
    };
    foreach (var property in root.EnumerateObject())
    {
        if (terminal.Contains(property.Name)) continue;
        if (property.Name == "stages")
        {
            var index = 0;
            foreach (var stage in property.Value.EnumerateArray())
            {
                await provenance.AppendFactAsync(recordId, new($"stage.{index:D4}", $"/stages/{index}", Encoding.UTF8.GetBytes(stage.GetRawText())));
                index++;
            }
        }
        else
        {
            await provenance.AppendFactAsync(recordId, new($"root.{property.Name}", $"/{EscapePointer(property.Name)}", Encoding.UTF8.GetBytes(property.Value.GetRawText())));
        }
    }
}

static CandidateSnapshot CandidateFromGolden(JsonElement root, BuildRecordId recordId)
{
    var candidate = root.GetProperty("candidate_distribution");
    return new(
        new(candidate.GetProperty("candidate_id").GetString()!),
        new(candidate.GetProperty("distribution_id").GetString()!),
        CandidateStorageState.Sealed,
        recordId,
        new(candidate.GetProperty("unsigned_manifest_digest").GetString()!),
        new(candidate.GetProperty("payload_manifest_digest").GetString()!),
        DateTimeOffset.Parse(candidate.GetProperty("sealed_utc").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
}

static OutboxEvent Event(OperationId operationId, long sequence, string eventType, DateTimeOffset occurredUtc) =>
    new(new(EventId.New(), OperationKind.Derivation, operationId.ToString(), sequence, eventType, occurredUtc, DerivationStage.FinalizeRecord, null, null, null, [], null));

static byte[] ReadFixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", name));

static byte[] TrimFinalLineEnding(byte[] bytes)
{
    var length = bytes.Length;
    if (length > 0 && bytes[length - 1] == (byte)'\n') length--;
    if (length > 0 && bytes[length - 1] == (byte)'\r') length--;
    return bytes[..length];
}

static string EscapePointer(string value) => value.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);

static async Task InTemporaryRoot(Func<string, Task> action)
{
    var root = Path.Combine(Path.GetTempPath(), "qivision-pep2-integration", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    try { await action(root); }
    finally { Directory.Delete(root, recursive: true); }
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
