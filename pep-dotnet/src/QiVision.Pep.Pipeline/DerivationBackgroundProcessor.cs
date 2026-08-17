using System.Collections.Concurrent;
using System.Threading.Channels;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Pipeline;

public sealed class DerivationBackgroundProcessor
{
    private readonly DerivationCoordinator _coordinator;
    private readonly string _ownerIdentity;
    private readonly DerivationBackgroundOptions _options;
    private readonly Channel<OperationId> _signals;
    private readonly ConcurrentDictionary<OperationId, byte> _active = new();

    public DerivationBackgroundProcessor(
        DerivationCoordinator coordinator,
        string ownerIdentity,
        DerivationBackgroundOptions options)
    {
        _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerIdentity);
        _ownerIdentity = ownerIdentity;
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _signals = Channel.CreateBounded<OperationId>(new BoundedChannelOptions(options.Capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = options.MaxConcurrency == 1,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });
    }

    // A false result is not a lost Operation: the durable Store remains the
    // authority and the next startup scan will recover the work.
    public bool TrySignal(OperationId operationId) => _signals.Writer.TryWrite(operationId);

    public async Task RunAsync(CancellationToken shutdownToken)
    {
        var workers = Enumerable.Range(0, _options.MaxConcurrency)
            .Select(_ => WorkerAsync())
            .ToArray();
        try
        {
            _ = await _coordinator.RecoverNonTerminalAsync(_ownerIdentity, shutdownToken).ConfigureAwait(false);
            await Task.Delay(Timeout.InfiniteTimeSpan, shutdownToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (shutdownToken.IsCancellationRequested)
        {
            // Host shutdown is only a cancellation request. Workers continue
            // during the caller-supplied bounded grace period so they can prove
            // executor exit and persist the matching canceled Record.
        }
        finally
        {
            foreach (var operationId in _active.Keys.OrderBy(item => item.ToString(), StringComparer.Ordinal))
            {
                _ = await _coordinator.RequestHostShutdownCancellationAsync(operationId, CancellationToken.None).ConfigureAwait(false);
            }
            _signals.Writer.TryComplete();
            using var grace = new CancellationTokenSource(_options.ShutdownGracePeriod);
            try
            {
                await Task.WhenAll(workers).WaitAsync(grace.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Active Operations intentionally remain non-terminal. A later
                // startup must recover them through owner/attestation semantics.
            }
        }
    }

    private async Task WorkerAsync()
    {
        await foreach (var operationId in _signals.Reader.ReadAllAsync())
        {
            if (!_active.TryAdd(operationId, 0)) continue;
            try
            {
                _ = await _coordinator.ExecuteAsync(operationId, _ownerIdentity, CancellationToken.None).ConfigureAwait(false);
            }
            finally
            {
                _active.TryRemove(operationId, out _);
            }
        }
    }
}
