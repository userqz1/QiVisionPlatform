using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Contracts.Ports;

public sealed record ResolvedPlanViewMetadata(
    Sha256Digest PlanDigest,
    Sha256Digest DefinitionSemanticDigest,
    IReadOnlyList<string> ExplicitCapabilityIds);

public interface IResolvedPlanViewMetadataStore
{
    ValueTask<bool> PutIfAbsentAsync(
        ResolvedPlanViewMetadata metadata,
        CancellationToken cancellationToken);

    ValueTask<ResolvedPlanViewMetadata?> GetAsync(
        Sha256Digest planDigest,
        CancellationToken cancellationToken);
}
