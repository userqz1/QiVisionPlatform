using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Contracts.Application;

public sealed record CanonicalDocument(
    string Projection,
    Sha256Digest Digest,
    ReadOnlyMemory<byte> CanonicalBytes);

public sealed record DefinitionSummary(
    string ProductId,
    string ProductVersion,
    string DisplayName,
    Sha256Digest SemanticDigest,
    Sha256Digest SourceRevision);

public sealed record OpenedDefinition(
    DefinitionSummary Summary,
    ReadOnlyMemory<byte> SourceBytes,
    CanonicalDocument SemanticProjection);

public sealed record DefinitionSaveResult(
    Sha256Digest SemanticDigest,
    Sha256Digest SourceRevision);

public sealed record AssetIdentity(
    string Kind,
    string Id,
    string Version,
    Sha256Digest Digest);

public sealed record AssetSnapshot(
    AssetIdentity Identity,
    ReadOnlyMemory<byte> Bytes);

public sealed record ArtifactRef(string ArtifactId, string MediaType, Sha256Digest Digest);

public sealed record PlanBlobRef(string Uri, string Projection, Sha256Digest Digest);
