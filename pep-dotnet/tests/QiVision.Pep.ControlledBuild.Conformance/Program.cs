using System.Text;
using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Application;
using QiVision.Pep.ControlledBuild;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Storage;

var scenarios = new (string Name, Func<Task> Run)[]
{
    ("machine_contract_vectors_are_closed", ContractVectorsAsync),
    ("real_child_process_is_deterministic_and_provenanced", RealBuildAsync),
    ("source_mutation_changes_input_and_compiled_subject", MutationAsync),
    ("undeclared_and_reparse_inputs_fail_closed", InputBoundaryAsync),
    ("profile_toolchain_and_request_are_fixed", ProfileBoundaryAsync),
    ("cancellation_kills_the_controlled_process_tree", CancellationAsync),
    ("recovered_handle_can_terminate_an_orphan", RecoveryAsync)
    ,("forge_host_uses_v2_binding_and_real_adapter", HostIntegrationAsync)
};
var passed = 0;
foreach (var scenario in scenarios)
{
    try { await scenario.Run(); Console.WriteLine("PASS " + scenario.Name); passed++; }
    catch (Exception exception) { Console.WriteLine("FAIL " + scenario.Name + ": " + exception); }
}
Console.WriteLine($"TOTAL={scenarios.Length} PASSED={passed} FAILED={scenarios.Length - passed}");
return passed == scenarios.Length ? 0 : 1;

static Task ContractVectorsAsync()
{
    var contracts = Path.Combine(AppContext.BaseDirectory, "contracts");
    Assert(ControlledBuildContractValidator.ValidateInput(File.ReadAllBytes(Path.Combine(contracts, "build-input", "v1", "vectors", "valid", "reference-product.json"))), "Valid Build Input vector was rejected.");
    Assert(!ControlledBuildContractValidator.ValidateInput(File.ReadAllBytes(Path.Combine(contracts, "build-input", "v1", "vectors", "invalid", "path-traversal.json"))), "Path traversal Build Input vector was accepted.");
    Assert(!ControlledBuildContractValidator.ValidateInput(File.ReadAllBytes(Path.Combine(contracts, "build-input", "v1", "vectors", "invalid", "case-collision.json"))), "Case-colliding Build Input vector was accepted.");
    Assert(ControlledBuildContractValidator.ValidateProfile(File.ReadAllBytes(Path.Combine(contracts, "build-profile", "v1", "vectors", "valid", "reference-dotnet.json"))), "Valid Build Profile vector was rejected.");
    Assert(!ControlledBuildContractValidator.ValidateProfile(File.ReadAllBytes(Path.Combine(contracts, "build-profile", "v1", "vectors", "invalid", "network-enabled.json"))), "Network-enabled Build Profile vector was accepted.");
    Assert(!ControlledBuildContractValidator.ValidateProfile(File.ReadAllBytes(Path.Combine(contracts, "build-profile", "v1", "vectors", "invalid", "arbitrary-adapter.json"))), "Arbitrary adapter Build Profile vector was accepted.");
    Assert(ControlledBuildContractValidator.ValidateRequest(File.ReadAllBytes(Path.Combine(contracts, "build-execution-request", "v2", "vectors", "valid", "reference-build.json"))), "Valid Build Execution Request v2 was rejected.");
    Assert(!ControlledBuildContractValidator.ValidateRequest(File.ReadAllBytes(Path.Combine(contracts, "build-execution-request", "v2", "vectors", "invalid", "arbitrary-command.json"))), "Arbitrary command entered Build Execution Request v2.");
    Assert(!ControlledBuildContractValidator.ValidateRequest(File.ReadAllBytes(Path.Combine(contracts, "build-execution-request", "v2", "vectors", "invalid", "host-path.json"))), "Host path entered Build Execution Request v2.");
    return Task.CompletedTask;
}

static async Task RealBuildAsync()
{
    await using var fixture = await Fixture.CreateAsync();
    var first = await fixture.BuildAsync(OperationId.New());
    var second = await fixture.BuildAsync(OperationId.New());
    Assert(first.ExitCode == 0 && second.ExitCode == 0, "Real child build did not succeed.");
    var firstProduct = first.Outputs.Where(item => item.RelativePath.Value.StartsWith("bin/", StringComparison.Ordinal)).ToArray();
    var secondProduct = second.Outputs.Where(item => item.RelativePath.Value.StartsWith("bin/", StringComparison.Ordinal)).ToArray();
    Assert(firstProduct.SequenceEqual(secondProduct), "Independent workspaces did not produce byte-identical subjects.");
    Assert(firstProduct.Length == 5, "Reference Product output closure is not exactly five files.");
    var evidence = first.Outputs.Single(item => item.RelativePath.Value == "evidence/build-provenance.json");
    var stored = await fixture.Staging.ReadVerifiedAsync(fixture.LastOperation, evidence.RelativePath, default);
    using var document = JsonDocument.Parse(stored!.Bytes);
    Assert(document.RootElement.GetProperty("schema").GetString() == "qivision.build-provenance/v1", "Provenance schema is wrong.");
    Assert(document.RootElement.GetProperty("invocation").GetProperty("build_input_digest").GetString() == fixture.Input.Digest.Tagged, "Provenance lost Build Input identity.");
    Assert(!document.RootElement.GetProperty("inherited_environment").GetBoolean(), "Build inherited host environment.");
    Assert(document.RootElement.GetProperty("network_policy").GetString() == "disabled", "Network policy is not disabled.");
}

static async Task MutationAsync()
{
    await using var fixture = await Fixture.CreateAsync();
    var baseline = await fixture.BuildAsync(OperationId.New());
    var source = Path.Combine(fixture.Root, "mutated-source");
    CopyDirectory(fixture.Source, source);
    await File.AppendAllTextAsync(Path.Combine(source, "Program.cs"), "\n// mutation changes compiled source\n");
    var mutatedInput = await fixture.Store.CaptureInputAsync("qivision.reference-product", "reference-v2", source, Fixture.SourceFiles);
    Assert(mutatedInput.Digest != fixture.Input.Digest, "Source mutation did not change Build Input identity.");
    var mutated = await fixture.BuildAsync(OperationId.New(), mutatedInput);
    var baselineDll = baseline.Outputs.Single(item => item.RelativePath.Value.EndsWith(".dll", StringComparison.Ordinal));
    var mutatedDll = mutated.Outputs.Single(item => item.RelativePath.Value.EndsWith(".dll", StringComparison.Ordinal));
    Assert(baselineDll.Artifact.Digest != mutatedDll.Artifact.Digest, "Source mutation did not change compiled DLL subject.");
}

static async Task InputBoundaryAsync()
{
    await using var fixture = await Fixture.CreateAsync();
    var extra = Path.Combine(fixture.Root, "extra-source");
    CopyDirectory(fixture.Source, extra);
    await File.WriteAllTextAsync(Path.Combine(extra, "unexpected.cmd"), "not allowed");
    await ExpectCodeAsync(ControlledBuildErrorCodes.IntegrityFailure, () => fixture.Store.CaptureInputAsync("qivision.reference-product", "extra", extra, Fixture.SourceFiles).AsTask());

    await ExpectCodeAsync(
        ControlledBuildErrorCodes.IntegrityFailure,
        () => Task.Run(() => ControlledBuildPathSafety.RejectAttributes(FileAttributes.Normal | FileAttributes.ReparsePoint)));
}

static async Task ProfileBoundaryAsync()
{
    await using var fixture = await Fixture.CreateAsync();
    var info = fixture.Adapter.CreateStartInfo(fixture.Profile, Path.Combine(fixture.Root, "inspection"), Path.Combine(fixture.Root, "inspection", "publish"));
    Assert(!info.UseShellExecute && info.FileName.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase), "Adapter is not fixed to direct dotnet execution.");
    Assert(!info.ArgumentList.Any(argument => argument.Contains("cmd", StringComparison.OrdinalIgnoreCase) || argument.Contains("powershell", StringComparison.OrdinalIgnoreCase)), "Adapter introduced a shell.");
    Assert(info.Environment.Keys.Order(StringComparer.Ordinal).SequenceEqual(FixedDotnetBuildToolAdapter.RequiredEnvironment), "Adapter inherited or invented environment names.");
    Assert(info.ArgumentList.All(argument => !argument.StartsWith("http", StringComparison.OrdinalIgnoreCase)), "Adapter introduced a network source.");

    using var node = JsonDocument.Parse(fixture.Profile.CanonicalDocument);
    var root = JsonSerializer.Deserialize<Dictionary<string, object?>>(fixture.Profile.CanonicalDocument.Span)!;
    _ = root;
    var wrong = CanonicalJson.Serialize(new
    {
        schema = "qivision.build-profile/v1",
        profile_id = "qivision.reference-dotnet-fdd",
        profile_version = "1.0.0",
        target = "windows-x64",
        adapter = new { adapter_id = "qivision.controlled-dotnet-publish", adapter_version = "1.0.0" },
        toolchain = new { family = "dotnet-sdk", version = fixture.Profile.ToolchainVersion, executable_digest = "sha256:" + new string('0', 64) },
        project_path = "QiVision.ReferenceProduct.csproj",
        network_policy = "disabled",
        environment_allowlist = FixedDotnetBuildToolAdapter.RequiredEnvironment,
        outputs = fixture.Profile.Outputs.Select(output => new { path = output.Path.Value, media_type = output.MediaType }).ToArray()
    });
    var wrongProfile = await fixture.Store.PutProfileAsync(wrong);
    await ExpectCodeAsync(ControlledBuildErrorCodes.IntegrityFailure, () => fixture.BuildAsync(OperationId.New(), fixture.Input, wrongProfile));

    var validRequest = fixture.Request(OperationId.New(), fixture.Input, fixture.Profile);
    using var requestDoc = JsonDocument.Parse(validRequest);
    var command = validRequest.TrimEnd('}') + ",\"command\":\"cmd /c arbitrary\"}";
    await ExpectCodeAsync(ControlledBuildErrorCodes.InvalidRequest, () => fixture.Executor.StartAsync(command, default).AsTask());
}

static async Task CancellationAsync()
{
    await using var fixture = await Fixture.CreateAsync();
    var operation = OperationId.New();
    var handle = await fixture.Executor.StartAsync(fixture.Request(operation, fixture.Input, fixture.Profile), default);
    await fixture.Executor.RequestCancelAsync(handle, default);
    var result = await fixture.Executor.GetResultAsync(handle, default);
    Assert(result?.ExitCode == 130, "Canceled build did not return the fixed cancellation exit code.");
    Assert(await fixture.Executor.ConfirmExitedAsync(handle, default), "Canceled controlled process tree is still alive.");
}

static async Task RecoveryAsync()
{
    await using var fixture = await Fixture.CreateAsync();
    var operation = OperationId.New();
    var handle = await fixture.Executor.StartAsync(fixture.Request(operation, fixture.Input, fixture.Profile), default);
    Assert(!await fixture.Executor.ConfirmExitedAsync(handle, default), "Recovery fixture exited before the recovery path could observe it.");
    await using var recovered = new ControlledBuildExecutor(fixture.Store, fixture.Adapter, fixture.Staging, Path.Combine(fixture.Root, "recovered-workspaces"), TimeSpan.FromSeconds(2));
    await recovered.RequestCancelAsync(handle, default);
    Assert(await recovered.ConfirmExitedAsync(handle, default), "Recovered exact process identity was not terminated.");
}

static async Task HostIntegrationAsync()
{
    await using var fixture = await Fixture.CreateAsync();
    var pepRoot = Path.Combine(fixture.Root, "pep-host");
    var failures = new List<string>();
    var options = new ForgeHostOptions(
        pepRoot, "pep7-b2-host", 1, 8, TimeSpan.FromMilliseconds(10), 16,
        TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5))
    {
        ControlledBuild = new ControlledBuildHostConfiguration(
            fixture.Store, fixture.Adapter, fixture.Input.Digest, fixture.Profile.Digest, Path.Combine(fixture.Root, "host-workspaces")),
        DerivationFailureObserver = (operation, exception) => failures.Add(operation + ":" + exception.Message),
        RecoveryFailureObserver = exception => failures.Add("recovery:" + exception.Message)
    };
    await using var host = new ForgeHost(options);
    _ = await host.InstallBundledSampleCatalogAsync();
    var create = await host.Application.CreateDefinitionAsync(new CommandEnvelope<CreateDefinitionCommand>(
        "pep7-b2-create", "pep7-b2-conformance", DateTimeOffset.UtcNow,
        new CreateDefinitionCommand(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "product-definition.json"))),
        IdempotencyKey: "pep7-b2-create"), default);
    Assert(create.Disposition == ResponseDisposition.Completed, "Controlled Host definition seed failed.");
    var opened = await host.Application.OpenDefinitionAsync(new(new DefinitionIdentity("mock.camera-viewer", "0.1.0")), default);
    Assert(opened.Value is not null, "Controlled Host could not reopen the Definition.");
    await host.StartAsync();
    var accepted = await host.Application.StartDerivationAsync(new CommandEnvelope<StartDerivationCommand>(
        "pep7-b2-start", "pep7-b2-conformance", DateTimeOffset.UtcNow,
        new StartDerivationCommand(
            new DefinitionIdentity(opened.Value!.Summary.ProductId, opened.Value.Summary.ProductVersion),
            opened.Value.Summary.SourceRevision,
            "windows-x64"),
        IdempotencyKey: "pep7-b2-start"), default);
    Assert(accepted.Value is not null, "Controlled Host did not accept derivation.");
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
    DerivationOperationSnapshot? terminal = null;
    while (!timeout.IsCancellationRequested)
    {
        var response = await host.Application.GetOperationAsync(new(accepted.Value!.OperationId), timeout.Token);
        if (response.Value?.State.IsTerminal() == true) { terminal = response.Value; break; }
        await Task.Delay(20, timeout.Token);
    }
    Assert(terminal?.State == DerivationState.Succeeded, "Controlled Host derivation did not succeed: " + string.Join(" | ", failures));
    var record = await host.Application.GetBuildRecordAsync(new(accepted.Value!.BuildRecordId), default);
    Assert(record.Value?.Outputs.Any(item => item.Path == "bin/QiVision.ReferenceProduct.exe") == true,
        "Host did not carry the real Reference Product output into the public Build Record.");
}

static async Task ExpectCodeAsync(string code, Func<Task> action)
{
    try { await action(); }
    catch (ControlledBuildException exception) when (exception.Code == code) { return; }
    throw new InvalidOperationException("Expected controlled build error " + code);
}

static void Assert(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
static void CopyDirectory(string source, string destination)
{
    Directory.CreateDirectory(destination);
    foreach (var file in Directory.EnumerateFiles(source)) File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
}

file sealed class Fixture : IAsyncDisposable
{
    public static readonly IReadOnlyDictionary<string, string> SourceFiles = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Program.cs"] = "text/x-csharp",
        ["QiVision.ReferenceProduct.csproj"] = "application/xml"
    };
    private Fixture(string root, string source, FileBuildContractStore store, FixedDotnetBuildToolAdapter adapter, FileStagingArtifactStore staging, ControlledBuildExecutor executor, StoredBuildInput input, StoredBuildProfile profile)
    { Root = root; Source = source; Store = store; Adapter = adapter; Staging = staging; Executor = executor; Input = input; Profile = profile; }
    public string Root { get; }
    public string Source { get; }
    public FileBuildContractStore Store { get; }
    public FixedDotnetBuildToolAdapter Adapter { get; }
    public FileStagingArtifactStore Staging { get; }
    public ControlledBuildExecutor Executor { get; }
    public StoredBuildInput Input { get; }
    public StoredBuildProfile Profile { get; }
    public OperationId LastOperation { get; private set; }

    public static async Task<Fixture> CreateAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "qivision-pep7-b2-" + Guid.NewGuid().ToString("N"));
        var source = Path.Combine(root, "source");
        CopyDirectory(Path.Combine(AppContext.BaseDirectory, "reference-product"), source);
        var store = new FileBuildContractStore(Path.Combine(root, "contracts"));
        var dotnet = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
        var adapter = new FixedDotnetBuildToolAdapter(dotnet);
        var input = await store.CaptureInputAsync("qivision.reference-product", "reference-v1", source, SourceFiles);
        var profile = await store.PutProfileAsync(await adapter.CreateReferenceProfileAsync());
        var staging = new FileStagingArtifactStore(Path.Combine(root, "staging"));
        var executor = new ControlledBuildExecutor(store, adapter, staging, Path.Combine(root, "workspaces"), TimeSpan.FromSeconds(2));
        return new Fixture(root, source, store, adapter, staging, executor, input, profile);
    }

    public async Task<BuildExecutionResult> BuildAsync(OperationId operation, StoredBuildInput? input = null, StoredBuildProfile? profile = null)
    {
        LastOperation = operation;
        var handle = await Executor.StartAsync(Request(operation, input ?? Input, profile ?? Profile), default);
        var result = await Executor.GetResultAsync(handle, default) ?? throw new InvalidOperationException("Build returned no terminal result.");
        if (result.ExitCode != 0)
        {
            var error = await Staging.ReadVerifiedAsync(operation, new CanonicalRelativePath("logs/build.stderr.log"), default);
            var output = await Staging.ReadVerifiedAsync(operation, new CanonicalRelativePath("logs/build.stdout.log"), default);
            var errorText = error is null ? "<missing stderr>" : Encoding.UTF8.GetString(error.Bytes.Span);
            var outputText = output is null ? "<missing stdout>" : Encoding.UTF8.GetString(output.Bytes.Span);
            throw new InvalidOperationException($"Controlled child build failed with exit {result.ExitCode}: stdout={outputText} stderr={errorText}");
        }
        return result;
    }

    public string Request(OperationId operation, StoredBuildInput input, StoredBuildProfile profile)
    {
        var plan = Sha256Digest.ComputeUtf8("pep7-b2-plan");
        return Encoding.UTF8.GetString(CanonicalJson.Serialize(new
        {
            schema = "qivision.build-execution-request/v2",
            operation_id = operation.ToString(),
            build_record_id = "br-pep7-b2-" + operation.Value.ToString("N"),
            plan_ref = new { uri = "pep://plans/" + plan.Tagged, projection = "pep.plan-core/v1", digest = plan.Tagged },
            target = "windows-x64",
            staging_scope_id = operation.ToString(),
            build_input_ref = new { uri = "pep://build-inputs/" + input.Digest.Tagged, projection = "qivision.build-input/v1", digest = input.Digest.Tagged },
            build_profile_ref = new { uri = "pep://build-profiles/" + profile.Digest.Tagged, projection = "qivision.build-profile/v1", digest = profile.Digest.Tagged }
        }));
    }

    public async ValueTask DisposeAsync()
    {
        await Executor.DisposeAsync();
        try { Directory.Delete(Root, true); } catch (IOException) { }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source)) File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
    }
}
