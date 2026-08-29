using System.Text.Json.Serialization;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Contracts.Serialization;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.ProductComposition;

namespace QiVision.Pep.Contracts.Application;

public static class ProductCatalogAssetKinds
{
    public const string PlatformRelease = "platform-release";
    public const string Capability = "capability";
    public const string Extension = "extension";
    public const string Template = "template";
    public const string Feature = "feature";
    public const string ProductComponentManifest = "product-component-manifest";
    public const string ProductParameterSchema = "product-parameter-schema";
    public const string EditorHints = "editor-hints";
    public const string ProductComposition = "product-composition";
    public const string ProductUiComposition = "product-ui-composition";

    public static IReadOnlySet<string> SnapshotV2Kinds { get; } = new HashSet<string>(
        [
            PlatformRelease,
            Capability,
            Extension,
            Template,
            Feature,
            ProductComponentManifest,
            ProductParameterSchema
        ],
        StringComparer.Ordinal);
}

public sealed class ProductAssemblyIdentity
{
    [JsonConstructor]
    public ProductAssemblyIdentity(string productId, string productVersion)
    {
        ProductId = RequireText(productId, nameof(productId));
        ProductVersion = RequireText(productVersion, nameof(productVersion));
    }

    public string ProductId { get; }
    public string ProductVersion { get; }

    private static string RequireText(string value, string name) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new ArgumentException("Value must not be empty.", name)
            : value;
}

public sealed class ProductCatalogSnapshotProjection
{
    [JsonConstructor]
    public ProductCatalogSnapshotProjection(string projection, IReadOnlyList<AssetIdentity> assets)
    {
        if (!string.Equals(projection, ProjectionVersions.CatalogSnapshotV2, StringComparison.Ordinal))
        {
            throw new ArgumentException($"Projection must be {ProjectionVersions.CatalogSnapshotV2}.", nameof(projection));
        }

        ArgumentNullException.ThrowIfNull(assets);
        var copy = assets.ToArray();
        for (var index = 0; index < copy.Length; index++)
        {
            ProductAssemblyContractValidation.ValidateCatalogIdentity(copy[index]);
            if (index > 0 &&
                (ProductAssemblyContractValidation.HasSameIdentityKey(copy[index - 1], copy[index]) ||
                 ProductAssemblyContractValidation.CompareIdentity(copy[index - 1], copy[index]) >= 0))
            {
                throw new ArgumentException("Catalog Snapshot assets must be strictly ordered and unique.", nameof(assets));
            }
        }

        Projection = projection;
        Assets = copy;
    }

    public string Projection { get; }
    public IReadOnlyList<AssetIdentity> Assets { get; }
}

public static class ProductCatalogSnapshotIdentity
{
    public static CatalogSnapshot Create(IEnumerable<AssetIdentity> assets)
    {
        ArgumentNullException.ThrowIfNull(assets);
        var sorted = assets
            .OrderBy(item => item.Kind, StringComparer.Ordinal)
            .ThenBy(item => item.Id, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ThenBy(item => item.Digest.Hex, StringComparer.Ordinal)
            .ToArray();
        var projection = new ProductCatalogSnapshotProjection(ProjectionVersions.CatalogSnapshotV2, sorted);
        var bytes = CanonicalJson.Serialize(projection, PepContractJson.Options);
        var digest = Sha256Digest.Compute(bytes);
        return new CatalogSnapshot(
            "catalog-sha256-" + digest.Hex,
            new CanonicalDocument(ProjectionVersions.CatalogSnapshotV2, digest, bytes));
    }
}

public sealed class ProductComponentReadBundle
{
    [JsonConstructor]
    public ProductComponentReadBundle(
        AssetSnapshot manifest,
        AssetSnapshot parameterSchema,
        AssetSnapshot? editorHints)
    {
        Manifest = ProductAssemblyContractValidation.CopyAndValidateManifest(manifest);
        ParameterSchema = ProductAssemblyContractValidation.CopyAndValidateParameterSchema(parameterSchema);
        EditorHints = editorHints is null
            ? null
            : ProductAssemblyContractValidation.CopyAndValidateEditorHints(editorHints);

        var manifestValue = ProductCompositionContractParser.ParseComponentManifest(Manifest.Bytes.Span);
        var schemaValue = ProductCompositionContractParser.ParseParameterSchema(ParameterSchema.Bytes.Span);
        if (!string.Equals(manifestValue.ParameterSchema.AssetId, ParameterSchema.Identity.Id, StringComparison.Ordinal) ||
            !string.Equals(manifestValue.ParameterSchema.Version, ParameterSchema.Identity.Version, StringComparison.Ordinal) ||
            !string.Equals(manifestValue.ParameterSchema.ContentDigest, ParameterSchema.Identity.Digest.Tagged, StringComparison.Ordinal) ||
            !string.Equals(schemaValue.OwnerComponentId, manifestValue.ComponentId, StringComparison.Ordinal))
        {
            throw new ArgumentException("Component Manifest and Parameter Schema do not bind each other.", nameof(parameterSchema));
        }

        if (EditorHints is not null)
        {
            var hints = ProductCompositionContractParser.ParseEditorHints(EditorHints.Bytes.Span);
            if (!string.Equals(hints.TargetParameterSchema.AssetId, ParameterSchema.Identity.Id, StringComparison.Ordinal) ||
                !string.Equals(hints.TargetParameterSchema.Version, ParameterSchema.Identity.Version, StringComparison.Ordinal) ||
                !string.Equals(hints.TargetParameterSchema.ContentDigest, ParameterSchema.Identity.Digest.Tagged, StringComparison.Ordinal))
            {
                throw new ArgumentException("Editor Hints do not target the bundled Parameter Schema.", nameof(editorHints));
            }
        }
    }

    public AssetSnapshot Manifest { get; }
    public AssetSnapshot ParameterSchema { get; }
    public AssetSnapshot? EditorHints { get; }
}

public sealed class ProductComponentPage
{
    [JsonConstructor]
    public ProductComponentPage(
        string catalogSnapshotId,
        IReadOnlyList<ProductComponentReadBundle> items,
        string? nextCursor)
    {
        ProductAssemblyContractValidation.ValidateCatalogSnapshotId(catalogSnapshotId, nameof(catalogSnapshotId));
        ArgumentNullException.ThrowIfNull(items);
        if (items.Any(static item => item is null))
        {
            throw new ArgumentException("Component page items must not contain null.", nameof(items));
        }
        CatalogSnapshotId = catalogSnapshotId;
        Items = items.ToArray();
        NextCursor = nextCursor;
    }

    public string CatalogSnapshotId { get; }
    public IReadOnlyList<ProductComponentReadBundle> Items { get; }
    public string? NextCursor { get; }
}

public sealed class ProductAssemblyRevisionBundle
{
    [JsonConstructor]
    public ProductAssemblyRevisionBundle(
        OpenedDefinition definition,
        AssetSnapshot composition,
        AssetSnapshot uiComposition,
        AssetSnapshot? editorHints,
        string actor,
        DateTimeOffset savedUtc)
    {
        ArgumentNullException.ThrowIfNull(definition);
        Definition = ProductAssemblyContractValidation.CopyAndValidateDefinition(definition);
        Composition = ProductAssemblyContractValidation.CopyAndValidateComposition(composition);
        UiComposition = ProductAssemblyContractValidation.CopyAndValidateUiComposition(uiComposition);
        EditorHints = editorHints is null
            ? null
            : ProductAssemblyContractValidation.CopyAndValidateEditorHints(editorHints);
        Actor = string.IsNullOrWhiteSpace(actor)
            ? throw new ArgumentException("Actor must not be empty.", nameof(actor))
            : actor;
        SavedUtc = savedUtc.Offset == TimeSpan.Zero
            ? savedUtc
            : throw new ArgumentException("Saved time must use the UTC offset.", nameof(savedUtc));

        var definitionValue = ProductCompositionContractParser.ParseProductDefinitionV02(Definition.SourceBytes.Span);
        ProductAssemblyContractValidation.RequireReference(definitionValue.ProductComposition, Composition.Identity, nameof(composition));
        ProductAssemblyContractValidation.RequireReference(definitionValue.ProductUiComposition, UiComposition.Identity, nameof(uiComposition));
    }

    public OpenedDefinition Definition { get; }
    public AssetSnapshot Composition { get; }
    public AssetSnapshot UiComposition { get; }
    public AssetSnapshot? EditorHints { get; }
    public string Actor { get; }
    public DateTimeOffset SavedUtc { get; }
}

public sealed class OpenedProductAssembly
{
    [JsonConstructor]
    public OpenedProductAssembly(ProductAssemblyRevisionBundle bundle, Sha256Digest assemblyRevision)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        var expected = ProductAssemblyRevisionIdentity.Compute(bundle);
        if (assemblyRevision != expected)
        {
            throw new ArgumentException("Assembly revision does not match the Revision Bundle.", nameof(assemblyRevision));
        }

        Bundle = bundle;
        AssemblyRevision = assemblyRevision;
    }

    public ProductAssemblyRevisionBundle Bundle { get; }
    public Sha256Digest AssemblyRevision { get; }
}

public sealed class ProductAssemblyRevisionProjection
{
    [JsonConstructor]
    public ProductAssemblyRevisionProjection(
        string projection,
        Sha256Digest definitionSourceRevision,
        Sha256Digest definitionSemanticDigest,
        AssetIdentity composition,
        AssetIdentity uiComposition,
        AssetIdentity? editorHints)
    {
        if (!string.Equals(projection, ProjectionVersions.ProductAssemblyRevision, StringComparison.Ordinal))
        {
            throw new ArgumentException($"Projection must be {ProjectionVersions.ProductAssemblyRevision}.", nameof(projection));
        }

        ProductAssemblyContractValidation.ValidateDigest(definitionSourceRevision, nameof(definitionSourceRevision));
        ProductAssemblyContractValidation.ValidateDigest(definitionSemanticDigest, nameof(definitionSemanticDigest));
        ProductAssemblyContractValidation.ValidateAssetIdentity(
            composition, ProductCatalogAssetKinds.ProductComposition, nameof(composition));
        ProductAssemblyContractValidation.ValidateAssetIdentity(
            uiComposition, ProductCatalogAssetKinds.ProductUiComposition, nameof(uiComposition));
        if (editorHints is not null)
        {
            ProductAssemblyContractValidation.ValidateAssetIdentity(
                editorHints, ProductCatalogAssetKinds.EditorHints, nameof(editorHints));
        }

        Projection = projection;
        DefinitionSourceRevision = definitionSourceRevision;
        DefinitionSemanticDigest = definitionSemanticDigest;
        Composition = composition;
        UiComposition = uiComposition;
        EditorHints = editorHints;
    }

    public string Projection { get; }
    public Sha256Digest DefinitionSourceRevision { get; }
    public Sha256Digest DefinitionSemanticDigest { get; }
    public AssetIdentity Composition { get; }
    public AssetIdentity UiComposition { get; }
    public AssetIdentity? EditorHints { get; }
}

public static class ProductAssemblyRevisionIdentity
{
    public static Sha256Digest Compute(ProductAssemblyRevisionBundle bundle)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        var projection = new ProductAssemblyRevisionProjection(
            ProjectionVersions.ProductAssemblyRevision,
            bundle.Definition.Summary.SourceRevision,
            bundle.Definition.Summary.SemanticDigest,
            bundle.Composition.Identity,
            bundle.UiComposition.Identity,
            bundle.EditorHints?.Identity);
        return Sha256Digest.Compute(CanonicalJson.Serialize(projection, PepContractJson.Options));
    }

    public static OpenedProductAssembly Open(ProductAssemblyRevisionBundle bundle) =>
        new(bundle, Compute(bundle));
}

public sealed class ProductAssemblySaveResult
{
    [JsonConstructor]
    public ProductAssemblySaveResult(
        ProductAssemblyIdentity identity,
        Sha256Digest assemblyRevision,
        Sha256Digest definitionSourceRevision,
        Sha256Digest definitionSemanticDigest,
        AssetIdentity composition,
        AssetIdentity uiComposition,
        AssetIdentity? editorHints)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ProductAssemblyContractValidation.ValidateDigest(assemblyRevision, nameof(assemblyRevision));
        ProductAssemblyContractValidation.ValidateDigest(definitionSourceRevision, nameof(definitionSourceRevision));
        ProductAssemblyContractValidation.ValidateDigest(definitionSemanticDigest, nameof(definitionSemanticDigest));
        ProductAssemblyContractValidation.ValidateAssetIdentity(
            composition, ProductCatalogAssetKinds.ProductComposition, nameof(composition));
        ProductAssemblyContractValidation.ValidateAssetIdentity(
            uiComposition, ProductCatalogAssetKinds.ProductUiComposition, nameof(uiComposition));
        if (editorHints is not null)
        {
            ProductAssemblyContractValidation.ValidateAssetIdentity(
                editorHints, ProductCatalogAssetKinds.EditorHints, nameof(editorHints));
        }

        Identity = identity;
        AssemblyRevision = assemblyRevision;
        DefinitionSourceRevision = definitionSourceRevision;
        DefinitionSemanticDigest = definitionSemanticDigest;
        Composition = composition;
        UiComposition = uiComposition;
        EditorHints = editorHints;
    }

    public ProductAssemblyIdentity Identity { get; }
    public Sha256Digest AssemblyRevision { get; }
    public Sha256Digest DefinitionSourceRevision { get; }
    public Sha256Digest DefinitionSemanticDigest { get; }
    public AssetIdentity Composition { get; }
    public AssetIdentity UiComposition { get; }
    public AssetIdentity? EditorHints { get; }

    public static ProductAssemblySaveResult From(OpenedProductAssembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var bundle = assembly.Bundle;
        return new ProductAssemblySaveResult(
            new ProductAssemblyIdentity(bundle.Definition.Summary.ProductId, bundle.Definition.Summary.ProductVersion),
            assembly.AssemblyRevision,
            bundle.Definition.Summary.SourceRevision,
            bundle.Definition.Summary.SemanticDigest,
            bundle.Composition.Identity,
            bundle.UiComposition.Identity,
            bundle.EditorHints?.Identity);
    }
}

public enum ProductAssemblySaveOutcome
{
    Saved,
    NotFound,
    RevisionConflict
}

public sealed class ProductAssemblyConditionalSaveResult
{
    [JsonConstructor]
    public ProductAssemblyConditionalSaveResult(ProductAssemblySaveOutcome outcome, ProductAssemblySaveResult? saved)
    {
        if (!Enum.IsDefined(outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown Product Assembly save outcome.");
        }

        if ((outcome == ProductAssemblySaveOutcome.Saved) != (saved is not null))
        {
            throw new ArgumentException("Saved requires a payload; non-saved outcomes forbid one.", nameof(saved));
        }

        Outcome = outcome;
        Saved = saved;
    }

    public ProductAssemblySaveOutcome Outcome { get; }
    public ProductAssemblySaveResult? Saved { get; }
}

public sealed record GetProductCatalogSnapshotQuery;

public sealed class ListProductComponentsQuery
{
    [JsonConstructor]
    public ListProductComponentsQuery(string catalogSnapshotId, string? filter, string? cursor)
    {
        ProductAssemblyContractValidation.ValidateCatalogSnapshotId(catalogSnapshotId, nameof(catalogSnapshotId));
        CatalogSnapshotId = catalogSnapshotId;
        Filter = filter;
        Cursor = cursor;
    }

    public string CatalogSnapshotId { get; }
    public string? Filter { get; }
    public string? Cursor { get; }
}

public sealed class OpenProductAssemblyQuery
{
    [JsonConstructor]
    public OpenProductAssemblyQuery(ProductAssemblyIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        Identity = identity;
    }

    public ProductAssemblyIdentity Identity { get; }
}

public sealed class ValidateProductAssemblyQuery
{
    [JsonConstructor]
    public ValidateProductAssemblyQuery(OpenedProductAssembly assembly, string catalogSnapshotId)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ProductAssemblyContractValidation.ValidateCatalogSnapshotId(catalogSnapshotId, nameof(catalogSnapshotId));
        Assembly = assembly;
        CatalogSnapshotId = catalogSnapshotId;
    }

    public OpenedProductAssembly Assembly { get; }
    public string CatalogSnapshotId { get; }
}

public sealed class ResolveProductAssemblyQuery
{
    [JsonConstructor]
    public ResolveProductAssemblyQuery(OpenedProductAssembly assembly, string catalogSnapshotId)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ProductAssemblyContractValidation.ValidateCatalogSnapshotId(catalogSnapshotId, nameof(catalogSnapshotId));
        Assembly = assembly;
        CatalogSnapshotId = catalogSnapshotId;
    }

    public OpenedProductAssembly Assembly { get; }
    public string CatalogSnapshotId { get; }
}

public sealed class SaveProductAssemblyCommand
{
    [JsonConstructor]
    public SaveProductAssemblyCommand(
        ProductAssemblyIdentity identity,
        ProductAssemblyRevisionBundle bundle,
        Sha256Digest expectedAssemblyRevision)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(bundle);
        ProductAssemblyContractValidation.ValidateDigest(expectedAssemblyRevision, nameof(expectedAssemblyRevision));
        if (!string.Equals(identity.ProductId, bundle.Definition.Summary.ProductId, StringComparison.Ordinal) ||
            !string.Equals(identity.ProductVersion, bundle.Definition.Summary.ProductVersion, StringComparison.Ordinal))
        {
            throw new ArgumentException("Command identity does not match the Revision Bundle Definition.", nameof(identity));
        }

        Identity = identity;
        Bundle = bundle;
        ExpectedAssemblyRevision = expectedAssemblyRevision;
    }

    public ProductAssemblyIdentity Identity { get; }
    public ProductAssemblyRevisionBundle Bundle { get; }
    public Sha256Digest ExpectedAssemblyRevision { get; }
}

public sealed class ProductAssemblyFinding
{
    [JsonConstructor]
    public ProductAssemblyFinding(
        string code,
        PepErrorCategory category,
        string ruleId,
        string path,
        string message,
        ValidationSeverity severity)
    {
        Code = ProductAssemblyContractValidation.RequirePepErrorCode(code, nameof(code));
        Category = Enum.IsDefined(category)
            ? category
            : throw new ArgumentOutOfRangeException(nameof(category), category, "Unknown error category.");
        RuleId = ProductAssemblyContractValidation.RequireText(ruleId, nameof(ruleId));
        Path = ProductAssemblyContractValidation.RequireText(path, nameof(path));
        Message = ProductAssemblyContractValidation.RequireText(message, nameof(message));
        Severity = Enum.IsDefined(severity)
            ? severity
            : throw new ArgumentOutOfRangeException(nameof(severity), severity, "Unknown finding severity.");
    }

    public string Code { get; }
    public PepErrorCategory Category { get; }
    public string RuleId { get; }
    public string Path { get; }
    public string Message { get; }
    public ValidationSeverity Severity { get; }
}

public sealed class ProductAssemblyValidationResult
{
    [JsonConstructor]
    public ProductAssemblyValidationResult(
        Sha256Digest inputAssemblyRevision,
        string catalogSnapshotId,
        IReadOnlyList<ProductAssemblyFinding> findings)
    {
        ProductAssemblyContractValidation.ValidateCatalogSnapshotId(catalogSnapshotId, nameof(catalogSnapshotId));
        ProductAssemblyContractValidation.ValidateDigest(inputAssemblyRevision, nameof(inputAssemblyRevision));
        ArgumentNullException.ThrowIfNull(findings);
        if (findings.Any(static finding => finding is null))
        {
            throw new ArgumentException("Validation findings must not contain null.", nameof(findings));
        }
        InputAssemblyRevision = inputAssemblyRevision;
        CatalogSnapshotId = catalogSnapshotId;
        Findings = findings.ToArray();
    }

    public Sha256Digest InputAssemblyRevision { get; }
    public string CatalogSnapshotId { get; }
    public IReadOnlyList<ProductAssemblyFinding> Findings { get; }
}

public sealed class ProductAssemblyResolutionResult
{
    [JsonConstructor]
    public ProductAssemblyResolutionResult(
        Sha256Digest inputAssemblyRevision,
        string catalogSnapshotId,
        CanonicalDocument? resolution,
        IReadOnlyList<string> minimalConflictSet)
    {
        ProductAssemblyContractValidation.ValidateCatalogSnapshotId(catalogSnapshotId, nameof(catalogSnapshotId));
        ProductAssemblyContractValidation.ValidateDigest(inputAssemblyRevision, nameof(inputAssemblyRevision));

        ArgumentNullException.ThrowIfNull(minimalConflictSet);
        if ((resolution is null) == (minimalConflictSet.Count == 0))
        {
            throw new ArgumentException("Resolution success requires a document and no conflicts; failure requires no document and at least one conflict.", nameof(minimalConflictSet));
        }

        if (resolution is not null)
        {
            ProductAssemblyContractValidation.ValidateCanonicalDocument(
                resolution,
                ProjectionVersions.ProductCompositionResolution,
                nameof(resolution));
        }

        var conflicts = minimalConflictSet.ToArray();
        if (conflicts.Any(string.IsNullOrWhiteSpace) ||
            conflicts.Distinct(StringComparer.Ordinal).Count() != conflicts.Length ||
            !conflicts.SequenceEqual(conflicts.OrderBy(item => item, StringComparer.Ordinal), StringComparer.Ordinal))
        {
            throw new ArgumentException("Conflict items must be non-empty, unique and Ordinal-sorted.", nameof(minimalConflictSet));
        }

        InputAssemblyRevision = inputAssemblyRevision;
        CatalogSnapshotId = catalogSnapshotId;
        Resolution = resolution is null ? null : ProductAssemblyContractValidation.Copy(resolution);
        MinimalConflictSet = conflicts;
    }

    public Sha256Digest InputAssemblyRevision { get; }
    public string CatalogSnapshotId { get; }
    public CanonicalDocument? Resolution { get; }
    public IReadOnlyList<string> MinimalConflictSet { get; }
}

internal static class ProductAssemblyContractValidation
{
    public static int CompareIdentity(AssetIdentity left, AssetIdentity right)
    {
        var kind = string.CompareOrdinal(left.Kind, right.Kind);
        if (kind != 0) return kind;
        var id = string.CompareOrdinal(left.Id, right.Id);
        if (id != 0) return id;
        var version = string.CompareOrdinal(left.Version, right.Version);
        return version != 0 ? version : string.CompareOrdinal(left.Digest.Hex, right.Digest.Hex);
    }

    public static bool HasSameIdentityKey(AssetIdentity left, AssetIdentity right) =>
        string.Equals(left.Kind, right.Kind, StringComparison.Ordinal) &&
        string.Equals(left.Id, right.Id, StringComparison.Ordinal) &&
        string.Equals(left.Version, right.Version, StringComparison.Ordinal);

    public static void ValidateCatalogIdentity(AssetIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (!ProductCatalogAssetKinds.SnapshotV2Kinds.Contains(identity.Kind) ||
            string.IsNullOrWhiteSpace(identity.Id) ||
            string.IsNullOrWhiteSpace(identity.Version))
        {
            throw new ArgumentException("Catalog Snapshot identity has an unsupported kind or empty identity field.", nameof(identity));
        }
        ValidateDigest(identity.Digest, nameof(identity));
    }

    public static void ValidateCatalogSnapshotId(string value, string name)
    {
        const string prefix = "catalog-sha256-";
        if (string.IsNullOrWhiteSpace(value) ||
            !value.StartsWith(prefix, StringComparison.Ordinal) ||
            value.Length != prefix.Length + 64 ||
            value.AsSpan(prefix.Length).ContainsAnyExcept("0123456789abcdef"))
        {
            throw new ArgumentException("Catalog Snapshot ID is invalid.", name);
        }
    }

    public static string RequireText(string value, string name) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new ArgumentException("Value must not be empty.", name)
            : value;

    public static string RequirePepErrorCode(string value, string name)
    {
        var code = RequireText(value, name);
        return code.StartsWith("PEP.", StringComparison.Ordinal)
            ? code
            : throw new ArgumentException("Error code must use the PEP. namespace.", name);
    }

    public static void ValidateDigest(Sha256Digest digest, string name)
    {
        if (digest.Hex is not { Length: 64 } hex ||
            hex.Any(static character => character is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
        {
            throw new ArgumentException("SHA-256 digest is not a valid machine value.", name);
        }
    }

    public static void ValidateAssetIdentity(AssetIdentity identity, string kind, string name)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (!string.Equals(identity.Kind, kind, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(identity.Id) ||
            string.IsNullOrWhiteSpace(identity.Version))
        {
            throw new ArgumentException($"Asset identity must be a non-empty {kind} identity.", name);
        }
        ValidateDigest(identity.Digest, name);
    }

    public static AssetSnapshot CopyAndValidateManifest(AssetSnapshot snapshot)
    {
        var copy = CopyAndVerify(snapshot, ProductCatalogAssetKinds.ProductComponentManifest);
        var value = ProductCompositionContractParser.ParseComponentManifest(copy.Bytes.Span);
        RequireIdentity(copy.Identity, value.ComponentId, value.Version, nameof(snapshot));
        if (Pep8IdentityProjection.ComputeComponentManifestDigest(value) != copy.Identity.Digest)
        {
            throw new ArgumentException("Component Manifest digest is invalid.", nameof(snapshot));
        }
        return copy;
    }

    public static AssetSnapshot CopyAndValidateParameterSchema(AssetSnapshot snapshot)
    {
        var copy = CopyAndVerify(snapshot, ProductCatalogAssetKinds.ProductParameterSchema);
        var value = ProductCompositionContractParser.ParseParameterSchema(copy.Bytes.Span);
        RequireIdentity(copy.Identity, value.SchemaId, value.Version, nameof(snapshot));
        if (Pep8IdentityProjection.ComputeParameterSchemaDigest(value) != copy.Identity.Digest)
        {
            throw new ArgumentException("Parameter Schema digest is invalid.", nameof(snapshot));
        }
        return copy;
    }

    public static AssetSnapshot CopyAndValidateComposition(AssetSnapshot snapshot)
    {
        var copy = CopyAndVerify(snapshot, ProductCatalogAssetKinds.ProductComposition);
        var value = ProductCompositionContractParser.ParseComposition(copy.Bytes.Span);
        RequireIdentity(copy.Identity, value.CompositionId, value.Version, nameof(snapshot));
        if (Pep8IdentityProjection.ComputeCompositionDigest(value) != copy.Identity.Digest)
        {
            throw new ArgumentException("Product Composition digest is invalid.", nameof(snapshot));
        }
        return copy;
    }

    public static AssetSnapshot CopyAndValidateUiComposition(AssetSnapshot snapshot)
    {
        var copy = CopyAndVerify(snapshot, ProductCatalogAssetKinds.ProductUiComposition);
        var value = ProductCompositionContractParser.ParseUiComposition(copy.Bytes.Span);
        RequireIdentity(copy.Identity, value.UiCompositionId, value.Version, nameof(snapshot));
        if (Pep8IdentityProjection.ComputeUiCompositionDigest(value) != copy.Identity.Digest)
        {
            throw new ArgumentException("Product UI Composition digest is invalid.", nameof(snapshot));
        }
        return copy;
    }

    public static AssetSnapshot CopyAndValidateEditorHints(AssetSnapshot snapshot)
    {
        var copy = CopyAndVerify(snapshot, ProductCatalogAssetKinds.EditorHints);
        var value = ProductCompositionContractParser.ParseEditorHints(copy.Bytes.Span);
        if (Sha256Digest.Compute(Pep8IdentityProjection.CreateEditorHintsStorageBytes(value)) != copy.Identity.Digest)
        {
            throw new ArgumentException("Editor Hints digest is invalid.", nameof(snapshot));
        }
        return copy;
    }

    public static OpenedDefinition CopyAndValidateDefinition(OpenedDefinition definition)
    {
        if (!string.Equals(definition.SemanticProjection.Projection, ProjectionVersions.DefinitionSemanticV2, StringComparison.Ordinal))
        {
            throw new ArgumentException("Product Assembly requires Definition semantic projection v2.", nameof(definition));
        }

        var source = definition.SourceBytes.ToArray();
        var parsed = ProductCompositionContractParser.ParseProductDefinitionV02(source);
        var canonical = Pep8IdentityProjection.CreateProductDefinitionV02SemanticProjection(parsed);
        if (!source.AsSpan().SequenceEqual(canonical))
        {
            throw new ArgumentException("Definition v0.2 source must be canonical.", nameof(definition));
        }

        ValidateCanonicalDocument(definition.SemanticProjection, ProjectionVersions.DefinitionSemanticV2, nameof(definition));
        if (!definition.SemanticProjection.CanonicalBytes.Span.SequenceEqual(canonical) ||
            definition.Summary.SemanticDigest != definition.SemanticProjection.Digest ||
            definition.Summary.SourceRevision != DefinitionRevision.ComputeSourceRevision(source) ||
            !string.Equals(definition.Summary.ProductId, parsed.Identity.ProductId, StringComparison.Ordinal) ||
            !string.Equals(definition.Summary.ProductVersion, parsed.Identity.ProductVersion, StringComparison.Ordinal) ||
            !string.Equals(definition.Summary.DisplayName, parsed.Identity.DisplayName, StringComparison.Ordinal))
        {
            throw new ArgumentException("Definition summary, source and semantic projection do not agree.", nameof(definition));
        }

        return new OpenedDefinition(
            definition.Summary,
            source,
            Copy(definition.SemanticProjection));
    }

    public static void ValidateCanonicalDocument(CanonicalDocument document, string projection, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!string.Equals(document.Projection, projection, StringComparison.Ordinal) ||
            Sha256Digest.Compute(document.CanonicalBytes.Span) != document.Digest)
        {
            throw new ArgumentException("Canonical document projection or digest is invalid.", name);
        }
    }

    public static CanonicalDocument Copy(CanonicalDocument document) =>
        new(document.Projection, document.Digest, document.CanonicalBytes.ToArray());

    public static void RequireReference(ExactAssetReference reference, AssetIdentity identity, string name)
    {
        if (!string.Equals(reference.AssetId, identity.Id, StringComparison.Ordinal) ||
            !string.Equals(reference.Version, identity.Version, StringComparison.Ordinal) ||
            !string.Equals(reference.ContentDigest, identity.Digest.Tagged, StringComparison.Ordinal))
        {
            throw new ArgumentException("Definition exact asset reference does not match the bundled asset.", name);
        }
    }

    private static AssetSnapshot CopyAndVerify(AssetSnapshot snapshot, string kind)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(snapshot.Identity);
        if (!string.Equals(snapshot.Identity.Kind, kind, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(snapshot.Identity.Id) ||
            string.IsNullOrWhiteSpace(snapshot.Identity.Version) ||
            Sha256Digest.Compute(snapshot.Bytes.Span) != snapshot.Identity.Digest)
        {
            throw new ArgumentException("Asset identity, kind or digest is invalid.", nameof(snapshot));
        }
        return new AssetSnapshot(snapshot.Identity, snapshot.Bytes.ToArray());
    }

    private static void RequireIdentity(AssetIdentity identity, string id, string version, string name)
    {
        if (!string.Equals(identity.Id, id, StringComparison.Ordinal) ||
            !string.Equals(identity.Version, version, StringComparison.Ordinal))
        {
            throw new ArgumentException("Asset identity does not match its canonical contents.", name);
        }
    }
}
