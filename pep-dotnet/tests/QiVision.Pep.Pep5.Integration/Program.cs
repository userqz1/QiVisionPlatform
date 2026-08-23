using System.Diagnostics;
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
using QiVision.Pep.Validator;
using QiVision.Pep.Workbench.Composition;
using QiVision.Pep.Workbench.Gateway;
using QiVision.ProductLifecycle;
using static Checks;

var tests = new (string Name, Func<Task> Run)[]
{
    ("cli_exports_a_standalone_distribution", () => RunEndToEndAsync(useCli: true)),
    ("workbench_exports_a_standalone_distribution", () => RunEndToEndAsync(useCli: false)),
    ("export_rejects_tamper_and_never_overwrites", ExportRejectsTamperAndNeverOverwrites),
    ("export_sidecar_installs_activates_and_launches_with_pep_offline", ExportSidecarInstallsActivatesAndLaunchesWithPepOffline)
};
var failures = new List<string>();
foreach (var (name, run) in tests)
{
    try { await run(); Console.WriteLine("PASS " + name); }
    catch (Exception exception) { failures.Add($"FAIL {name}: {exception}"); Console.Error.WriteLine(failures[^1]); }
}
Console.WriteLine($"TOTAL={tests.Length} PASSED={tests.Length - failures.Count} FAILED={failures.Count}");
return failures.Count == 0 ? 0 : 1;

static async Task RunEndToEndAsync(bool useCli)
{
    var scenario = await Scenario.CreateAsync(useCli ? "cli" : "workbench");
    try
    {
        var exported = await scenario.BuildPublishExportAsync(useCli);
        var replay = await scenario.ExportAsync(useCli, exported.CandidateId, "export-key");
        Assert(exported == replay, "Exact export replay did not return the first persisted identity.");
        await scenario.DisposeHostAsync();

        var inaccessible = scenario.PepRoot + ".offline";
        Directory.Move(scenario.PepRoot, inaccessible);
        Assert(!Directory.Exists(scenario.PepRoot), "The original PEP root remained accessible.");
        var process = await LaunchAsync(scenario.ExportRoot);
        Assert(process.ExitCode == 0 && process.Output.Contains("MOCK_CAMERA_VIEWER_SELF_TEST_PASS", StringComparison.Ordinal),
            "The exported product did not run independently: " + process.Error);

        var pepAssemblies = Directory.EnumerateFiles(scenario.ExportRoot, "QiVision.Pep*.dll", SearchOption.AllDirectories).ToArray();
        Assert(pepAssemblies.Length == 0, "A PEP assembly leaked into the Product Distribution.");
        AssertStandaloneReferences(Path.Combine(scenario.ExportRoot, "bin", "mock-camera-viewer.dll"));
    }
    finally { await scenario.CleanupAsync(); }
}

static async Task ExportRejectsTamperAndNeverOverwrites()
{
    var scenario = await Scenario.CreateAsync("negative");
    try
    {
        var exported = await scenario.BuildPublishExportAsync(useCli: false);
        var config = Path.Combine(scenario.ExportRoot, "config", "product.json");
        var original = await File.ReadAllBytesAsync(config);
        await File.WriteAllTextAsync(config, "{\"tampered\":true}");
        var rejected = await scenario.Gateway.ExportDistributionAsync(
            scenario.ReleaseKey, exported.CandidateId, scenario.ExportRoot, "different-export-key", default);
        Assert(rejected.IsRejected && rejected.Error?.Code == "PEP.EXPORT.DESTINATION_CONFLICT",
            "A changed destination was overwritten or accepted.");
        Assert((await File.ReadAllTextAsync(config)).Contains("tampered", StringComparison.Ordinal),
            "The exporter overwrote an existing destination.");
        var process = await LaunchAsync(scenario.ExportRoot);
        Assert(process.ExitCode != 0, "The standalone self-test accepted tampered payload bytes.");
        await File.WriteAllBytesAsync(config, original);
    }
    finally { await scenario.CleanupAsync(); }
}

static async Task ExportSidecarInstallsActivatesAndLaunchesWithPepOffline()
{
    var scenario = await Scenario.CreateAsync("lifecycle");
    try
    {
        var exported = await scenario.BuildPublishExportAsync(useCli: false);
        var verified = await new ExportVerifier().VerifyAsync(scenario.ExportRoot);
        Assert(verified.DistributionId == exported.DistributionId.Value &&
               verified.CandidateId == exported.CandidateId.Value &&
               verified.PublicationId == exported.PublicationId.Value &&
               verified.ReleaseKey == exported.ReleaseKey,
            "PEP export sidecar did not echo the exact public binding.");

        var managedRoot = Path.Combine(scenario.BaseRoot, "pilot-root");
        var installer = await ImmutableProductInstaller.CreateAsync(managedRoot);
        _ = await installer.InstallAsync(scenario.ExportRoot);
        var activation = await ProductActivationManager.OpenAsync(managedRoot);
        var active = await activation.ActivateAsync(Scenario.ProductId, exported.DistributionId.Value);
        Assert(active.Active.Generation == 1 && active.Active.DistributionId == exported.DistributionId.Value,
            "Exported Distribution did not become the exact first active version.");

        var tools = Path.Combine(managedRoot, "tools");
        Directory.CreateDirectory(tools);
        foreach (var name in new[]
        {
            "qivision-product-launcher.exe", "qivision-product-launcher.dll",
            "qivision-product-launcher.deps.json", "qivision-product-launcher.runtimeconfig.json",
            "QiVision.ProductLifecycle.Core.dll"
        }) File.Copy(Path.Combine(AppContext.BaseDirectory, name), Path.Combine(tools, name));

        await scenario.DisposeHostAsync();
        Directory.Move(scenario.PepRoot, scenario.PepRoot + ".offline");
        var launched = await RunProcessAsync(
            Path.Combine(tools, "qivision-product-launcher.exe"),
            ["--self-test", "--product", Scenario.ProductId]);
        Assert(launched.ExitCode == 0 &&
               launched.Output.Contains("MOCK_CAMERA_VIEWER_SELF_TEST_PASS", StringComparison.Ordinal) &&
               launched.Output.Contains("started_and_verified", StringComparison.Ordinal),
            "Active product did not launch and self-verify with PEP offline: " + launched.Error);
        Assert(!Directory.EnumerateFiles(managedRoot, "QiVision.Pep*.dll", SearchOption.AllDirectories).Any(),
            "PEP assembly leaked into the managed product root.");
    }
    finally { await scenario.CleanupAsync(); }
}

static async Task<(int ExitCode, string Output, string Error)> LaunchAsync(string root)
{
    var start = new ProcessStartInfo(Path.Combine(root, "bin", "mock-camera-viewer.exe"))
    {
        WorkingDirectory = root,
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true
    };
    start.ArgumentList.Add("--self-test");
    start.ArgumentList.Add("--manifest");
    start.ArgumentList.Add("distribution-manifest.json");
    using var process = Process.Start(start) ?? throw new InvalidOperationException("Fixture process did not start.");
    var output = await process.StandardOutput.ReadToEndAsync();
    var error = await process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    return (process.ExitCode, output, error);
}

static async Task<(int ExitCode, string Output, string Error)> RunProcessAsync(
    string executable,
    IReadOnlyList<string> arguments)
{
    var start = new ProcessStartInfo(executable)
    {
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true
    };
    foreach (var argument in arguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start " + executable);
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    return (process.ExitCode, await output, await error);
}

static void AssertStandaloneReferences(string assemblyPath)
{
    using var stream = File.OpenRead(assemblyPath);
    using var reader = new PEReader(stream);
    var metadata = reader.GetMetadataReader();
    var references = metadata.AssemblyReferences
        .Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name)).ToArray();
    Assert(references.All(name => !name.StartsWith("QiVision.Pep", StringComparison.Ordinal) &&
                                  !name.Contains("Http", StringComparison.OrdinalIgnoreCase)),
        "The standalone fixture references PEP or a network client assembly: " + string.Join(",", references));
}

internal sealed class Scenario : IAsyncDisposable
{
    public const string ProductId = "mock.camera-viewer";
    public const string ProductVersion = "0.1.0";
    public const string Target = "windows-x64";
    private WorkbenchHostController? _controller;

    private Scenario(string baseRoot, WorkbenchHostController controller)
    {
        BaseRoot = baseRoot;
        PepRoot = Path.Combine(baseRoot, "pep-root");
        ExportRoot = Path.Combine(baseRoot, "installed-product");
        ReleaseKey = "pep5-" + Path.GetFileName(baseRoot);
        _controller = controller;
        Gateway = new WorkbenchForgeGateway(controller.Application, controller, "pep5-workbench");
        Cli = new ForgeCli(controller.Application);
    }

    public string BaseRoot { get; }
    public string PepRoot { get; }
    public string ExportRoot { get; }
    public string ReleaseKey { get; }
    public IWorkbenchGateway Gateway { get; }
    public ForgeCli Cli { get; }

    public static async Task<Scenario> CreateAsync(string name)
    {
        var baseRoot = Path.Combine(Path.GetTempPath(), "qivision-pep5", name + "-" + Guid.NewGuid().ToString("N"));
        var pepRoot = Path.Combine(baseRoot, "pep-root");
        Directory.CreateDirectory(pepRoot);
        await SeedAssetsAsync(new FileAssetRepository(Path.Combine(pepRoot, "assets")));
        var controller = new WorkbenchHostController(Options(pepRoot, "pep5-" + name));
        await controller.StartAsync();
        return new Scenario(baseRoot, controller);
    }

    public async Task<DistributionExportResult> BuildPublishExportAsync(bool useCli)
    {
        var bytes = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "fixtures", "product-definition.json"));
        if (useCli)
        {
            RequireCli<DefinitionSaveResult>(await Cli.ExecuteAsync([
                "definition", "create", Path.Combine(AppContext.BaseDirectory, "fixtures", "product-definition.json"),
                "--actor", "pep5-cli", "--idempotency", "create-key"]));
        }
        else
        {
            RequireGateway(await Gateway.CreateDefinitionAsync(bytes, "create-key", default));
        }
        var opened = RequireGateway(await Gateway.OpenDefinitionAsync(ProductId, ProductVersion, default));
        var snapshot = RequireGateway(await Gateway.GetCatalogSnapshotAsync(default));
        var validation = RequireGateway(await Gateway.ValidateDefinitionAsync(opened, default));
        Assert(validation.Findings.Count == 0, "Definition validation failed.");
        var resolution = RequireGateway(await Gateway.ResolveDefinitionAsync(opened, snapshot.SnapshotId, default));
        Assert(resolution.Plan is not null, "Definition resolution did not produce a Plan.");

        DerivationOperationSnapshot operation;
        if (useCli)
        {
            operation = RequireCli<DerivationOperationSnapshot>(await Cli.ExecuteAsync([
                "derive", "start", ProductId, ProductVersion, "--expected", opened.Summary.SourceRevision.Tagged,
                "--target", Target, "--actor", "pep5-cli", "--idempotency", "derive-key"]));
        }
        else
        {
            var accepted = RequireGateway(await Gateway.StartDerivationAsync(
                new DefinitionIdentity(ProductId, ProductVersion), opened.Summary.SourceRevision, Target, "derive-key", default));
            operation = await WaitDerivationAsync(accepted.OperationId);
        }
        Assert(operation.State == DerivationState.Succeeded, "Derivation did not succeed.");
        var record = RequireGateway(await Gateway.GetBuildRecordAsync(operation.BuildRecordId, default));
        var candidateId = record.Candidate?.CandidateId ?? throw new InvalidOperationException("Succeeded Record has no Candidate.");

        PublishAccepted acceptedPublish = useCli
            ? RequireCli<PublishAccepted>(await Cli.ExecuteAsync([
                "publish", "start", candidateId.Value, ReleaseKey, "--actor", "pep5-cli", "--idempotency", "publish-key"]))
            : RequireGateway(await Gateway.PublishCandidateAsync(candidateId, ReleaseKey, "publish-key", default));
        var publish = await WaitPublishAsync(acceptedPublish.OperationId);
        Assert(publish.State == PublishState.Succeeded && publish.CommittedBinding?.CandidateId == candidateId,
            "Explicit publish did not create the exact binding.");
        Directory.CreateDirectory(Path.GetDirectoryName(ExportRoot)!);
        return await ExportAsync(useCli, candidateId, "export-key");
    }

    public async Task<DistributionExportResult> ExportAsync(bool useCli, CandidateId candidateId, string key) =>
        useCli
            ? RequireCli<DistributionExportResult>(await Cli.ExecuteAsync([
                "distribution", "export", ReleaseKey, "--candidate", candidateId.Value,
                "--destination", ExportRoot, "--actor", "pep5-cli", "--idempotency", key]))
            : RequireGateway(await Gateway.ExportDistributionAsync(ReleaseKey, candidateId, ExportRoot, key, default));

    private async Task<DerivationOperationSnapshot> WaitDerivationAsync(OperationId id)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (true)
        {
            var value = RequireGateway(await Gateway.GetOperationAsync(id, timeout.Token));
            if (value.State.IsTerminal()) return value;
            await Task.Delay(20, timeout.Token);
        }
    }

    private async Task<PublishOperationSnapshot> WaitPublishAsync(PublishOperationId id)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var value = RequireGateway(await Gateway.GetPublishOperationAsync(id, timeout.Token));
            if (value.State is PublishState.Succeeded or PublishState.Failed) return value;
            await Task.Delay(20, timeout.Token);
        }
    }

    public async Task DisposeHostAsync()
    {
        if (_controller is null) return;
        await _controller.DisposeAsync();
        _controller = null;
    }

    public async Task CleanupAsync()
    {
        await DisposeHostAsync();
        await DeleteWithRetryAsync(BaseRoot);
        await DeleteWithRetryAsync(PepRoot + ".offline");
    }

    public ValueTask DisposeAsync() => new(CleanupAsync());

    private static async Task DeleteWithRetryAsync(string path)
    {
        for (var attempt = 0; attempt < 50 && Directory.Exists(path); attempt++)
        {
            try { Directory.Delete(path, recursive: true); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (attempt == 49) throw;
                await Task.Delay(20);
            }
        }
    }

    private static ForgeHostOptions Options(string root, string owner) => new(
        root, owner, 2, 32, TimeSpan.FromMilliseconds(10), 64, TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5));

    private static async Task SeedAssetsAsync(FileAssetRepository repository)
    {
        var capabilities = new[] { Capability("cap.device.acquisition.core"), Capability("cap.studio.shell"), Capability("cap.viewer.2d.basic") };
        await Put(repository, ValidatorAssetKinds.PlatformRelease, "pep-mock-release-1.0.0+mock.1", "1.0.0+mock.1",
            new PlatformReleaseAsset { PlatformReleaseId = "pep-mock-release-1.0.0+mock.1", ConstraintModelVersion = 1, Capabilities = capabilities });
        foreach (var capability in capabilities) await Put(repository, ValidatorAssetKinds.Capability, capability.CapabilityId, capability.Version, capability);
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
            content = new { schema = "pep.materializer-template/v1", template_id = "tpl.mock.viewer-workspace", version = "1.0.0", template_kind = "workspace", artifact_type = MaterializedArtifactTypes.DefaultWorkspace, workspace = new { layout_id = "workspace.mock.default", panels = Array.Empty<object>() }, brand = (object?)null }
        });
        await Put(repository, ValidatorAssetKinds.Template, "brand.mock.default", "1.0.0", new
        {
            template_id = "brand.mock.default",
            template_kind = "brand",
            version = "1.0.0",
            hash = "mock-sha256-brand-default-0001",
            content = new { schema = "pep.materializer-template/v1", template_id = "brand.mock.default", version = "1.0.0", template_kind = "brand", artifact_type = MaterializedArtifactTypes.BrandIndex, workspace = (object?)null, brand = new { display_name = "Mock Camera Viewer", resources = Array.Empty<object>() } }
        });
        await Put(repository, ValidatorAssetKinds.Feature, "feature.mock.camera-basic", "1.0.0", new { feature_id = "feature.mock.camera-basic" });
    }

    private static CapabilityAsset Capability(string id) => new() { CapabilityId = id, Version = "1.0.0", Artifacts = [], Requires = [], Excludes = [], Contributions = [] };
    private static async Task Put<T>(FileAssetRepository repository, string kind, string id, string version, T value)
    {
        var bytes = CanonicalJson.Serialize(value);
        var identity = new AssetIdentity(kind, id, version, Sha256Digest.Compute(bytes));
        Assert(await repository.PutImmutableAsync(new AssetSnapshot(identity, bytes), default), "Asset seed failed: " + id);
    }
}

internal static class Checks
{
    public static T RequireCli<T>(CliExecution execution) => execution.Response.Value is T value
        ? value : throw new InvalidOperationException($"CLI {execution.Response.Disposition}: {execution.Response.Error?.Code} {execution.Response.Error?.Message}");
    public static T RequireGateway<T>(GatewayResult<T> result) => result.HasValue
        ? result.Value! : throw new InvalidOperationException($"Workbench {result.Outcome}: {result.Error?.Code} {result.Error?.Message}");
    public static void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
