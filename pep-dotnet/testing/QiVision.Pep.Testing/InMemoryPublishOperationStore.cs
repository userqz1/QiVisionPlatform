using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Testing;

public sealed class InMemoryPublishOperationStore : IPublishOperationStore
{
    private sealed class Entry(PublishOperationSnapshot snapshot)
    {
        public PublishOperationSnapshot Snapshot { get; set; } = snapshot;
        public long Version { get; set; }
        public Dictionary<EventId, OutboxEvent> PendingOutbox { get; } = [];
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<PublishOperationId, Entry> _entries = [];

    public ValueTask<bool> CreateIfAbsentAsync(PublishOperationSnapshot operation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult(_entries.TryAdd(operation.OperationId, new Entry(operation)));
        }
    }

    public ValueTask<Versioned<PublishOperationSnapshot>?> GetAsync(PublishOperationId operationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult<Versioned<PublishOperationSnapshot>?>(
                _entries.TryGetValue(operationId, out var entry)
                    ? new Versioned<PublishOperationSnapshot>(entry.Snapshot, entry.Version)
                    : null);
        }
    }

    public ValueTask<bool> CompareExchangeWithOutboxAsync(
        PublishOperationId operationId,
        long expectedVersion,
        PublishOperationSnapshot replacement,
        OutboxEvent outboxEvent,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_entries.TryGetValue(operationId, out var entry) || entry.Version != expectedVersion ||
                !OperationStateMachine.CanTransition(entry.Snapshot.State, replacement.State, replacement.CommittedBinding is not null) ||
                replacement.OperationId != operationId ||
                outboxEvent.OperationKind != OperationKind.Publish ||
                !string.Equals(outboxEvent.OperationId, operationId.ToString(), StringComparison.Ordinal) ||
                outboxEvent.Sequence != entry.Snapshot.NextEventSequence)
            {
                return ValueTask.FromResult(false);
            }

            if (replacement.CommittedBinding is { } binding &&
                (binding.ReleaseKey != replacement.ReleaseKey ||
                 binding.CandidateId != replacement.CandidateId ||
                 binding.PublicationId != replacement.PublicationId))
            {
                return ValueTask.FromResult(false);
            }

            entry.Snapshot = replacement;
            entry.Version++;
            entry.PendingOutbox.Add(outboxEvent.EventId, outboxEvent);
            return ValueTask.FromResult(true);
        }
    }

    public ValueTask<IReadOnlyList<OutboxEvent>> ReadPendingOutboxAsync(PublishOperationId operationId, CancellationToken cancellationToken)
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

    public ValueTask<bool> AcknowledgeOutboxAsync(PublishOperationId operationId, EventId eventId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult(
                _entries.TryGetValue(operationId, out var entry) && entry.PendingOutbox.Remove(eventId));
        }
    }
}
