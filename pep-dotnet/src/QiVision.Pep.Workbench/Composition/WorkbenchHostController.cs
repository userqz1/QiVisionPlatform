using QiVision.Pep.Application;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Workbench.Gateway;

namespace QiVision.Pep.Workbench.Composition;

/// <summary>
/// Owns the lifecycle of the single in-process <see cref="ForgeHost"/> (DR-PEP-009: the Workbench
/// composes the sole production composition root in-process; it never re-assembles modules).
///
/// Availability semantics: while the host is merely STOPPED, queries and command acceptance still
/// work against the durable model and the next start's recovery scan adopts anything accepted in
/// between — pages therefore stay functional and the shell shows the processor state separately.
/// Only DISPOSAL makes the gateway answer Offline. This mirrors the Host contract instead of
/// inventing a stricter one.
/// </summary>
public sealed class WorkbenchHostController : IHostAvailability, IAsyncDisposable
{
    private readonly ForgeHost _host;
    private volatile bool _disposed;
    private volatile bool _processorRunning;

    public WorkbenchHostController(ForgeHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _host = new ForgeHost(options);
    }

    /// <summary>The single public application entry point, handed to the one gateway.</summary>
    public IForgeApplication Application => _host.Application;

    public bool IsAvailable => !_disposed;

    public string? UnavailableReason => _disposed ? "host_disposed" : null;

    /// <summary>True while the background processor lifecycle is started.</summary>
    public bool IsProcessorRunning => _processorRunning;

    public event EventHandler? ProcessorStateChanged;

    public async ValueTask StartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _host.StartAsync(cancellationToken).ConfigureAwait(false);
        _processorRunning = true;
        ProcessorStateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask StopAsync(CancellationToken cancellationToken = default)
    {
        await _host.StopAsync(cancellationToken).ConfigureAwait(false);
        _processorRunning = false;
        ProcessorStateChanged?.Invoke(this, EventArgs.Empty);
    }

    public ValueTask RecoverNowAsync(CancellationToken cancellationToken = default) =>
        _host.RecoverNowAsync(cancellationToken);

    /// <summary>
    /// Explicit Alpha onboarding action. It installs only the versioned Mock Catalog; Definition
    /// persistence continues through the public Workbench gateway.
    /// </summary>
    public ValueTask<ForgeBundledSampleCatalogResult> InstallBundledSampleCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _host.InstallBundledSampleCatalogAsync(cancellationToken);
    }

    public ValueTask<LocalRunSessionSnapshot> StartLocalRunAsync(
        CandidateId candidateId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _host.StartLocalRunAsync(candidateId, cancellationToken);
    }

    public ValueTask<LocalRunSessionSnapshot?> GetLocalRunAsync(
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _host.GetLocalRunAsync(sessionId, cancellationToken);
    }

    public ValueTask<LocalRunSessionSnapshot?> StopLocalRunAsync(
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _host.StopLocalRunAsync(sessionId, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        // Flip availability FIRST so gateway calls stop entering the host before its teardown,
        // then stop and dispose. In-flight calls that raced past the flag surface as Offline via
        // the gateway's ObjectDisposedException mapping.
        _disposed = true;
        _processorRunning = false;
        ProcessorStateChanged?.Invoke(this, EventArgs.Empty);
        await _host.DisposeAsync().ConfigureAwait(false);
    }
}
