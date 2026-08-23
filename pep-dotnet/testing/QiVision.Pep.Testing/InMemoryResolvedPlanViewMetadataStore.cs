using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Testing;

public sealed class InMemoryResolvedPlanViewMetadataStore : IResolvedPlanViewMetadataStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Sha256Digest, ResolvedPlanViewMetadata> _entries = [];

    public ValueTask<bool> PutIfAbsentAsync(
        ResolvedPlanViewMetadata metadata,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = Normalize(metadata);
        lock (_gate)
        {
            if (_entries.TryGetValue(normalized.PlanDigest, out var existing))
            {
                if (existing != normalized &&
                    (existing.DefinitionSemanticDigest != normalized.DefinitionSemanticDigest ||
                     !existing.ExplicitCapabilityIds.SequenceEqual(normalized.ExplicitCapabilityIds, StringComparer.Ordinal)))
                {
                    throw new InvalidDataException("Plan view metadata is already bound to different source semantics.");
                }
                return ValueTask.FromResult(false);
            }
            _entries.Add(normalized.PlanDigest, normalized);
            return ValueTask.FromResult(true);
        }
    }

    public ValueTask<ResolvedPlanViewMetadata?> GetAsync(
        Sha256Digest planDigest,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult<ResolvedPlanViewMetadata?>(
                _entries.TryGetValue(planDigest, out var value)
                    ? value with { ExplicitCapabilityIds = value.ExplicitCapabilityIds.ToArray() }
                    : null);
        }
    }

    private static ResolvedPlanViewMetadata Normalize(ResolvedPlanViewMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        var values = metadata.ExplicitCapabilityIds?.Order(StringComparer.Ordinal).ToArray()
            ?? throw new ArgumentException("Explicit Capability identities are required.", nameof(metadata));
        if (values.Any(string.IsNullOrWhiteSpace) || values.Distinct(StringComparer.Ordinal).Count() != values.Length)
        {
            throw new ArgumentException("Explicit Capability identities must be non-empty and unique.", nameof(metadata));
        }
        return metadata with { ExplicitCapabilityIds = values };
    }
}
