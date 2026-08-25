using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;

namespace QiVision.Pep.Domain.ProductComposition;

public sealed record ProductDefinitionV02MigrationResult(
    ProductDefinitionV02 Definition,
    byte[] CanonicalSourceBytes,
    Sha256Digest SourceRevision,
    Sha256Digest SemanticDigest);

public static class ProductDefinitionV02Migration
{
    public static ProductDefinitionV02MigrationResult Migrate(
        ProductDefinition source,
        ExactAssetReference productComposition,
        ExactAssetReference productUiComposition)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(productComposition);
        ArgumentNullException.ThrowIfNull(productUiComposition);

        _ = ProductDefinitionParser.CreateSemanticProjection(source);
        var migrated = new ProductDefinitionV02
        {
            Schema = ProductCompositionContractParser.ProductDefinitionSchema,
            Identity = source.Identity,
            PlatformRelease = source.PlatformRelease,
            Capabilities = source.Capabilities.Order(StringComparer.Ordinal).ToArray(),
            Extensions = source.Extensions
                .OrderBy(item => item.ExtensionId, StringComparer.Ordinal)
                .ThenBy(item => item.VersionRange, StringComparer.Ordinal)
                .ToArray(),
            Template = source.Template,
            Brand = source.Brand,
            Licensing = new LicensingDefinitionV02
            {
                FeatureMap = source.Licensing.FeatureMap
                    .OrderBy(static pair => pair.Key, StringComparer.Ordinal)
                    .Select(static pair => new LicenseFeatureBinding { OwnerId = pair.Key, FeatureId = pair.Value })
                    .ToArray()
            },
            ProductComposition = productComposition,
            ProductUiComposition = productUiComposition
        };

        var canonicalSource = Pep8IdentityProjection.CreateProductDefinitionV02SemanticProjection(migrated);
        return new ProductDefinitionV02MigrationResult(
            migrated,
            canonicalSource,
            DefinitionRevision.ComputeSourceRevision(canonicalSource),
            Sha256Digest.Compute(canonicalSource));
    }
}
