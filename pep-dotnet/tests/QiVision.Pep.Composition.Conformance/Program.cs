using QiVision.Pep.Catalog;
using QiVision.Pep.ComponentCatalog;
using QiVision.Pep.CompositionResolver;
using QiVision.Pep.CompositionValidator;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.ProductComposition;

var tests = new (string Name, Func<Task> Run)[]
{
    ("valid_assembly_resolves_with_complete_defaults_deterministically", ResolveAsync),
    ("multiple_instances_can_share_one_parameter_schema", SharedSchemaAsync),
    ("stale_product_catalog_snapshot_is_rejected_before_analysis", StaleAsync)
};
var passed = 0;
foreach (var test in tests)
{
    try { await test.Run(); Console.WriteLine($"PASS {test.Name}"); passed++; }
    catch (Exception ex) { Console.WriteLine($"FAIL {test.Name}: {ex}"); }
}
Console.WriteLine($"TOTAL={tests.Length} PASSED={passed} FAILED={tests.Length - passed}");
return passed == tests.Length ? 0 : 1;

static async Task ResolveAsync()
{
    var root = Temp();
    try
    {
        var assets = new FileAssetRepository(Path.Combine(root, "assets"));
        var fixture = await Fixture.CreateAsync(assets);
        var catalog = new ProductComponentCatalog(assets);
        var validator = new ProductAssemblyValidator(catalog);
        var resolver = new ProductAssemblyResolver(catalog, validator);
        var snapshot = await catalog.GetSnapshotAsync(default);
        var opened = ProductAssemblyRevisionIdentity.Open(fixture.Bundle);
        var validation = await validator.ValidateAsync(opened, snapshot.SnapshotId, default);
        Equal(0, validation.Findings.Count, "Reference assembly must validate without findings.");
        var first = await resolver.ResolveAsync(opened, snapshot.SnapshotId, default);
        var second = await resolver.ResolveAsync(opened, snapshot.SnapshotId, default);
        True(first.Resolution is not null, "Resolution must succeed.");
        True(first.Resolution!.CanonicalBytes.Span.SequenceEqual(second.Resolution!.CanonicalBytes.Span), "Resolution must be byte deterministic.");
        var document = QiVision.Pep.Domain.ProductComposition.ProductCompositionContractParser.ParseResolution(
            first.Resolution.CanonicalBytes.Span,
            new Dictionary<string, QiVision.Pep.Domain.ProductComposition.ProductParameterSchema>
            {
                [fixture.Schema.Identity.Digest.Tagged] = QiVision.Pep.Domain.ProductComposition.ProductCompositionContractParser.ParseParameterSchema(fixture.Schema.Bytes.Span)
            });
        Equal(1, document.Value.Components[0].Parameters.Count, "All schema parameters must be expanded.");
        Equal("operator-enabled", document.Value.Components[0].Parameters[0].ParameterId, "Default expansion must use schema order.");
    }
    finally { Directory.Delete(root, true); }
}

static async Task StaleAsync()
{
    var root = Temp();
    try
    {
        var assets = new FileAssetRepository(Path.Combine(root, "assets"));
        var fixture = await Fixture.CreateAsync(assets);
        var catalog = new ProductComponentCatalog(assets);
        var stale = await catalog.GetSnapshotAsync(default);
        var bytes = fixture.Schema.Bytes.ToArray();
        await assets.PutImmutableAsync(new AssetSnapshot(
            new AssetIdentity(ProductCatalogAssetKinds.ProductParameterSchema, "schema.unrelated", "1.0.0", Sha256Digest.Compute(bytes)), bytes), default);
        var validator = new ProductAssemblyValidator(catalog);
        try
        {
            _ = await validator.ValidateAsync(ProductAssemblyRevisionIdentity.Open(fixture.Bundle), stale.SnapshotId, default);
            throw new Exception("Stale snapshot was accepted.");
        }
        catch (ProductCatalogSnapshotMismatchException) { }
    }
    finally { Directory.Delete(root, true); }
}

static async Task SharedSchemaAsync()
{
    var root = Temp();
    try
    {
        var assets = new FileAssetRepository(Path.Combine(root, "assets"));
        var fixture = await Fixture.CreateAsync(assets);
        var originalComposition = ProductCompositionContractParser.ParseComposition(fixture.Bundle.Composition.Bytes.Span);
        var first = originalComposition.Instances.Single();
        var composition = new ProductComposition
        {
            Schema = originalComposition.Schema,
            CompositionId = originalComposition.CompositionId,
            Version = originalComposition.Version,
            Instances =
            [
                first,
                new ProductComponentInstance
                {
                    InstanceId = "shell.secondary",
                    ComponentId = first.ComponentId,
                    Version = first.Version,
                    ManifestDigest = first.ManifestDigest,
                    ParameterSchemaDigest = first.ParameterSchemaDigest,
                    ParameterValues = []
                }
            ],
            Relations = []
        };
        var compositionBytes = Pep8IdentityProjection.CreateCompositionProjection(composition);
        var compositionAsset = new AssetSnapshot(
            new AssetIdentity(ProductCatalogAssetKinds.ProductComposition, composition.CompositionId,
                composition.Version, Sha256Digest.Compute(compositionBytes)),
            compositionBytes);
        var originalDefinition = ProductCompositionContractParser.ParseProductDefinitionV02(fixture.Bundle.Definition.SourceBytes.Span);
        var definition = new ProductDefinitionV02
        {
            Schema = originalDefinition.Schema,
            Identity = originalDefinition.Identity,
            PlatformRelease = originalDefinition.PlatformRelease,
            Capabilities = originalDefinition.Capabilities,
            Extensions = originalDefinition.Extensions,
            Template = originalDefinition.Template,
            Brand = originalDefinition.Brand,
            Licensing = originalDefinition.Licensing,
            ProductComposition = new ExactAssetReference
            {
                AssetId = composition.CompositionId,
                Version = composition.Version,
                ContentDigest = compositionAsset.Identity.Digest.Tagged
            },
            ProductUiComposition = originalDefinition.ProductUiComposition
        };
        var definitionBytes = Pep8IdentityProjection.CreateProductDefinitionV02SemanticProjection(definition);
        var definitionDigest = Sha256Digest.Compute(definitionBytes);
        var openedDefinition = new OpenedDefinition(
            new DefinitionSummary(definition.Identity.ProductId, definition.Identity.ProductVersion,
                definition.Identity.DisplayName, definitionDigest, DefinitionRevision.ComputeSourceRevision(definitionBytes)),
            definitionBytes,
            new CanonicalDocument(ProjectionVersions.DefinitionSemanticV2, definitionDigest, definitionBytes));
        var bundle = new ProductAssemblyRevisionBundle(openedDefinition, compositionAsset,
            fixture.Bundle.UiComposition, fixture.Bundle.EditorHints, "test", DateTimeOffset.UnixEpoch);
        var catalog = new ProductComponentCatalog(assets);
        var validator = new ProductAssemblyValidator(catalog);
        var resolver = new ProductAssemblyResolver(catalog, validator);
        var snapshot = await catalog.GetSnapshotAsync(default);

        var result = await resolver.ResolveAsync(ProductAssemblyRevisionIdentity.Open(bundle), snapshot.SnapshotId, default);

        True(result.Resolution is not null, "Two component instances sharing one schema must resolve.");
        var document = ProductCompositionContractParser.ParseResolution(result.Resolution!.CanonicalBytes.Span,
            new Dictionary<string, ProductParameterSchema>
            {
                [fixture.Schema.Identity.Digest.Tagged] = ProductCompositionContractParser.ParseParameterSchema(fixture.Schema.Bytes.Span)
            });
        Equal(2, document.Value.Components.Count, "Both component instances must appear in the resolution.");
    }
    finally { Directory.Delete(root, true); }
}

static string Temp() { var path = Path.Combine(Path.GetTempPath(), "qivision-pep8-composition-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path); return path; }
static void True(bool value, string message) { if (!value) throw new Exception(message); }
static void Equal<T>(T expected, T actual, string message) where T : notnull { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{message} expected={expected} actual={actual}"); }
