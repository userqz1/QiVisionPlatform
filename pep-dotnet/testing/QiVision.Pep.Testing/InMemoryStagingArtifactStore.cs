using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Testing;

public sealed class InMemoryStagingArtifactStore : IStagingArtifactStore
{
    private sealed record Entry(BuildOutputRef Reference, byte[] Bytes);
    private sealed class Scope
    {
        public Dictionary<string, Entry> Entries { get; } = new(StringComparer.Ordinal);
        public string? QuarantineReason { get; set; }
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<OperationId, Scope> _scopes = [];

    public ValueTask<bool> PutImmutableAsync(
        OperationId operationId,
        BuildOutputRef reference,
        ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = new StagedArtifactContent(reference, bytes);
        lock (_gate)
        {
            var scope = GetOrCreate(operationId);
            if (scope.QuarantineReason is not null)
            {
                throw new InvalidOperationException("A quarantined staging scope cannot accept artifacts.");
            }

            if (scope.Entries.TryGetValue(reference.RelativePath.Value, out var existing))
            {
                if (existing.Reference != reference || !existing.Bytes.AsSpan().SequenceEqual(bytes.Span))
                {
                    throw new InvalidOperationException("A staging artifact path cannot be rebound to different content.");
                }

                return ValueTask.FromResult(false);
            }

            scope.Entries.Add(reference.RelativePath.Value, new Entry(reference, bytes.ToArray()));
            return ValueTask.FromResult(true);
        }
    }

    public ValueTask<StagedArtifactContent?> ReadVerifiedAsync(
        OperationId operationId,
        CanonicalRelativePath relativePath,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_scopes.TryGetValue(operationId, out var scope))
            {
                return ValueTask.FromResult<StagedArtifactContent?>(null);
            }

            if (scope.QuarantineReason is not null)
            {
                throw new InvalidOperationException("A quarantined staging scope cannot be consumed.");
            }

            if (!scope.Entries.TryGetValue(relativePath.Value, out var entry))
            {
                return ValueTask.FromResult<StagedArtifactContent?>(null);
            }

            return ValueTask.FromResult<StagedArtifactContent?>(new StagedArtifactContent(entry.Reference, entry.Bytes));
        }
    }

    public ValueTask<IReadOnlyList<BuildOutputRef>> ListAsync(
        OperationId operationId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_scopes.TryGetValue(operationId, out var scope))
            {
                return ValueTask.FromResult<IReadOnlyList<BuildOutputRef>>([]);
            }

            if (scope.QuarantineReason is not null)
            {
                throw new InvalidOperationException("A quarantined staging scope cannot be consumed.");
            }

            return ValueTask.FromResult<IReadOnlyList<BuildOutputRef>>(
                scope.Entries.Values
                    .Select(entry => entry.Reference)
                    .OrderBy(reference => reference.RelativePath.Value, StringComparer.Ordinal)
                    .ToArray());
        }
    }

    public ValueTask<bool> QuarantineAsync(
        OperationId operationId,
        string reasonCode,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);
        lock (_gate)
        {
            var scope = GetOrCreate(operationId);
            if (scope.QuarantineReason is null)
            {
                scope.QuarantineReason = reasonCode;
                return ValueTask.FromResult(true);
            }

            return ValueTask.FromResult(string.Equals(scope.QuarantineReason, reasonCode, StringComparison.Ordinal));
        }
    }

    private Scope GetOrCreate(OperationId operationId)
    {
        if (!_scopes.TryGetValue(operationId, out var scope))
        {
            scope = new Scope();
            _scopes.Add(operationId, scope);
        }

        return scope;
    }
}
