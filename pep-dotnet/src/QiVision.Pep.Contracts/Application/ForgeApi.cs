using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Contracts.Application;

public sealed record DefinitionIdentity(string ProductId, string ProductVersion);

public sealed record ListDefinitionsQuery(string? Filter, string? Cursor);
public sealed record OpenDefinitionQuery(DefinitionIdentity Identity);
public sealed record CreateDefinitionCommand(ReadOnlyMemory<byte> SourceBytes);
public sealed record SaveDefinitionCommand(DefinitionIdentity Identity, ReadOnlyMemory<byte> SourceBytes, Sha256Digest ExpectedSourceRevision);
public sealed record ListAssetsQuery(string Kind, string? VersionRange, string? Cursor);
public sealed record GetAssetQuery(AssetIdentity Identity);
public sealed record GetCatalogSnapshotQuery;
public sealed record ValidateDefinitionQuery(OpenedDefinition Definition);
public sealed record ResolveDefinitionQuery(OpenedDefinition Definition, string CatalogSnapshotId);
public sealed record StartDerivationCommand(DefinitionIdentity Identity, Sha256Digest ExpectedSourceRevision, string Target);
public sealed record CancelDerivationCommand(OperationId OperationId);
public sealed record GetOperationQuery(OperationId OperationId);
public sealed record GetPublishOperationQuery(PublishOperationId OperationId);
public sealed record GetOperationEventsQuery(OperationKind OperationKind, string OperationId, long AfterSequence, int PageSize);
public sealed record GetBuildRecordQuery(BuildRecordId BuildRecordId);
public sealed record LookupProvenanceQuery(string Locator);
public sealed record ListOperationArtifactsQuery(OperationId OperationId, DerivationStage? Stage, string? Cursor);
public sealed record GetCandidateQuery(CandidateId CandidateId);
public sealed record PreviewManifestQuery(CandidateId CandidateId);
public sealed record PublishCandidateCommand(CandidateId CandidateId, string ReleaseKey);
public sealed record ListDistributionsQuery(string? Filter, string? Cursor);
public sealed record ExportDistributionCommand(
    string ReleaseKey,
    CandidateId ExpectedCandidateId,
    string DestinationDirectory);

public sealed record GetForgeHealthQuery;

public enum ForgeHostLifecycle
{
    Stopped,
    Running,
    Disposed
}

public enum StorageHealthStatus
{
    Healthy,
    Unavailable,
    Corrupt
}

public sealed record StorageHealthCheck(string CheckId, StorageHealthStatus Status);

public sealed record ForgeOperationCounts(long? Derivation, long? Publish);

public sealed record ForgeHealthSnapshot(
    string Schema,
    ForgeHostLifecycle Lifecycle,
    IReadOnlyList<StorageHealthCheck> StorageChecks,
    ForgeOperationCounts NonterminalCounts,
    long? PendingOutboxCount,
    IReadOnlyList<string> Warnings,
    DateTimeOffset ObservedUtc);

public sealed record DerivationAccepted(OperationId OperationId, BuildRecordId BuildRecordId);
public sealed record PublishAccepted(PublishOperationId OperationId, PublicationId PublicationId);
public sealed record DistributionExportResult(
    string ReleaseKey,
    CandidateId CandidateId,
    DistributionId DistributionId,
    PublicationId PublicationId,
    string DestinationDirectory,
    Sha256Digest DistributionManifestDigest,
    int PayloadCount);

/// <summary>
/// Closed severity vocabulary for Validation Findings (DR-PEP-009). Consumers must never infer
/// severity from message text; unknown values are a schema violation, not a display choice.
/// </summary>
public enum ValidationSeverity
{
    Error,
    Warning
}

public sealed record ValidationFinding(string RuleId, string Location, string Message, ValidationSeverity Severity);

/// <summary>
/// Analysis results carry the exact semantic digest of the analyzed Definition (DR-PEP-009):
/// after a save produces a new revision, an old result is mechanically stale when its
/// <c>InputSemanticDigest</c> no longer equals the reopened Definition's semantic digest.
/// UIs must compare digests, never recompute them.
/// </summary>
public sealed record ValidationResult(Sha256Digest InputSemanticDigest, IReadOnlyList<ValidationFinding> Findings);

public sealed record ResolutionResult(
    Sha256Digest InputSemanticDigest,
    CanonicalDocument? Plan,
    IReadOnlyList<string> MinimalConflictSet);

public sealed record CatalogSnapshot(string SnapshotId, CanonicalDocument Projection);

/// <summary>
/// Result of the field-locator reverse lookup (DR-PEP-009). The lookup resolves only through the
/// authoritative Candidate / Release binding / Record relations; <c>LocatorKind</c> names which
/// grammar matched. Unknown, ambiguous, corrupted, or identity-mismatched inputs fail decidably.
/// </summary>
public sealed record ProvenanceLookupResult(
    string LocatorKind,
    BuildRecordId BuildRecordId,
    CandidateId? CandidateId,
    DistributionId? DistributionId,
    PublicationId? PublicationId,
    BuildRecordView Record);

public interface IForgeApplication
{
    ValueTask<ResponseEnvelope<CatalogSnapshot>> GetProductCatalogSnapshotAsync(GetProductCatalogSnapshotQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<ProductComponentPage>> ListProductComponentsAsync(ListProductComponentsQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<OpenedProductAssembly>> OpenProductAssemblyAsync(OpenProductAssemblyQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<ProductAssemblyValidationResult>> ValidateProductAssemblyAsync(ValidateProductAssemblyQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<ProductAssemblyResolutionResult>> ResolveProductAssemblyAsync(ResolveProductAssemblyQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<ProductAssemblySaveResult>> SaveProductAssemblyAsync(CommandEnvelope<SaveProductAssemblyCommand> command, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<Page<DefinitionSummary>>> ListDefinitionsAsync(ListDefinitionsQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<OpenedDefinition>> OpenDefinitionAsync(OpenDefinitionQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<DefinitionSaveResult>> CreateDefinitionAsync(CommandEnvelope<CreateDefinitionCommand> command, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<DefinitionSaveResult>> SaveDefinitionAsync(CommandEnvelope<SaveDefinitionCommand> command, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<Page<AssetIdentity>>> ListAssetsAsync(ListAssetsQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<AssetSnapshot>> GetAssetAsync(GetAssetQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<CatalogSnapshot>> GetCatalogSnapshotAsync(GetCatalogSnapshotQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<ValidationResult>> ValidateDefinitionAsync(ValidateDefinitionQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<ResolutionResult>> ResolveDefinitionAsync(ResolveDefinitionQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<DerivationAccepted>> StartDerivationAsync(CommandEnvelope<StartDerivationCommand> command, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<DerivationOperationSnapshot>> CancelDerivationAsync(CommandEnvelope<CancelDerivationCommand> command, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<DerivationOperationSnapshot>> GetOperationAsync(GetOperationQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<Page<DerivationOperationView>>> ListDerivationOperationsAsync(ListDerivationOperationsQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<Page<OperationEvent>>> GetOperationEventsAsync(GetOperationEventsQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<BuildRecordView>> GetBuildRecordAsync(GetBuildRecordQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<ProvenanceLookupResult>> LookupProvenanceAsync(LookupProvenanceQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<Page<ArtifactRef>>> ListOperationArtifactsAsync(ListOperationArtifactsQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<CandidateSnapshot>> GetCandidateAsync(GetCandidateQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<string>> PreviewManifestAsync(PreviewManifestQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<PublishAccepted>> PublishCandidateAsync(CommandEnvelope<PublishCandidateCommand> command, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<PublishOperationSnapshot>> GetPublishOperationAsync(GetPublishOperationQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<Page<PublishOperationSnapshot>>> ListPublishOperationsAsync(ListPublishOperationsQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<ResolvedPlanView>> GetResolvedPlanViewAsync(GetResolvedPlanViewQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<ReleaseCapabilityIndexView>> GetReleaseCapabilityIndexAsync(GetReleaseCapabilityIndexQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<Page<PublicationBinding>>> ListDistributionsAsync(ListDistributionsQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<DistributionExportResult>> ExportDistributionAsync(CommandEnvelope<ExportDistributionCommand> command, CancellationToken cancellationToken);
}
