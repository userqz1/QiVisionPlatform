using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Identity;
using System.Text.Json;

namespace QiVision.Pep.Testing;

public sealed class InMemoryPlanBlobStore : IPlanBlobStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, CanonicalDocument> _documents = new(StringComparer.Ordinal);

    public ValueTask<PlanBlobRef> PutIfAbsentAsync(CanonicalDocument planCore, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(planCore.Projection, ProjectionVersions.PlanCore, StringComparison.Ordinal))
        {
            throw new ArgumentException("Unexpected Plan projection.", nameof(planCore));
        }

        var key = planCore.Digest.Hex;
        lock (_gate)
        {
            if (_documents.TryGetValue(key, out var existing) && !existing.CanonicalBytes.Span.SequenceEqual(planCore.CanonicalBytes.Span))
            {
                throw new InvalidOperationException("Digest collision or non-canonical Plan bytes.");
            }

            _documents.TryAdd(key, planCore);
            return ValueTask.FromResult(new PlanBlobRef(
                $"pep://plan-blobs/{ProjectionVersions.PlanCore}/sha256/{key}",
                ProjectionVersions.PlanCore,
                planCore.Digest));
        }
    }

    public ValueTask<CanonicalDocument?> GetAsync(PlanBlobRef reference, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult<CanonicalDocument?>(
                _documents.TryGetValue(reference.Digest.Hex, out var document) ? document : null);
        }
    }

    public async ValueTask<bool> VerifyAsync(PlanBlobRef reference, CancellationToken cancellationToken)
    {
        var document = await GetAsync(reference, cancellationToken);
        return document is not null && document.Digest == reference.Digest;
    }
}

public sealed class InMemoryRecordStore : IRecordStore
{
    private sealed record Entry(OperationId OperationId, string RequestDigest)
    {
        public Dictionary<string, string> Facts { get; } = new(StringComparer.Ordinal);
        public string? Outcome { get; set; }
        public string? FinalRecordJson { get; set; }
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<BuildRecordId, Entry> _entries = [];

    public ValueTask<bool> CreateDraftIfAbsentAsync(BuildRecordId recordId, OperationId operationId, string requestDigest, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult(_entries.TryAdd(recordId, new Entry(operationId, requestDigest)));
        }
    }

    public ValueTask<bool> AppendFactOnceAsync(BuildRecordId recordId, string factId, string factJson, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var parsedFact = JsonDocument.Parse(factJson);
        lock (_gate)
        {
            if (!_entries.TryGetValue(recordId, out var entry) || entry.FinalRecordJson is not null)
            {
                return ValueTask.FromResult(false);
            }

            if (entry.Facts.TryGetValue(factId, out var existing))
            {
                return ValueTask.FromResult(string.Equals(existing, factJson, StringComparison.Ordinal));
            }

            entry.Facts.Add(factId, factJson);
            return ValueTask.FromResult(true);
        }
    }

    public ValueTask<bool> FinalizeOnceAsync(BuildRecordId recordId, string outcome, string finalRecordJson, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var parsedRecord = JsonDocument.Parse(finalRecordJson);
        if (outcome is not ("succeeded" or "failed" or "canceled"))
        {
            throw new ArgumentException("Unknown Build Record outcome.", nameof(outcome));
        }

        lock (_gate)
        {
            if (!_entries.TryGetValue(recordId, out var entry))
            {
                return ValueTask.FromResult(false);
            }

            if (entry.FinalRecordJson is not null)
            {
                return ValueTask.FromResult(
                    string.Equals(entry.Outcome, outcome, StringComparison.Ordinal) &&
                    string.Equals(entry.FinalRecordJson, finalRecordJson, StringComparison.Ordinal));
            }

            entry.Outcome = outcome;
            entry.FinalRecordJson = finalRecordJson;
            return ValueTask.FromResult(true);
        }
    }

    public ValueTask<string?> GetAsync(BuildRecordId recordId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_entries.TryGetValue(recordId, out var entry))
            {
                return ValueTask.FromResult<string?>(null);
            }

            if (entry.FinalRecordJson is not null)
            {
                return ValueTask.FromResult<string?>(entry.FinalRecordJson);
            }

            var facts = entry.Facts
                .OrderBy(item => item.Key, StringComparer.Ordinal)
                .ToDictionary(
                    item => item.Key,
                    item => JsonSerializer.Deserialize<JsonElement>(item.Value),
                    StringComparer.Ordinal);
            return ValueTask.FromResult<string?>(JsonSerializer.Serialize(new
            {
                record_state = "draft",
                facts
            }));
        }
    }
}
