using System.Text;
using System.Text.Json;
using QiVision.Pep.Application;
using QiVision.Pep.Catalog;
using QiVision.Pep.Conformance;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Materializer;
using QiVision.Pep.MockBuildExecutor;
using QiVision.Pep.Package;
using QiVision.Pep.Pipeline;
using QiVision.Pep.Provenance;
using QiVision.Pep.Publish;
using QiVision.Pep.Resolver;
using QiVision.Pep.Storage;
using QiVision.Pep.Validator;

var tests = new (string Name, Func<Task> Run)[]
{
    ("catalog_snapshot_is_public_deterministic_and_stale_safe", CatalogSnapshotIsPublicDeterministicAndStaleSafe),
    ("public_errors_use_registered_stable_metadata", PublicErrorsUseRegisteredStableMetadata),
    ("single_application_completes_derivation_and_explicit_publish", SingleApplicationCompletesDerivationAndExplicitPublish),
    ("restart_replays_the_same_public_identities_and_receipt", RestartReplaysTheSamePublicIdentitiesAndReceipt)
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
        Console.Error.WriteLine(exception);
    }
}

Console.WriteLine($"RESULT {tests.Length - failures.Count}/{tests.Length} PASS");
return failures.Count == 0 ? 0 : 1;

static async Task CatalogSnapshotIsPublicDeterministicAndStaleSafe()
{
    await using var harness = await Pep3Harness.CreateAsync();
    IForgeApplication application = harness.Application;
    var first = RequireCompleted(await application.GetCatalogSnapshotAsync(new(), default));
    var second = RequireCompleted(await application.GetCatalogSnapshotAsync(new(), default));
    Assert(first.SnapshotId == second.SnapshotId &&
           first.Projection.Digest == second.Projection.Digest &&
           first.Projection.CanonicalBytes.Span.SequenceEqual(second.Projection.CanonicalBytes.Span),
        "Public Catalog Snapshot is not deterministic.");
    Assert(first.SnapshotId == "catalog-sha256-" + first.Projection.Digest.Hex &&
           first.Projection.Projection == ProjectionVersions.CatalogSnapshot,
        "Catalog Snapshot identity is not a reproducible projection digest.");

    var opened = RequireCompleted(await application.OpenDefinitionAsync(
        new(new DefinitionIdentity("mock.camera-viewer", "0.1.0")), default));
    var resolved = await application.ResolveDefinitionAsync(new(opened, first.SnapshotId), default);
    Assert(resolved.Disposition == ResponseDisposition.Completed && resolved.Value?.Plan is not null,
        "Snapshot-bound Resolve did not succeed through IForgeApplication.");

    await harness.AddFeatureAsync("feature.mock.snapshot-change");
    var stale = await application.ResolveDefinitionAsync(new(opened, first.SnapshotId), default);
    Assert(stale.Disposition == ResponseDisposition.Rejected &&
           stale.Error?.Code == "PEP.RESOLVER.INPUT_INTEGRITY" &&
           stale.Error.RuleId == "catalog_snapshot_mismatch" &&
           stale.Value is null,
        "Stale Catalog Snapshot did not fail closed with the approved error/rule pair.");
    var changed = RequireCompleted(await application.GetCatalogSnapshotAsync(new(), default));
    Assert(changed.SnapshotId != first.SnapshotId,
        "Adding an asset did not change the Catalog Snapshot identity.");

    await using var reopened = await harness.ReopenAsync();
    var afterRestart = RequireCompleted(await reopened.Application.GetCatalogSnapshotAsync(new(), default));
    Assert(afterRestart.SnapshotId == changed.SnapshotId &&
           afterRestart.Projection.CanonicalBytes.Span.SequenceEqual(changed.Projection.CanonicalBytes.Span),
        "Catalog Snapshot changed across Store restart without asset changes.");
}

static async Task PublicErrorsUseRegisteredStableMetadata()
{
    await using var harness = await Pep3Harness.CreateAsync();
    IForgeApplication application = harness.Application;

    var missing = await application.OpenDefinitionAsync(
        new(new DefinitionIdentity("missing.product", "1.0.0")), default);
    Assert(missing.Disposition == ResponseDisposition.Rejected &&
           missing.Error is
           {
               Code: "PEP.RESOURCE.NOT_FOUND",
               Category: PepErrorCategory.NotFound,
               OwnerModule: "PEP3-APP",
               Retryability: PepRetryability.AfterExternalChange
           },
        "Generic public not-found response did not use its registered stable metadata.");

    var invalidCatalog = await application.ListAssetsAsync(new("../invalid", null, null), default);
    Assert(invalidCatalog.Disposition == ResponseDisposition.Rejected &&
           invalidCatalog.Error is
           {
               Code: "PEP.CATALOG.INVALID_PATH",
               Category: PepErrorCategory.Validation,
               OwnerModule: "F-CATALOG",
               Retryability: PepRetryability.Never
           },
        "F-CATALOG validation error was remapped to inconsistent public metadata.");
}

static async Task SingleApplicationCompletesDerivationAndExplicitPublish()
{
    await using var harness = await Pep3Harness.CreateAsync();
    await harness.StartProcessorAsync();
    IForgeApplication application = harness.Application;
    var start = StartCommand("pep3-e-start");
    var acceptedResponse = await application.StartDerivationAsync(start, default);
    Assert(acceptedResponse.Disposition == ResponseDisposition.Accepted && acceptedResponse.Value is not null,
        "StartDerivation did not return accepted through IForgeApplication.");
    var accepted = acceptedResponse.Value!;
    var operation = await WaitForTerminalAsync(application, accepted.OperationId, harness.BackgroundFailures);
    if (operation.State != DerivationState.Succeeded)
    {
        var failedRecord = await application.GetBuildRecordAsync(new(accepted.BuildRecordId), default);
        throw new InvalidOperationException(
            $"Background F-PIPELINE ended as {operation.State}; failures: {string.Join(" | ", harness.BackgroundFailures)}; record: {failedRecord.Value}");
    }

    var recordJson = RequireCompleted(await application.GetBuildRecordAsync(new(accepted.BuildRecordId), default));
    var candidateId = ReadCandidateId(recordJson);
    var candidate = RequireCompleted(await application.GetCandidateAsync(new(candidateId), default));
    Assert(candidate.StorageState == CandidateStorageState.Sealed,
        "Successful derivation did not expose a sealed Candidate.");
    var manifest = RequireCompleted(await application.PreviewManifestAsync(new(candidateId), default));
    using (var manifestDocument = JsonDocument.Parse(manifest))
    {
        Assert(!manifestDocument.RootElement.TryGetProperty("candidate_id", out _),
            "Distribution Manifest unexpectedly duplicated Candidate identity.");
        Assert(manifestDocument.RootElement.GetProperty("signature").GetString()!.StartsWith("mock-sha256-", StringComparison.Ordinal),
            "PreviewManifest did not expose the approved Mock signature status.");
    }

    var materializeArtifacts = RequireCompleted(await application.ListOperationArtifactsAsync(
        new(accepted.OperationId, DerivationStage.Materialize, null), default));
    var packageArtifacts = RequireCompleted(await application.ListOperationArtifactsAsync(
        new(accepted.OperationId, DerivationStage.Package, null), default));
    Assert(materializeArtifacts.Items.Count == 5 && packageArtifacts.Items.Count == 2,
        "Stage-filtered managed Artifact refs were not projected through IForgeApplication.");

    var publishCommand = PublishCommand(candidateId, "pep3-e-release", "pep3-e-publish");
    var published = await application.PublishCandidateAsync(publishCommand, default);
    Assert(published.Disposition == ResponseDisposition.Completed && published.Value is not null,
        "Explicit Publish did not complete after a successful derivation.");
    var publishOperation = RequireCompleted(await application.GetPublishOperationAsync(
        new(published.Value!.OperationId), default));
    Assert(publishOperation.State == PublishState.Succeeded && publishOperation.CommittedBinding is not null,
        "Publish Operation has no immutable committed binding.");
    var distributions = RequireCompleted(await application.ListDistributionsAsync(new(null, null), default));
    Assert(distributions.Items.Count == 1 && distributions.Items[0] == publishOperation.CommittedBinding,
        "Published binding is not visible from the sole application API.");
    Assert(harness.BackgroundFailures.Count == 0,
        "Background processor observed an unhandled per-operation failure: " + string.Join(" | ", harness.BackgroundFailures));
}

static async Task RestartReplaysTheSamePublicIdentitiesAndReceipt()
{
    await using var harness = await Pep3Harness.CreateAsync();
    await harness.StartProcessorAsync();
    var firstStart = await harness.Application.StartDerivationAsync(StartCommand("pep3-e-replay-start"), default);
    var accepted = firstStart.Value ?? throw new InvalidOperationException("Derivation was not accepted.");
    _ = await WaitForTerminalAsync(harness.Application, accepted.OperationId, harness.BackgroundFailures);
    var recordJson = RequireCompleted(await harness.Application.GetBuildRecordAsync(new(accepted.BuildRecordId), default));
    var candidateId = ReadCandidateId(recordJson);
    var command = PublishCommand(candidateId, "pep3-e-replay-release", "pep3-e-replay-publish");
    var firstPublish = RequireCompleted(await harness.Application.PublishCandidateAsync(command, default));
    var firstOperation = RequireCompleted(await harness.Application.GetPublishOperationAsync(new(firstPublish.OperationId), default));
    var firstBinding = firstOperation.CommittedBinding ?? throw new InvalidOperationException("First Publish has no binding.");
    var firstManifest = RequireCompleted(await harness.Application.PreviewManifestAsync(new(candidateId), default));

    await harness.StopProcessorAsync();
    await using var reopened = await harness.ReopenAsync();
    IForgeApplication application = reopened.Application;
    var startReplay = await application.StartDerivationAsync(StartCommand("pep3-e-replay-start"), default);
    Assert(startReplay.Value == accepted,
        "Restart did not replay the original Derivation identities.");
    var publishReplay = await application.PublishCandidateAsync(command, default);
    Assert(publishReplay.Disposition == ResponseDisposition.Completed && publishReplay.Value == firstPublish,
        "Restart did not replay the original Publish identities.");
    var replayOperation = RequireCompleted(await application.GetPublishOperationAsync(new(firstPublish.OperationId), default));
    Assert(replayOperation.CommittedBinding == firstBinding,
        "Restart rebuilt a different Publication binding/receipt.");
    var replayManifest = RequireCompleted(await application.PreviewManifestAsync(new(candidateId), default));
    Assert(string.Equals(replayManifest, firstManifest, StringComparison.Ordinal),
        "Restart changed the sealed Distribution Manifest bytes.");
    var events = RequireCompleted(await application.GetOperationEventsAsync(
        new(OperationKind.Derivation, accepted.OperationId.ToString(), 0, 256), default));
    Assert(events.Items.Count > 0 && events.Items[^1].State == "succeeded" &&
           events.Items.Select(item => item.EventId).Distinct().Count() == events.Items.Count,
        "Restart did not preserve a unique terminal Derivation event stream.");
}

static CommandEnvelope<StartDerivationCommand> StartCommand(string key) => new(
    "request-" + key,
    "pep3-e-test",
    DateTimeOffset.UtcNow,
    new StartDerivationCommand(
        new DefinitionIdentity("mock.camera-viewer", "0.1.0"),
        DefinitionCatalog.CreateSnapshot(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "product-definition.json"))).Summary.SourceRevision,
        "windows-x64"),
    IdempotencyKey: key);

static CommandEnvelope<PublishCandidateCommand> PublishCommand(CandidateId candidateId, string releaseKey, string key) => new(
    "request-" + key,
    "pep3-e-test",
    DateTimeOffset.UtcNow,
    new PublishCandidateCommand(candidateId, releaseKey),
    IdempotencyKey: key);

static async Task<DerivationOperationSnapshot> WaitForTerminalAsync(
    IForgeApplication application,
    OperationId operationId,
    IReadOnlyList<string> backgroundFailures)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    try
    {
        while (true)
        {
            var response = await application.GetOperationAsync(new(operationId), timeout.Token);
            var operation = RequireCompleted(response);
            if (operation.State.IsTerminal()) return operation;
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }
    catch (OperationCanceledException) when (timeout.IsCancellationRequested)
    {
        var last = await application.GetOperationAsync(new(operationId), CancellationToken.None);
        throw new InvalidOperationException(
            $"Derivation timed out in {last.Value?.State}/{last.Value?.Stage}; background failures: {string.Join(" | ", backgroundFailures)}");
    }
}

static CandidateId ReadCandidateId(string recordJson)
{
    using var document = JsonDocument.Parse(recordJson);
    return new CandidateId(document.RootElement.GetProperty("candidate_distribution").GetProperty("candidate_id").GetString()!);
}

static T RequireCompleted<T>(ResponseEnvelope<T> response)
{
    if (response.Disposition != ResponseDisposition.Completed || response.Value is null)
    {
        throw new InvalidOperationException($"Expected completed response, got {response.Disposition}: {response.Error?.Code} {response.Error?.Message}");
    }
    return response.Value;
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

file sealed class Pep3Harness : IAsyncDisposable
{
    private readonly string _root;
    private readonly FixedClock _clock;
    private readonly FixedFixtureBuildExecutor _executor;
    private readonly DerivationBackgroundProcessor _processor;
    private readonly bool _ownsRoot;
    private CancellationTokenSource? _processorStop;
    private Task? _processorTask;

    private Pep3Harness(
        string root,
        FixedClock clock,
        FileAssetRepository assets,
        ForgeApplication application,
        FixedFixtureBuildExecutor executor,
        DerivationBackgroundProcessor processor,
        List<string> backgroundFailures,
        bool ownsRoot)
    {
        _root = root;
        _clock = clock;
        Assets = assets;
        Application = application;
        _executor = executor;
        _processor = processor;
        _ownsRoot = ownsRoot;
        BackgroundFailures = backgroundFailures;
    }

    public ForgeApplication Application { get; }
    public FileAssetRepository Assets { get; }
    public List<string> BackgroundFailures { get; }

    public static async Task<Pep3Harness> CreateAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "qivision-pep3-app", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var clock = new FixedClock(new DateTimeOffset(2026, 8, 17, 5, 0, 0, TimeSpan.Zero));
        var assets = new FileAssetRepository(Path.Combine(root, "assets"));
        await SeedAssetsAsync(assets);
        var definitions = new FileDefinitionRepository(Path.Combine(root, "definitions"));
        var opened = DefinitionCatalog.CreateSnapshot(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "product-definition.json")));
        TestAssert.That(await definitions.CreateIfAbsentAsync(opened, default), "Definition seed failed.");
        return CreateFromExisting(root, clock, assets, definitions, ownsRoot: true);
    }

    public Task<Pep3Harness> ReopenAsync() => Task.FromResult(CreateFromExisting(
        _root,
        _clock,
        new FileAssetRepository(Path.Combine(_root, "assets")),
        new FileDefinitionRepository(Path.Combine(_root, "definitions")),
        ownsRoot: false));

    public async Task AddFeatureAsync(string id)
    {
        var bytes = CanonicalJson.Serialize(new { feature_id = id });
        var identity = new AssetIdentity(ValidatorAssetKinds.Feature, id, "1.0.0", Sha256Digest.Compute(bytes));
        TestAssert.That(await Assets.PutImmutableAsync(new AssetSnapshot(identity, bytes), default), "Feature seed did not change the Catalog.");
    }

    public Task StartProcessorAsync()
    {
        if (_processorTask is not null) return Task.CompletedTask;
        _processorStop = new CancellationTokenSource();
        _processorTask = _processor.RunAsync(_processorStop.Token);
        return Task.CompletedTask;
    }

    public async Task StopProcessorAsync()
    {
        if (_processorTask is null) return;
        _processorStop!.Cancel();
        await _processorTask.WaitAsync(TimeSpan.FromSeconds(10));
        _processorStop.Dispose();
        _processorStop = null;
        _processorTask = null;
    }

    public async ValueTask DisposeAsync()
    {
        await StopProcessorAsync();
        await _executor.DisposeAsync();
        if (_ownsRoot && Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static Pep3Harness CreateFromExisting(
        string root,
        FixedClock clock,
        FileAssetRepository assets,
        FileDefinitionRepository definitions,
        bool ownsRoot)
    {
        var operations = new FileOperationStore(Path.Combine(root, "operations"), () => clock.UtcNow);
        var plans = new FilePlanBlobStore(Path.Combine(root, "plans"));
        var staging = new FileStagingArtifactStore(Path.Combine(root, "staging"));
        var records = new FileRecordStore(Path.Combine(root, "records"));
        var candidates = new FileCandidateStore(Path.Combine(root, "candidates"));
        var idempotency = new FileIdempotencyStore(Path.Combine(root, "idempotency"));
        var events = new FileEventStore(Path.Combine(root, "events"));
        var publishOperations = new FilePublishOperationStore(Path.Combine(root, "publish-operations"));
        var releases = new FileReleaseRepository(Path.Combine(root, "releases"), () => clock.UtcNow);
        var executor = new FixedFixtureBuildExecutor(staging, new MockBuildExecutorOptions(TimeSpan.FromSeconds(2)));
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
            plans,
            staging,
            candidates,
            idempotency,
            events,
            clock,
            new DerivationPipelineOptions(TimeSpan.FromMilliseconds(10), 32));
        var failures = new List<string>();
        var processor = new DerivationBackgroundProcessor(
            coordinator,
            "pep3-e-host",
            new DerivationBackgroundOptions(16, 2, TimeSpan.FromSeconds(5)),
            (operationId, exception) => failures.Add(operationId + ":" + exception.Message),
            exception => failures.Add("recovery-scan:" + exception.Message));
        var publisher = new CandidatePublisher(
            candidates,
            records,
            releases,
            publishOperations,
            idempotency,
            events,
            clock);
        var application = new ForgeApplication(
            definitions,
            assets,
            new ProductDefinitionValidator(assets),
            new ProductResolver(assets, new FixedTimeProvider(clock.UtcNow)),
            coordinator,
            processor.TrySignal,
            operations,
            events,
            records,
            candidates,
            publisher,
            publishOperations,
            releases);
        return new Pep3Harness(root, clock, assets, application, executor, processor, failures, ownsRoot);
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
        TestAssert.That(await repository.PutImmutableAsync(new AssetSnapshot(identity, bytes), default), $"Asset seed failed for {kind}:{id}.");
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

file sealed class FixedClock(DateTimeOffset now) : IUtcClock
{
    public DateTimeOffset UtcNow { get; } = now;
    public long MonotonicTimestamp => 0;
}

file sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => value;
}

file static class TestAssert
{
    public static void That(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
