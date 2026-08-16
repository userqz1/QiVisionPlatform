using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.MockBuildRunner;

namespace QiVision.Pep.MockBuildExecutor;

public sealed class FixedFixtureBuildExecutor : IBuildExecutor, IAsyncDisposable
{
    private readonly IStagingArtifactStore _staging;
    private readonly MockBuildExecutorOptions _options;
    private readonly SemaphoreSlim _startGate = new(1, 1);
    private readonly ConcurrentDictionary<string, ExecutionSession> _sessions = new(StringComparer.Ordinal);
    private readonly Dictionary<OperationId, OperationRegistration> _operations = [];

    public FixedFixtureBuildExecutor(IStagingArtifactStore staging, MockBuildExecutorOptions options)
    {
        ArgumentNullException.ThrowIfNull(staging);
        ArgumentNullException.ThrowIfNull(options);
        _staging = staging;
        _options = options;
    }

    public async ValueTask<BuildExecutionHandle> StartAsync(string executionRequestJson, CancellationToken cancellationToken)
    {
        var request = BuildExecutionRequestParser.Parse(executionRequestJson);
        await _startGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_operations.TryGetValue(request.OperationId, out var existing))
            {
                if (existing.RequestDigest != request.RequestDigest)
                {
                    throw new MockBuildExecutorException(
                        MockBuildExecutorErrorCodes.OperationConflict,
                        "The operation is already bound to a different execution request.");
                }
                return existing.Handle;
            }

            var session = await StartFixedRunnerAsync(request, cancellationToken).ConfigureAwait(false);
            _sessions.AddOrUpdate(session.Handle.ExecutionId, session, (_, _) =>
                throw new InvalidOperationException("Execution identity collision."));
            _operations.Add(request.OperationId, new OperationRegistration(request.RequestDigest, session.Handle));
            return session.Handle;
        }
        finally
        {
            _startGate.Release();
        }
    }

    public async ValueTask RequestCancelAsync(BuildExecutionHandle handle, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(handle);
        if (!_sessions.TryGetValue(handle.ExecutionId, out var session) || session.Handle != handle)
        {
            await TerminateRecoveredTreeAsync(handle, cancellationToken).ConfigureAwait(false);
            return;
        }

        await session.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (session.Result is not null || session.Process.HasExited)
            {
                return;
            }

            session.CancelRequested = true;
            cancellationToken.ThrowIfCancellationRequested();
            await session.Process.StandardInput.WriteLineAsync("CANCEL").ConfigureAwait(false);
            await session.Process.StandardInput.FlushAsync(CancellationToken.None).ConfigureAwait(false);

            using var bounded = new CancellationTokenSource();
            bounded.CancelAfter(_options.CooperativeCancelWindow);
            try
            {
                await session.Process.WaitForExitAsync(bounded.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                session.Process.Kill(entireProcessTree: true);
                await session.Process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
        finally
        {
            session.Gate.Release();
        }
    }

    public ValueTask<bool> ConfirmExitedAsync(BuildExecutionHandle handle, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var identity = ProcessTreeIdentity.Parse(handle.ProcessIdentity);
        return ValueTask.FromResult(
            HasExitedOrIdentityChanged(identity.ParentProcessId, identity.ParentStartUtcTicks) &&
            HasExitedOrIdentityChanged(identity.ChildProcessId, identity.ChildStartUtcTicks));
    }

    public async ValueTask<BuildExecutionResult?> GetResultAsync(BuildExecutionHandle handle, CancellationToken cancellationToken)
    {
        var session = GetLiveSession(handle);
        await session.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (session.Result is not null)
            {
                return session.Result;
            }

            string? resultLine = null;
            if (!session.Process.HasExited && !session.CancelRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                session.RunRequested = true;
                await session.Process.StandardInput.WriteLineAsync("RUN").ConfigureAwait(false);
                // Once RUN crosses the process boundary, result collection and
                // staging finish as one executor-owned transaction. A caller
                // cancellation cannot leave a successful child with lost bytes.
                await session.Process.StandardInput.FlushAsync(CancellationToken.None).ConfigureAwait(false);
                resultLine = await session.Process.StandardOutput.ReadLineAsync(CancellationToken.None).ConfigureAwait(false);
            }

            await session.Process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            var trailingOutput = await session.Process.StandardOutput.ReadToEndAsync(CancellationToken.None).ConfigureAwait(false);
            var standardError = await session.Process.StandardError.ReadToEndAsync(CancellationToken.None).ConfigureAwait(false);
            var standardOutput = BuildCapturedOutput(session.ReadyLine, resultLine, trailingOutput);

            var stdoutReference = await StageLogAsync(
                session.Request.OperationId,
                "logs/build.stdout.log",
                standardOutput,
                CancellationToken.None).ConfigureAwait(false);
            var stderrReference = await StageLogAsync(
                session.Request.OperationId,
                "logs/build.stderr.log",
                standardError,
                CancellationToken.None).ConfigureAwait(false);

            var outputs = new List<BuildOutputRef>();
            if (session.RunRequested && !session.CancelRequested && session.Process.ExitCode == 0)
            {
                foreach (var artifact in RunnerProtocol.ParseResult(resultLine))
                {
                    var reference = CreateReference(artifact.Path, artifact.MediaType, artifact.Bytes);
                    await _staging.PutImmutableAsync(
                        session.Request.OperationId,
                        reference,
                        artifact.Bytes,
                        CancellationToken.None).ConfigureAwait(false);
                    outputs.Add(reference);
                }
            }

            outputs.Sort((left, right) => string.CompareOrdinal(left.RelativePath.Value, right.RelativePath.Value));
            session.Result = new BuildExecutionResult(
                session.CancelRequested ? 130 : session.Process.ExitCode,
                stdoutReference.Artifact,
                stderrReference.Artifact,
                outputs);
            return session.Result;
        }
        finally
        {
            session.Gate.Release();
        }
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

    private static async Task<ExecutionSession> StartFixedRunnerAsync(
        ParsedBuildExecutionRequest request,
        CancellationToken cancellationToken)
    {
        var startInfo = CreateFixedRunnerStartInfo();
        var process = Process.Start(startInfo)
            ?? throw new MockBuildExecutorException(
                MockBuildExecutorErrorCodes.RunnerProtocolFailure,
                "The repository-owned fixed runner could not be started.");
        try
        {
            var parentStartedUtc = process.StartTime.ToUniversalTime().Ticks;
            var readyLine = await process.StandardOutput.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            var ready = RunnerProtocol.ParseReady(readyLine);
            var identity = new ProcessTreeIdentity(
                process.Id,
                parentStartedUtc,
                ready.ChildProcessId,
                ready.ChildStartUtcTicks,
                Guid.NewGuid().ToString("N"));
            var handle = new BuildExecutionHandle($"mockexec-{Guid.NewGuid():N}", identity.ToString());
            return new ExecutionSession(request, handle, process, readyLine!);
        }
        catch
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            }
            process.Dispose();
            throw;
        }
    }

    private static ProcessStartInfo CreateFixedRunnerStartInfo()
    {
        var runnerDll = typeof(RunnerAssemblyMarker).Assembly.Location;
        var appHost = Path.ChangeExtension(runnerDll, OperatingSystem.IsWindows() ? ".exe" : null);
        ProcessStartInfo startInfo;
        if (File.Exists(appHost))
        {
            startInfo = new ProcessStartInfo(appHost);
        }
        else
        {
            startInfo = new ProcessStartInfo("dotnet");
            startInfo.ArgumentList.Add(runnerDll);
        }

        startInfo.UseShellExecute = false;
        startInfo.CreateNoWindow = true;
        startInfo.RedirectStandardInput = true;
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        return startInfo;
    }

    private ExecutionSession GetLiveSession(BuildExecutionHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        if (!_sessions.TryGetValue(handle.ExecutionId, out var session) || session.Handle != handle)
        {
            throw new MockBuildExecutorException(
                MockBuildExecutorErrorCodes.UnknownExecution,
                "The execution handle is not owned by this executor instance.");
        }
        return session;
    }

    private static async Task TerminateRecoveredTreeAsync(
        BuildExecutionHandle handle,
        CancellationToken cancellationToken)
    {
        if (!handle.ExecutionId.StartsWith("mockexec-", StringComparison.Ordinal) ||
            handle.ExecutionId.Length != "mockexec-".Length + 32 ||
            !Guid.TryParseExact(handle.ExecutionId["mockexec-".Length..], "N", out _))
        {
            throw new MockBuildExecutorException(
                MockBuildExecutorErrorCodes.UnknownExecution,
                "The recovered execution identity is malformed.");
        }

        var identity = ProcessTreeIdentity.Parse(handle.ProcessIdentity);
        await KillMatchingProcessAsync(
            identity.ParentProcessId,
            identity.ParentStartUtcTicks,
            entireTree: true,
            cancellationToken).ConfigureAwait(false);
        await KillMatchingProcessAsync(
            identity.ChildProcessId,
            identity.ChildStartUtcTicks,
            entireTree: true,
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task KillMatchingProcessAsync(
        int processId,
        long expectedStartUtcTicks,
        bool entireTree,
        CancellationToken cancellationToken)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            if (process.StartTime.ToUniversalTime().Ticks != expectedStartUtcTicks || process.HasExited)
            {
                return;
            }

            process.Kill(entireTree);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ArgumentException)
        {
            // The exact PID/start-time identity is already absent.
        }
        catch (InvalidOperationException)
        {
            // The exact process exited between identity verification and kill.
        }
    }

    private async ValueTask<BuildOutputRef> StageLogAsync(
        OperationId operationId,
        string path,
        string contents,
        CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(contents);
        var reference = CreateReference(path, "text/plain; charset=utf-8", bytes);
        await _staging.PutImmutableAsync(operationId, reference, bytes, cancellationToken).ConfigureAwait(false);
        return reference;
    }

    private static BuildOutputRef CreateReference(string path, string mediaType, ReadOnlySpan<byte> bytes)
    {
        var digest = Sha256Digest.Compute(bytes);
        return new BuildOutputRef(
            new CanonicalRelativePath(path),
            new ArtifactRef($"artifact-{digest.Hex}", mediaType, digest));
    }

    private static string BuildCapturedOutput(string ready, string? result, string trailing)
    {
        var builder = new StringBuilder(ready).Append('\n');
        if (result is not null)
        {
            builder.Append(result).Append('\n');
        }
        builder.Append(trailing);
        return builder.ToString();
    }

    private static bool HasExitedOrIdentityChanged(int processId, long expectedStartUtcTicks)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.StartTime.ToUniversalTime().Ticks != expectedStartUtcTicks || process.HasExited;
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private sealed record OperationRegistration(Sha256Digest RequestDigest, BuildExecutionHandle Handle);

    private sealed class ExecutionSession : IDisposable
    {
        public ExecutionSession(
            ParsedBuildExecutionRequest request,
            BuildExecutionHandle handle,
            Process process,
            string readyLine)
        {
            Request = request;
            Handle = handle;
            Process = process;
            ReadyLine = readyLine;
        }

        public ParsedBuildExecutionRequest Request { get; }
        public BuildExecutionHandle Handle { get; }
        public Process Process { get; }
        public string ReadyLine { get; }
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public bool CancelRequested { get; set; }
        public bool RunRequested { get; set; }
        public BuildExecutionResult? Result { get; set; }

        public void Dispose()
        {
            Gate.Dispose();
            Process.Dispose();
        }
    }

    private sealed record ProcessTreeIdentity(
        int ParentProcessId,
        long ParentStartUtcTicks,
        int ChildProcessId,
        long ChildStartUtcTicks,
        string Nonce)
    {
        private const string Prefix = "pep.mock-process/v1";

        public override string ToString() =>
            $"{Prefix}:{ParentProcessId}:{ParentStartUtcTicks}:{ChildProcessId}:{ChildStartUtcTicks}:{Nonce}";

        public static ProcessTreeIdentity Parse(string value)
        {
            var parts = value.Split(':', StringSplitOptions.None);
            if (parts.Length != 6 ||
                !string.Equals(parts[0], Prefix, StringComparison.Ordinal) ||
                !int.TryParse(parts[1], out var parentId) ||
                !long.TryParse(parts[2], out var parentTicks) ||
                !int.TryParse(parts[3], out var childId) ||
                !long.TryParse(parts[4], out var childTicks) ||
                parts[5].Length != 32 ||
                !Guid.TryParseExact(parts[5], "N", out _))
            {
                throw new MockBuildExecutorException(
                    MockBuildExecutorErrorCodes.UnknownExecution,
                    "The process-tree identity is malformed.");
            }

            return new ProcessTreeIdentity(parentId, parentTicks, childId, childTicks, parts[5]);
        }
    }
}
