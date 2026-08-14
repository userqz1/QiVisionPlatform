using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Testing;

public sealed class InMemoryOperationStore : IOperationStore
{
    private sealed class Entry(DerivationOperationSnapshot snapshot)
    {
        public DerivationOperationSnapshot Snapshot { get; set; } = snapshot;
        public long Version { get; set; }
        public Dictionary<EventId, OutboxEvent> PendingOutbox { get; } = [];
        public OwnerLease? Lease { get; set; }
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<OperationId, Entry> _entries = [];

    public ValueTask<bool> CreateIfAbsentAsync(DerivationOperationSnapshot operation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult(_entries.TryAdd(operation.OperationId, new Entry(operation)));
        }
    }

    public ValueTask<Versioned<DerivationOperationSnapshot>?> GetAsync(OperationId operationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult<Versioned<DerivationOperationSnapshot>?>(
                _entries.TryGetValue(operationId, out var entry)
                    ? new Versioned<DerivationOperationSnapshot>(entry.Snapshot, entry.Version)
                    : null);
        }
    }

    public ValueTask<bool> CompareExchangeWithOutboxAsync(
        OperationId operationId,
        long expectedVersion,
        DerivationOperationSnapshot replacement,
        OutboxEvent outboxEvent,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_entries.TryGetValue(operationId, out var entry) || entry.Version != expectedVersion)
            {
                return ValueTask.FromResult(false);
            }

            if (!OperationStateMachine.CanTransition(entry.Snapshot.State, replacement.State))
            {
                return ValueTask.FromResult(false);
            }

            if (replacement.OperationId != operationId ||
                outboxEvent.OperationKind != OperationKind.Derivation ||
                !string.Equals(outboxEvent.OperationId, operationId.ToString(), StringComparison.Ordinal) ||
                outboxEvent.Sequence != entry.Snapshot.NextEventSequence)
            {
                return ValueTask.FromResult(false);
            }

            entry.Snapshot = replacement;
            entry.Version++;
            entry.PendingOutbox.Add(outboxEvent.EventId, outboxEvent);
            return ValueTask.FromResult(true);
        }
    }

    public ValueTask<OwnerLease?> TryAcquireOwnerAsync(OperationId operationId, string ownerIdentity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_entries.TryGetValue(operationId, out var entry) || entry.Lease is not null)
            {
                return ValueTask.FromResult<OwnerLease?>(null);
            }

            entry.Lease = new OwnerLease(ownerIdentity, Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow.AddMinutes(1), 1);
            return ValueTask.FromResult<OwnerLease?>(entry.Lease);
        }
    }

    public ValueTask<bool> RenewOwnerAsync(OperationId operationId, OwnerLease lease, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_entries.TryGetValue(operationId, out var entry) || entry.Lease?.LeaseToken != lease.LeaseToken)
            {
                return ValueTask.FromResult(false);
            }

            entry.Lease = lease with { ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(1) };
            return ValueTask.FromResult(true);
        }
    }

    public ValueTask ReleaseOwnerAsync(OperationId operationId, OwnerLease lease, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (_entries.TryGetValue(operationId, out var entry) && entry.Lease?.LeaseToken == lease.LeaseToken)
            {
                entry.Lease = null;
            }
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask<IReadOnlyList<OutboxEvent>> ReadPendingOutboxAsync(OperationId operationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            IReadOnlyList<OutboxEvent> result = _entries.TryGetValue(operationId, out var entry)
                ? entry.PendingOutbox.Values.OrderBy(item => item.Sequence).ToArray()
                : [];
            return ValueTask.FromResult(result);
        }
    }

    public ValueTask<bool> AcknowledgeOutboxAsync(OperationId operationId, EventId eventId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult(
                _entries.TryGetValue(operationId, out var entry) && entry.PendingOutbox.Remove(eventId));
        }
    }
}
