using System.Reflection;
using System.Text.Json;
using QiVision.Pep.Application;
using QiVision.Pep.Cli;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

var tests = new (string Name, Func<Task> Run)[]
{
    ("all_application_api_operations_are_reachable", AllApplicationApiOperationsAreReachable),
    ("resolve_requires_explicit_snapshot_and_never_fetches_current", ResolveRequiresExplicitSnapshotAndNeverFetchesCurrent),
    ("mutations_require_actor_and_idempotency", MutationsRequireActorAndIdempotency),
    ("derive_start_waits_for_a_durable_terminal_operation", DeriveStartWaitsForADurableTerminalOperation),
    ("human_and_json_render_the_same_response", HumanAndJsonRenderTheSameResponse),
    ("exit_codes_use_only_disposition_category_and_terminal_state", ExitCodesUseOnlyDispositionCategoryAndTerminalState),
    ("global_invocation_is_explicit_and_help_is_host_free", GlobalInvocationIsExplicitAndHelpIsHostFree),
    ("real_host_reopens_the_same_persisted_definition", RealHostReopensTheSamePersistedDefinition),
    ("cli_reference_graph_has_no_module_store_or_spike_dependency", CliReferenceGraphHasNoModuleStoreOrSpikeDependency)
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
        failures.Add($"FAIL {name}: {exception.GetType().Name}: {exception.Message}");
        Console.Error.WriteLine(failures[^1]);
        Console.Error.WriteLine(exception);
    }
}
Console.WriteLine($"RESULT {tests.Length - failures.Count}/{tests.Length} PASS");
return failures.Count == 0 ? 0 : 1;

static async Task AllApplicationApiOperationsAreReachable()
{
    var (application, proxy) = RecordingApplication.Create();
    var cli = new ForgeCli(application);
    var source = Path.GetTempFileName();
    await File.WriteAllTextAsync(source, "{}");
    var hex = new string('0', 64);
    var op = "op-00000000-0000-0000-0000-000000000001";
    var pubop = "pubop-00000000-0000-0000-0000-000000000002";
    try
    {
        string[][] commands =
        [
            ["definition", "list"],
            ["definition", "open", "p", "1.0.0"],
            ["definition", "create", source, "--actor", "tester", "--idempotency", "create"],
            ["definition", "save", "p", "1.0.0", source, "--expected", "sha256:" + hex, "--actor", "tester", "--idempotency", "save"],
            ["catalog", "list", "capability"],
            ["catalog", "get", "capability", "cap.a", "1.0.0", "sha256:" + hex],
            ["catalog", "snapshot"],
            ["analyze", "validate", "p", "1.0.0"],
            ["analyze", "resolve", "p", "1.0.0", "--catalog-snapshot", "catalog-sha256-" + hex],
            ["derive", "start", "p", "1.0.0", "--expected", "sha256:" + hex, "--target", "windows-x64", "--actor", "tester", "--idempotency", "derive"],
            ["derive", "cancel", op, "--actor", "tester", "--idempotency", "cancel"],
            ["derive", "status", op],
            ["derive", "list", "--state", "succeeded"],
            ["operation", "events", "derivation", op],
            ["record", "get", "br-sha256-" + hex],
            ["plan", "get", "br-sha256-" + hex],
            ["provenance", "lookup", "candidate-sha256-" + hex],
            ["artifact", "list", op, "--stage", "seal_candidate"],
            ["candidate", "get", "candidate-sha256-" + hex],
            ["manifest", "preview", "candidate-sha256-" + hex],
            ["publish", "start", "candidate-sha256-" + hex, "release-a", "--actor", "tester", "--idempotency", "publish"],
            ["publish", "status", pubop],
            ["publish", "list", "--candidate", "candidate-sha256-" + hex],
            ["release", "capabilities", "release-a", "1.0.0", "sha256:" + hex,
                "--catalog-snapshot", "catalog-sha256-" + hex],
            ["distribution", "list"],
            ["distribution", "export", "release-a", "--candidate", "candidate-sha256-" + hex,
                "--destination", Path.Combine(Path.GetTempPath(), "pep-cli-export-map"),
                "--actor", "tester", "--idempotency", "export"]
        ];

        foreach (var command in commands)
        {
            _ = await cli.ExecuteAsync(command);
        }
        var composerOperations = new HashSet<string>(StringComparer.Ordinal)
        {
            nameof(IForgeApplication.GetProductCatalogSnapshotAsync),
            nameof(IForgeApplication.ListProductComponentsAsync),
            nameof(IForgeApplication.OpenProductAssemblyAsync),
            nameof(IForgeApplication.ValidateProductAssemblyAsync),
            nameof(IForgeApplication.ResolveProductAssemblyAsync),
            nameof(IForgeApplication.SaveProductAssemblyAsync)
        };
        var applicationOperations = typeof(IForgeApplication).GetMethods()
            .Select(method => method.Name)
            .ToHashSet(StringComparer.Ordinal);
        Assert(composerOperations.IsSubsetOf(applicationOperations),
            "The approved Product Assembly Composer API boundary is incomplete.");
        var expected = applicationOperations.Except(composerOperations, StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);
        var actual = proxy.Calls.ToHashSet(StringComparer.Ordinal);
        Assert(expected.SetEquals(actual), "Established CLI API coverage mismatch. Missing: " + string.Join(',', expected.Except(actual)));
        Assert(!actual.Overlaps(composerOperations),
            "PEP8-B exposed Product Assembly Composer operations through the CLI before PEP8-C.");
    }
    finally
    {
        File.Delete(source);
    }
}

static async Task ResolveRequiresExplicitSnapshotAndNeverFetchesCurrent()
{
    var (application, proxy) = RecordingApplication.Create();
    var cli = new ForgeCli(application);
    await AssertThrowsAsync<CliUsageException>(() => cli.ExecuteAsync(["analyze", "resolve", "p", "1.0.0"]).AsTask());
    Assert(proxy.Calls.Count == 0, "Resolve touched the API before rejecting a missing explicit snapshot.");
    _ = await cli.ExecuteAsync(["analyze", "resolve", "p", "1.0.0", "--catalog-snapshot", "catalog-sha256-x"]);
    Assert(proxy.Calls.SequenceEqual(["OpenDefinitionAsync", "ResolveDefinitionAsync"]),
        "Resolve fetched an implicit current snapshot or called an unexpected API.");
}

static async Task MutationsRequireActorAndIdempotency()
{
    var (application, proxy) = RecordingApplication.Create();
    var cli = new ForgeCli(application);
    await AssertThrowsAsync<CliUsageException>(() => cli.ExecuteAsync([
        "publish", "start", "candidate-sha256-x", "release-a", "--actor", "tester"]).AsTask());
    Assert(proxy.Calls.Count == 0, "Invalid mutation reached the API without an idempotency key.");
}

static async Task DeriveStartWaitsForADurableTerminalOperation()
{
    var (application, proxy) = RecordingApplication.Create();
    var cli = new ForgeCli(application);
    var result = await cli.ExecuteAsync([
        "derive", "start", "p", "1.0.0", "--expected", "sha256:" + new string('0', 64),
        "--target", "windows-x64", "--actor", "tester", "--idempotency", "derive"]);
    Assert(proxy.Calls.SequenceEqual(["StartDerivationAsync", "GetOperationAsync"]),
        "Derivation start did not remain attached through the durable terminal observation.");
    Assert(result.Response.Value is DerivationOperationSnapshot { State: DerivationState.Succeeded },
        "Derivation start returned before the durable Operation became terminal.");
}

static async Task HumanAndJsonRenderTheSameResponse()
{
    var digest = new Sha256Digest(new string('a', 64));
    var response = new CliResponse(
        ResponseDisposition.Completed,
        new CatalogSnapshot("catalog-sha256-" + digest.Hex, new CanonicalDocument("pep.catalog-snapshot/v1", digest, "{}"u8.ToArray())),
        null);
    using var machine = new StringWriter();
    using var human = new StringWriter();
    await CliRenderer.WriteAsync(response, true, machine);
    await CliRenderer.WriteAsync(response, false, human);
    using var document = JsonDocument.Parse(machine.ToString());
    Assert(document.RootElement.GetProperty("disposition").GetString() == "completed", "Machine output lost disposition.");
    Assert(document.RootElement.GetProperty("value").GetProperty("snapshot_id").GetString() == "catalog-sha256-" + digest.Hex,
        "Machine output did not serialize the response value.");
    Assert(human.ToString().Contains("catalog-sha256-" + digest.Hex, StringComparison.Ordinal),
        "Human output did not render the same response value.");
}

static Task ExitCodesUseOnlyDispositionCategoryAndTerminalState()
{
    var error = new PepError("PEP.SCHEMA.INVALID", PepErrorCategory.Validation, "F-MODEL", "x", "arbitrary", PepRetryability.Never, []);
    Assert(CliExecution.From(ResponseEnvelope<string>.Rejected(error)).ExitCode == CliExitCodes.Usage, "Validation category exit code drifted.");
    Assert(CliExecution.From(ResponseEnvelope<string>.Rejected(error with { Category = PepErrorCategory.Conflict, Message = "different" })).ExitCode == CliExitCodes.BusinessFailure,
        "Conflict exit code drifted or depended on message text.");
    var failed = Operation(DerivationState.Failed);
    var succeeded = Operation(DerivationState.Succeeded);
    Assert(CliExecution.From(ResponseEnvelope<DerivationOperationSnapshot>.Completed(failed)).ExitCode == CliExitCodes.BusinessFailure,
        "Failed terminal operation did not fail the process.");
    Assert(CliExecution.From(ResponseEnvelope<DerivationOperationSnapshot>.Completed(succeeded)).ExitCode == CliExitCodes.Success,
        "Succeeded terminal operation did not succeed the process.");
    Assert(CliExecution.From(ResponseEnvelope<string>.Accepted("queued")).ExitCode == CliExitCodes.Success,
        "Accepted response did not map to success.");
    return Task.CompletedTask;
}

static async Task GlobalInvocationIsExplicitAndHelpIsHostFree()
{
    AssertThrows<CliUsageException>(() => CliInvocation.Parse(["catalog", "snapshot"]));
    AssertThrows<System.Security.SecurityException>(() =>
        CliInvocation.Parse(["--root", "r", "catalog", "snapshot"]).CreateHostOptions());
    var parsed = CliInvocation.Parse(["--root", "r", "--internal-pilot", "--json", "catalog", "snapshot"]);
    Assert(parsed.Json && parsed.RootPath == "r" && parsed.CommandArguments.SequenceEqual(["catalog", "snapshot"]),
        "Global parsing changed command arguments.");
    Assert(parsed.CreateHostOptions().ControlledBuild is null, "Explicit internal-pilot mode did not preserve the development fixture Host.");

    var policyRoot = Path.Combine(Path.GetTempPath(), "qivision-cli-policy-" + Guid.NewGuid().ToString("N"));
    var executableDirectory = Path.Combine(policyRoot, "cli");
    Directory.CreateDirectory(executableDirectory);
    try
    {
        await File.WriteAllTextAsync(Path.Combine(policyRoot, ProductionHostLaunchPolicy.FileName),
            "{\"schema\":\"qivision.production-host-launch-policy/v1\",\"require_signed_host_profile\":true,\"allow_internal_pilot\":false}");
        var options = parsed.CreateHostOptions();
        AssertThrows<System.Security.SecurityException>(() => ProductionHostLaunchPolicy.Apply(
            options, null, null, internalPilot: true, executableDirectory));
    }
    finally { Directory.Delete(policyRoot, recursive: true); }
    using var output = new StringWriter();
    using var error = new StringWriter();
    var exit = await ForgeCliProgram.RunAsync(["--help"], output, error);
    Assert(exit == CliExitCodes.Success && output.ToString().Contains("QiVision PEP CLI", StringComparison.Ordinal),
        "Help attempted to construct a Host or failed.");
}

static async Task RealHostReopensTheSamePersistedDefinition()
{
    var repository = LocateRepositoryRoot();
    var fixture = Path.Combine(repository, "pep-dotnet", "contracts", "product-definition", "v0.1", "vectors", "valid", "minimal.json");
    var root = Path.Combine(Path.GetTempPath(), "qivision-pep-cli-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    try
    {
        using var createOutput = new StringWriter();
        using var createError = new StringWriter();
        var createExit = await ForgeCliProgram.RunAsync([
            "--root", root, "--internal-pilot", "--json", "definition", "create", fixture,
            "--actor", "conformance", "--idempotency", "create-1"], createOutput, createError);
        Assert(createExit == CliExitCodes.Success, "Real Host create failed: " + createError);

        using var listOutput = new StringWriter();
        using var listError = new StringWriter();
        var listExit = await ForgeCliProgram.RunAsync(
            ["--root", root, "--internal-pilot", "--json", "definition", "list"], listOutput, listError);
        Assert(listExit == CliExitCodes.Success, "Real Host list failed: " + listError);
        using var listed = JsonDocument.Parse(listOutput.ToString());
        Assert(listed.RootElement.GetProperty("value").GetProperty("items")[0]
            .GetProperty("product_id").GetString() == "mock.camera-viewer",
            "A new formal Host did not observe the persisted Definition.");

        using var openOutput = new StringWriter();
        using var openError = new StringWriter();
        var openExit = await ForgeCliProgram.RunAsync([
            "--root", root, "--internal-pilot", "--json", "definition", "open", "mock.camera-viewer", "0.1.0"], openOutput, openError);
        Assert(openExit == CliExitCodes.Success, "Real Host open failed: " + openError);
        using var opened = JsonDocument.Parse(openOutput.ToString());
        Assert(opened.RootElement.GetProperty("value").GetProperty("summary")
            .GetProperty("product_version").GetString() == "0.1.0",
            "Reopened Definition identity changed across Host lifecycles.");
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

static Task CliReferenceGraphHasNoModuleStoreOrSpikeDependency()
{
    var root = LocateRepositoryRoot();
    var project = File.ReadAllText(Path.Combine(root, "pep-dotnet", "src", "QiVision.Pep.Cli", "QiVision.Pep.Cli.csproj"));
    Assert(project.Contains("QiVision.Pep.Application", StringComparison.Ordinal) && project.Contains("QiVision.Pep.Contracts", StringComparison.Ordinal),
        "CLI does not reference the approved Host and Contracts.");
    foreach (var forbidden in new[] { "QiVision.Pep.Storage", "QiVision.Pep.Resolver", "QiVision.Pep.Pipeline", "spikes" })
    {
        Assert(!project.Contains(forbidden, StringComparison.Ordinal), "CLI project references forbidden dependency " + forbidden);
    }
    var source = string.Join('\n', Directory.GetFiles(Path.Combine(root, "pep-dotnet", "src", "QiVision.Pep.Cli"), "*.cs")
        .Select(File.ReadAllText));
    Assert(!source.Contains("QiVision.Pep.Storage", StringComparison.Ordinal) && !source.Contains("QiVision.Pep.Resolver", StringComparison.Ordinal),
        "CLI source imports an internal Store or F-* module.");
    return Task.CompletedTask;
}

static DerivationOperationSnapshot Operation(DerivationState state) => new(
    new OperationId(Guid.Empty), new BuildRecordId("br-sha256-" + new string('0', 64)), state,
    DerivationStage.FinalizeRecord, "sha256:" + new string('0', 64), false, 1, DateTimeOffset.UnixEpoch);

static async Task AssertThrowsAsync<T>(Func<Task> action) where T : Exception
{
    try { await action(); }
    catch (T) { return; }
    throw new InvalidOperationException("Expected " + typeof(T).Name + ".");
}

static void AssertThrows<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException("Expected " + typeof(T).Name + ".");
}

static string LocateRepositoryRoot()
{
    var current = new DirectoryInfo(AppContext.BaseDirectory);
    while (current is not null)
    {
        if (File.Exists(Path.Combine(current.FullName, "QiVisionPlatform.sln"))) return current.FullName;
        current = current.Parent;
    }
    throw new InvalidOperationException("Repository root not found.");
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

file class RecordingApplication : DispatchProxy
{
    private static readonly Sha256Digest Digest = new(new string('0', 64));
    public List<string> Calls { get; } = [];

    public static (IForgeApplication Application, RecordingApplication Proxy) Create()
    {
        var application = DispatchProxy.Create<IForgeApplication, RecordingApplication>();
        return (application, (RecordingApplication)(object)application);
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        Calls.Add(targetMethod.Name);
        if (targetMethod.Name == nameof(IForgeApplication.OpenDefinitionAsync))
        {
            var opened = new OpenedDefinition(
                new DefinitionSummary("p", "1.0.0", "P", Digest, Digest),
                "{}"u8.ToArray(),
                new CanonicalDocument("pep.definition-semantic/v1", Digest, "{}"u8.ToArray()));
            return ValueTask.FromResult(ResponseEnvelope<OpenedDefinition>.Completed(opened));
        }
        if (targetMethod.Name == nameof(IForgeApplication.StartDerivationAsync))
        {
            var accepted = new DerivationAccepted(
                new OperationId(Guid.Empty), new BuildRecordId("br-sha256-" + new string('0', 64)));
            return ValueTask.FromResult(ResponseEnvelope<DerivationAccepted>.Accepted(accepted));
        }
        if (targetMethod.Name == nameof(IForgeApplication.GetOperationAsync))
        {
            return ValueTask.FromResult(ResponseEnvelope<DerivationOperationSnapshot>.Completed(
                new DerivationOperationSnapshot(
                    new OperationId(Guid.Empty),
                    new BuildRecordId("br-sha256-" + new string('0', 64)),
                    DerivationState.Succeeded,
                    DerivationStage.FinalizeRecord,
                    "sha256:" + new string('0', 64),
                    false,
                    1,
                    DateTimeOffset.UnixEpoch)));
        }

        var responseType = targetMethod.ReturnType.GetGenericArguments()[0];
        var payloadType = responseType.GetGenericArguments()[0];
        var error = new PepError("PEP.RESOURCE.NOT_FOUND", PepErrorCategory.NotFound, "test", "recorded", "recorded", PepRetryability.Never, []);
        var rejected = responseType.GetMethod("Rejected", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [error]);
        return Activator.CreateInstance(typeof(ValueTask<>).MakeGenericType(responseType), rejected)!;
    }
}
