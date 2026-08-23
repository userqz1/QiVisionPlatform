using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.Catalog;
using QiVision.Pep.Conformance;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Materializer;
using QiVision.Pep.MockBuildExecutor;
using QiVision.Pep.Package;
using QiVision.Pep.Pipeline;
using QiVision.Pep.Provenance;
using QiVision.Pep.Resolver;
using QiVision.Pep.Storage;
using QiVision.Pep.Testing;
using QiVision.Pep.Validator;

var tests = new (string Name, Func<Task> Run)[]
{
    ("real_modules_complete_one_derivation", RealModulesCompleteOneDerivation),
    ("start_and_cancel_are_idempotent_and_recoverable", StartAndCancelAreIdempotentAndRecoverable),
    ("cancel_wins_before_success_commit_and_quarantines_candidate", CancelWinsBeforeSuccessCommitAndQuarantinesCandidate),
    ("success_commit_wins_cancellation_and_replays_original_result", SuccessCommitWinsCancellationAndReplaysOriginalResult),
    ("crash_after_succeeded_record_recovers_same_success", CrashAfterSucceededRecordRecoversSameSuccess),
    ("crash_before_succeeded_record_quarantines_and_closes_process_lost", CrashBeforeSucceededRecordQuarantinesAndClosesProcessLost),
    ("background_signal_is_bounded_and_not_durable_authority", BackgroundSignalIsBoundedAndNotDurableAuthority),
    ("background_worker_survives_one_operation_failure", BackgroundWorkerSurvivesOneOperationFailure),
    ("background_processor_survives_startup_recovery_failure", BackgroundProcessorSurvivesStartupRecoveryFailure)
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

Console.WriteLine($"RESULT {tests.Length - failures.Count}/{tests.Length} PASS");
return failures.Count == 0 ? 0 : 1;

static async Task RealModulesCompleteOneDerivation()
{
    await using var harness = await PipelineHarness.CreateAsync(useRealExecutor: true);
    var accepted = await harness.StartAsync("start-real");
    var replay = await harness.StartAsync("start-real");
    Assert(replay == accepted, "StartDerivation replay did not return the original identities.");

    var result = await harness.Coordinator.ExecuteAsync(accepted.OperationId, "pipeline-real", default);
    Assert(result.Outcome == DerivationRunOutcome.Succeeded && result.Candidate?.StorageState == CandidateStorageState.Sealed,
        "Real module chain did not produce a sealed successful Candidate.");
    var operation = await harness.Operations.GetAsync(accepted.OperationId, default);
    var record = await harness.Provenance.ReadRecoverySnapshotAsync(accepted.BuildRecordId, default);
    Assert(operation?.Value.State == DerivationState.Succeeded && record?.Outcome == "succeeded",
        "Operation and Build Record did not converge on succeeded.");
    Assert(record is not null && PepIdentityProjection.ComputeBuildRecordHash(record.CanonicalRecordBytes.Span).Hex.Length == 64,
        "Succeeded Build Record does not carry a reproducible frozen hash.");
    var events = await harness.Events.ReadAfterAsync(OperationKind.Derivation, accepted.OperationId.ToString(), 0, 100, default);
    Assert(events.Items.Count > 0 && events.Items[^1].State == "succeeded",
        "Durable event stream did not close with the succeeded terminal event.");
}

static async Task StartAndCancelAreIdempotentAndRecoverable()
{
    await using var harness = await PipelineHarness.CreateAsync();
    var accepted = await harness.StartAsync("start-cancel");
    await harness.DriftDefinitionAsync();
    var acceptedReplay = await harness.StartAsync("start-cancel");
    Assert(acceptedReplay == accepted,
        "StartDerivation did not replay its original accepted identity after the source Definition changed.");
    var first = await harness.CancelAsync(accepted.OperationId, "cancel-1");
    var replay = await harness.CancelAsync(accepted.OperationId, "cancel-1");
    Assert(first.Outcome == DerivationCancelRequestOutcome.Requested &&
           first.Operation?.Value.State == DerivationState.CancelRequested &&
           replay == first,
        "CancelDerivation was not a stable idempotent request.");
    var result = await harness.Coordinator.ExecuteAsync(accepted.OperationId, "pipeline-cancel", default);
    Assert(result.Outcome == DerivationRunOutcome.Canceled && result.Operation.State == DerivationState.Canceled,
        "Accepted cancellation did not close through a canceled Build Record and Operation.");
    var record = await harness.Provenance.ReadRecoverySnapshotAsync(accepted.BuildRecordId, default);
    Assert(record?.Outcome == "canceled", "Canceled Operation has no matching immutable Build Record.");
}

static async Task CancelWinsBeforeSuccessCommitAndQuarantinesCandidate()
{
    var gate = new FinalizeCommitGateOperationStore(new InMemoryOperationStore());
    var candidates = new TrackingCandidateStore(new InMemoryCandidateStore());
    await using var harness = await PipelineHarness.CreateAsync(operations: gate, candidates: candidates);
    var accepted = await harness.StartAsync("start-race");
    var execution = harness.Coordinator.ExecuteAsync(accepted.OperationId, "pipeline-race", default).AsTask();
    await gate.FinalizeAttempted.Task.WaitAsync(TimeSpan.FromSeconds(15));
    var canceled = await harness.CancelAsync(accepted.OperationId, "cancel-race");
    Assert(canceled.Outcome == DerivationCancelRequestOutcome.Requested &&
           canceled.Operation?.Value.State == DerivationState.CancelRequested,
        "Cancellation did not win before success commit intent.");
    gate.AllowFinalize.TrySetResult();
    var result = await execution;
    Assert(result.Outcome == DerivationRunOutcome.Canceled, "Cancel-first race did not close canceled.");
    Assert(candidates.LastSealed is { } candidate &&
           (await candidates.GetAsync(candidate.CandidateId, default))?.StorageState == CandidateStorageState.Quarantined,
        "Canceled derivation left a sealed Candidate publishable.");
    var record = await harness.Provenance.ReadRecoverySnapshotAsync(accepted.BuildRecordId, default);
    Assert(record?.Outcome == "canceled", "Cancel-first race finalized the wrong Build Record outcome.");
}

static async Task SuccessCommitWinsCancellationAndReplaysOriginalResult()
{
    var recordGate = new SuccessFinalizeGateRecordStore(new InMemoryRecordStore());
    await using var harness = await PipelineHarness.CreateAsync(records: recordGate);
    var accepted = await harness.StartAsync("start-success-commit-race");
    var execution = harness.Coordinator.ExecuteAsync(accepted.OperationId, "pipeline-success-commit", default).AsTask();
    await recordGate.FinalizeAttempted.Task.WaitAsync(TimeSpan.FromSeconds(15));

    var cancellation = await harness.CancelAsync(accepted.OperationId, "cancel-after-success-commit");
    Assert(cancellation.Outcome == DerivationCancelRequestOutcome.SuccessCommitStarted &&
           cancellation.Operation?.Value is { State: DerivationState.Running, Stage: DerivationStage.FinalizeRecord },
        "Success-commit-first race did not expose the non-cancelable commit boundary.");

    recordGate.AllowFinalize.TrySetResult();
    var result = await execution;
    Assert(result.Outcome == DerivationRunOutcome.Succeeded,
        "A cancellation arriving after success commit intent prevented success convergence.");

    var replay = await harness.CancelAsync(accepted.OperationId, "cancel-after-success-commit");
    Assert(replay == cancellation,
        "Completed cancellation idempotency did not replay the original success-commit result after the Operation advanced.");
}

static async Task CrashAfterSucceededRecordRecoversSameSuccess()
{
    var clock = new MutableClock(new DateTimeOffset(2026, 8, 16, 8, 0, 0, TimeSpan.Zero));
    var inner = new InMemoryOperationStore(() => clock.UtcNow, TimeSpan.FromSeconds(10));
    using var crash = new CancellationTokenSource();
    var operations = new CrashOnTerminalOperationStore(inner, DerivationState.Succeeded, crash);
    await using var harness = await PipelineHarness.CreateAsync(clock: clock, operations: operations);
    var accepted = await harness.StartAsync("start-record-crash");
    await ExpectAsync<OperationCanceledException>(() =>
        harness.Coordinator.ExecuteAsync(accepted.OperationId, "pipeline-before-crash", crash.Token).AsTask());

    var beforeRecovery = await harness.Provenance.ReadRecoverySnapshotAsync(accepted.BuildRecordId, default)
        ?? throw new InvalidOperationException("Succeeded Build Record disappeared before recovery.");
    Assert(beforeRecovery.Outcome == "succeeded" &&
           (await inner.GetAsync(accepted.OperationId, default))?.Value.State == DerivationState.Running,
        "Crash injection did not land between succeeded Record and Operation terminal CAS.");
    clock.Advance(TimeSpan.FromMinutes(1));
    var recovered = await harness.Coordinator.RecoverNonTerminalAsync("pipeline-after-crash", default);
    Assert(recovered.Single().Outcome == DerivationRunOutcome.Succeeded,
        "Finalized succeeded Record did not recover the matching Operation terminal state.");
    var afterRecovery = await harness.Provenance.ReadRecoverySnapshotAsync(accepted.BuildRecordId, default);
    Assert(afterRecovery?.CanonicalRecordBytes.Span.SequenceEqual(beforeRecovery.CanonicalRecordBytes.Span) == true,
        "Success recovery rewrote the immutable Build Record.");
}

static async Task CrashBeforeSucceededRecordQuarantinesAndClosesProcessLost()
{
    var clock = new MutableClock(new DateTimeOffset(2026, 8, 16, 8, 30, 0, TimeSpan.Zero));
    var operations = new InMemoryOperationStore(() => clock.UtcNow, TimeSpan.FromSeconds(10));
    var innerRecords = new InMemoryRecordStore();
    using var crash = new CancellationTokenSource();
    var records = new CrashBeforeSucceededRecordStore(innerRecords, crash);
    var candidates = new TrackingCandidateStore(new InMemoryCandidateStore());
    await using var harness = await PipelineHarness.CreateAsync(
        clock: clock,
        operations: operations,
        records: records,
        candidates: candidates);
    var accepted = await harness.StartAsync("start-draft-crash");
    await ExpectAsync<OperationCanceledException>(() =>
        harness.Coordinator.ExecuteAsync(accepted.OperationId, "pipeline-before-crash", crash.Token).AsTask());

    var draft = await harness.Provenance.ReadRecoverySnapshotAsync(accepted.BuildRecordId, default);
    Assert(draft?.RecordState == "draft" &&
           (await operations.GetAsync(accepted.OperationId, default))?.Value.Stage == DerivationStage.FinalizeRecord,
        "Crash injection did not land after success intent and before Record finalization.");
    records.DisableCrash();
    clock.Advance(TimeSpan.FromMinutes(1));
    var recovered = await harness.Coordinator.RecoverNonTerminalAsync("pipeline-after-crash", default);
    Assert(recovered.Single().Outcome == DerivationRunOutcome.Failed,
        "Draft success window did not recover conservatively as process_lost.");
    var finalRecord = await harness.Provenance.ReadRecoverySnapshotAsync(accepted.BuildRecordId, default);
    Assert(finalRecord?.Outcome == "failed", "Draft crash did not finalize a failed Build Record.");
    Assert(candidates.LastSealed is { } candidate &&
           (await candidates.GetAsync(candidate.CandidateId, default))?.StorageState == CandidateStorageState.Quarantined,
        "Draft crash left the sealed Candidate publishable.");
}

static async Task BackgroundSignalIsBoundedAndNotDurableAuthority()
{
    await using var harness = await PipelineHarness.CreateAsync();
    var processor = new DerivationBackgroundProcessor(
        harness.Coordinator,
        "background-host",
        new DerivationBackgroundOptions(1, 1, TimeSpan.FromSeconds(1)));
    Assert(processor.TrySignal(OperationId.New()), "First bounded wake-up signal was rejected.");
    Assert(!processor.TrySignal(OperationId.New()), "Full wake-up queue applied hidden backpressure instead of returning false.");
}

static async Task BackgroundWorkerSurvivesOneOperationFailure()
{
    await using var harness = await PipelineHarness.CreateAsync();
    var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var processor = new DerivationBackgroundProcessor(
        harness.Coordinator,
        "background-survival-host",
        new DerivationBackgroundOptions(2, 1, TimeSpan.FromSeconds(2)),
        (_, _) => observed.TrySetResult());
    Assert(processor.TrySignal(OperationId.New()), "Unknown Operation signal was not queued for the negative control.");
    using var stop = new CancellationTokenSource();
    var running = processor.RunAsync(stop.Token);
    await observed.Task.WaitAsync(TimeSpan.FromSeconds(10));

    var accepted = await harness.StartAsync("background-survival");
    Assert(processor.TrySignal(accepted.OperationId), "Valid Operation was not queued after the worker observed a failure.");
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    while ((await harness.Operations.GetAsync(accepted.OperationId, timeout.Token))?.Value.State is not DerivationState.Succeeded)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
    }
    stop.Cancel();
    await running.WaitAsync(TimeSpan.FromSeconds(5));
}

static async Task BackgroundProcessorSurvivesStartupRecoveryFailure()
{
    var operations = new FailFirstListOperationStore(new InMemoryOperationStore());
    await using var harness = await PipelineHarness.CreateAsync(operations: operations);
    var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var processor = new DerivationBackgroundProcessor(
        harness.Coordinator,
        "background-recovery-survival-host",
        new DerivationBackgroundOptions(2, 1, TimeSpan.FromSeconds(2)),
        recoveryFailureObserver: _ => observed.TrySetResult());
    using var stop = new CancellationTokenSource();
    var running = processor.RunAsync(stop.Token);
    await observed.Task.WaitAsync(TimeSpan.FromSeconds(10));

    var accepted = await harness.StartAsync("background-after-recovery-failure");
    Assert(processor.TrySignal(accepted.OperationId), "Valid Operation was not queued after startup recovery failed.");
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    while ((await harness.Operations.GetAsync(accepted.OperationId, timeout.Token))?.Value.State is not DerivationState.Succeeded)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
    }
    stop.Cancel();
    await running.WaitAsync(TimeSpan.FromSeconds(5));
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
    if (!condition) throw new InvalidOperationException(message);
}

file sealed class PipelineHarness : IAsyncDisposable
{
    private readonly string _root;
    private readonly IAsyncDisposable? _executorLifetime;
    private readonly InMemoryDefinitionRepository _definitions;
    private readonly OpenedDefinition _definition;

    private PipelineHarness(
        string root,
        DerivationCoordinator coordinator,
        IOperationStore operations,
        BuildRecordProvenance provenance,
        IEventStore events,
        InMemoryDefinitionRepository definitions,
        OpenedDefinition definition,
        IAsyncDisposable? executorLifetime)
    {
        _root = root;
        Coordinator = coordinator;
        Operations = operations;
        Provenance = provenance;
        Events = events;
        _definitions = definitions;
        _definition = definition;
        _executorLifetime = executorLifetime;
    }

    public DerivationCoordinator Coordinator { get; }
    public IOperationStore Operations { get; }
    public BuildRecordProvenance Provenance { get; }
    public IEventStore Events { get; }

    public static async Task<PipelineHarness> CreateAsync(
        bool useRealExecutor = false,
        MutableClock? clock = null,
        IOperationStore? operations = null,
        IRecordStore? records = null,
        ICandidateStore? candidates = null)
    {
        var root = Path.Combine(Path.GetTempPath(), "qivision-pep3-pipeline", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        clock ??= new MutableClock(new DateTimeOffset(2026, 8, 16, 8, 0, 0, TimeSpan.Zero));
        operations ??= new InMemoryOperationStore(() => clock.UtcNow, TimeSpan.FromSeconds(10));
        records ??= new InMemoryRecordStore();
        candidates ??= new InMemoryCandidateStore();
        var staging = new FileStagingArtifactStore(Path.Combine(root, "staging"));
        var assets = new FileAssetRepository(Path.Combine(root, "assets"));
        await SeedAssetsAsync(assets);
        var definitions = new InMemoryDefinitionRepository();
        var definition = DefinitionCatalog.CreateSnapshot(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "product-definition.json")));
        if (!await definitions.CreateIfAbsentAsync(definition, default))
        {
            throw new InvalidOperationException("Definition seed failed.");
        }

        IBuildExecutor executor;
        IAsyncDisposable? executorLifetime = null;
        if (useRealExecutor)
        {
            var real = new FixedFixtureBuildExecutor(staging, new MockBuildExecutorOptions(TimeSpan.FromMilliseconds(200)));
            executor = real;
            executorLifetime = real;
        }
        else
        {
            executor = new ImmediateBuildExecutor(staging);
        }

        var events = new InMemoryEventStore();
        var provenance = new BuildRecordProvenance(records);
        var coordinator = new DerivationCoordinator(
            definitions,
            new ProductDefinitionValidator(assets),
            new ProductResolver(assets, new FixedTimeProvider(clock.UtcNow)),
            new CompositionMaterializer(),
            new FixedMaterializationInputAdapter(),
            executor,
            CreateEvaluator(),
            new PassingConformanceProvider(),
            new DistributionPackager(staging, new MockSha256Signer()),
            provenance,
            operations,
            new InMemoryPlanBlobStore(),
            new InMemoryResolvedPlanViewMetadataStore(),
            staging,
            candidates,
            new InMemoryIdempotencyStore(),
            events,
            clock,
            new DerivationPipelineOptions(TimeSpan.FromMilliseconds(5), 20));
        return new PipelineHarness(root, coordinator, operations, provenance, events, definitions, definition, executorLifetime);
    }

    public ValueTask<DerivationAccepted> StartAsync(string key) => Coordinator.StartAsync(
        new CommandEnvelope<StartDerivationCommand>(
            "request-" + key,
            "pipeline-test",
            DateTimeOffset.UtcNow,
            new StartDerivationCommand(
                new DefinitionIdentity(_definition.Summary.ProductId, _definition.Summary.ProductVersion),
                _definition.Summary.SourceRevision,
                "windows-x64"),
            IdempotencyKey: key),
        default);

    public async ValueTask DriftDefinitionAsync()
    {
        var root = JsonNode.Parse(_definition.SourceBytes.Span)?.AsObject()
            ?? throw new InvalidOperationException("Definition fixture is not a JSON object.");
        root["identity"]!.AsObject()["display_name"] = "Changed after acceptance";
        var changed = Encoding.UTF8.GetBytes(root.ToJsonString());
        var result = await _definitions.ConditionalSaveAsync(
            _definition.Summary.ProductId,
            _definition.Summary.ProductVersion,
            _definition.Summary.SourceRevision,
            changed,
            default);
        if (result.Outcome != DefinitionSaveOutcome.Saved)
        {
            throw new InvalidOperationException("Definition drift setup failed.");
        }
    }

    public ValueTask<DerivationCancelRequestResult> CancelAsync(OperationId operationId, string key) => Coordinator.RequestCancellationAsync(
        new CommandEnvelope<CancelDerivationCommand>(
            "request-" + key,
            "pipeline-test",
            DateTimeOffset.UtcNow,
            new CancelDerivationCommand(operationId),
            IdempotencyKey: key),
        default);

    public async ValueTask DisposeAsync()
    {
        if (_executorLifetime is not null) await _executorLifetime.DisposeAsync();
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static ConformanceEvaluator CreateEvaluator() => new([
        new("PEP3.CONTRACT.VECTORS", "1", ConformanceLayer.ContractVectors),
        new("PEP3.EXTENSION.ENVELOPE", "1", ConformanceLayer.ExtensionEnvelope, requiresExtension: true),
        new("PEP3.PAYLOAD.OWNER", "1", ConformanceLayer.PayloadOwner),
        new("PEP3.PRODUCT.SMOKE", "1", ConformanceLayer.ProductSmoke)
    ]);

    private static async Task SeedAssetsAsync(FileAssetRepository repository)
    {
        var capabilities = new[]
        {
            Capability("cap.device.acquisition.core"),
            Capability("cap.studio.shell"),
            Capability("cap.viewer.2d.basic")
        };
        await Put(repository, ValidatorAssetKinds.PlatformRelease, "pep-mock-release-1.0.0+mock.1", "1.0.0+mock.1",
            new PlatformReleaseAsset { PlatformReleaseId = "pep-mock-release-1.0.0+mock.1", ConstraintModelVersion = 1, Capabilities = capabilities });
        foreach (var capability in capabilities)
        {
            await Put(repository, ValidatorAssetKinds.Capability, capability.CapabilityId, capability.Version, capability);
        }
        await Put(repository, ValidatorAssetKinds.Extension, "ext.mock.devices-panel", "0.1.0", new ExtensionAsset
        {
            ExtensionId = "ext.mock.devices-panel",
            Version = "0.1.0",
            CompatibleProducts = ["mock.camera-viewer"],
            PlatformReleaseRange = ">=1.0.0 <2.0.0",
            RequiresCapabilities = ["cap.studio.shell"],
            Artifacts = []
        });
        await Put(repository, ValidatorAssetKinds.Template, "tpl.mock.viewer-workspace", "1.0.0",
            new TemplateAsset { TemplateId = "tpl.mock.viewer-workspace", TemplateKind = "workspace", Version = "1.0.0", Hash = "mock-sha256-tpl-viewerws-1000" });
        await Put(repository, ValidatorAssetKinds.Template, "brand.mock.default", "1.0.0",
            new TemplateAsset { TemplateId = "brand.mock.default", TemplateKind = "brand", Version = "1.0.0", Hash = "mock-sha256-brand-default-0001" });
        await Put(repository, ValidatorAssetKinds.Feature, "feature.mock.camera-basic", "1.0.0", new { feature_id = "feature.mock.camera-basic" });
    }

    private static CapabilityAsset Capability(string id) => new()
    {
        CapabilityId = id,
        Version = "1.0.0",
        Artifacts = [],
        Requires = [],
        Excludes = [],
        Contributions = []
    };

    private static async Task Put<T>(FileAssetRepository repository, string kind, string id, string version, T value)
    {
        var bytes = CanonicalJson.Serialize(value);
        var identity = new AssetIdentity(kind, id, version, Sha256Digest.Compute(bytes));
        if (!await repository.PutImmutableAsync(new AssetSnapshot(identity, bytes), default))
        {
            throw new InvalidOperationException($"Asset seed failed for {kind}:{id}.");
        }
    }
}

file sealed class FixedMaterializationInputAdapter : IMaterializationInputAdapter
{
    public ValueTask<IReadOnlyList<VerifiedMaterializationAsset>> LoadAsync(CanonicalDocument planCore, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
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
            brand = new { display_name = "Mock Camera Viewer", resources = Array.Empty<object>() }
        });
        IReadOnlyList<VerifiedMaterializationAsset> result =
        [
            new(new("tpl.mock.viewer-workspace", "1.0.0", "workspace", "mock-sha256-tpl-viewerws-1000"), Sha256Digest.Compute(workspace), workspace),
            new(new("brand.mock.default", "1.0.0", "brand", "mock-sha256-brand-default-0001"), Sha256Digest.Compute(brand), brand)
        ];
        return ValueTask.FromResult(result);
    }
}

file sealed class PassingConformanceProvider : IConformanceProvider
{
    private static readonly string[] Checks =
    [
        "PEP3.CONTRACT.VECTORS",
        "PEP3.EXTENSION.ENVELOPE",
        "PEP3.PAYLOAD.OWNER",
        "PEP3.PRODUCT.SMOKE"
    ];

    public ValueTask<IReadOnlyList<string>> EnumerateChecksAsync(string planJson, CancellationToken cancellationToken) =>
        ValueTask.FromResult<IReadOnlyList<string>>(Checks);

    public ValueTask<ConformanceResult> ExecuteAsync(string checkId, string inputJson, CancellationToken cancellationToken) =>
        ValueTask.FromResult(new ConformanceResult(checkId, "1", ConformanceOutcome.Pass, null, []));
}

file sealed class ImmediateBuildExecutor(IStagingArtifactStore staging) : IBuildExecutor
{
    private readonly Dictionary<string, (BuildExecutionHandle Handle, BuildExecutionResult Result)> _results = new(StringComparer.Ordinal);

    public async ValueTask<BuildExecutionHandle> StartAsync(string executionRequestJson, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(executionRequestJson);
        var operationText = document.RootElement.GetProperty("operation_id").GetString()!;
        var operation = new OperationId(Guid.Parse(operationText["op-".Length..]));
        if (_results.Values.FirstOrDefault(item => item.Handle.ExecutionId == operationText) is var existing && existing.Handle is not null)
        {
            return existing.Handle;
        }
        var bytes = Encoding.UTF8.GetBytes("fixed-build-output");
        var digest = Sha256Digest.Compute(bytes);
        var output = new BuildOutputRef(
            new CanonicalRelativePath("bin/mock-product.exe"),
            new ArtifactRef("artifact-sha256-" + digest.Hex, "application/octet-stream", digest));
        _ = await staging.PutImmutableAsync(operation, output, bytes, cancellationToken);
        var handle = new BuildExecutionHandle(operationText, "pep.test-process/v1:exited");
        _results[operationText] = (handle, new BuildExecutionResult(0, null, null, [output]));
        return handle;
    }

    public ValueTask RequestCancelAsync(BuildExecutionHandle handle, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    public ValueTask<bool> ConfirmExitedAsync(BuildExecutionHandle handle, CancellationToken cancellationToken) => ValueTask.FromResult(true);
    public ValueTask<BuildExecutionResult?> GetResultAsync(BuildExecutionHandle handle, CancellationToken cancellationToken) =>
        ValueTask.FromResult<BuildExecutionResult?>(_results.TryGetValue(handle.ExecutionId, out var result) ? result.Result : null);
}

file sealed class MutableClock(DateTimeOffset now) : IUtcClock
{
    public DateTimeOffset UtcNow { get; private set; } = now;
    public long MonotonicTimestamp { get; private set; }
    public void Advance(TimeSpan duration)
    {
        UtcNow = UtcNow.Add(duration);
        MonotonicTimestamp += duration.Ticks;
    }
}

file sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => value;
}

file sealed class TrackingCandidateStore(ICandidateStore inner) : ICandidateStore
{
    public CandidateSnapshot? LastSealed { get; private set; }
    public async ValueTask<CandidateSnapshot> SealAsync(CandidateSnapshot candidate, ReadOnlyMemory<byte> distributionBytes, CancellationToken cancellationToken)
    {
        LastSealed = await inner.SealAsync(candidate, distributionBytes, cancellationToken);
        return LastSealed;
    }
    public ValueTask<CandidateSnapshot?> GetAsync(CandidateId candidateId, CancellationToken cancellationToken) => inner.GetAsync(candidateId, cancellationToken);
    public ValueTask<CandidateContentReadResult> ReadSealedContentAsync(CandidateId candidateId, CancellationToken cancellationToken) => inner.ReadSealedContentAsync(candidateId, cancellationToken);
    public ValueTask<bool> QuarantineAsync(CandidateId candidateId, string reasonCode, CancellationToken cancellationToken) => inner.QuarantineAsync(candidateId, reasonCode, cancellationToken);
}

file class DelegatingOperationStore(IOperationStore inner) : IOperationStore
{
    protected IOperationStore Inner { get; } = inner;
    public ValueTask<bool> CreateIfAbsentAsync(DerivationOperationSnapshot operation, CancellationToken cancellationToken) => Inner.CreateIfAbsentAsync(operation, cancellationToken);
    public ValueTask<Versioned<DerivationOperationSnapshot>?> GetAsync(OperationId operationId, CancellationToken cancellationToken) => Inner.GetAsync(operationId, cancellationToken);
    public ValueTask<Page<Versioned<DerivationOperationSnapshot>>> ListAsync(string? cursor, int pageSize, CancellationToken cancellationToken) => Inner.ListAsync(cursor, pageSize, cancellationToken);
    public virtual ValueTask<Page<Versioned<DerivationOperationSnapshot>>> ListNonTerminalAsync(string? cursor, int pageSize, CancellationToken cancellationToken) => Inner.ListNonTerminalAsync(cursor, pageSize, cancellationToken);
    public ValueTask<DerivationCancelRequestResult> RequestCancellationAsync(OperationId operationId, EventId eventId, DateTimeOffset requestedUtc, CancellationToken cancellationToken) => Inner.RequestCancellationAsync(operationId, eventId, requestedUtc, cancellationToken);
    public virtual ValueTask<bool> CompareExchangeWithOutboxAsync(OperationId operationId, long expectedVersion, DerivationOperationSnapshot replacement, OutboxEvent outboxEvent, OwnerFence? ownerFence, CancellationToken cancellationToken) => Inner.CompareExchangeWithOutboxAsync(operationId, expectedVersion, replacement, outboxEvent, ownerFence, cancellationToken);
    public ValueTask<OwnerLeaseObservation?> GetOwnerAsync(OperationId operationId, CancellationToken cancellationToken) => Inner.GetOwnerAsync(operationId, cancellationToken);
    public ValueTask<OwnerLease?> TryAcquireOwnerAsync(OperationId operationId, string ownerIdentity, CancellationToken cancellationToken) => Inner.TryAcquireOwnerAsync(operationId, ownerIdentity, cancellationToken);
    public ValueTask<OwnerLease?> TryTakeoverExpiredOwnerAsync(OperationId operationId, long expectedOwnerEpoch, string newOwnerIdentity, RecoveryAttestation attestation, CancellationToken cancellationToken) => Inner.TryTakeoverExpiredOwnerAsync(operationId, expectedOwnerEpoch, newOwnerIdentity, attestation, cancellationToken);
    public ValueTask<OwnerLeaseChangeResult> RenewOwnerAsync(OperationId operationId, OwnerFence ownerFence, CancellationToken cancellationToken) => Inner.RenewOwnerAsync(operationId, ownerFence, cancellationToken);
    public ValueTask<OwnerLeaseChangeResult> ReleaseOwnerAsync(OperationId operationId, OwnerFence ownerFence, CancellationToken cancellationToken) => Inner.ReleaseOwnerAsync(operationId, ownerFence, cancellationToken);
    public ValueTask<IReadOnlyList<OutboxEvent>> ReadPendingOutboxAsync(OperationId operationId, CancellationToken cancellationToken) => Inner.ReadPendingOutboxAsync(operationId, cancellationToken);
    public ValueTask<bool> AcknowledgeOutboxAsync(OperationId operationId, EventId eventId, CancellationToken cancellationToken) => Inner.AcknowledgeOutboxAsync(operationId, eventId, cancellationToken);
}

file sealed class FailFirstListOperationStore(IOperationStore inner) : DelegatingOperationStore(inner)
{
    private int _fail = 1;

    public override ValueTask<Page<Versioned<DerivationOperationSnapshot>>> ListNonTerminalAsync(
        string? cursor,
        int pageSize,
        CancellationToken cancellationToken) =>
        Interlocked.Exchange(ref _fail, 0) == 1
            ? ValueTask.FromException<Page<Versioned<DerivationOperationSnapshot>>>(
                new IOException("Injected startup recovery scan failure."))
            : base.ListNonTerminalAsync(cursor, pageSize, cancellationToken);
}

file sealed class FinalizeCommitGateOperationStore(IOperationStore inner) : DelegatingOperationStore(inner)
{
    public TaskCompletionSource FinalizeAttempted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource AllowFinalize { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override async ValueTask<bool> CompareExchangeWithOutboxAsync(OperationId operationId, long expectedVersion, DerivationOperationSnapshot replacement, OutboxEvent outboxEvent, OwnerFence? ownerFence, CancellationToken cancellationToken)
    {
        if (replacement.State == DerivationState.Running && replacement.Stage == DerivationStage.FinalizeRecord)
        {
            FinalizeAttempted.TrySetResult();
            await AllowFinalize.Task.WaitAsync(cancellationToken);
        }
        return await base.CompareExchangeWithOutboxAsync(operationId, expectedVersion, replacement, outboxEvent, ownerFence, cancellationToken);
    }
}

file sealed class CrashOnTerminalOperationStore(IOperationStore inner, DerivationState terminal, CancellationTokenSource crash) : DelegatingOperationStore(inner)
{
    private int _armed = 1;
    public override ValueTask<bool> CompareExchangeWithOutboxAsync(OperationId operationId, long expectedVersion, DerivationOperationSnapshot replacement, OutboxEvent outboxEvent, OwnerFence? ownerFence, CancellationToken cancellationToken)
    {
        if (replacement.State == terminal && Interlocked.Exchange(ref _armed, 0) == 1)
        {
            crash.Cancel();
            throw new OperationCanceledException(crash.Token);
        }
        return base.CompareExchangeWithOutboxAsync(operationId, expectedVersion, replacement, outboxEvent, ownerFence, cancellationToken);
    }
}

file sealed class CrashBeforeSucceededRecordStore(IRecordStore inner, CancellationTokenSource crash) : IRecordStore
{
    private int _armed = 1;
    public void DisableCrash() => Interlocked.Exchange(ref _armed, 0);
    public ValueTask<bool> CreateDraftIfAbsentAsync(BuildRecordId recordId, OperationId operationId, string requestDigest, CancellationToken cancellationToken) => inner.CreateDraftIfAbsentAsync(recordId, operationId, requestDigest, cancellationToken);
    public ValueTask<bool> AppendFactOnceAsync(BuildRecordId recordId, string factId, string factJson, CancellationToken cancellationToken) => inner.AppendFactOnceAsync(recordId, factId, factJson, cancellationToken);
    public ValueTask<bool> FinalizeOnceAsync(BuildRecordId recordId, string outcome, string finalRecordJson, CancellationToken cancellationToken)
    {
        if (outcome == "succeeded" && Interlocked.Exchange(ref _armed, 0) == 1)
        {
            crash.Cancel();
            throw new OperationCanceledException(crash.Token);
        }
        return inner.FinalizeOnceAsync(recordId, outcome, finalRecordJson, cancellationToken);
    }
    public ValueTask<string?> GetAsync(BuildRecordId recordId, CancellationToken cancellationToken) => inner.GetAsync(recordId, cancellationToken);
}

file sealed class SuccessFinalizeGateRecordStore(IRecordStore inner) : IRecordStore
{
    public TaskCompletionSource FinalizeAttempted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource AllowFinalize { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ValueTask<bool> CreateDraftIfAbsentAsync(BuildRecordId recordId, OperationId operationId, string requestDigest, CancellationToken cancellationToken) =>
        inner.CreateDraftIfAbsentAsync(recordId, operationId, requestDigest, cancellationToken);

    public ValueTask<bool> AppendFactOnceAsync(BuildRecordId recordId, string factId, string factJson, CancellationToken cancellationToken) =>
        inner.AppendFactOnceAsync(recordId, factId, factJson, cancellationToken);

    public async ValueTask<bool> FinalizeOnceAsync(
        BuildRecordId recordId,
        string outcome,
        string finalRecordJson,
        CancellationToken cancellationToken)
    {
        if (outcome == "succeeded")
        {
            FinalizeAttempted.TrySetResult();
            await AllowFinalize.Task.WaitAsync(cancellationToken);
        }
        return await inner.FinalizeOnceAsync(recordId, outcome, finalRecordJson, cancellationToken);
    }

    public ValueTask<string?> GetAsync(BuildRecordId recordId, CancellationToken cancellationToken) =>
        inner.GetAsync(recordId, cancellationToken);
}
