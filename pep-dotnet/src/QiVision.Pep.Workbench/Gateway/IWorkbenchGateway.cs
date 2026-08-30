using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Workbench.Gateway;

/// <summary>
/// How a gateway call ended, from the presentation layer's point of view.
/// Completed/Accepted/Rejected mirror the contract's ResponseDisposition 1:1; Offline is the
/// gateway-level outcome for "the in-process Forge Host cannot take this call at all" — it is
/// decided from host lifecycle state, never from message text.
/// </summary>
public enum GatewayOutcome
{
    Completed,
    Accepted,
    Rejected,
    Offline
}

/// <summary>Projection of one ResponseEnvelope for ViewModel consumption.</summary>
public sealed record GatewayResult<T>(GatewayOutcome Outcome, T? Value, PepError? Error)
{
    public bool IsCompleted => Outcome == GatewayOutcome.Completed;
    public bool IsAccepted => Outcome == GatewayOutcome.Accepted;
    public bool IsRejected => Outcome == GatewayOutcome.Rejected;
    public bool IsOffline => Outcome == GatewayOutcome.Offline;
    public bool HasValue => Value is not null;
}

/// <summary>
/// Availability of the in-process Forge Host, owned by the hosting shell. The gateway consults it
/// to answer Offline instead of calling into a disposed host. This is mechanical lifecycle state —
/// it is never derived from an error message.
/// </summary>
public interface IHostAvailability
{
    bool IsAvailable { get; }
    string? UnavailableReason { get; }
}

/// <summary>
/// The ONLY seam between the Workbench presentation layer and the Forge Application API
/// (WI-PEP4-START-CLOSURE-001 §4: 唯一 Gateway 是 IForgeApplication adapter).
///
/// Boundary rules this interface encodes:
///   * One member per <c>IForgeApplication</c> operation — all current members, same names — and each
///     implementation member calls exactly its counterpart, nothing else. The gateway does
///     invocation, cancellation, result projection and error-state mapping; it holds no business
///     judgement, re-computes no snapshot/plan/conflict/manifest identity, and reads no store.
///   * Every member is async and takes a CancellationToken. There is no synchronous door.
///   * A structured rejection is a normal return value, not an exception. ViewModels branch on
///     stable codes/categories via <see cref="Presentation.WorkbenchErrorPresenter"/>.
///   * Value types are the public Application Contract DTOs. No parallel DTO mirror exists —
///     a second Forge API surface is exactly what this product must not grow.
/// </summary>
public interface IWorkbenchGateway
{
    ValueTask<GatewayResult<CatalogSnapshot>> GetProductCatalogSnapshotAsync(CancellationToken cancellationToken);
    ValueTask<GatewayResult<ProductComponentPage>> ListProductComponentsAsync(string catalogSnapshotId, string? filter, string? cursor, CancellationToken cancellationToken);
    ValueTask<GatewayResult<OpenedProductAssembly>> OpenProductAssemblyAsync(ProductAssemblyIdentity identity, CancellationToken cancellationToken);
    ValueTask<GatewayResult<ProductAssemblyValidationResult>> ValidateProductAssemblyAsync(OpenedProductAssembly assembly, string catalogSnapshotId, CancellationToken cancellationToken);
    ValueTask<GatewayResult<ProductAssemblyResolutionResult>> ResolveProductAssemblyAsync(OpenedProductAssembly assembly, string catalogSnapshotId, CancellationToken cancellationToken);
    ValueTask<GatewayResult<ProductAssemblySaveResult>> SaveProductAssemblyAsync(ProductAssemblyIdentity identity, ProductAssemblyRevisionBundle bundle, Sha256Digest expectedAssemblyRevision, string idempotencyKey, CancellationToken cancellationToken);
    ValueTask<GatewayResult<Page<DefinitionSummary>>> ListDefinitionsAsync(string? filter, string? cursor, CancellationToken cancellationToken);
    ValueTask<GatewayResult<OpenedDefinition>> OpenDefinitionAsync(string productId, string productVersion, CancellationToken cancellationToken);
    ValueTask<GatewayResult<DefinitionSaveResult>> CreateDefinitionAsync(ReadOnlyMemory<byte> sourceBytes, string idempotencyKey, CancellationToken cancellationToken);
    ValueTask<GatewayResult<DefinitionSaveResult>> SaveDefinitionAsync(DefinitionIdentity identity, ReadOnlyMemory<byte> sourceBytes, Sha256Digest expectedSourceRevision, string idempotencyKey, CancellationToken cancellationToken);
    ValueTask<GatewayResult<Page<AssetIdentity>>> ListAssetsAsync(string kind, string? versionRange, string? cursor, CancellationToken cancellationToken);
    ValueTask<GatewayResult<AssetSnapshot>> GetAssetAsync(AssetIdentity identity, CancellationToken cancellationToken);
    ValueTask<GatewayResult<CatalogSnapshot>> GetCatalogSnapshotAsync(CancellationToken cancellationToken);
    ValueTask<GatewayResult<ValidationResult>> ValidateDefinitionAsync(OpenedDefinition definition, CancellationToken cancellationToken);
    ValueTask<GatewayResult<ResolutionResult>> ResolveDefinitionAsync(OpenedDefinition definition, string catalogSnapshotId, CancellationToken cancellationToken);
    ValueTask<GatewayResult<DerivationAccepted>> StartDerivationAsync(DefinitionIdentity identity, Sha256Digest expectedSourceRevision, string target, string idempotencyKey, CancellationToken cancellationToken);
    ValueTask<GatewayResult<DerivationOperationSnapshot>> CancelDerivationAsync(OperationId operationId, CancellationToken cancellationToken);
    ValueTask<GatewayResult<DerivationOperationSnapshot>> GetOperationAsync(OperationId operationId, CancellationToken cancellationToken);
    ValueTask<GatewayResult<Page<DerivationOperationView>>> ListDerivationOperationsAsync(DerivationState? state, string? cursor, int pageSize, CancellationToken cancellationToken);
    ValueTask<GatewayResult<Page<OperationEvent>>> GetOperationEventsAsync(OperationKind operationKind, string operationId, long afterSequence, int pageSize, CancellationToken cancellationToken);
    ValueTask<GatewayResult<BuildRecordView>> GetBuildRecordAsync(BuildRecordId buildRecordId, CancellationToken cancellationToken);
    ValueTask<GatewayResult<ProvenanceLookupResult>> LookupProvenanceAsync(string locator, CancellationToken cancellationToken);
    ValueTask<GatewayResult<Page<ArtifactRef>>> ListOperationArtifactsAsync(OperationId operationId, DerivationStage? stage, string? cursor, CancellationToken cancellationToken);
    ValueTask<GatewayResult<CandidateSnapshot>> GetCandidateAsync(CandidateId candidateId, CancellationToken cancellationToken);
    ValueTask<GatewayResult<string>> PreviewManifestAsync(CandidateId candidateId, CancellationToken cancellationToken);
    ValueTask<GatewayResult<PublishAccepted>> PublishCandidateAsync(CandidateId candidateId, string releaseKey, string idempotencyKey, CancellationToken cancellationToken);
    ValueTask<GatewayResult<PublishOperationSnapshot>> GetPublishOperationAsync(PublishOperationId operationId, CancellationToken cancellationToken);
    ValueTask<GatewayResult<Page<PublishOperationSnapshot>>> ListPublishOperationsAsync(PublicationId? publicationId, CandidateId? candidateId, string? releaseKey, PublishState? state, string? cursor, int pageSize, CancellationToken cancellationToken);
    ValueTask<GatewayResult<ResolvedPlanView>> GetResolvedPlanViewAsync(BuildRecordId buildRecordId, CancellationToken cancellationToken);
    ValueTask<GatewayResult<ReleaseCapabilityIndexView>> GetReleaseCapabilityIndexAsync(string catalogSnapshotId, AssetIdentity platformRelease, CancellationToken cancellationToken);
    ValueTask<GatewayResult<Page<PublicationBinding>>> ListDistributionsAsync(string? filter, string? cursor, CancellationToken cancellationToken);
    ValueTask<GatewayResult<DistributionExportResult>> ExportDistributionAsync(string releaseKey, CandidateId expectedCandidateId, string destinationDirectory, string idempotencyKey, CancellationToken cancellationToken);
}
