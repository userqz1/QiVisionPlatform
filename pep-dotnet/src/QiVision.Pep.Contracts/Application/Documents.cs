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

public enum DefinitionSaveOutcome
{
    Saved,
    NotFound,
    RevisionConflict
}

public sealed record DefinitionConditionalSaveResult
{
    public DefinitionConditionalSaveResult(DefinitionSaveOutcome outcome, DefinitionSaveResult? saved)
    {
        if (!Enum.IsDefined(outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown conditional-save outcome.");
        }

        if ((outcome == DefinitionSaveOutcome.Saved) != (saved is not null))
        {
            throw new ArgumentException("Saved requires a payload; non-saved outcomes forbid one.", nameof(saved));
        }

        Outcome = outcome;
        Saved = saved;
    }

    public DefinitionSaveOutcome Outcome { get; }
    public DefinitionSaveResult? Saved { get; }
}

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
