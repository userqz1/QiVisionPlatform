using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Contracts.Application;

public sealed record ListDerivationOperationsQuery(
    DerivationState? State,
    string? Cursor,
    int PageSize = 64);

public sealed record DerivationOperationView(
    OperationId OperationId,
    BuildRecordId BuildRecordId,
    DefinitionIdentity Definition,
    Sha256Digest DefinitionSemanticDigest,
    DerivationState State,
    DerivationStage Stage,
    string Target,
    DateTimeOffset UpdatedUtc);

public sealed record ListPublishOperationsQuery(
    PublicationId? PublicationId,
    CandidateId? CandidateId,
    string? ReleaseKey,
    PublishState? State,
    string? Cursor,
    int PageSize = 64);

public sealed record GetResolvedPlanViewQuery(BuildRecordId BuildRecordId);

public enum CapabilitySelectionKind
{
    Explicit,
    DependencyClosure
}

public sealed record ResolvedCapabilityView(
    string CapabilityId,
    string Version,
    CapabilitySelectionKind SelectionKind,
    IReadOnlyList<string> Contributions);

public sealed record ResolvedExtensionView(string ExtensionId, string Version);

public sealed record ResolvedTemplateView(
    string TemplateId,
    string Version,
    string TemplateKind,
    string ContentHash);

public sealed record ResolvedPlanView(
    string PlanProjection,
    Sha256Digest PlanDigest,
    string VariantId,
    int ConstraintModelVersion,
    DefinitionIdentity Definition,
    Sha256Digest DefinitionSemanticDigest,
    string PlatformReleaseId,
    IReadOnlyList<ResolvedCapabilityView> Capabilities,
    IReadOnlyList<ResolvedExtensionView> Extensions,
    IReadOnlyList<ResolvedTemplateView> Templates);

public sealed record GetReleaseCapabilityIndexQuery(
    string CatalogSnapshotId,
    AssetIdentity PlatformRelease);

public sealed record ReleaseCapabilityMemberView(
    string CapabilityId,
    string Version,
    Sha256Digest ProjectionDigest,
    IReadOnlyList<string> Requires,
    IReadOnlyList<string> Excludes,
    IReadOnlyList<string> Contributions);

public sealed record ReleaseCapabilityIndexView(
    string CatalogSnapshotId,
    AssetIdentity PlatformRelease,
    Sha256Digest ProjectionDigest,
    IReadOnlyList<ReleaseCapabilityMemberView> Capabilities);
