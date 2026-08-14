using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Testing;

public sealed class InMemoryEventStore : IEventStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<EventId, OperationEvent> _eventsById = [];

    public ValueTask<bool> AppendIfAbsentAsync(OperationEvent operationEvent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult(_eventsById.TryAdd(operationEvent.EventId, operationEvent));
        }
    }

    public ValueTask<Page<OperationEvent>> ReadAfterAsync(
        OperationKind operationKind,
        string operationId,
        long afterSequence,
        int pageSize,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        lock (_gate)
        {
            var matching = _eventsById.Values
                .Where(item => item.OperationKind == operationKind &&
                               string.Equals(item.OperationId, operationId, StringComparison.Ordinal) &&
                               item.Sequence > afterSequence)
                .OrderBy(item => item.Sequence)
                .Take(pageSize + 1)
                .ToArray();

            var hasMore = matching.Length > pageSize;
            var page = matching.Take(pageSize).ToArray();
            var cursor = hasMore ? page[^1].Sequence.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
            return ValueTask.FromResult(new Page<OperationEvent>(page, cursor));
        }
    }
}
