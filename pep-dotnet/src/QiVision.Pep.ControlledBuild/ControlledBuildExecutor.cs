using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.ControlledBuild;

public sealed class ControlledBuildExecutor : IBuildExecutor, IAsyncDisposable
{
    private readonly FileBuildContractStore _contracts;
    private readonly IBuildToolAdapter _adapter;
    private readonly IStagingArtifactStore _staging;
    private readonly string _workspaceRoot;
    private readonly TimeSpan _cancelWindow;
    private readonly SemaphoreSlim _startGate = new(1, 1);
    private readonly ConcurrentDictionary<string, Session> _sessions = new(StringComparer.Ordinal);
    private readonly Dictionary<OperationId, (Sha256Digest RequestDigest, BuildExecutionHandle Handle)> _operations = [];

    public ControlledBuildExecutor(
        FileBuildContractStore contracts,
        IBuildToolAdapter adapter,
        IStagingArtifactStore staging,
        string workspaceRoot,
        TimeSpan cooperativeCancelWindow)
    {
        _contracts = contracts ?? throw new ArgumentNullException(nameof(contracts));
        _adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
        _staging = staging ?? throw new ArgumentNullException(nameof(staging));
        ArgumentException.ThrowIfNullOrWhiteSpace(workspaceRoot);
        if (cooperativeCancelWindow <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(cooperativeCancelWindow));
        _workspaceRoot = Path.GetFullPath(workspaceRoot);
        Directory.CreateDirectory(_workspaceRoot);
        _cancelWindow = cooperativeCancelWindow;
    }

    public async ValueTask<BuildExecutionHandle> StartAsync(string executionRequestJson, CancellationToken cancellationToken)
    {
        var request = BuildContractParser.ParseRequest(executionRequestJson);
        await _startGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_operations.TryGetValue(request.OperationId, out var existing))
            {
                if (existing.RequestDigest != request.RequestDigest) throw Failure(ControlledBuildErrorCodes.OperationConflict, "Operation is already bound to another Build Execution Request.");
                return existing.Handle;
            }

            var input = _contracts.ReadInput(request.BuildInputDigest);
            var profile = _contracts.ReadProfile(request.BuildProfileDigest);
            if (!string.Equals(request.Target, profile.Target, StringComparison.Ordinal)) throw Failure(ControlledBuildErrorCodes.IntegrityFailure, "Request target differs from the approved Build Profile.");
            var adapterIdentity = await _adapter.ValidateAndDescribeAsync(profile, cancellationToken).ConfigureAwait(false);
            var workspace = await MaterializeWorkspaceAsync(request, input, cancellationToken).ConfigureAwait(false);
            var publish = Path.Combine(workspace, "publish");
            Directory.CreateDirectory(publish);
            var startInfo = _adapter.CreateStartInfo(profile, workspace, publish);
            var startedUtc = DateTimeOffset.UtcNow;
            var process = Process.Start(startInfo) ?? throw Failure(ControlledBuildErrorCodes.BuildFailed, "Fixed Build Tool Adapter failed to start its child process.");
            var identity = new ProcessIdentity(process.Id, process.StartTime.ToUniversalTime().Ticks, Guid.NewGuid().ToString("N"));
            var handle = new BuildExecutionHandle("controlledexec-" + Guid.NewGuid().ToString("N"), identity.ToString());
            var session = new Session(request, input, profile, adapterIdentity, handle, workspace, publish, process, startedUtc);
            if (!_sessions.TryAdd(handle.ExecutionId, session)) throw new InvalidOperationException("Controlled build execution identity collision.");
            _operations.Add(request.OperationId, (request.RequestDigest, handle));
            return handle;
        }
        finally { _startGate.Release(); }
    }

    public async ValueTask RequestCancelAsync(BuildExecutionHandle handle, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(handle);
        if (!_sessions.TryGetValue(handle.ExecutionId, out var session) || session.Handle != handle)
        {
            await KillRecoveredAsync(handle, cancellationToken).ConfigureAwait(false);
            return;
        }
        await session.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (session.Process.HasExited || session.Result is not null) return;
            session.CancelRequested = true;
            session.Process.Kill(entireProcessTree: true);
            using var bounded = new CancellationTokenSource(_cancelWindow);
            try { await session.Process.WaitForExitAsync(bounded.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { await session.Process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false); }
        }
        finally { session.Gate.Release(); }
    }

    public ValueTask<bool> ConfirmExitedAsync(BuildExecutionHandle handle, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var identity = ProcessIdentity.Parse(handle);
        return ValueTask.FromResult(HasExitedOrChanged(identity.ProcessId, identity.StartUtcTicks));
    }

    public async ValueTask<BuildExecutionResult?> GetResultAsync(BuildExecutionHandle handle, CancellationToken cancellationToken)
    {
        var session = GetSession(handle);
        await session.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (session.Result is not null) return session.Result;
            var stdoutTask = session.Process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var stderrTask = session.Process.StandardError.ReadToEndAsync(CancellationToken.None);
            await session.Process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            var stdoutRef = await StageAsync(session.Request.OperationId, "logs/build.stdout.log", "text/plain", Encoding.UTF8.GetBytes(stdout), CancellationToken.None).ConfigureAwait(false);
            var stderrRef = await StageAsync(session.Request.OperationId, "logs/build.stderr.log", "text/plain", Encoding.UTF8.GetBytes(stderr), CancellationToken.None).ConfigureAwait(false);
            var outputs = new List<BuildOutputRef>();
            var finishedUtc = DateTimeOffset.UtcNow;
            string? failureReason = null;
            var effectiveExitCode = session.CancelRequested ? 130 : session.Process.ExitCode;

            if (!session.CancelRequested && session.Process.ExitCode == 0)
            {
                var observed = Directory.EnumerateFiles(session.PublishPath, "*", SearchOption.AllDirectories)
                    .Select(path => Path.GetRelativePath(session.PublishPath, path).Replace('\\', '/'))
                    .Order(StringComparer.Ordinal).ToArray();
                var expected = session.Profile.Outputs.Select(output => output.Path.Value["bin/".Length..]).Order(StringComparer.Ordinal).ToArray();
                if (!observed.SequenceEqual(expected, StringComparer.Ordinal))
                {
                    effectiveExitCode = 70;
                    failureReason = "output_closure_mismatch";
                }
                else
                {
                    foreach (var output in session.Profile.Outputs)
                    {
                        var relative = output.Path.Value["bin/".Length..];
                        var bytes = await File.ReadAllBytesAsync(Path.Combine(session.PublishPath, relative), CancellationToken.None).ConfigureAwait(false);
                        outputs.Add(await StageAsync(session.Request.OperationId, output.Path.Value, output.MediaType, bytes, CancellationToken.None).ConfigureAwait(false));
                    }
                }
            }

            failureReason ??= session.CancelRequested ? "canceled" : session.Process.ExitCode == 0 ? null : "tool_exit_nonzero";

            outputs.Sort((left, right) => string.CompareOrdinal(left.RelativePath.Value, right.RelativePath.Value));
            var provenance = CreateProvenance(session, finishedUtc, effectiveExitCode, failureReason, outputs, stdoutRef, stderrRef);
            var provenanceRef = await StageAsync(session.Request.OperationId, "evidence/build-provenance.json", "application/json", provenance, CancellationToken.None).ConfigureAwait(false);
            outputs.Add(provenanceRef);
            outputs.Sort((left, right) => string.CompareOrdinal(left.RelativePath.Value, right.RelativePath.Value));
            session.Result = new BuildExecutionResult(effectiveExitCode, stdoutRef.Artifact, stderrRef.Artifact, outputs);
            return session.Result;
        }
        finally { session.Gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions.Values)
        {
            if (!session.Process.HasExited)
            {
                session.Process.Kill(entireProcessTree: true);
                await session.Process.WaitForExitAsync().ConfigureAwait(false);
            }
            session.Dispose();
        }
        _startGate.Dispose();
    }

    private async ValueTask<string> MaterializeWorkspaceAsync(ControlledBuildRequest request, StoredBuildInput input, CancellationToken cancellationToken)
    {
        var operationRoot = Path.Combine(_workspaceRoot, request.OperationId.Value.ToString("D"));
        var workspace = Path.Combine(operationRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workspace);
        foreach (var file in input.Files)
        {
            var target = ResolveUnder(workspace, file.Path.Value);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllBytesAsync(target, _contracts.ReadInputFile(input, file), cancellationToken).ConfigureAwait(false);
        }
        var nuget = "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration><packageSources><clear /></packageSources><auditSources><clear /></auditSources></configuration>";
        await File.WriteAllTextAsync(Path.Combine(workspace, "NuGet.Config"), nuget, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        return workspace;
    }

    private static string ResolveUnder(string root, string relative)
    {
        var fullRoot = Path.GetFullPath(root);
        var target = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!target.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw Failure(ControlledBuildErrorCodes.IntegrityFailure, "Build input escaped its fresh workspace.");
        return target;
    }

    private static byte[] CreateProvenance(
        Session session,
        DateTimeOffset finishedUtc,
        int effectiveExitCode,
        string? failureReason,
        IReadOnlyList<BuildOutputRef> outputs,
        BuildOutputRef stdout,
        BuildOutputRef stderr) =>
        CanonicalJson.Serialize(new
        {
            schema = "qivision.build-provenance/v1",
            builder = new { builder_id = session.Adapter.BuilderId, builder_version = session.Adapter.BuilderVersion, adapter_digest = session.Adapter.AdapterDigest.Tagged },
            invocation = new
            {
                build_input_digest = session.Input.Digest.Tagged,
                build_profile_digest = session.Profile.Digest.Tagged,
                plan_digest = session.Request.PlanDigest.Tagged,
                target = session.Request.Target,
                toolchain_digest = session.Adapter.ToolchainDigest.Tagged
            },
            started_utc = session.StartedUtc.UtcDateTime.ToString("O"),
            finished_utc = finishedUtc.UtcDateTime.ToString("O"),
            result = session.CancelRequested ? "canceled" : effectiveExitCode == 0 ? "succeeded" : "failed",
            subjects = outputs.Where(output => output.RelativePath.Value.StartsWith("bin/", StringComparison.Ordinal)).Select(output => new
            {
                path = output.RelativePath.Value,
                digest = output.Artifact.Digest.Tagged,
                size_bytes = new FileInfo(Path.Combine(session.PublishPath, output.RelativePath.Value["bin/".Length..])).Length,
                media_type = output.Artifact.MediaType
            }).ToArray(),
            network_policy = "disabled",
            inherited_environment = false,
            environment_allowlist = session.Profile.EnvironmentAllowlist,
            diagnostics = new { stdout_digest = stdout.Artifact.Digest.Tagged, stderr_digest = stderr.Artifact.Digest.Tagged },
            failure_reason = failureReason
        });

    private async ValueTask<BuildOutputRef> StageAsync(OperationId operationId, string path, string mediaType, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        var digest = Sha256Digest.Compute(bytes.Span);
        var reference = new BuildOutputRef(new CanonicalRelativePath(path), new ArtifactRef("artifact-" + digest.Hex, mediaType, digest));
        _ = await _staging.PutImmutableAsync(operationId, reference, bytes, cancellationToken).ConfigureAwait(false);
        return reference;
    }

    private Session GetSession(BuildExecutionHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        if (!_sessions.TryGetValue(handle.ExecutionId, out var session) || session.Handle != handle) throw Failure(ControlledBuildErrorCodes.UnknownExecution, "Execution handle is not owned by this executor instance.");
        return session;
    }

    private static async ValueTask KillRecoveredAsync(BuildExecutionHandle handle, CancellationToken cancellationToken)
    {
        var identity = ProcessIdentity.Parse(handle);
        try
        {
            using var process = Process.GetProcessById(identity.ProcessId);
            if (process.StartTime.ToUniversalTime().Ticks != identity.StartUtcTicks || process.HasExited) return;
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
    }

    private static bool HasExitedOrChanged(int processId, long ticks)
    {
        try { using var process = Process.GetProcessById(processId); return process.StartTime.ToUniversalTime().Ticks != ticks || process.HasExited; }
        catch (ArgumentException) { return true; }
        catch (InvalidOperationException) { return true; }
    }

    private static ControlledBuildException Failure(string code, string message) => new(code, message);

    private sealed record ProcessIdentity(int ProcessId, long StartUtcTicks, string Nonce)
    {
        private const string Prefix = "pep.controlled-process/v1";
        public override string ToString() => $"{Prefix}:{ProcessId}:{StartUtcTicks}:{Nonce}";
        public static ProcessIdentity Parse(BuildExecutionHandle handle)
        {
            if (!handle.ExecutionId.StartsWith("controlledexec-", StringComparison.Ordinal) || !Guid.TryParseExact(handle.ExecutionId["controlledexec-".Length..], "N", out _)) throw Failure(ControlledBuildErrorCodes.UnknownExecution, "Controlled execution identity is malformed.");
            var parts = handle.ProcessIdentity.Split(':');
            if (parts.Length != 4 || parts[0] != Prefix || !int.TryParse(parts[1], out var pid) || !long.TryParse(parts[2], out var ticks) || !Guid.TryParseExact(parts[3], "N", out _)) throw Failure(ControlledBuildErrorCodes.UnknownExecution, "Controlled process identity is malformed.");
            return new ProcessIdentity(pid, ticks, parts[3]);
        }
    }

    private sealed class Session(
        ControlledBuildRequest request,
        StoredBuildInput input,
        StoredBuildProfile profile,
        BuildAdapterIdentity adapter,
        BuildExecutionHandle handle,
        string workspacePath,
        string publishPath,
        Process process,
        DateTimeOffset startedUtc) : IDisposable
    {
        public ControlledBuildRequest Request { get; } = request;
        public StoredBuildInput Input { get; } = input;
        public StoredBuildProfile Profile { get; } = profile;
        public BuildAdapterIdentity Adapter { get; } = adapter;
        public BuildExecutionHandle Handle { get; } = handle;
        public string WorkspacePath { get; } = workspacePath;
        public string PublishPath { get; } = publishPath;
        public Process Process { get; } = process;
        public DateTimeOffset StartedUtc { get; } = startedUtc;
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public bool CancelRequested { get; set; }
        public BuildExecutionResult? Result { get; set; }
        public void Dispose() { Gate.Dispose(); Process.Dispose(); }
    }
}
