using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;

namespace QiVision.Pep.Testing;

public sealed class InMemoryIdempotencyStore : IIdempotencyStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<(OperationKind Kind, string Key), IdempotencyEntry> _entries = [];

    public ValueTask<IdempotencyBeginResult> BeginAsync(IdempotencyEntry pendingEntry, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (pendingEntry.State != IdempotencyState.Pending || string.IsNullOrWhiteSpace(pendingEntry.Key))
        {
            throw new ArgumentException("A begin request must contain a non-empty key and a pending entry.", nameof(pendingEntry));
        }

        lock (_gate)
        {
            var key = (pendingEntry.OperationKind, pendingEntry.Key);
            if (!_entries.TryGetValue(key, out var existing))
            {
                _entries.Add(key, pendingEntry);
                return ValueTask.FromResult(new IdempotencyBeginResult(IdempotencyBeginStatus.Created, pendingEntry));
            }

            var status = string.Equals(existing.RequestDigest, pendingEntry.RequestDigest, StringComparison.Ordinal)
                ? IdempotencyBeginStatus.ExistingSameRequest
                : IdempotencyBeginStatus.Conflict;
            return ValueTask.FromResult(new IdempotencyBeginResult(status, existing));
        }
    }

    public ValueTask<IdempotencyEntry?> GetAsync(OperationKind operationKind, string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult<IdempotencyEntry?>(
                _entries.TryGetValue((operationKind, key), out var entry) ? entry : null);
        }
    }

    public ValueTask<bool> CompleteAsync(
        OperationKind operationKind,
        string key,
        string requestDigest,
        string finalResponseJson,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var lookup = (operationKind, key);
            if (!_entries.TryGetValue(lookup, out var existing) ||
                !string.Equals(existing.RequestDigest, requestDigest, StringComparison.Ordinal))
            {
                return ValueTask.FromResult(false);
            }

            if (existing.State == IdempotencyState.Completed)
            {
                return ValueTask.FromResult(string.Equals(existing.FinalResponseJson, finalResponseJson, StringComparison.Ordinal));
            }

            _entries[lookup] = existing with
            {
                State = IdempotencyState.Completed,
                FinalResponseJson = finalResponseJson
            };
            return ValueTask.FromResult(true);
        }
    }
}
