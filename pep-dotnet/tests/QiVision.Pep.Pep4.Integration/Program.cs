using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using QiVision.Pep.Application;
using QiVision.Pep.Catalog;
using QiVision.Pep.Cli;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Materializer;
using QiVision.Pep.Resolver;
using QiVision.Pep.Storage;
using QiVision.Pep.Validator;
using QiVision.Pep.Workbench.Composition;
using QiVision.Pep.Workbench.Gateway;
using static Checks;

var tests = new (string Name, Func<Task> Run)[]
{
    ("cli_and_workbench_share_definition_snapshot_and_analysis", CliAndWorkbenchShareDefinitionSnapshotAndAnalysis),
    ("cli_and_workbench_share_operation_evidence_and_explicit_publication", CliAndWorkbenchShareOperationEvidenceAndExplicitPublication),
    ("workbench_shutdown_persists_cancellation_without_fabricating_success", WorkbenchShutdownPersistsCancellationWithoutFabricatingSuccess),
    ("frontend_reference_graphs_have_no_module_store_or_spike_dependency", FrontendReferenceGraphsHaveNoModuleStoreOrSpikeDependency)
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

Console.WriteLine($"TOTAL={tests.Length} PASSED={tests.Length - failures.Count} FAILED={failures.Count}");
return failures.Count == 0 ? 0 : 1;

static async Task CliAndWorkbenchShareDefinitionSnapshotAndAnalysis()
{
    await using var harness = await Pep4Harness.CreateAsync();
    await harness.CreateDefinitionViaCliAsync("pep4-d-create-analysis");

    var cliDefinition = RequireCli<OpenedDefinition>(await harness.Cli.ExecuteAsync([
        "definition", "open", Pep4Harness.ProductId, Pep4Harness.ProductVersion]));
    var workbenchDefinition = RequireGateway(await harness.Gateway.OpenDefinitionAsync(
        Pep4Harness.ProductId,
        Pep4Harness.ProductVersion,
        default));
    Assert(cliDefinition.Summary.SourceRevision == workbenchDefinition.Summary.SourceRevision &&
           cliDefinition.Summary.SemanticDigest == workbenchDefinition.Summary.SemanticDigest,
        "CLI and Workbench observed different Definition identities.");

    var cliSnapshot = RequireCli<CatalogSnapshot>(await harness.Cli.ExecuteAsync(["catalog", "snapshot"]));
    var workbenchSnapshot = RequireGateway(await harness.Gateway.GetCatalogSnapshotAsync(default));
    Assert(cliSnapshot.SnapshotId == workbenchSnapshot.SnapshotId &&
           cliSnapshot.Projection.Digest == workbenchSnapshot.Projection.Digest &&
           cliSnapshot.Projection.CanonicalBytes.Span.SequenceEqual(workbenchSnapshot.Projection.CanonicalBytes.Span),
        "CLI and Workbench observed different Catalog snapshots.");

    var cliValidation = RequireCli<ValidationResult>(await harness.Cli.ExecuteAsync([
        "analyze", "validate", Pep4Harness.ProductId, Pep4Harness.ProductVersion]));
    var workbenchValidation = RequireGateway(await harness.Gateway.ValidateDefinitionAsync(workbenchDefinition, default));
    Assert(cliValidation.InputSemanticDigest == workbenchValidation.InputSemanticDigest &&
           cliValidation.InputSemanticDigest == cliDefinition.Summary.SemanticDigest &&
           cliValidation.Findings.SequenceEqual(workbenchValidation.Findings),
        "CLI and Workbench validation results did not bind to the same semantic input.");

    var cliResolution = RequireCli<ResolutionResult>(await harness.Cli.ExecuteAsync([
        "analyze", "resolve", Pep4Harness.ProductId, Pep4Harness.ProductVersion,
        "--catalog-snapshot", cliSnapshot.SnapshotId]));
    var workbenchResolution = RequireGateway(await harness.Gateway.ResolveDefinitionAsync(
        workbenchDefinition,
        workbenchSnapshot.SnapshotId,
        default));
    Assert(cliResolution.InputSemanticDigest == workbenchResolution.InputSemanticDigest &&
           cliResolution.MinimalConflictSet.SequenceEqual(workbenchResolution.MinimalConflictSet) &&
           cliResolution.Plan?.Digest == workbenchResolution.Plan?.Digest &&
           (cliResolution.Plan is null || workbenchResolution.Plan is not null &&
               cliResolution.Plan.CanonicalBytes.Span.SequenceEqual(workbenchResolution.Plan.CanonicalBytes.Span)),
        "CLI and Workbench resolution results diverged.");
}

static async Task CliAndWorkbenchShareOperationEvidenceAndExplicitPublication()
{
    await using var harness = await Pep4Harness.CreateAsync();
    await harness.CreateDefinitionViaCliAsync("pep4-d-create-operation");
    var definition = RequireGateway(await harness.Gateway.OpenDefinitionAsync(
        Pep4Harness.ProductId,
        Pep4Harness.ProductVersion,
        default));

    var accepted = RequireGateway(await harness.Gateway.StartDerivationAsync(
        new DefinitionIdentity(definition.Summary.ProductId, definition.Summary.ProductVersion),
        definition.Summary.SourceRevision,
        Pep4Harness.Target,
        "pep4-d-derive",
        default));
    var operation = await harness.WaitForTerminalAsync(accepted.OperationId);
    Assert(operation.State == DerivationState.Succeeded, "Shared Derivation did not succeed.");

    var cliOperation = RequireCli<DerivationOperationSnapshot>(await harness.Cli.ExecuteAsync([
        "derive", "status", accepted.OperationId.ToString()]));
    var workbenchOperation = RequireGateway(await harness.Gateway.GetOperationAsync(accepted.OperationId, default));
    Assert(cliOperation == workbenchOperation && cliOperation == operation,
        "CLI and Workbench did not observe the same durable Operation.");

    await harness.WaitForEventStreamAsync(operation);
    var cliEvents = RequireCli<Page<OperationEvent>>(await harness.Cli.ExecuteAsync([
        "operation", "events", "derivation", accepted.OperationId.ToString(), "--page-size", "100"]));
    var workbenchEvents = RequireGateway(await harness.Gateway.GetOperationEventsAsync(
        OperationKind.Derivation,
        accepted.OperationId.ToString(),
        0,
        100,
        default));
    Assert(cliEvents.Items.Select(item => item.EventId).SequenceEqual(workbenchEvents.Items.Select(item => item.EventId)) &&
           cliEvents.Items.SelectMany(item => item.ArtifactRefs).All(item => item.Digest.Hex.Length == 64),
        "Event/evidence identities differ or contain an invalid Artifact digest.");

    var cliRecord = RequireCli<BuildRecordView>(await harness.Cli.ExecuteAsync([
        "record", "get", accepted.BuildRecordId.Value]));
    var workbenchRecord = RequireGateway(await harness.Gateway.GetBuildRecordAsync(accepted.BuildRecordId, default));
    Assert(cliRecord.RecordHash == workbenchRecord.RecordHash && cliRecord.Candidate == workbenchRecord.Candidate,
        "CLI and Workbench did not observe the same finalized Build Record.");
    var candidateId = cliRecord.Candidate?.CandidateId ?? throw new InvalidOperationException("Succeeded Record has no Candidate.");

    var cliManifest = RequireCli<string>(await harness.Cli.ExecuteAsync(["manifest", "preview", candidateId.Value]));
    var workbenchManifest = RequireGateway(await harness.Gateway.PreviewManifestAsync(candidateId, default));
    Assert(string.Equals(cliManifest, workbenchManifest, StringComparison.Ordinal),
        "CLI and Workbench manifest bytes differ.");
    var beforePublish = RequireGateway(await harness.Gateway.ListDistributionsAsync(null, null, default));
    Assert(beforePublish.Items.Count == 0, "Derivation implicitly published a Distribution.");

    var cliPublish = RequireCli<PublishAccepted>(await harness.Cli.ExecuteAsync([
        "publish", "start", candidateId.Value, "pep4-d-release",
        "--actor", "pep4-d-cli", "--idempotency", "pep4-d-publish"]));
    var workbenchReplay = RequireGateway(await harness.Gateway.PublishCandidateAsync(
        candidateId,
        "pep4-d-release",
        "pep4-d-publish",
        default));
    Assert(cliPublish == workbenchReplay, "Cross-frontend idempotent Publish did not replay the same identities.");

    var cliPublishOperation = RequireCli<PublishOperationSnapshot>(await harness.Cli.ExecuteAsync([
        "publish", "status", cliPublish.OperationId.ToString()]));
    var workbenchPublishOperation = RequireGateway(await harness.Gateway.GetPublishOperationAsync(
        cliPublish.OperationId,
        default));
    Assert(cliPublishOperation.CommittedBinding == workbenchPublishOperation.CommittedBinding &&
           cliPublishOperation.CommittedBinding is not null,
        "CLI and Workbench did not observe the same committed binding.");
    var visible = RequireGateway(await harness.Gateway.ListDistributionsAsync(null, null, default));
    Assert(visible.Items.Single() == cliPublishOperation.CommittedBinding,
        "Committed binding is not the single public Distribution identity.");
}

static async Task WorkbenchShutdownPersistsCancellationWithoutFabricatingSuccess()
{
    await using var harness = await Pep4Harness.CreateAsync();
    await harness.CreateDefinitionViaCliAsync("pep4-d-create-shutdown");
    var definition = RequireGateway(await harness.Gateway.OpenDefinitionAsync(
        Pep4Harness.ProductId,
        Pep4Harness.ProductVersion,
        default));

    await harness.Controller.StopAsync();
    var accepted = RequireGateway(await harness.Gateway.StartDerivationAsync(
        new DefinitionIdentity(definition.Summary.ProductId, definition.Summary.ProductVersion),
        definition.Summary.SourceRevision,
        Pep4Harness.Target,
        "pep4-d-shutdown-derive",
        default));
    var cancellation = RequireGateway(await harness.Gateway.CancelDerivationAsync(accepted.OperationId, default));
    Assert(cancellation.State == DerivationState.CancelRequested,
        "Workbench shutdown preparation did not persist a cancellation request.");
    await harness.Controller.DisposeAsync();

    await using var reopened = Pep4Harness.OpenController(harness.Root, "pep4-d-shutdown-reopen");
    var gateway = new WorkbenchForgeGateway(reopened.Application, reopened, "pep4-d-shutdown-reopen");
    var persisted = RequireGateway(await gateway.GetOperationAsync(accepted.OperationId, default));
    Assert(persisted.State == DerivationState.CancelRequested && persisted.State != DerivationState.Succeeded,
        "Workbench close fabricated success instead of retaining durable cancellation truth.");
}

static Task FrontendReferenceGraphsHaveNoModuleStoreOrSpikeDependency()
{
    var forbidden = new[]
    {
        "QiVision.Pep.Storage", "QiVision.Pep.Catalog", "QiVision.Pep.Validator",
        "QiVision.Pep.Resolver", "QiVision.Pep.Pipeline", "QiVision.Pep.Publish",
        "QiVision.Pep.Package", "QiVision.Pep.Provenance", "QiVision.Pep.Materializer",
        "QiVision.Pep.MockBuild", "QiVision.Pep.Conformance", "QiVision.Pep.WorkbenchUi",
        "spikes"
    };
    AssertCleanReferences(typeof(ForgeCli).Assembly, forbidden);
    AssertCleanReferences(typeof(WorkbenchForgeGateway).Assembly, forbidden);
    return Task.CompletedTask;
}

static void AssertCleanReferences(System.Reflection.Assembly assembly, IReadOnlyList<string> forbidden)
{
    var assemblyReferences = assembly.GetReferencedAssemblies().Select(item => item.Name ?? string.Empty);
    var typeReferences = ReadTypeReferenceNamespaces(assembly.Location);
    var violations = assemblyReferences.Concat(typeReferences)
        .Where(value => forbidden.Any(prefix => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal)
        .ToArray();
    Assert(violations.Length == 0,
        $"Frontend '{assembly.GetName().Name}' has forbidden references: {string.Join(", ", violations)}");
}

static IReadOnlyList<string> ReadTypeReferenceNamespaces(string assemblyPath)
{
    using var stream = File.OpenRead(assemblyPath);
    using var reader = new PEReader(stream);
    var metadata = reader.GetMetadataReader();
    return metadata.TypeReferences
        .Select(handle => metadata.GetString(metadata.GetTypeReference(handle).Namespace))
        .Where(value => !string.IsNullOrWhiteSpace(value))
        .ToArray();
}

internal sealed class Pep4Harness : IAsyncDisposable
{
    public const string ProductId = "mock.camera-viewer";
    public const string ProductVersion = "0.1.0";
    public const string Target = "windows-x64";

    private bool _disposed;

    private Pep4Harness(string root, WorkbenchHostController controller)
    {
        Root = root;
        Controller = controller;
        Gateway = new WorkbenchForgeGateway(controller.Application, controller, "pep4-d-workbench");
        Cli = new ForgeCli(controller.Application);
    }

    public string Root { get; }
    public WorkbenchHostController Controller { get; }
    public IWorkbenchGateway Gateway { get; }
    public ForgeCli Cli { get; }

    public static async Task<Pep4Harness> CreateAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "qivision-pep4-integration", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        await SeedAssetsAsync(new FileAssetRepository(Path.Combine(root, "assets")));
        var controller = OpenController(root, "pep4-d-host");
        await controller.StartAsync();
        return new Pep4Harness(root, controller);
    }

    public static WorkbenchHostController OpenController(string root, string owner) => new(new ForgeHostOptions(
        rootPath: root,
        ownerIdentity: owner,
        maxConcurrency: 2,
        signalQueueCapacity: 32,
        executionPollInterval: TimeSpan.FromMilliseconds(10),
        recoveryPageSize: 64,
        ownerLeaseDuration: TimeSpan.FromSeconds(10),
        releaseWriterLeaseDuration: TimeSpan.FromSeconds(10),
        cooperativeCancelWindow: TimeSpan.FromSeconds(2),
        shutdownGracePeriod: TimeSpan.FromSeconds(5)));

    public async Task CreateDefinitionViaCliAsync(string idempotencyKey)
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "fixtures", "product-definition.json");
        _ = RequireCli<DefinitionSaveResult>(await Cli.ExecuteAsync([
            "definition", "create", fixture,
            "--actor", "pep4-d-cli", "--idempotency", idempotencyKey]));
    }

    public async Task<DerivationOperationSnapshot> WaitForTerminalAsync(OperationId operationId)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (true)
        {
            var operation = RequireGateway(await Gateway.GetOperationAsync(operationId, timeout.Token));
            if (operation.State.IsTerminal()) return operation;
            await Task.Delay(20, timeout.Token);
        }
    }

    public async Task WaitForEventStreamAsync(DerivationOperationSnapshot operation)
    {
        var expectedEventCount = checked(operation.NextEventSequence - 1);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var page = RequireGateway(await Gateway.GetOperationEventsAsync(
                OperationKind.Derivation,
                operation.OperationId.ToString(),
                0,
                100,
                timeout.Token));
            if (page.Items.Count == expectedEventCount && page.NextCursor is null)
            {
                return;
            }
            if (page.Items.Count > expectedEventCount)
            {
                throw new InvalidDataException(
                    $"Event stream contains {page.Items.Count} events but Operation expects {expectedEventCount}.");
            }
            await Task.Delay(20, timeout.Token);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await Controller.DisposeAsync();
        if (Directory.Exists(Root))
        {
            try { Directory.Delete(Root, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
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
        Assert(await repository.PutImmutableAsync(new AssetSnapshot(identity, bytes), default),
            $"Asset seed failed for {kind}:{id}.");
    }
}

internal static class Checks
{
    public static T RequireCli<T>(CliExecution execution) =>
        execution.Response.Value is T value
            ? value
            : throw new InvalidOperationException(
                $"CLI returned {execution.Response.Disposition}: {execution.Response.Error?.Code} {execution.Response.Error?.Message}");

    public static T RequireGateway<T>(GatewayResult<T> result) =>
        result.HasValue
            ? result.Value!
            : throw new InvalidOperationException(
                $"Workbench returned {result.Outcome}: {result.Error?.Code} {result.Error?.Message}");

    public static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
