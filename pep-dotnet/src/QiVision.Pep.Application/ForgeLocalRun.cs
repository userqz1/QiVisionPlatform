using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Package;

namespace QiVision.Pep.Application;

public enum LocalRunState
{
    Preparing,
    Running,
    Stopping,
    Stopped,
    Exited,
    Failed
}

public sealed record LocalRunLogEntry(long Sequence, DateTimeOffset ObservedUtc, string Stream, string Text);

/// <summary>
/// Host-local observation of one explicitly started child-product process. This is not a durable
/// Product contract and not a publication/install record; Candidate and Distribution identities
/// remain the only bridge back to the immutable Forge result.
/// </summary>
public sealed record LocalRunSessionSnapshot(
    string SessionId,
    CandidateId CandidateId,
    DistributionId DistributionId,
    string ProductId,
    string ProductVersion,
    LocalRunState State,
    int? ProcessId,
    int? ExitCode,
    DateTimeOffset StartedUtc,
    DateTimeOffset? EndedUtc,
    string WorkspacePath,
    IReadOnlyList<LocalRunLogEntry> Logs)
{
    public bool IsTerminal => State is LocalRunState.Stopped or LocalRunState.Exited or LocalRunState.Failed;
}

public sealed class LocalRunException : Exception
{
    public LocalRunException(string code, string message)
        : base(message) => Code = code;

    public string Code { get; }
}

/// <summary>
/// First local-run implementation. It is intentionally narrower than a general Run Profile:
/// only the bundled mock-camera-viewer profile is executable, with a fixed path and arguments.
/// Candidate bytes are reverified and materialized under a Forge-owned workspace before the
/// child process starts. No Publish, Export, install or activation operation is called.
/// </summary>
internal sealed class ForgeLocalRunManager : IAsyncDisposable
{
    private const int LogCapacity = 512;
    private const string ManifestName = "distribution-manifest.json";
    private const string SupportedProduct = "mock.camera-viewer";
    private const string SupportedVersion = "0.1.0";
    private const string SupportedTarget = "windows-x64";
    private const string ExecutablePath = "bin/mock-camera-viewer.exe";
    private static readonly TimeSpan CooperativeStopWindow = TimeSpan.FromSeconds(2);

    private readonly ICandidateStore _candidates;
    private readonly string _root;
    private readonly ConcurrentDictionary<string, Session> _sessions = new(StringComparer.Ordinal);
    private volatile bool _disposed;

    public ForgeLocalRunManager(ICandidateStore candidates, string root)
    {
        _candidates = candidates ?? throw new ArgumentNullException(nameof(candidates));
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        _root = Path.GetFullPath(root);
    }

    public async ValueTask<LocalRunSessionSnapshot> StartAsync(
        CandidateId candidateId,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var read = await _candidates.ReadSealedContentAsync(candidateId, cancellationToken).ConfigureAwait(false);
        if (read.Outcome != CandidateContentReadOutcome.Available || read.Content is null)
        {
            throw new LocalRunException(
                "PEP.LOCAL_RUN.CANDIDATE_UNAVAILABLE",
                $"Candidate cannot be run locally: {read.Outcome}.");
        }

        VerifiedPackagedDistribution verified;
        Process? startedProcess = null;
        try
        {
            verified = PackagedDistributionCodec.ReadVerified(read.Content.DistributionBytes.Span);
        }
        catch (PackageException exception)
        {
            throw new LocalRunException("PEP.LOCAL_RUN.INTEGRITY", exception.Message);
        }

        if (verified.CandidateId != read.Content.Snapshot.CandidateId ||
            verified.DistributionId != read.Content.Snapshot.DistributionId)
        {
            throw new LocalRunException(
                "PEP.LOCAL_RUN.INTEGRITY",
                "Verified package identity does not match the sealed Candidate snapshot.");
        }

        var identity = ReadIdentity(verified.DistributionManifest.CanonicalBytes);
        if (!string.Equals(identity.ProductId, SupportedProduct, StringComparison.Ordinal) ||
            !string.Equals(identity.ProductVersion, SupportedVersion, StringComparison.Ordinal) ||
            !string.Equals(identity.Target, SupportedTarget, StringComparison.Ordinal))
        {
            throw new LocalRunException(
                "PEP.LOCAL_RUN.PROFILE_UNSUPPORTED",
                "The first local-run profile accepts only mock.camera-viewer@0.1.0 for windows-x64.");
        }

        var sessionId = "run-" + Guid.NewGuid().ToString("D");
        var workspace = ResolveWorkspace(sessionId);
        var session = new Session(
            sessionId,
            verified.CandidateId,
            verified.DistributionId,
            identity.ProductId,
            identity.ProductVersion,
            workspace);
        if (!_sessions.TryAdd(sessionId, session))
        {
            throw new InvalidOperationException("A generated local-run identity collided.");
        }

        try
        {
            await MaterializeAsync(workspace, verified, cancellationToken).ConfigureAwait(false);
            var executable = ResolveContained(workspace, ExecutablePath);
            if (!File.Exists(executable))
            {
                throw new LocalRunException(
                    "PEP.LOCAL_RUN.ENTRYPOINT_MISSING",
                    "The fixed mock-camera-viewer entry point is missing from the Candidate.");
            }

            var start = new ProcessStartInfo(executable)
            {
                WorkingDirectory = workspace,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            start.ArgumentList.Add("--debug-run");
            start.ArgumentList.Add("--manifest");
            start.ArgumentList.Add(ManifestName);

            startedProcess = new Process { StartInfo = start, EnableRaisingEvents = true };
            startedProcess.OutputDataReceived += (_, args) => session.Append("stdout", args.Data);
            startedProcess.ErrorDataReceived += (_, args) => session.Append("stderr", args.Data);
            if (!startedProcess.Start())
            {
                throw new LocalRunException("PEP.LOCAL_RUN.START_FAILED", "The child process did not start.");
            }
            session.Attach(startedProcess);
            startedProcess.BeginOutputReadLine();
            startedProcess.BeginErrorReadLine();
            _ = MonitorAsync(session, startedProcess);
            return session.Snapshot();
        }
        catch (Exception exception)
        {
            await TerminateStartedProcessAsync(startedProcess).ConfigureAwait(false);
            session.Fail(exception.Message);
            throw;
        }
    }

    public ValueTask<LocalRunSessionSnapshot?> GetAsync(string sessionId, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        return ValueTask.FromResult(_sessions.TryGetValue(sessionId, out var session) ? session.Snapshot() : null);
    }

    public async ValueTask<LocalRunSessionSnapshot?> StopAsync(
        string sessionId,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        if (!_sessions.TryGetValue(sessionId, out var session))
        {
            return null;
        }
        if (!session.RequestStop(out var process))
        {
            return session.Snapshot();
        }

        try
        {
            await process.StandardInput.WriteLineAsync("STOP".AsMemory(), cancellationToken).ConfigureAwait(false);
            await process.StandardInput.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            session.Append("host", "Cooperative stop was unavailable; terminating the process tree.");
        }

        using var cooperative = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cooperative.CancelAfter(CooperativeStopWindow);
        try
        {
            await process.WaitForExitAsync(cooperative.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        session.MarkExited(process.ExitCode);
        return session.Snapshot();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        foreach (var session in _sessions.Values)
        {
            try
            {
                _ = await StopAsync(session.SessionId, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception)
            {
                session.ForceTerminate();
            }
        }
        _disposed = true;
    }

    private static async Task MonitorAsync(Session session, Process process)
    {
        try
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
            session.MarkExited(process.ExitCode);
        }
        catch (Exception exception)
        {
            session.Fail(exception.Message);
        }
    }

    private static async Task TerminateStartedProcessAsync(Process? process)
    {
        if (process is null)
        {
            return;
        }
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // The process either never started or disappeared while the failure path was closing it.
        }
    }

    private static (string ProductId, string ProductVersion, string Target) ReadIdentity(ReadOnlyMemory<byte> manifestBytes)
    {
        using var document = JsonDocument.Parse(manifestBytes);
        var root = document.RootElement;
        return (
            root.GetProperty("product_id").GetString() ?? string.Empty,
            root.GetProperty("product_version").GetString() ?? string.Empty,
            root.GetProperty("target").GetString() ?? string.Empty);
    }

    private async Task MaterializeAsync(
        string workspace,
        VerifiedPackagedDistribution verified,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_root);
        RejectReparse(new DirectoryInfo(_root));
        Directory.CreateDirectory(workspace);
        RejectReparse(new DirectoryInfo(workspace));

        await WriteNewAsync(
            ResolveContained(workspace, ManifestName),
            verified.DistributionManifest.CanonicalBytes,
            cancellationToken).ConfigureAwait(false);
        foreach (var payload in verified.Payloads.OrderBy(item => item.RelativePath.Value, StringComparer.Ordinal))
        {
            var target = ResolveContained(workspace, payload.RelativePath.Value);
            EnsureSafeDirectoryChain(workspace, Path.GetDirectoryName(target)!);
            await WriteNewAsync(target, payload.Bytes, cancellationToken).ConfigureAwait(false);
        }
    }

    private string ResolveWorkspace(string sessionId)
    {
        var workspace = Path.GetFullPath(Path.Combine(_root, sessionId, "workspace"));
        var prefix = Path.TrimEndingDirectorySeparator(_root) + Path.DirectorySeparatorChar;
        if (!workspace.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("A local-run workspace escaped the Forge root.");
        }
        return workspace;
    }

    private static string ResolveContained(string root, string relativePath)
    {
        var canonical = new CanonicalRelativePath(relativePath);
        var target = Path.GetFullPath(Path.Combine(root, canonical.Value.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        if (!target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new LocalRunException("PEP.LOCAL_RUN.INVALID_PATH", "A Candidate path escapes the local-run workspace.");
        }
        return target;
    }

    private static void EnsureSafeDirectoryChain(string root, string targetParent)
    {
        var relative = Path.GetRelativePath(root, targetParent);
        var current = root;
        foreach (var segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            Directory.CreateDirectory(current);
            RejectReparse(new DirectoryInfo(current));
        }
    }

    private static async Task WriteNewAsync(
        string path,
        ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            65536,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Flush(flushToDisk: true);
    }

    private static void RejectReparse(FileSystemInfo entry)
    {
        entry.Refresh();
        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new LocalRunException("PEP.LOCAL_RUN.INVALID_PATH", "Local-run paths cannot contain reparse points.");
        }
    }

    private sealed class Session
    {
        private readonly object _gate = new();
        private readonly Queue<LocalRunLogEntry> _logs = new();
        private Process? _process;
        private long _nextSequence = 1;
        private LocalRunState _state = LocalRunState.Preparing;
        private int? _processId;
        private int? _exitCode;
        private DateTimeOffset? _endedUtc;
        private bool _stopRequested;

        public Session(
            string sessionId,
            CandidateId candidateId,
            DistributionId distributionId,
            string productId,
            string productVersion,
            string workspacePath)
        {
            SessionId = sessionId;
            CandidateId = candidateId;
            DistributionId = distributionId;
            ProductId = productId;
            ProductVersion = productVersion;
            WorkspacePath = workspacePath;
            StartedUtc = DateTimeOffset.UtcNow;
        }

        public string SessionId { get; }
        private CandidateId CandidateId { get; }
        private DistributionId DistributionId { get; }
        private string ProductId { get; }
        private string ProductVersion { get; }
        private string WorkspacePath { get; }
        private DateTimeOffset StartedUtc { get; }

        public void Attach(Process process)
        {
            lock (_gate)
            {
                _process = process;
                _processId = process.Id;
                _state = LocalRunState.Running;
                AppendLocked("host", $"Started independent child process pid={process.Id}.");
            }
        }

        public void Append(string stream, string? text)
        {
            if (text is null)
            {
                return;
            }
            lock (_gate)
            {
                AppendLocked(stream, text);
            }
        }

        public bool RequestStop(out Process process)
        {
            lock (_gate)
            {
                if (_state is LocalRunState.Stopped or LocalRunState.Exited or LocalRunState.Failed || _process is null)
                {
                    process = _process!;
                    return false;
                }
                _stopRequested = true;
                _state = LocalRunState.Stopping;
                process = _process;
                AppendLocked("host", "Stop requested by the Workbench.");
                return true;
            }
        }

        public void MarkExited(int exitCode)
        {
            lock (_gate)
            {
                if (_endedUtc is not null)
                {
                    return;
                }
                _exitCode = exitCode;
                _endedUtc = DateTimeOffset.UtcNow;
                _state = _stopRequested
                    ? (exitCode == 0 ? LocalRunState.Stopped : LocalRunState.Failed)
                    : (exitCode == 0 ? LocalRunState.Exited : LocalRunState.Failed);
                AppendLocked("host", $"Child process exited with code {exitCode}.");
            }
        }

        public void Fail(string message)
        {
            lock (_gate)
            {
                _state = LocalRunState.Failed;
                _endedUtc ??= DateTimeOffset.UtcNow;
                AppendLocked("host", "Local run failed: " + message);
            }
        }

        public void ForceTerminate()
        {
            lock (_gate)
            {
                if (_process is { HasExited: false } process)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
        }

        public LocalRunSessionSnapshot Snapshot()
        {
            lock (_gate)
            {
                return new LocalRunSessionSnapshot(
                    SessionId,
                    CandidateId,
                    DistributionId,
                    ProductId,
                    ProductVersion,
                    _state,
                    _processId,
                    _exitCode,
                    StartedUtc,
                    _endedUtc,
                    WorkspacePath,
                    _logs.ToArray());
            }
        }

        private void AppendLocked(string stream, string text)
        {
            _logs.Enqueue(new LocalRunLogEntry(_nextSequence++, DateTimeOffset.UtcNow, stream, text));
            while (_logs.Count > LogCapacity)
            {
                _logs.Dequeue();
            }
        }
    }
}
