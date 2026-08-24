using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json.Nodes;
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
using QiVision.Pep.Workbench.Gateway;
using QiVision.ProductLifecycle;
using static Checks;

var tests = new (string Name, Func<Task> Run)[]
{
    ("cli_and_workbench_complete_matching_two_version_offline_pilots", TwoFrontendPilotsAsync),
    ("product_tools_have_exact_zero_pep_reference_graph", ProductReferenceGraphAsync)
};
var failures = new List<string>();
foreach (var (name, run) in tests)
{
    try
    {
        await run();
        Console.WriteLine("PASS " + name);
    }
    catch (Exception exception)
    {
        failures.Add($"FAIL {name}: {exception}");
        Console.Error.WriteLine(failures[^1]);
    }
}

Console.WriteLine($"TOTAL={tests.Length} PASSED={tests.Length - failures.Count} FAILED={failures.Count}");
return failures.Count == 0 ? 0 : 1;

static async Task TwoFrontendPilotsAsync()
{
    var cli = await PilotScenario.RunAsync(FrontendKind.Cli);
    var workbench = await PilotScenario.RunAsync(FrontendKind.Workbench);
    Assert(cli.V1.DefinitionSemanticDigest == workbench.V1.DefinitionSemanticDigest &&
           cli.V1.DistributionId == workbench.V1.DistributionId,
        $"CLI and Workbench produced different v1 semantic/Distribution identities: " +
        $"{cli.V1.DefinitionSemanticDigest.Tagged}/{cli.V1.DistributionId.Value} vs " +
        $"{workbench.V1.DefinitionSemanticDigest.Tagged}/{workbench.V1.DistributionId.Value}.");
    Assert(cli.V2.DefinitionSemanticDigest == workbench.V2.DefinitionSemanticDigest &&
           cli.V2.DistributionId == workbench.V2.DistributionId,
        $"CLI and Workbench produced different v2 semantic/Distribution identities: " +
        $"{cli.V2.DefinitionSemanticDigest.Tagged}/{cli.V2.DistributionId.Value} vs " +
        $"{workbench.V2.DefinitionSemanticDigest.Tagged}/{workbench.V2.DistributionId.Value}.");
    Assert(cli.V1.DistributionId != cli.V2.DistributionId && cli.V1.CandidateId != cli.V2.CandidateId,
        "The two Product Definition versions collapsed to one Distribution identity.");
}

static Task ProductReferenceGraphAsync()
{
    AssertIsolatedProductAssembly(typeof(ImmutableProductInstaller).Assembly.Location);
    AssertIsolatedProductAssembly(Path.Combine(AppContext.BaseDirectory, "qivision-productctl.dll"));
    AssertIsolatedProductAssembly(Path.Combine(AppContext.BaseDirectory, "qivision-product-launcher.dll"));
    return Task.CompletedTask;
}

static void AssertIsolatedProductAssembly(string path)
{
    using var stream = File.OpenRead(path);
    using var reader = new PEReader(stream);
    var metadata = reader.GetMetadataReader();
    var names = metadata.AssemblyReferences
        .Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name))
        .Concat(metadata.TypeReferences.Select(handle =>
            metadata.GetString(metadata.GetTypeReference(handle).Namespace)))
        .Where(value => !string.IsNullOrWhiteSpace(value))
        .ToArray();
    var violations = names.Where(value =>
            value.StartsWith("QiVision.Pep", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("System.Net", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("Http", StringComparison.OrdinalIgnoreCase))
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal)
        .ToArray();
    Assert(violations.Length == 0,
        $"Product assembly '{Path.GetFileName(path)}' references PEP or networking: {string.Join(", ", violations)}");
}

internal enum FrontendKind { Cli, Workbench }

internal sealed record VersionOutcome(
    string VersionLabel,
    Sha256Digest DefinitionSemanticDigest,
    CandidateId CandidateId,
    DistributionId DistributionId,
    Sha256Digest ManifestDigest,
    BuildRecordId BuildRecordId,
    OperationId OperationId,
    PublishOperationId PublishOperationId,
    string ReleaseKey,
    string ExportRoot);

internal sealed record PilotOutcome(VersionOutcome V1, VersionOutcome V2);

internal sealed class PilotScenario
{
    public const string ProductId = "mock.camera-viewer";
    private const string Target = "windows-x64";
    private readonly string _baseRoot;
    private readonly string _pepRoot;
    private readonly string _pilotRoot;
    private readonly FrontendKind _kind;
    private readonly AssetIdentity _releaseIdentity;
    private OpenedDefinition? _currentDefinition;
    private ForgeHost? _host;
    private IPilotFrontend? _frontend;

    private PilotScenario(
        string baseRoot,
        FrontendKind kind,
        AssetIdentity releaseIdentity,
        ForgeHost host,
        IPilotFrontend frontend)
    {
        _baseRoot = baseRoot;
        _pepRoot = Path.Combine(baseRoot, "pep-root");
        _pilotRoot = Path.Combine(baseRoot, "pilot-root");
        _kind = kind;
        _releaseIdentity = releaseIdentity;
        _host = host;
        _frontend = frontend;
    }

    public static async Task<PilotOutcome> RunAsync(FrontendKind kind)
    {
        var baseRoot = Path.Combine(Path.GetTempPath(), "qivision-pep6-d", kind.ToString().ToLowerInvariant() + "-" + Guid.NewGuid().ToString("N"));
        var pepRoot = Path.Combine(baseRoot, "pep-root");
        Directory.CreateDirectory(pepRoot);
        var release = await SeedAssetsAsync(new FileAssetRepository(Path.Combine(pepRoot, "assets")));
        var host = new ForgeHost(Options(pepRoot, "pep6-d-" + kind.ToString().ToLowerInvariant()));
        await host.StartAsync();
        var scenario = new PilotScenario(baseRoot, kind, release, host, CreateFrontend(kind, host.Application));
        try
        {
            var v1 = await scenario.BuildVersionAsync("v1");
            var v2 = await scenario.BuildVersionAsync("v2");
            await scenario.RestartAndAssertOperationalViewsAsync(v1, v2);
            await scenario.DisposeHostAsync();
            Directory.Move(scenario._pepRoot, scenario._pepRoot + ".offline");
            Assert(!Directory.Exists(scenario._pepRoot), "The PEP root remained available to the pilot tools.");
            await scenario.RunOfflineLifecycleAsync(v1, v2);
            await scenario.RunFourCrashWindowsAsync(v1, v2);
            if (kind == FrontendKind.Cli &&
                Environment.GetEnvironmentVariable("QIVISION_PEP6_EXPORT_EVIDENCE_ROOT") is { Length: > 0 } evidenceRoot)
            {
                PreserveExportEvidence(v1.ExportRoot, Path.Combine(evidenceRoot, "export-v1"));
                PreserveExportEvidence(v2.ExportRoot, Path.Combine(evidenceRoot, "export-v2"));
            }
            return new PilotOutcome(v1, v2);
        }
        finally
        {
            await scenario.DisposeHostAsync();
            await DeleteWithRetryAsync(baseRoot);
        }
    }

    private static void PreserveExportEvidence(string source, string destination)
    {
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new InvalidOperationException("PEP-6 export evidence destination already exists: " + destination);
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        }
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    private async Task<VersionOutcome> BuildVersionAsync(string versionLabel)
    {
        var frontend = _frontend ?? throw new InvalidOperationException("Frontend is not available.");
        const string productVersion = "0.1.0";
        var sourcePath = Path.Combine(_baseRoot, "definition-" + versionLabel + ".json");
        var source = await DefinitionBytesAsync(versionLabel);
        await File.WriteAllBytesAsync(sourcePath, source);
        var opened = await frontend.CreateOrSaveAndOpenAsync(
            sourcePath, source, ProductId, productVersion, _currentDefinition?.Summary.SourceRevision,
            (_currentDefinition is null ? "create-" : "save-") + versionLabel);
        _currentDefinition = opened;
        var snapshot = await frontend.GetSnapshotAsync();
        var validation = await frontend.ValidateAsync(opened);
        Assert(validation.InputSemanticDigest == opened.Summary.SemanticDigest && validation.Findings.Count == 0,
            "Validation did not bind to the exact Definition semantic digest.");
        var resolution = await frontend.ResolveAsync(opened, snapshot.SnapshotId);
        Assert(resolution.InputSemanticDigest == opened.Summary.SemanticDigest && resolution.Plan is not null,
            "Resolution did not produce a Plan bound to the exact Definition.");
        var operation = await frontend.DeriveAsync(opened, Target, "derive-" + versionLabel);
        Assert(operation.State == DerivationState.Succeeded, "Derivation did not succeed for " + versionLabel);
        var record = await frontend.GetRecordAsync(operation.BuildRecordId);
        var candidate = record.Candidate?.CandidateId
            ?? throw new InvalidOperationException("Succeeded Record did not contain a Candidate.");
        var releaseKey = "pilot-release-" + versionLabel;
        var publish = await frontend.PublishAsync(candidate, releaseKey, "publish-" + versionLabel);
        Assert(publish.State == PublishState.Succeeded && publish.CommittedBinding?.CandidateId == candidate,
            "Explicit Publish did not produce the exact Candidate binding.");
        var exportRoot = Path.Combine(_baseRoot, "export-" + versionLabel);
        var exported = await frontend.ExportAsync(releaseKey, candidate, exportRoot, "export-" + versionLabel);
        var verified = await new ExportVerifier().VerifyAsync(exportRoot);
        Assert(verified.CandidateId == candidate.Value && verified.DistributionId == exported.DistributionId.Value &&
               verified.PublicationId == exported.PublicationId.Value && verified.ReleaseKey == releaseKey,
            "The exported sidecar did not echo the exact public binding.");
        return new VersionOutcome(
            versionLabel, opened.Summary.SemanticDigest, candidate, exported.DistributionId, exported.DistributionManifestDigest,
            operation.BuildRecordId, operation.OperationId, publish.OperationId, releaseKey, exportRoot);
    }

    private async Task RestartAndAssertOperationalViewsAsync(VersionOutcome v1, VersionOutcome v2)
    {
        await DisposeHostAsync();
        await using (var healthHost = new ForgeHost(Options(_pepRoot, "pep6-d-health-" + _kind)))
        {
            var stopped = await healthHost.GetForgeHealthAsync();
            Assert(stopped.Lifecycle == ForgeHostLifecycle.Stopped &&
                   stopped.StorageChecks.All(item => item.Status == StorageHealthStatus.Healthy),
                "Stopped Host health was not a healthy, side-effect-free snapshot.");
            await healthHost.StartAsync();
            var running = await healthHost.GetForgeHealthAsync();
            Assert(running.Lifecycle == ForgeHostLifecycle.Running && running.Warnings.Count == 0,
                "Restarted Host health did not report a clean running state.");
        }

        _host = new ForgeHost(Options(_pepRoot, "pep6-d-reopen-" + _kind));
        await _host.StartAsync();
        _frontend = CreateFrontend(_kind, _host.Application);
        await _frontend.AssertOperationalViewsAsync([v1, v2], _releaseIdentity);
    }

    private async Task RunOfflineLifecycleAsync(VersionOutcome v1, VersionOutcome v2)
    {
        var sourceCtl = Path.Combine(AppContext.BaseDirectory, "qivision-productctl.exe");
        RequireSuccess(await RunProcessAsync(sourceCtl,
            ["install", "--source", v1.ExportRoot, "--root", _pilotRoot]), "initial install");
        var tools = Path.Combine(_pilotRoot, "tools");
        Directory.CreateDirectory(tools);
        CopyTool("qivision-productctl", tools);
        CopyTool("qivision-product-launcher", tools);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "QiVision.ProductLifecycle.Core.dll"),
            Path.Combine(tools, "QiVision.ProductLifecycle.Core.dll"));
        var ctl = Path.Combine(tools, "qivision-productctl.exe");
        var launcher = Path.Combine(tools, "qivision-product-launcher.exe");

        RequireSuccess(await RunProcessAsync(ctl,
            ["activate", "--product", ProductId, "--distribution", v1.DistributionId.Value]), "activate v1");
        RequireLaunch(await RunProcessAsync(launcher, ["--self-test", "--product", ProductId]), v1, 1);
        RequireSuccess(await RunProcessAsync(ctl, ["install", "--source", v2.ExportRoot]), "install v2");
        RequireSuccess(await RunProcessAsync(ctl,
            ["activate", "--product", ProductId, "--distribution", v2.DistributionId.Value]), "activate v2");
        RequireLaunch(await RunProcessAsync(launcher, ["--self-test", "--product", ProductId]), v2, 2);
        RequireSuccess(await RunProcessAsync(ctl,
            ["rollback", "--product", ProductId, "--distribution", v1.DistributionId.Value]), "rollback v1");
        RequireLaunch(await RunProcessAsync(launcher, ["--self-test", "--product", ProductId]), v1, 3);
        var status = await RunProcessAsync(ctl, ["status", "--product", ProductId]);
        RequireSuccess(status, "status after rollback");
        Assert(status.Output.Contains(v1.DistributionId.Value, StringComparison.Ordinal) &&
               status.Output.Contains("\"Generation\": 3", StringComparison.Ordinal),
            "The durable status did not expose rollback generation 3 and v1 identity.");

        var versions = Path.Combine(_pilotRoot, "products", ProductId, "versions");
        Assert(Directory.Exists(Path.Combine(versions, v1.DistributionId.Value)) &&
               Directory.Exists(Path.Combine(versions, v2.DistributionId.Value)),
            "Activation or rollback deleted an immutable installed version.");
        Assert(!Directory.EnumerateFiles(_pilotRoot, "QiVision.Pep*.dll", SearchOption.AllDirectories).Any(),
            "A PEP assembly leaked into the offline pilot root.");
        var forbidden = Directory.EnumerateFiles(_pilotRoot, "*", SearchOption.AllDirectories)
            .Select(Path.GetFileName)
            .Where(name => name is not null &&
                (name.Contains("product-definition", StringComparison.OrdinalIgnoreCase) ||
                 name.Contains("resolved-product-plan", StringComparison.OrdinalIgnoreCase) ||
                 name.Contains("build-record", StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        Assert(forbidden.Length == 0, "Internal PEP assets leaked into the pilot root: " + string.Join(",", forbidden));
    }

    private async Task RunFourCrashWindowsAsync(VersionOutcome v1, VersionOutcome v2)
    {
        var root = Path.Combine(_baseRoot, "crash-root");
        var installer = await ImmutableProductInstaller.CreateAsync(root);
        await ExpectCrashAsync(() => installer.InstallAsync(
            v1.ExportRoot, crashPoint: InstallCrashPoint.BeforeVersionVisible).AsTask());
        Assert((await installer.ListAsync()).Count == 0, "A pre-visible install crash exposed a half version.");
        _ = await installer.InstallAsync(v1.ExportRoot);
        await ExpectCrashAsync(() => installer.InstallAsync(
            v2.ExportRoot, crashPoint: InstallCrashPoint.AfterVersionVisible).AsTask());
        Assert((await installer.ListAsync()).Count == 2, "A post-visible install crash hid a complete version.");
        _ = await installer.InstallAsync(v2.ExportRoot);

        var activation = await ProductActivationManager.OpenAsync(root);
        _ = await activation.ActivateAsync(ProductId, v1.DistributionId.Value);
        await ExpectCrashAsync(() => activation.ActivateAsync(
            ProductId, v2.DistributionId.Value, crashPoint: ActivationCrashPoint.BeforePointerVisible).AsTask());
        Assert((await activation.GetRequiredActiveAsync(ProductId)).DistributionId == v1.DistributionId.Value,
            "A pre-visible pointer crash displaced the old active version.");
        _ = await activation.ActivateAsync(ProductId, v2.DistributionId.Value);
        await ExpectCrashAsync(() => activation.RollbackAsync(
            ProductId, v1.DistributionId.Value, crashPoint: ActivationCrashPoint.AfterPointerVisible).AsTask());
        var visible = await activation.GetRequiredActiveAsync(ProductId);
        Assert(visible.DistributionId == v1.DistributionId.Value && visible.Generation == 3,
            "A post-visible pointer crash did not converge to the new complete pointer.");
        var replay = await activation.RollbackAsync(ProductId, v1.DistributionId.Value);
        Assert(replay.Replayed && replay.Active.Generation == 3,
            "Crash recovery did not reconstruct the visible activation response without a new generation.");
    }

    private async Task DisposeHostAsync()
    {
        if (_host is null) return;
        await _host.DisposeAsync();
        _host = null;
        _frontend = null;
    }

    private static IPilotFrontend CreateFrontend(FrontendKind kind, IForgeApplication application) => kind switch
    {
        FrontendKind.Cli => new CliPilotFrontend(new ForgeCli(application)),
        FrontendKind.Workbench => new WorkbenchPilotFrontend(
            new WorkbenchForgeGateway(application, AlwaysAvailable.Instance, "pep6-d-workbench")),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static ForgeHostOptions Options(string root, string owner) => new(
        root, owner, 2, 32, TimeSpan.FromMilliseconds(10), 64, TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5));

    private static async Task<byte[]> DefinitionBytesAsync(string versionLabel)
    {
        var bytes = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "fixtures", "product-definition.json"));
        var node = JsonNode.Parse(bytes)?.AsObject() ?? throw new InvalidDataException("Definition fixture is invalid.");
        var identity = node["identity"]?.AsObject() ?? throw new InvalidDataException("Definition identity is absent.");
        identity["product_version"] = "0.1.0";
        identity["display_name"] = "Mock Camera Viewer " + versionLabel;
        return Encoding.UTF8.GetBytes(node.ToJsonString());
    }

    private static async Task<AssetIdentity> SeedAssetsAsync(FileAssetRepository repository)
    {
        var capabilities = new[]
        {
            Capability("cap.device.acquisition.core"), Capability("cap.studio.shell"), Capability("cap.viewer.2d.basic")
        };
        var release = new PlatformReleaseAsset
        {
            PlatformReleaseId = "pep-mock-release-1.0.0+mock.1",
            ConstraintModelVersion = 1,
            Capabilities = capabilities
        };
        var releaseIdentity = await Put(repository, ValidatorAssetKinds.PlatformRelease,
            release.PlatformReleaseId, "1.0.0+mock.1", release);
        foreach (var capability in capabilities)
            _ = await Put(repository, ValidatorAssetKinds.Capability, capability.CapabilityId, capability.Version, capability);
        _ = await Put(repository, ValidatorAssetKinds.Extension, "ext.mock.devices-panel", "0.1.0", new ExtensionAsset
        {
            ExtensionId = "ext.mock.devices-panel",
            Version = "0.1.0",
            CompatibleProducts = [ProductId],
            PlatformReleaseRange = ">=1.0.0 <2.0.0",
            RequiresCapabilities = ["cap.studio.shell"],
            Artifacts = []
        });
        _ = await Put(repository, ValidatorAssetKinds.Template, "tpl.mock.viewer-workspace", "1.0.0", new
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
        _ = await Put(repository, ValidatorAssetKinds.Template, "brand.mock.default", "1.0.0", new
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
        _ = await Put(repository, ValidatorAssetKinds.Feature, "feature.mock.camera-basic", "1.0.0",
            new { feature_id = "feature.mock.camera-basic" });
        return releaseIdentity;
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

    private static async Task<AssetIdentity> Put<T>(FileAssetRepository repository, string kind, string id, string version, T value)
    {
        var bytes = CanonicalJson.Serialize(value);
        var identity = new AssetIdentity(kind, id, version, Sha256Digest.Compute(bytes));
        Assert(await repository.PutImmutableAsync(new AssetSnapshot(identity, bytes), default), "Asset seed failed: " + id);
        return identity;
    }

    private static void CopyTool(string name, string destination)
    {
        foreach (var extension in new[] { ".exe", ".dll", ".deps.json", ".runtimeconfig.json" })
            File.Copy(Path.Combine(AppContext.BaseDirectory, name + extension), Path.Combine(destination, name + extension));
    }

    private static void RequireLaunch(ProcessResult result, VersionOutcome expected, long generation)
    {
        RequireSuccess(result, "launch " + expected.VersionLabel);
        Assert(result.Output.Contains("MOCK_CAMERA_VIEWER_SELF_TEST_PASS", StringComparison.Ordinal) &&
               result.Output.Contains(expected.DistributionId.Value, StringComparison.Ordinal) &&
               result.Output.Contains($"\"Generation\":{generation}", StringComparison.Ordinal),
            "Launcher did not run the exact active version/generation: " + result.Output);
    }

    private static void RequireSuccess(ProcessResult result, string operation) =>
        Assert(result.ExitCode == 0, operation + " failed: " + result.Error + result.Output);

    private static async Task<ProcessResult> RunProcessAsync(string executable, IReadOnlyList<string> arguments)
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
        return new ProcessResult(process.ExitCode, await output, await error);
    }

    private static async Task ExpectCrashAsync(Func<Task> action)
    {
        try { await action(); }
        catch (InjectedLifecycleCrashException) { return; }
        throw new InvalidOperationException("The approved lifecycle crash point did not interrupt the operation.");
    }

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
}

internal interface IPilotFrontend
{
    Task<OpenedDefinition> CreateOrSaveAndOpenAsync(
        string sourcePath, byte[] source, string productId, string version, Sha256Digest? expectedRevision, string key);
    Task<CatalogSnapshot> GetSnapshotAsync();
    Task<ValidationResult> ValidateAsync(OpenedDefinition definition);
    Task<ResolutionResult> ResolveAsync(OpenedDefinition definition, string snapshotId);
    Task<DerivationOperationSnapshot> DeriveAsync(OpenedDefinition definition, string target, string key);
    Task<BuildRecordView> GetRecordAsync(BuildRecordId id);
    Task<PublishOperationSnapshot> PublishAsync(CandidateId candidate, string releaseKey, string key);
    Task<DistributionExportResult> ExportAsync(string releaseKey, CandidateId candidate, string destination, string key);
    Task AssertOperationalViewsAsync(IReadOnlyList<VersionOutcome> versions, AssetIdentity releaseIdentity);
}

internal sealed class CliPilotFrontend(ForgeCli cli) : IPilotFrontend
{
    public async Task<OpenedDefinition> CreateOrSaveAndOpenAsync(
        string sourcePath, byte[] source, string productId, string version, Sha256Digest? expectedRevision, string key)
    {
        _ = source;
        _ = expectedRevision is null
            ? RequireCli<DefinitionSaveResult>(await cli.ExecuteAsync([
                "definition", "create", sourcePath, "--actor", "pep6-d-cli", "--idempotency", key]))
            : RequireCli<DefinitionSaveResult>(await cli.ExecuteAsync([
                "definition", "save", productId, version, sourcePath, "--expected", expectedRevision.Value.Tagged,
                "--actor", "pep6-d-cli", "--idempotency", key]));
        return RequireCli<OpenedDefinition>(await cli.ExecuteAsync(["definition", "open", productId, version]));
    }

    public async Task<CatalogSnapshot> GetSnapshotAsync() =>
        RequireCli<CatalogSnapshot>(await cli.ExecuteAsync(["catalog", "snapshot"]));

    public async Task<ValidationResult> ValidateAsync(OpenedDefinition definition) =>
        RequireCli<ValidationResult>(await cli.ExecuteAsync([
            "analyze", "validate", definition.Summary.ProductId, definition.Summary.ProductVersion]));

    public async Task<ResolutionResult> ResolveAsync(OpenedDefinition definition, string snapshotId) =>
        RequireCli<ResolutionResult>(await cli.ExecuteAsync([
            "analyze", "resolve", definition.Summary.ProductId, definition.Summary.ProductVersion,
            "--catalog-snapshot", snapshotId]));

    public async Task<DerivationOperationSnapshot> DeriveAsync(OpenedDefinition definition, string target, string key) =>
        RequireCli<DerivationOperationSnapshot>(await cli.ExecuteAsync([
            "derive", "start", definition.Summary.ProductId, definition.Summary.ProductVersion,
            "--expected", definition.Summary.SourceRevision.Tagged, "--target", target,
            "--actor", "pep6-d-cli", "--idempotency", key]));

    public async Task<BuildRecordView> GetRecordAsync(BuildRecordId id) =>
        RequireCli<BuildRecordView>(await cli.ExecuteAsync(["record", "get", id.Value]));

    public async Task<PublishOperationSnapshot> PublishAsync(CandidateId candidate, string releaseKey, string key)
    {
        var accepted = RequireCli<PublishAccepted>(await cli.ExecuteAsync([
            "publish", "start", candidate.Value, releaseKey, "--actor", "pep6-d-cli", "--idempotency", key]));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var value = RequireCli<PublishOperationSnapshot>(await cli.ExecuteAsync(
                ["publish", "status", accepted.OperationId.ToString()], timeout.Token));
            if (value.State is PublishState.Succeeded or PublishState.Failed) return value;
            await Task.Delay(20, timeout.Token);
        }
    }

    public async Task<DistributionExportResult> ExportAsync(string releaseKey, CandidateId candidate, string destination, string key) =>
        RequireCli<DistributionExportResult>(await cli.ExecuteAsync([
            "distribution", "export", releaseKey, "--candidate", candidate.Value, "--destination", destination,
            "--actor", "pep6-d-cli", "--idempotency", key]));

    public async Task AssertOperationalViewsAsync(IReadOnlyList<VersionOutcome> versions, AssetIdentity releaseIdentity)
    {
        var derivations = RequireCli<Page<DerivationOperationView>>(await cli.ExecuteAsync([
            "derive", "list", "--page-size", "64"]));
        Assert(versions.All(version => derivations.Items.Any(item => item.OperationId == version.OperationId)),
            "CLI restart did not rediscover all Derivation Operations.");
        var publishes = RequireCli<Page<PublishOperationSnapshot>>(await cli.ExecuteAsync([
            "publish", "list", "--page-size", "64"]));
        Assert(versions.All(version => publishes.Items.Any(item => item.OperationId == version.PublishOperationId)),
            "CLI restart did not rediscover all Publish Operations.");
        foreach (var version in versions)
        {
            var plan = RequireCli<ResolvedPlanView>(await cli.ExecuteAsync(["plan", "get", version.BuildRecordId.Value]));
            Assert(plan.DefinitionSemanticDigest == version.DefinitionSemanticDigest,
                "CLI Plan view semantic binding drifted after restart.");
        }
        var snapshot = await GetSnapshotAsync();
        var index = RequireCli<ReleaseCapabilityIndexView>(await cli.ExecuteAsync([
            "release", "capabilities", releaseIdentity.Id, releaseIdentity.Version, releaseIdentity.Digest.Tagged,
            "--catalog-snapshot", snapshot.SnapshotId]));
        Assert(index.Capabilities.Count == 3, "CLI Release capability index is incomplete.");
    }
}

internal sealed class WorkbenchPilotFrontend(IWorkbenchGateway gateway) : IPilotFrontend
{
    public async Task<OpenedDefinition> CreateOrSaveAndOpenAsync(
        string sourcePath, byte[] source, string productId, string version, Sha256Digest? expectedRevision, string key)
    {
        _ = sourcePath;
        _ = expectedRevision is null
            ? RequireGateway(await gateway.CreateDefinitionAsync(source, key, default))
            : RequireGateway(await gateway.SaveDefinitionAsync(
                new DefinitionIdentity(productId, version), source, expectedRevision.Value, key, default));
        return RequireGateway(await gateway.OpenDefinitionAsync(productId, version, default));
    }

    public async Task<CatalogSnapshot> GetSnapshotAsync() => RequireGateway(await gateway.GetCatalogSnapshotAsync(default));
    public async Task<ValidationResult> ValidateAsync(OpenedDefinition definition) =>
        RequireGateway(await gateway.ValidateDefinitionAsync(definition, default));
    public async Task<ResolutionResult> ResolveAsync(OpenedDefinition definition, string snapshotId) =>
        RequireGateway(await gateway.ResolveDefinitionAsync(definition, snapshotId, default));

    public async Task<DerivationOperationSnapshot> DeriveAsync(OpenedDefinition definition, string target, string key)
    {
        var accepted = RequireGateway(await gateway.StartDerivationAsync(
            new DefinitionIdentity(definition.Summary.ProductId, definition.Summary.ProductVersion),
            definition.Summary.SourceRevision, target, key, default));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (true)
        {
            var value = RequireGateway(await gateway.GetOperationAsync(accepted.OperationId, timeout.Token));
            if (value.State.IsTerminal()) return value;
            await Task.Delay(20, timeout.Token);
        }
    }

    public async Task<BuildRecordView> GetRecordAsync(BuildRecordId id) =>
        RequireGateway(await gateway.GetBuildRecordAsync(id, default));

    public async Task<PublishOperationSnapshot> PublishAsync(CandidateId candidate, string releaseKey, string key)
    {
        var accepted = RequireGateway(await gateway.PublishCandidateAsync(candidate, releaseKey, key, default));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var value = RequireGateway(await gateway.GetPublishOperationAsync(accepted.OperationId, timeout.Token));
            if (value.State is PublishState.Succeeded or PublishState.Failed) return value;
            await Task.Delay(20, timeout.Token);
        }
    }

    public async Task<DistributionExportResult> ExportAsync(string releaseKey, CandidateId candidate, string destination, string key) =>
        RequireGateway(await gateway.ExportDistributionAsync(releaseKey, candidate, destination, key, default));

    public async Task AssertOperationalViewsAsync(IReadOnlyList<VersionOutcome> versions, AssetIdentity releaseIdentity)
    {
        var derivations = RequireGateway(await gateway.ListDerivationOperationsAsync(null, null, 64, default));
        Assert(versions.All(version => derivations.Items.Any(item => item.OperationId == version.OperationId)),
            "Workbench restart did not rediscover all Derivation Operations.");
        var publishes = RequireGateway(await gateway.ListPublishOperationsAsync(null, null, null, null, null, 64, default));
        Assert(versions.All(version => publishes.Items.Any(item => item.OperationId == version.PublishOperationId)),
            "Workbench restart did not rediscover all Publish Operations.");
        foreach (var version in versions)
        {
            var plan = RequireGateway(await gateway.GetResolvedPlanViewAsync(version.BuildRecordId, default));
            Assert(plan.DefinitionSemanticDigest == version.DefinitionSemanticDigest,
                "Workbench Plan view semantic binding drifted after restart.");
        }
        var snapshot = await GetSnapshotAsync();
        var index = RequireGateway(await gateway.GetReleaseCapabilityIndexAsync(snapshot.SnapshotId, releaseIdentity, default));
        Assert(index.Capabilities.Count == 3, "Workbench Release capability index is incomplete.");
    }
}

internal sealed class AlwaysAvailable : IHostAvailability
{
    public static AlwaysAvailable Instance { get; } = new();
    public bool IsAvailable => true;
    public string? UnavailableReason => null;
}

internal sealed record ProcessResult(int ExitCode, string Output, string Error);

internal static class Checks
{
    public static T RequireCli<T>(CliExecution execution) => execution.Response.Value is T value
        ? value
        : throw new InvalidOperationException($"CLI {execution.Response.Disposition}: {execution.Response.Error?.Code} {execution.Response.Error?.Message}");

    public static T RequireGateway<T>(GatewayResult<T> result) => result.HasValue
        ? result.Value!
        : throw new InvalidOperationException($"Workbench {result.Outcome}: {result.Error?.Code} {result.Error?.Message}");

    public static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
