using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Contracts.Ports;

public interface IDefinitionRepository
{
    ValueTask<Page<DefinitionSummary>> ListAsync(string? filter, string? cursor, CancellationToken cancellationToken);
    ValueTask<OpenedDefinition?> OpenAsync(string productId, string productVersion, CancellationToken cancellationToken);
    ValueTask<bool> CreateIfAbsentAsync(OpenedDefinition definition, CancellationToken cancellationToken);
    ValueTask<DefinitionConditionalSaveResult> ConditionalSaveAsync(
        string productId,
        string productVersion,
        Sha256Digest expectedSourceRevision,
        ReadOnlyMemory<byte> sourceBytes,
        CancellationToken cancellationToken);
}

public interface IAssetRepository
{
    ValueTask<Page<AssetIdentity>> EnumerateAsync(string kind, string? range, string? cursor, CancellationToken cancellationToken);
    ValueTask<AssetSnapshot?> GetAsync(AssetIdentity identity, CancellationToken cancellationToken);
    ValueTask<bool> PutImmutableAsync(AssetSnapshot asset, CancellationToken cancellationToken);
    ValueTask<bool> VerifyAsync(AssetIdentity identity, CancellationToken cancellationToken);
}

public interface IPlanBlobStore
{
    ValueTask<PlanBlobRef> PutIfAbsentAsync(CanonicalDocument planCore, CancellationToken cancellationToken);
    ValueTask<CanonicalDocument?> GetAsync(PlanBlobRef reference, CancellationToken cancellationToken);
    ValueTask<bool> VerifyAsync(PlanBlobRef reference, CancellationToken cancellationToken);
}

public interface IRecordStore
{
    ValueTask<bool> CreateDraftIfAbsentAsync(BuildRecordId recordId, OperationId operationId, string requestDigest, CancellationToken cancellationToken);
    ValueTask<bool> AppendFactOnceAsync(BuildRecordId recordId, string factId, string factJson, CancellationToken cancellationToken);
    ValueTask<bool> FinalizeOnceAsync(BuildRecordId recordId, string outcome, string finalRecordJson, CancellationToken cancellationToken);
    ValueTask<string?> GetAsync(BuildRecordId recordId, CancellationToken cancellationToken);
}

public interface ICandidateStore
{
    ValueTask<CandidateSnapshot> SealAsync(CandidateSnapshot candidate, ReadOnlyMemory<byte> distributionBytes, CancellationToken cancellationToken);
    ValueTask<CandidateSnapshot?> GetAsync(CandidateId candidateId, CancellationToken cancellationToken);
    ValueTask<CandidateContentReadResult> ReadSealedContentAsync(CandidateId candidateId, CancellationToken cancellationToken);
    ValueTask<bool> QuarantineAsync(CandidateId candidateId, string reasonCode, CancellationToken cancellationToken);
}

public interface IStagingArtifactStore
{
    ValueTask<bool> PutImmutableAsync(
        OperationId operationId,
        BuildOutputRef reference,
        ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken);
    ValueTask<StagedArtifactContent?> ReadVerifiedAsync(
        OperationId operationId,
        CanonicalRelativePath relativePath,
        CancellationToken cancellationToken);
    ValueTask<IReadOnlyList<BuildOutputRef>> ListAsync(OperationId operationId, CancellationToken cancellationToken);
    ValueTask<bool> QuarantineAsync(OperationId operationId, string reasonCode, CancellationToken cancellationToken);
}

public interface IReleaseRepository
{
    ValueTask<OwnerLease?> TryAcquireWriterAsync(string ownerIdentity, CancellationToken cancellationToken);
    ValueTask<OwnerLeaseObservation?> GetWriterAsync(CancellationToken cancellationToken);
    ValueTask<OwnerLease?> TryTakeoverExpiredWriterAsync(
        long expectedWriterEpoch,
        string newOwnerIdentity,
        CancellationToken cancellationToken);
    ValueTask<ReleaseWriterLeaseChangeResult> RenewWriterAsync(OwnerFence writerFence, CancellationToken cancellationToken);
    ValueTask<ReleaseWriterLeaseChangeResult> ReleaseWriterAsync(OwnerFence writerFence, CancellationToken cancellationToken);
    ValueTask<PublicationBinding?> ReadBindingAsync(string releaseKey, CancellationToken cancellationToken);
    ValueTask<PublicationBinding> CommitBindingAsync(OwnerFence writerFence, PublicationBindingRequest request, CancellationToken cancellationToken);
    ValueTask<Page<PublicationBinding>> ListAsync(string? filter, string? cursor, CancellationToken cancellationToken);
}
