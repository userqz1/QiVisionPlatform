using System.Diagnostics;
using System.Text.Json.Nodes;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.MockBuildExecutor;
using QiVision.Pep.Storage;

var tests = new (string Name, Func<Task> Run)[]
{
    ("fixed_profile_stages_real_bytes_and_returns_verified_refs", FixedProfileStagesRealBytesAndReturnsVerifiedRefs),
    ("approved_request_vectors_and_closed_profile_are_enforced", ApprovedRequestVectorsAndClosedProfileAreEnforced),
    ("same_operation_same_request_is_idempotent_but_drift_conflicts", SameOperationSameRequestIsIdempotentButDriftConflicts),
    ("concurrent_start_has_one_process_identity", ConcurrentStartHasOneProcessIdentity),
    ("cancel_terminates_the_fixed_process_tree", CancelTerminatesTheFixedProcessTree),
    ("recovered_handle_can_terminate_an_orphaned_fixed_tree", RecoveredHandleCanTerminateAnOrphanedFixedTree),
    ("unknown_or_forged_handles_cannot_control_execution", UnknownOrForgedHandlesCannotControlExecution),
    ("result_replay_is_stable_and_staging_remains_immutable", ResultReplayIsStableAndStagingRemainsImmutable)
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

static async Task FixedProfileStagesRealBytesAndReturnsVerifiedRefs()
{
    await InTemporaryRoot(async root =>
    {
        var staging = new FileStagingArtifactStore(root);
        await using var executor = NewExecutor(staging);
        var handle = await executor.StartAsync(ReadVector("valid/minimal.json"), default);
        Assert(!await executor.ConfirmExitedAsync(handle, default), "A running fixed process tree was reported as exited.");

        var result = await executor.GetResultAsync(handle, default);
        Assert(result is { ExitCode: 0 }, "Fixed execution did not succeed.");
        var completed = result ?? throw new InvalidOperationException("Fixed execution returned no result.");
        Assert(completed.Outputs.Count == 5, "Fixed execution did not return the closed output set.");
        Assert(completed.Outputs.Select(output => output.RelativePath.Value).SequenceEqual(
            ["bin/mock-camera-viewer.deps.json", "bin/mock-camera-viewer.dll", "bin/mock-camera-viewer.exe", "bin/mock-camera-viewer.runtimeconfig.json", "config/product.json"]), "Fixed output order is not deterministic.");
        Assert(completed.StandardOutput is not null && completed.StandardError is not null, "Captured logs were not represented by ArtifactRef.");

        var operation = ParseOperation(ReadVector("valid/minimal.json"));
        foreach (var output in completed.Outputs)
        {
            var staged = await staging.ReadVerifiedAsync(operation, output.RelativePath, default);
            Assert(staged is not null && staged.Reference == output, "Build output did not resolve to verified staging bytes.");
        }
        Assert((await staging.ListAsync(operation, default)).Count == 7, "Outputs and both captured logs were not all staged.");
        Assert(await executor.ConfirmExitedAsync(handle, default), "Completed fixed process tree was not confirmed exited.");
    });
}

static async Task ApprovedRequestVectorsAndClosedProfileAreEnforced()
{
    await InTemporaryRoot(async root =>
    {
        await using var executor = NewExecutor(new FileStagingArtifactStore(root));
        await ExpectCodeAsync(
            MockBuildExecutorErrorCodes.InvalidRequest,
            () => executor.StartAsync(ReadVector("invalid/arbitrary-command.json"), default).AsTask());
        await ExpectCodeAsync(
            MockBuildExecutorErrorCodes.InvalidRequest,
            () => executor.StartAsync(ReadVector("invalid/host-path.json"), default).AsTask());

        var duplicate = ReadVector("valid/minimal.json").Replace(
            "\"build_record_id\": \"br-pep3-contract-0001\"",
            "\"build_record_id\": \"br-pep3-contract-0001\",\n  \"build_record_id\": \"duplicate\"",
            StringComparison.Ordinal);
        await ExpectCodeAsync(MockBuildExecutorErrorCodes.InvalidRequest, () => executor.StartAsync(duplicate, default).AsTask());

        var unsupported = MutateRequest(rootNode => rootNode["executor_profile_id"] = "customer.shell");
        await ExpectCodeAsync(MockBuildExecutorErrorCodes.UnsupportedProfile, () => executor.StartAsync(unsupported, default).AsTask());

        var mismatchedScope = MutateRequest(rootNode => rootNode["staging_scope_id"] = "op-22222222-2222-2222-2222-222222222222");
        await ExpectCodeAsync(MockBuildExecutorErrorCodes.InvalidRequest, () => executor.StartAsync(mismatchedScope, default).AsTask());
    });
}

static async Task SameOperationSameRequestIsIdempotentButDriftConflicts()
{
    await InTemporaryRoot(async root =>
    {
        await using var executor = NewExecutor(new FileStagingArtifactStore(root));
        var request = ReadVector("valid/minimal.json");
        var first = await executor.StartAsync(request, default);
        var replay = await executor.StartAsync(JsonNode.Parse(request)!.ToJsonString(), default);
        Assert(first == replay, "Semantically identical start replay created another execution.");

        var drift = MutateRequest(rootNode => rootNode["build_record_id"] = "br-different");
        await ExpectCodeAsync(MockBuildExecutorErrorCodes.OperationConflict, () => executor.StartAsync(drift, default).AsTask());
        await executor.RequestCancelAsync(first, default);
    });
}

static async Task ConcurrentStartHasOneProcessIdentity()
{
    await InTemporaryRoot(async root =>
    {
        await using var executor = NewExecutor(new FileStagingArtifactStore(root));
        var request = ReadVector("valid/minimal.json");
        var starts = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => executor.StartAsync(request, default).AsTask()));
        Assert(starts.Distinct().Count() == 1, "Concurrent idempotent starts launched multiple fixed process trees.");
        await executor.RequestCancelAsync(starts[0], default);
    });
}

static async Task CancelTerminatesTheFixedProcessTree()
{
    await InTemporaryRoot(async root =>
    {
        var staging = new FileStagingArtifactStore(root);
        await using var executor = NewExecutor(staging);
        var handle = await executor.StartAsync(ReadVector("valid/minimal.json"), default);
        var (parentId, childId) = ParseProcessIds(handle.ProcessIdentity);
        Assert(ProcessExists(parentId) && ProcessExists(childId), "Fixed parent/child processes were not both running.");

        await executor.RequestCancelAsync(handle, default);
        Assert(await executor.ConfirmExitedAsync(handle, default), "Canceled process tree was not confirmed exited.");
        Assert(!ProcessExists(parentId) && !ProcessExists(childId), "Cancel left a fixed runner descendant alive.");

        var result = await executor.GetResultAsync(handle, default);
        Assert(result is { ExitCode: 130 } && result.Outputs.Count == 0, "Canceled execution produced success outputs.");
        Assert((await staging.ListAsync(ParseOperation(ReadVector("valid/minimal.json")), default)).Count == 2, "Canceled logs were not durably staged.");
    });
}

static async Task UnknownOrForgedHandlesCannotControlExecution()
{
    await InTemporaryRoot(async root =>
    {
        await using var executor = NewExecutor(new FileStagingArtifactStore(root));
        var handle = await executor.StartAsync(ReadVector("valid/minimal.json"), default);
        var forged = handle with { ExecutionId = "mockexec-forged" };
        await ExpectCodeAsync(MockBuildExecutorErrorCodes.UnknownExecution, () => executor.RequestCancelAsync(forged, default).AsTask());
        await ExpectCodeAsync(MockBuildExecutorErrorCodes.UnknownExecution, () => executor.GetResultAsync(forged, default).AsTask());
        await ExpectCodeAsync(
            MockBuildExecutorErrorCodes.UnknownExecution,
            () => executor.ConfirmExitedAsync(handle with { ProcessIdentity = "malformed" }, default).AsTask());
        await executor.RequestCancelAsync(handle, default);
    });
}

static async Task RecoveredHandleCanTerminateAnOrphanedFixedTree()
{
    await InTemporaryRoot(async root =>
    {
        var staging = new FileStagingArtifactStore(root);
        await using var original = NewExecutor(staging);
        var handle = await original.StartAsync(ReadVector("valid/minimal.json"), default);
        var (parentId, childId) = ParseProcessIds(handle.ProcessIdentity);

        await using var recovered = NewExecutor(new FileStagingArtifactStore(root));
        await recovered.RequestCancelAsync(handle, default);
        Assert(await recovered.ConfirmExitedAsync(handle, default), "Recovered executor did not confirm the fixed tree exit.");
        Assert(!ProcessExists(parentId) && !ProcessExists(childId), "Recovered cancellation left an orphan descendant alive.");
        await ExpectCodeAsync(MockBuildExecutorErrorCodes.UnknownExecution, () => recovered.GetResultAsync(handle, default).AsTask());
    });
}

static async Task ResultReplayIsStableAndStagingRemainsImmutable()
{
    await InTemporaryRoot(async root =>
    {
        var staging = new FileStagingArtifactStore(root);
        await using var executor = NewExecutor(staging);
        var request = ReadVector("valid/minimal.json");
        var handle = await executor.StartAsync(request, default);
        var first = await executor.GetResultAsync(handle, default);
        var replay = await executor.GetResultAsync(handle, default);
        Assert(ReferenceEquals(first, replay), "Result replay reconstructed a different terminal result.");

        var output = first!.Outputs[0];
        var changed = "changed"u8.ToArray();
        var conflicting = new BuildOutputRef(
            output.RelativePath,
            new ArtifactRef("artifact-conflict", output.Artifact.MediaType, Sha256Digest.Compute(changed)));
        await ExpectAsync<InvalidOperationException>(() => staging.PutImmutableAsync(ParseOperation(request), conflicting, changed, default).AsTask());
        var reread = await staging.ReadVerifiedAsync(ParseOperation(request), output.RelativePath, default);
        Assert(reread is not null && reread.Reference == output, "Conflicting write changed immutable staging bytes.");
    });
}

static FixedFixtureBuildExecutor NewExecutor(FileStagingArtifactStore staging) =>
    new(staging, new MockBuildExecutorOptions(TimeSpan.FromMilliseconds(100)));

static string ReadVector(string relative) =>
    File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "build-execution-request", "v1", "vectors", relative));

static string MutateRequest(Action<JsonObject> mutate)
{
    var root = JsonNode.Parse(ReadVector("valid/minimal.json"))!.AsObject();
    mutate(root);
    return root.ToJsonString();
}

static OperationId ParseOperation(string request)
{
    var root = JsonNode.Parse(request)!.AsObject();
    var text = root["operation_id"]!.GetValue<string>();
    return new OperationId(Guid.Parse(text["op-".Length..]));
}

static (int Parent, int Child) ParseProcessIds(string identity)
{
    var parts = identity.Split(':');
    return (int.Parse(parts[1]), int.Parse(parts[3]));
}

static bool ProcessExists(int processId)
{
    try
    {
        using var process = Process.GetProcessById(processId);
        return !process.HasExited;
    }
    catch (ArgumentException)
    {
        return false;
    }
}

static async Task InTemporaryRoot(Func<string, Task> run)
{
    var root = Path.Combine(Path.GetTempPath(), $"qivision-pep3-exec-{Guid.NewGuid():N}");
    Directory.CreateDirectory(root);
    try
    {
        await run(root);
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static async Task ExpectCodeAsync(string code, Func<Task> action)
{
    try
    {
        await action();
    }
    catch (MockBuildExecutorException exception) when (exception.Code == code)
    {
        return;
    }
    throw new InvalidOperationException($"Expected error code {code}.");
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
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
