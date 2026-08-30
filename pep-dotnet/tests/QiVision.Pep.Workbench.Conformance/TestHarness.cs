using System.IO;
using QiVision.Pep.Catalog;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Domain.ProductComposition;
using QiVision.Pep.Materializer;
using QiVision.Pep.Resolver;
using QiVision.Pep.Storage;
using QiVision.Pep.Validator;
using QiVision.Pep.Workbench.Composition;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;
using QiVision.Pep.Workbench.ViewModels;
using ForgeHostOptions = QiVision.Pep.Application.ForgeHostOptions;

namespace QiVision.Pep.Workbench.Conformance;

/// <summary>
/// One Workbench under test: a real Forge Host over a seeded file-backed root, the real
/// <see cref="WorkbenchForgeGateway"/>, and nothing mocked in between.
///
/// The harness seeds assets through the file repository directly (a test-fixture concern, exactly
/// as the PEP4-A conformance harness does) and creates the Definition through the PUBLIC API.
/// </summary>
public sealed class WorkbenchHarness : IAsyncDisposable
{
    public const string ProductId = "mock.camera-viewer";
    public const string ProductVersion = "0.1.0";
    public const string Target = "windows-x64";

    private readonly bool _ownsRoot;

    private WorkbenchHarness(string root, WorkbenchHostController controller, IWorkbenchGateway gateway, bool ownsRoot)
    {
        Root = root;
        Controller = controller;
        Gateway = gateway;
        _ownsRoot = ownsRoot;
    }

    public string Root { get; }

    public WorkbenchHostController Controller { get; }

    public IWorkbenchGateway Gateway { get; }

    public static string DefinitionFixturePath =>
        Path.Combine(AppContext.BaseDirectory, "fixtures", "product-definition.json");

    public static string RepositoryRoot { get; } = LocateRepositoryRoot();

    /// <summary>
    /// Creates a fresh root, seeds the Catalog and creates the Definition through the public API.
    /// <paramref name="syntheticCapabilities"/> pads the capability catalog so the virtualization
    /// gate has a genuinely large list to measure.
    /// </summary>
    public static async Task<WorkbenchHarness> CreateAsync(int syntheticCapabilities = 0)
    {
        var root = Path.Combine(Path.GetTempPath(), "qivision-pep4-workbench", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        await SeedAssetsAsync(new FileAssetRepository(Path.Combine(root, "assets")), syntheticCapabilities);

        var harness = Open(root, "pep4-workbench-conformance", ownsRoot: true);
        var created = await harness.Gateway.CreateDefinitionAsync(
            File.ReadAllBytes(DefinitionFixturePath),
            idempotencyKey: "seed-definition",
            CancellationToken.None);
        if (!created.IsCompleted)
        {
            throw new InvalidOperationException("Definition seed via the public API failed: " + created.Error?.Message);
        }

        if (syntheticCapabilities >= 1000)
        {
            var fixture = await Fixture.CreateAsync(new FileAssetRepository(Path.Combine(root, "assets")));
            var sourceDefinition = await harness.OpenDefinitionAsync();
            var migration = ProductDefinitionV02Migration.Migrate(
                ProductDefinitionParser.Parse(sourceDefinition.SourceBytes.Span),
                new ExactAssetReference
                {
                    AssetId = fixture.Bundle.Composition.Identity.Id,
                    Version = fixture.Bundle.Composition.Identity.Version,
                    ContentDigest = fixture.Bundle.Composition.Identity.Digest.Tagged
                },
                new ExactAssetReference
                {
                    AssetId = fixture.Bundle.UiComposition.Identity.Id,
                    Version = fixture.Bundle.UiComposition.Identity.Version,
                    ContentDigest = fixture.Bundle.UiComposition.Identity.Digest.Tagged
                });
            var migratedDefinition = new OpenedDefinition(
                new DefinitionSummary(
                    migration.Definition.Identity.ProductId,
                    migration.Definition.Identity.ProductVersion,
                    migration.Definition.Identity.DisplayName,
                    migration.SemanticDigest,
                    migration.SourceRevision),
                migration.CanonicalSourceBytes,
                new CanonicalDocument(
                    ProjectionVersions.DefinitionSemanticV2,
                    migration.SemanticDigest,
                    migration.CanonicalSourceBytes));
            var migratedBundle = new ProductAssemblyRevisionBundle(
                migratedDefinition,
                fixture.Bundle.Composition,
                fixture.Bundle.UiComposition,
                fixture.Bundle.EditorHints,
                "pep4-workbench-conformance",
                fixture.Bundle.SavedUtc);
            var assembly = await harness.Gateway.SaveProductAssemblyAsync(
                new ProductAssemblyIdentity(ProductId, ProductVersion),
                migratedBundle,
                new Sha256Digest(new string('0', 64)),
                idempotencyKey: "seed-composer-assembly",
                CancellationToken.None);
            if (!assembly.IsCompleted)
            {
                throw new InvalidOperationException("Composer Assembly seed via the public API failed: " + assembly.Error?.Message);
            }
        }

        return harness;
    }

    /// <summary>
    /// Creates the same real file-backed Host without seeding Catalog assets or a Definition. Used
    /// to prove the formal Workbench can leave its genuine first-run Empty state.
    /// </summary>
    public static WorkbenchHarness CreateEmpty()
    {
        var root = Path.Combine(Path.GetTempPath(), "qivision-pep-alpha-first-run", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return Open(root, "pep-alpha-first-run", ownsRoot: true);
    }

    /// <summary>Opens a SECOND Workbench over the same root — the "host restart" scenario.</summary>
    public WorkbenchHarness Reopen(string ownerIdentity = "pep4-workbench-conformance") =>
        Open(Root, ownerIdentity, ownsRoot: false);

    private static WorkbenchHarness Open(string root, string ownerIdentity, bool ownsRoot)
    {
        var controller = new WorkbenchHostController(new ForgeHostOptions(
            rootPath: root,
            ownerIdentity: ownerIdentity,
            maxConcurrency: 2,
            signalQueueCapacity: 16,
            executionPollInterval: TimeSpan.FromMilliseconds(10),
            recoveryPageSize: 32,
            ownerLeaseDuration: TimeSpan.FromSeconds(10),
            releaseWriterLeaseDuration: TimeSpan.FromSeconds(10),
            cooperativeCancelWindow: TimeSpan.FromSeconds(2),
            shutdownGracePeriod: TimeSpan.FromSeconds(5)));

        var gateway = new WorkbenchForgeGateway(controller.Application, controller, actor: "pep4-workbench-conformance");
        return new WorkbenchHarness(root, controller, gateway, ownsRoot);
    }

    public async Task<OpenedDefinition> OpenDefinitionAsync()
    {
        var opened = await Gateway.OpenDefinitionAsync(ProductId, ProductVersion, CancellationToken.None);
        return opened.Value ?? throw new InvalidOperationException("Definition open failed: " + opened.Error?.Message);
    }

    /// <summary>Runs one derivation to a terminal state through the public API only.</summary>
    public async Task<DerivationOperationSnapshot> RunDerivationAsync(string idempotencyKey)
    {
        var definition = await OpenDefinitionAsync();
        var accepted = await Gateway.StartDerivationAsync(
            new DefinitionIdentity(ProductId, ProductVersion),
            definition.Summary.SourceRevision,
            Target,
            idempotencyKey,
            CancellationToken.None);
        var value = accepted.Value ?? throw new InvalidOperationException("Derivation was not accepted: " + accepted.Error?.Message);
        return await WaitForTerminalAsync(value.OperationId);
    }

    public async Task<DerivationOperationSnapshot> WaitForTerminalAsync(OperationId operationId)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (true)
        {
            var response = await Gateway.GetOperationAsync(operationId, timeout.Token);
            var operation = response.Value ?? throw new InvalidOperationException("Operation disappeared.");
            if (operation.State.IsTerminal())
            {
                return operation;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Controller.DisposeAsync();
        if (_ownsRoot && Directory.Exists(Root))
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // A temp root the OS still holds open is not a conformance failure.
            }
        }
    }

    private static string LocateRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "QiVisionPlatform.sln")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("Repository root with QiVisionPlatform.sln was not found.");
    }

    private static async Task SeedAssetsAsync(FileAssetRepository repository, int syntheticCapabilities)
    {
        var capabilities = new[]
        {
            Capability("cap.device.acquisition.core"),
            Capability("cap.studio.shell"),
            Capability("cap.viewer.2d.basic")
        };

        await Put(repository, ValidatorAssetKinds.PlatformRelease, "pep-mock-release-1.0.0+mock.1", "1.0.0+mock.1",
            new PlatformReleaseAsset
            {
                PlatformReleaseId = "pep-mock-release-1.0.0+mock.1",
                ConstraintModelVersion = 1,
                Capabilities = capabilities
            });

        foreach (var capability in capabilities)
        {
            await Put(repository, ValidatorAssetKinds.Capability, capability.CapabilityId, capability.Version, capability);
        }

        // Synthetic capability assets exist only to give the browser a large list. They are NOT in
        // the platform release, so they never change validation or resolution of the fixture.
        for (var index = 0; index < syntheticCapabilities; index++)
        {
            var id = $"cap.synthetic.sample{index:D4}";
            await Put(repository, ValidatorAssetKinds.Capability, id, "1.0.0", Capability(id));
        }

        // The same large-fixture switch also creates a REAL Product Component catalog. The
        // Workbench render gate therefore measures the Composer's own virtualized component list,
        // not a generic surrogate list or a property-only assertion.
        var syntheticComponentCount = syntheticCapabilities >= 1000
            ? syntheticCapabilities - 1 // Fixture adds the one real reference component.
            : syntheticCapabilities;
        for (var index = 0; index < syntheticComponentCount; index++)
        {
            var componentId = $"component.synthetic.sample{index:D4}";
            var schema = new ProductParameterSchema
            {
                Schema = ProductCompositionContractParser.ParameterSchema,
                SchemaId = $"schema.synthetic.sample{index:D4}",
                Version = "1.0.0",
                OwnerComponentId = componentId,
                Parameters =
                [
                    new ProductParameterDefinition
                    {
                        ParameterId = "enabled",
                        ValueType = "boolean",
                        Required = true,
                        DefaultValue = new ProductParameterValue { Kind = "boolean", BooleanValue = true },
                        Constraints = new ProductParameterConstraints(),
                        Exposure = "operator-write",
                        UpdatePolicy = "hot-reloadable"
                    }
                ]
            };
            var schemaBytes = Pep8IdentityProjection.CreateParameterSchemaProjection(schema);
            var schemaAsset = new AssetSnapshot(
                new AssetIdentity(ProductCatalogAssetKinds.ProductParameterSchema, schema.SchemaId, schema.Version, Sha256Digest.Compute(schemaBytes)),
                schemaBytes);
            await repository.PutImmutableAsync(schemaAsset, default);

            var manifest = new ProductComponentManifest
            {
                Schema = ProductCompositionContractParser.ComponentManifestSchema,
                ComponentId = componentId,
                Version = "1.0.0",
                ComponentKind = "product-extension",
                Owner = "team.synthetic",
                Targets = [Target],
                Payloads =
                [
                    new ComponentPayloadReference
                    {
                        ArtifactId = $"artifact.synthetic.sample{index:D4}",
                        Version = "1.0.0",
                        RelativePath = $"components/sample{index:D4}.dll",
                        ContentDigest = "sha256:" + new string('1', 64)
                    }
                ],
                Dependencies = [],
                Conflicts = [],
                ParameterSchema = new ExactAssetReference
                {
                    AssetId = schema.SchemaId,
                    Version = schema.Version,
                    ContentDigest = schemaAsset.Identity.Digest.Tagged
                },
                ConformanceProfiles =
                [
                    new ExactAssetReference
                    {
                        AssetId = "profile.synthetic",
                        Version = "1.0.0",
                        ContentDigest = "sha256:" + new string('2', 64)
                    }
                ],
                RequiredSignerRoles = []
            };
            var manifestBytes = Pep8IdentityProjection.CreateComponentManifestProjection(manifest);
            await repository.PutImmutableAsync(new AssetSnapshot(
                new AssetIdentity(ProductCatalogAssetKinds.ProductComponentManifest, componentId, manifest.Version, Sha256Digest.Compute(manifestBytes)),
                manifestBytes), default);
        }

        await Put(repository, ValidatorAssetKinds.Extension, "ext.mock.devices-panel", "0.1.0", new ExtensionAsset
        {
            ExtensionId = "ext.mock.devices-panel",
            Version = "0.1.0",
            CompatibleProducts = [ProductId],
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

        await Put(repository, ValidatorAssetKinds.Feature, "feature.mock.camera-basic", "1.0.0",
            new { feature_id = "feature.mock.camera-basic" });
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
        if (!await repository.PutImmutableAsync(new AssetSnapshot(identity, bytes), CancellationToken.None))
        {
            throw new InvalidOperationException($"Asset seed failed for {kind}:{id}.");
        }
    }
}

/// <summary>
/// Records which <see cref="IForgeApplication"/> member was invoked, then delegates to the real
/// application. This is how the suite proves each Gateway member calls exactly its one counterpart
/// and nothing else.
/// </summary>
public sealed class RecordingForgeApplication(IForgeApplication inner) : IForgeApplication
{
    private readonly List<string> _calls = [];

    public IReadOnlyList<string> Calls
    {
        get { lock (_calls) { return _calls.ToArray(); } }
    }

    public void Reset()
    {
        lock (_calls)
        {
            _calls.Clear();
        }
    }

    private void Record(string name)
    {
        lock (_calls)
        {
            _calls.Add(name);
        }
    }

    public ValueTask<ResponseEnvelope<CatalogSnapshot>> GetProductCatalogSnapshotAsync(GetProductCatalogSnapshotQuery query, CancellationToken cancellationToken)
    { Record(nameof(GetProductCatalogSnapshotAsync)); return inner.GetProductCatalogSnapshotAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<ProductComponentPage>> ListProductComponentsAsync(ListProductComponentsQuery query, CancellationToken cancellationToken)
    { Record(nameof(ListProductComponentsAsync)); return inner.ListProductComponentsAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<OpenedProductAssembly>> OpenProductAssemblyAsync(OpenProductAssemblyQuery query, CancellationToken cancellationToken)
    { Record(nameof(OpenProductAssemblyAsync)); return inner.OpenProductAssemblyAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<ProductAssemblyValidationResult>> ValidateProductAssemblyAsync(ValidateProductAssemblyQuery query, CancellationToken cancellationToken)
    { Record(nameof(ValidateProductAssemblyAsync)); return inner.ValidateProductAssemblyAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<ProductAssemblyResolutionResult>> ResolveProductAssemblyAsync(ResolveProductAssemblyQuery query, CancellationToken cancellationToken)
    { Record(nameof(ResolveProductAssemblyAsync)); return inner.ResolveProductAssemblyAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<ProductAssemblySaveResult>> SaveProductAssemblyAsync(CommandEnvelope<SaveProductAssemblyCommand> command, CancellationToken cancellationToken)
    { Record(nameof(SaveProductAssemblyAsync)); return inner.SaveProductAssemblyAsync(command, cancellationToken); }

    public ValueTask<ResponseEnvelope<Page<DefinitionSummary>>> ListDefinitionsAsync(ListDefinitionsQuery query, CancellationToken cancellationToken)
    { Record(nameof(ListDefinitionsAsync)); return inner.ListDefinitionsAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<OpenedDefinition>> OpenDefinitionAsync(OpenDefinitionQuery query, CancellationToken cancellationToken)
    { Record(nameof(OpenDefinitionAsync)); return inner.OpenDefinitionAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<DefinitionSaveResult>> CreateDefinitionAsync(CommandEnvelope<CreateDefinitionCommand> command, CancellationToken cancellationToken)
    { Record(nameof(CreateDefinitionAsync)); return inner.CreateDefinitionAsync(command, cancellationToken); }

    public ValueTask<ResponseEnvelope<DefinitionSaveResult>> SaveDefinitionAsync(CommandEnvelope<SaveDefinitionCommand> command, CancellationToken cancellationToken)
    { Record(nameof(SaveDefinitionAsync)); return inner.SaveDefinitionAsync(command, cancellationToken); }

    public ValueTask<ResponseEnvelope<Page<AssetIdentity>>> ListAssetsAsync(ListAssetsQuery query, CancellationToken cancellationToken)
    { Record(nameof(ListAssetsAsync)); return inner.ListAssetsAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<AssetSnapshot>> GetAssetAsync(GetAssetQuery query, CancellationToken cancellationToken)
    { Record(nameof(GetAssetAsync)); return inner.GetAssetAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<CatalogSnapshot>> GetCatalogSnapshotAsync(GetCatalogSnapshotQuery query, CancellationToken cancellationToken)
    { Record(nameof(GetCatalogSnapshotAsync)); return inner.GetCatalogSnapshotAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<ValidationResult>> ValidateDefinitionAsync(ValidateDefinitionQuery query, CancellationToken cancellationToken)
    { Record(nameof(ValidateDefinitionAsync)); return inner.ValidateDefinitionAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<ResolutionResult>> ResolveDefinitionAsync(ResolveDefinitionQuery query, CancellationToken cancellationToken)
    { Record(nameof(ResolveDefinitionAsync)); return inner.ResolveDefinitionAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<DerivationAccepted>> StartDerivationAsync(CommandEnvelope<StartDerivationCommand> command, CancellationToken cancellationToken)
    { Record(nameof(StartDerivationAsync)); return inner.StartDerivationAsync(command, cancellationToken); }

    public ValueTask<ResponseEnvelope<DerivationOperationSnapshot>> CancelDerivationAsync(CommandEnvelope<CancelDerivationCommand> command, CancellationToken cancellationToken)
    { Record(nameof(CancelDerivationAsync)); return inner.CancelDerivationAsync(command, cancellationToken); }

    public ValueTask<ResponseEnvelope<DerivationOperationSnapshot>> GetOperationAsync(GetOperationQuery query, CancellationToken cancellationToken)
    { Record(nameof(GetOperationAsync)); return inner.GetOperationAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<Page<DerivationOperationView>>> ListDerivationOperationsAsync(ListDerivationOperationsQuery query, CancellationToken cancellationToken)
    { Record(nameof(ListDerivationOperationsAsync)); return inner.ListDerivationOperationsAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<Page<OperationEvent>>> GetOperationEventsAsync(GetOperationEventsQuery query, CancellationToken cancellationToken)
    { Record(nameof(GetOperationEventsAsync)); return inner.GetOperationEventsAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<BuildRecordView>> GetBuildRecordAsync(GetBuildRecordQuery query, CancellationToken cancellationToken)
    { Record(nameof(GetBuildRecordAsync)); return inner.GetBuildRecordAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<ProvenanceLookupResult>> LookupProvenanceAsync(LookupProvenanceQuery query, CancellationToken cancellationToken)
    { Record(nameof(LookupProvenanceAsync)); return inner.LookupProvenanceAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<Page<ArtifactRef>>> ListOperationArtifactsAsync(ListOperationArtifactsQuery query, CancellationToken cancellationToken)
    { Record(nameof(ListOperationArtifactsAsync)); return inner.ListOperationArtifactsAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<CandidateSnapshot>> GetCandidateAsync(GetCandidateQuery query, CancellationToken cancellationToken)
    { Record(nameof(GetCandidateAsync)); return inner.GetCandidateAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<string>> PreviewManifestAsync(PreviewManifestQuery query, CancellationToken cancellationToken)
    { Record(nameof(PreviewManifestAsync)); return inner.PreviewManifestAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<PublishAccepted>> PublishCandidateAsync(CommandEnvelope<PublishCandidateCommand> command, CancellationToken cancellationToken)
    { Record(nameof(PublishCandidateAsync)); return inner.PublishCandidateAsync(command, cancellationToken); }

    public ValueTask<ResponseEnvelope<PublishOperationSnapshot>> GetPublishOperationAsync(GetPublishOperationQuery query, CancellationToken cancellationToken)
    { Record(nameof(GetPublishOperationAsync)); return inner.GetPublishOperationAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<Page<PublishOperationSnapshot>>> ListPublishOperationsAsync(ListPublishOperationsQuery query, CancellationToken cancellationToken)
    { Record(nameof(ListPublishOperationsAsync)); return inner.ListPublishOperationsAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<ResolvedPlanView>> GetResolvedPlanViewAsync(GetResolvedPlanViewQuery query, CancellationToken cancellationToken)
    { Record(nameof(GetResolvedPlanViewAsync)); return inner.GetResolvedPlanViewAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<ReleaseCapabilityIndexView>> GetReleaseCapabilityIndexAsync(GetReleaseCapabilityIndexQuery query, CancellationToken cancellationToken)
    { Record(nameof(GetReleaseCapabilityIndexAsync)); return inner.GetReleaseCapabilityIndexAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<Page<PublicationBinding>>> ListDistributionsAsync(ListDistributionsQuery query, CancellationToken cancellationToken)
    { Record(nameof(ListDistributionsAsync)); return inner.ListDistributionsAsync(query, cancellationToken); }

    public ValueTask<ResponseEnvelope<DistributionExportResult>> ExportDistributionAsync(CommandEnvelope<ExportDistributionCommand> command, CancellationToken cancellationToken)
    { Record(nameof(ExportDistributionAsync)); return inner.ExportDistributionAsync(command, cancellationToken); }
}

/// <summary>Host availability double so gateway Offline behaviour can be exercised directly.</summary>
public sealed class SwitchableAvailability : IHostAvailability
{
    public bool IsAvailable { get; set; } = true;

    public string? UnavailableReason => IsAvailable ? null : "test_offline";
}

/// <summary>
/// A page whose load body the test supplies, so overlapping loads complete in a chosen order
/// instead of racing the scheduler. The body receives a 1-based call index.
/// </summary>
public sealed class ProbePageViewModel(
    IWorkbenchGateway gateway,
    IUiDispatcher dispatcher,
    Func<int, CancellationToken, Task<SurfaceStatus>> body)
    : PageViewModel(gateway, dispatcher)
{
    private int _callCount;

    public override string Title => "probe";

    public override string NavigationGlyph => "?";

    public int CallCount => Volatile.Read(ref _callCount);

    protected override Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken) =>
        body(Interlocked.Increment(ref _callCount), cancellationToken);
}

/// <summary>Assertion helpers. Failures throw; the runner turns them into FAIL lines.</summary>
public static class Check
{
    public static void True(bool condition, string because)
    {
        if (!condition)
        {
            throw new InvalidOperationException(because);
        }
    }

    public static void Equal<T>(T expected, T actual, string because)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"{because} (expected '{expected}', got '{actual}')");
        }
    }

    public static void NotEqual<T>(T unexpected, T actual, string because)
    {
        if (EqualityComparer<T>.Default.Equals(unexpected, actual))
        {
            throw new InvalidOperationException($"{because} (both were '{actual}')");
        }
    }
}

/// <summary>
/// A dispatcher that QUEUES callbacks instead of running them, letting a test choose the order in
/// which they land. The real WPF dispatcher always lands later than the code that queued it; this
/// double makes that gap observable and controllable. It never reports itself as the UI thread, so
/// every write takes the posting path.
/// </summary>
public sealed class QueuedDispatcher : IUiDispatcher
{
    private readonly List<Action?> _queue = [];

    public bool IsOnUiThread => false;

    /// <summary>Callbacks queued so far, including ones already run.</summary>
    public int Count
    {
        get { lock (_queue) { return _queue.Count; } }
    }

    /// <summary>Callbacks queued but not yet run.</summary>
    public int PendingCount
    {
        get { lock (_queue) { return _queue.Count(action => action is not null); } }
    }

    public void Post(Action action)
    {
        lock (_queue)
        {
            _queue.Add(action);
        }
    }

    public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
    {
        Post(action);
        return Task.CompletedTask;
    }

    /// <summary>Runs the callback queued at <paramref name="index"/>, out of order if the test says so.</summary>
    public void Run(int index)
    {
        Action? action;
        lock (_queue)
        {
            action = _queue[index];
            _queue[index] = null;
        }

        action?.Invoke();
    }

    /// <summary>Runs every callback not yet run, oldest first.</summary>
    public void RunAllRemaining()
    {
        while (true)
        {
            Action? action = null;
            lock (_queue)
            {
                for (var index = 0; index < _queue.Count; index++)
                {
                    if (_queue[index] is null)
                    {
                        continue;
                    }

                    action = _queue[index];
                    _queue[index] = null;
                    break;
                }
            }

            if (action is null)
            {
                return;
            }

            action();
        }
    }
}

/// <summary>Runs callbacks inline and records whether they had to be marshalled.</summary>
public sealed class RecordingDispatcher : IUiDispatcher
{
    private readonly int _uiThreadId;

    public RecordingDispatcher(bool pretendCallerIsUiThread = true) =>
        _uiThreadId = pretendCallerIsUiThread ? Environment.CurrentManagedThreadId : -1;

    public int PostedCount { get; private set; }

    public bool IsOnUiThread => Environment.CurrentManagedThreadId == _uiThreadId;

    public void Post(Action action)
    {
        PostedCount++;
        action();
    }

    public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
    {
        PostedCount++;
        action();
        return Task.CompletedTask;
    }
}

/// <summary>A dispatcher that reports it is NEVER on the UI thread, so every write must be posted.</summary>
public sealed class AlwaysOffThreadDispatcher : IUiDispatcher
{
    public int PostedCount { get; private set; }

    public bool IsOnUiThread => false;

    public void Post(Action action)
    {
        PostedCount++;
        action();
    }

    public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
    {
        Post(action);
        return Task.CompletedTask;
    }
}

/// <summary>Shorthand for building a PepError in error-mapping scenarios.</summary>
public static class Errors
{
    public static PepError Make(string code, PepErrorCategory category, PepRetryability retryability) =>
        new(code, category, "F-TEST", code, "message", retryability, []);
}
