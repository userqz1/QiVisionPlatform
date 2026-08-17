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
public sealed record GetOperationEventsQuery(OperationKind OperationKind, string OperationId, long AfterSequence, int PageSize);
public sealed record GetBuildRecordQuery(BuildRecordId BuildRecordId);
public sealed record ListOperationArtifactsQuery(OperationId OperationId, DerivationStage? Stage, string? Cursor);
public sealed record GetCandidateQuery(CandidateId CandidateId);
public sealed record PreviewManifestQuery(CandidateId CandidateId);
public sealed record PublishCandidateCommand(CandidateId CandidateId, string ReleaseKey);
public sealed record GetPublishOperationQuery(PublishOperationId OperationId);
public sealed record ListDistributionsQuery(string? Filter, string? Cursor);

public sealed record DerivationAccepted(OperationId OperationId, BuildRecordId BuildRecordId);
public sealed record PublishAccepted(PublishOperationId OperationId, PublicationId PublicationId);
public sealed record ValidationFinding(string RuleId, string Location, string Message);
public sealed record ValidationResult(IReadOnlyList<ValidationFinding> Findings);
public sealed record ResolutionResult(CanonicalDocument? Plan, IReadOnlyList<string> MinimalConflictSet);
public sealed record CatalogSnapshot(string SnapshotId, CanonicalDocument Projection);

public interface IForgeApplication
{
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
    ValueTask<ResponseEnvelope<Page<OperationEvent>>> GetOperationEventsAsync(GetOperationEventsQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<string>> GetBuildRecordAsync(GetBuildRecordQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<Page<ArtifactRef>>> ListOperationArtifactsAsync(ListOperationArtifactsQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<CandidateSnapshot>> GetCandidateAsync(GetCandidateQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<string>> PreviewManifestAsync(PreviewManifestQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<PublishAccepted>> PublishCandidateAsync(CommandEnvelope<PublishCandidateCommand> command, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<PublishOperationSnapshot>> GetPublishOperationAsync(GetPublishOperationQuery query, CancellationToken cancellationToken);
    ValueTask<ResponseEnvelope<Page<PublicationBinding>>> ListDistributionsAsync(ListDistributionsQuery query, CancellationToken cancellationToken);
}
