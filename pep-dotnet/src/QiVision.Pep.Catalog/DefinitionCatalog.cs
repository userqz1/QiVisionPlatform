using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;
using System.Text;

namespace QiVision.Pep.Catalog;

public static class DefinitionCatalog
{
    public static OpenedDefinition CreateSnapshot(ReadOnlyMemory<byte> sourceBytes)
    {
        try
        {
            var ownedSource = sourceBytes.ToArray();
            var parsed = ProductDefinitionParser.Parse(ownedSource);
            var semanticBytes = ProductDefinitionParser.CreateSemanticProjection(parsed);
            var semanticDigest = Sha256Digest.Compute(semanticBytes);
            var sourceRevision = DefinitionRevision.ComputeSourceRevision(ownedSource);
            return new OpenedDefinition(
                new DefinitionSummary(
                    parsed.Identity.ProductId,
                    parsed.Identity.ProductVersion,
                    parsed.Identity.DisplayName,
                    semanticDigest,
                    sourceRevision),
                ownedSource,
                new CanonicalDocument(ProjectionVersions.DefinitionSemantic, semanticDigest, semanticBytes));
        }
        catch (Exception exception) when (exception is PepCanonicalizationException or DecoderFallbackException)
        {
            throw new CatalogException(
                CatalogErrorCodes.DefinitionIntegrity,
                "Product Definition bytes are not a valid PEP-0 Product Definition v0.1 document.",
                exception);
        }
    }

    internal static OpenedDefinition VerifySnapshot(OpenedDefinition supplied)
    {
        ArgumentNullException.ThrowIfNull(supplied);
        var computed = CreateSnapshot(supplied.SourceBytes);
        if (computed.Summary != supplied.Summary ||
            !string.Equals(computed.SemanticProjection.Projection, supplied.SemanticProjection.Projection, StringComparison.Ordinal) ||
            computed.SemanticProjection.Digest != supplied.SemanticProjection.Digest ||
            !computed.SemanticProjection.CanonicalBytes.Span.SequenceEqual(supplied.SemanticProjection.CanonicalBytes.Span))
        {
            throw new CatalogException(
                CatalogErrorCodes.DefinitionIntegrity,
                "The supplied Definition summary or semantic projection does not match its source bytes.");
        }

        return computed;
    }
}
