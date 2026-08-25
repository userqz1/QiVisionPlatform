using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Domain.ProductComposition;

public static class Pep8IdentityProjection
{
    public static byte[] CreateComponentManifestProjection(ProductComponentManifest manifest)
    {
        ProductCompositionContractParser.ValidateComponentManifest(manifest);
        return CanonicalJson.Serialize(manifest, ProductCompositionContractParser.JsonOptions);
    }

    public static Sha256Digest ComputeComponentManifestDigest(ProductComponentManifest manifest) =>
        Sha256Digest.Compute(CreateComponentManifestProjection(manifest));

    public static byte[] CreateParameterSchemaProjection(ProductParameterSchema schema)
    {
        ProductCompositionContractParser.ValidateParameterSchema(schema);
        return CanonicalJson.Serialize(schema, ProductCompositionContractParser.JsonOptions);
    }

    public static Sha256Digest ComputeParameterSchemaDigest(ProductParameterSchema schema) =>
        Sha256Digest.Compute(CreateParameterSchemaProjection(schema));

    public static byte[] CreateCompositionProjection(ProductComposition composition)
    {
        ProductCompositionContractParser.ValidateComposition(composition);
        return CanonicalJson.Serialize(composition, ProductCompositionContractParser.JsonOptions);
    }

    public static Sha256Digest ComputeCompositionDigest(ProductComposition composition) =>
        Sha256Digest.Compute(CreateCompositionProjection(composition));

    public static byte[] CreateUiCompositionProjection(ProductUiComposition composition)
    {
        ProductCompositionContractParser.ValidateUiComposition(composition);
        return CanonicalJson.Serialize(composition, ProductCompositionContractParser.JsonOptions);
    }

    public static Sha256Digest ComputeUiCompositionDigest(ProductUiComposition composition) =>
        Sha256Digest.Compute(CreateUiCompositionProjection(composition));

    public static byte[] CreateProductDefinitionV02SemanticProjection(ProductDefinitionV02 definition)
    {
        ProductCompositionContractParser.ValidateProductDefinitionV02(definition);
        return CanonicalJson.Serialize(definition, ProductCompositionContractParser.JsonOptions);
    }

    public static Sha256Digest ComputeProductDefinitionV02SemanticDigest(ProductDefinitionV02 definition) =>
        Sha256Digest.Compute(CreateProductDefinitionV02SemanticProjection(definition));

    public static byte[] CreateResolutionProjection(ResolvedProductComposition resolution)
    {
        ProductCompositionContractParser.ValidateResolution(resolution);
        return CanonicalJson.Serialize(resolution, ProductCompositionContractParser.JsonOptions);
    }

    public static Sha256Digest ComputeResolutionDigest(ResolvedProductComposition resolution) =>
        Sha256Digest.Compute(CreateResolutionProjection(resolution));

    public static byte[] CreateEditorHintsStorageBytes(EditorHints hints)
    {
        ProductCompositionContractParser.ValidateEditorHints(hints);
        return CanonicalJson.Serialize(hints, ProductCompositionContractParser.JsonOptions);
    }
}
