using System.Text.Json;
using QiVision.Pep.Application;
using QiVision.Pep.Catalog;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Contracts.Serialization;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Materializer;
using QiVision.Pep.Resolver;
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
    Assert(resolved.Value!.InputSemanticDigest == opened.Summary.SemanticDigest,
        "ResolutionResult did not carry the analyzed Definition's semantic digest.");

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
            $"Background F-PIPELINE ended as {operation.State}; failures: {string.Join(" | ", harness.BackgroundFailures)}; " +
            $"record failure: {failedRecord.Value?.Failure?.Code} {failedRecord.Value?.Failure?.Message}");
    }

    var record = RequireCompleted(await application.GetBuildRecordAsync(new(accepted.BuildRecordId), default));
    Assert(record.State == BuildRecordViewState.Finalized && record.Outcome == "succeeded" &&
           record.RecordHash is not null && record.Derivation is not null && record.Plan is not null &&
           record.Execution is not null && record.Stages.Count > 0 && record.Outputs.Count > 0,
        "Typed Build Record view did not project the finalized succeeded Record.");
    var candidateId = RequireRecordCandidate(record).CandidateId;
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
    var publicArtifactBytes = JsonSerializer.SerializeToUtf8Bytes(materializeArtifacts, PepContractJson.Options);
    var publicArtifactRoundTrip = JsonSerializer.Deserialize<Page<ArtifactRef>>(
        publicArtifactBytes,
        PepContractJson.Options);
    Assert(publicArtifactRoundTrip is not null &&
           publicArtifactRoundTrip.Items.Count == materializeArtifacts.Items.Count &&
           publicArtifactRoundTrip.Items.All(artifact => artifact.Digest.Hex.Length == 64),
        "Persisted public Artifact refs do not round-trip with valid machine digests.");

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

    var binding = publishOperation.CommittedBinding!;
    foreach (var locator in new[]
             {
                 accepted.BuildRecordId.Value,
                 "pep://build-records/" + accepted.BuildRecordId.Value,
                 candidateId.Value,
                 binding.DistributionId.Value,
                 binding.PublicationId.Value
             })
    {
        var lookup = RequireCompleted(await application.LookupProvenanceAsync(new(locator), default));
        Assert(lookup.BuildRecordId == accepted.BuildRecordId && lookup.Record.Outcome == "succeeded",
            $"Locator '{locator}' did not resolve to the authoritative Build Record.");
    }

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
    var record = RequireCompleted(await harness.Application.GetBuildRecordAsync(new(accepted.BuildRecordId), default));
    var candidateId = RequireRecordCandidate(record).CandidateId;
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
    var replayRecord = RequireCompleted(await application.GetBuildRecordAsync(new(accepted.BuildRecordId), default));
    Assert(replayRecord.RecordHash == record.RecordHash && replayRecord.Outcome == record.Outcome,
        "Restart changed the typed Build Record identity.");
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

static BuildRecordCandidateView RequireRecordCandidate(BuildRecordView record) =>
    record.Candidate ?? throw new InvalidOperationException("Succeeded Build Record view has no Candidate identity.");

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

// The PEP-3 integration harness composes NOTHING by hand any more: it owns a temp root plus test
// seed data, and every module is assembled by the sole production ForgeHost (PEP4-A). Frontends
// and tests share exactly this composition path.
file sealed class Pep3Harness : IAsyncDisposable
{
    private readonly string _root;
    private readonly FixedClock _clock;
    private readonly ForgeHost _host;
    private readonly bool _ownsRoot;
    private bool _started;

    private Pep3Harness(string root, FixedClock clock, ForgeHost host, FileAssetRepository assets, List<string> backgroundFailures, bool ownsRoot)
    {
        _root = root;
        _clock = clock;
        _host = host;
        Assets = assets;
        BackgroundFailures = backgroundFailures;
        _ownsRoot = ownsRoot;
    }

    public IForgeApplication Application => _host.Application;
    public FileAssetRepository Assets { get; }
    public List<string> BackgroundFailures { get; }

    public static async Task<Pep3Harness> CreateAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "qivision-pep3-app", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var clock = new FixedClock(new DateTimeOffset(2026, 8, 17, 5, 0, 0, TimeSpan.Zero));
        var assets = new FileAssetRepository(Path.Combine(root, "assets"));
        await SeedAssetsAsync(assets);
        var harness = CreateFromExisting(root, clock, assets, ownsRoot: true);

        var sourceBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "product-definition.json"));
        var created = await harness.Application.CreateDefinitionAsync(new CommandEnvelope<CreateDefinitionCommand>(
            "request-seed-definition",
            "pep3-e-test",
            DateTimeOffset.UtcNow,
            new CreateDefinitionCommand(sourceBytes),
            IdempotencyKey: "seed-definition"), default);
        TestAssert.That(created.Disposition == ResponseDisposition.Completed, "Definition seed via the public API failed.");
        return harness;
    }

    public Task<Pep3Harness> ReopenAsync() => Task.FromResult(CreateFromExisting(
        _root,
        _clock,
        new FileAssetRepository(Path.Combine(_root, "assets")),
        ownsRoot: false));

    public async Task AddFeatureAsync(string id)
    {
        var bytes = CanonicalJson.Serialize(new { feature_id = id });
        var identity = new AssetIdentity(ValidatorAssetKinds.Feature, id, "1.0.0", Sha256Digest.Compute(bytes));
        TestAssert.That(await Assets.PutImmutableAsync(new AssetSnapshot(identity, bytes), default), "Feature seed did not change the Catalog.");
    }

    public async Task StartProcessorAsync()
    {
        if (_started) return;
        await _host.StartAsync();
        _started = true;
    }

    public async Task StopProcessorAsync()
    {
        if (!_started) return;
        await _host.StopAsync();
        _started = false;
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        if (_ownsRoot && Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static Pep3Harness CreateFromExisting(string root, FixedClock clock, FileAssetRepository assets, bool ownsRoot)
    {
        var backgroundFailures = new List<string>();
        var host = new ForgeHost(new ForgeHostOptions(
            rootPath: root,
            ownerIdentity: "pep3-e-host",
            maxConcurrency: 2,
            signalQueueCapacity: 16,
            executionPollInterval: TimeSpan.FromMilliseconds(10),
            recoveryPageSize: 32,
            ownerLeaseDuration: TimeSpan.FromSeconds(10),
            releaseWriterLeaseDuration: TimeSpan.FromSeconds(10),
            cooperativeCancelWindow: TimeSpan.FromSeconds(2),
            shutdownGracePeriod: TimeSpan.FromSeconds(5))
        {
            Clock = clock,
            DerivationFailureObserver = (operationId, exception) => backgroundFailures.Add(operationId + ":" + exception.Message),
            RecoveryFailureObserver = exception => backgroundFailures.Add("recovery-scan:" + exception.Message)
        });
        return new Pep3Harness(root, clock, host, assets, backgroundFailures, ownsRoot);
    }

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
        await Put(repository, ValidatorAssetKinds.Template, "tpl.mock.viewer-workspace", "1.0.0", new
        {
            template_id = "tpl.mock.viewer-workspace",
            template_kind = "workspace",
            version = "1.0.0",
            hash = "mock-sha256-tpl-viewerws-1000",
            content = new
            {
                schema = "pep.materializer-template/v1",
                template_id = "tpl.mock.viewer-workspace",
                version = "1.0.0",
                template_kind = "workspace",
                artifact_type = MaterializedArtifactTypes.DefaultWorkspace,
                workspace = new { layout_id = "workspace.mock.default", panels = Array.Empty<object>() },
                brand = (object?)null
            }
        });
        await Put(repository, ValidatorAssetKinds.Template, "brand.mock.default", "1.0.0", new
        {
            template_id = "brand.mock.default",
            template_kind = "brand",
            version = "1.0.0",
            hash = "mock-sha256-brand-default-0001",
            content = new
            {
                schema = "pep.materializer-template/v1",
                template_id = "brand.mock.default",
                version = "1.0.0",
                template_kind = "brand",
                artifact_type = MaterializedArtifactTypes.BrandIndex,
                workspace = (object?)null,
                brand = new { display_name = "Mock Camera Viewer", resources = Array.Empty<object>() }
            }
        });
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

file sealed class FixedClock(DateTimeOffset now) : IUtcClock
{
    public DateTimeOffset UtcNow { get; } = now;
    public long MonotonicTimestamp => 0;
}

file static class TestAssert
{
    public static void That(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
