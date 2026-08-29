using System.Text;
using QiVision.Pep.Catalog;
using QiVision.Pep.ComponentCatalog;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.ProductComposition;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;

var tests = new (string Name, Func<Task> Run)[]
{
    ("catalog_snapshot_v2_and_component_bundle_are_restart_stable", CatalogAsync),
    ("assembly_revision_bundle_is_atomic_conditional_and_durable", AssemblyAsync)
};
var passed = 0;
foreach (var test in tests)
{
    try { await test.Run(); Console.WriteLine($"PASS {test.Name}"); passed++; }
    catch (Exception ex) { Console.WriteLine($"FAIL {test.Name}: {ex}"); }
}
Console.WriteLine($"TOTAL={tests.Length} PASSED={passed} FAILED={tests.Length - passed}");
return passed == tests.Length ? 0 : 1;

static async Task CatalogAsync()
{
    var root = Temp();
    try
    {
        var assets = new FileAssetRepository(Path.Combine(root, "assets"));
        var fixture = await Fixture.CreateAsync(assets);
        var catalog = new ProductComponentCatalog(assets);
        var first = await catalog.GetSnapshotAsync(default);
        var second = await new ProductComponentCatalog(new FileAssetRepository(Path.Combine(root, "assets"))).GetSnapshotAsync(default);
        Equal(first.SnapshotId, second.SnapshotId, "Snapshot ID must survive restart.");
        True(first.Projection.CanonicalBytes.Span.SequenceEqual(second.Projection.CanonicalBytes.Span), "Snapshot bytes must survive restart.");
        var page = await catalog.ListAsync(first.SnapshotId, "reference.shell", null, default);
        Equal(1, page.Items.Count, "Exactly one component must be listed.");
        Equal(fixture.Manifest.Identity, page.Items[0].Manifest.Identity, "Manifest identity must be exact.");
        Equal(fixture.Schema.Identity, page.Items[0].ParameterSchema.Identity, "Schema identity must be exact.");
        True(page.Items[0].EditorHints is not null, "Editor hints must be included when present.");
    }
    finally { Directory.Delete(root, true); }
}

static async Task AssemblyAsync()
{
    var root = Temp();
    try
    {
        var assets = new FileAssetRepository(Path.Combine(root, "assets"));
        var fixture = await Fixture.CreateAsync(assets);
        var repository = new FileProductAssemblyRepository(Path.Combine(root, "assemblies"));
        True(await repository.CreateIfAbsentAsync(fixture.Bundle, default), "First create must win.");
        True(!await repository.CreateIfAbsentAsync(fixture.Bundle, default), "Create replay must not overwrite.");
        var identity = new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0");
        var opened = await repository.OpenAsync(identity, default) ?? throw new Exception("Assembly missing.");
        Equal(ProductAssemblyRevisionIdentity.Compute(fixture.Bundle), opened.AssemblyRevision, "Revision must be derived from the atomic bundle.");
        var stale = await repository.ConditionalSaveAsync(identity, new Sha256Digest(new string('0', 64)), fixture.Bundle, default);
        Equal(ProductAssemblySaveOutcome.RevisionConflict, stale.Outcome, "Stale save must be distinguishable.");
        var saved = await repository.ConditionalSaveAsync(identity, opened.AssemblyRevision, fixture.Bundle, default);
        Equal(ProductAssemblySaveOutcome.Saved, saved.Outcome, "Matching revision must save.");
        var restarted = await new FileProductAssemblyRepository(Path.Combine(root, "assemblies")).OpenAsync(identity, default);
        Equal(opened.AssemblyRevision, restarted!.AssemblyRevision, "Saved assembly must survive restart.");
        var absent = await repository.ConditionalSaveAsync(new ProductAssemblyIdentity("missing.product", "1.0.0"), opened.AssemblyRevision, fixture.Bundle, default);
        Equal(ProductAssemblySaveOutcome.NotFound, absent.Outcome, "Missing and stale must remain distinct.");
    }
    finally { Directory.Delete(root, true); }
}

static string Temp() { var path = Path.Combine(Path.GetTempPath(), "qivision-pep8-b-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path); return path; }
static void True(bool value, string message) { if (!value) throw new Exception(message); }
static void Equal<T>(T expected, T actual, string message) where T : notnull { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{message} expected={expected} actual={actual}"); }

public sealed record Fixture(AssetSnapshot Manifest, AssetSnapshot Schema, ProductAssemblyRevisionBundle Bundle)
{
    public static async Task<Fixture> CreateAsync(FileAssetRepository assets)
    {
        var schema = new ProductParameterSchema
        {
            Schema = ProductCompositionContractParser.ParameterSchema,
            SchemaId = "schema.reference.shell",
            Version = "1.0.0",
            OwnerComponentId = "component.reference.shell",
            Parameters = [new ProductParameterDefinition
            {
                ParameterId = "operator-enabled", ValueType = "boolean", Required = true,
                DefaultValue = new ProductParameterValue { Kind = "boolean", BooleanValue = true },
                Constraints = new ProductParameterConstraints(), Exposure = "operator-write", UpdatePolicy = "hot-reloadable"
            }]
        };
        var schemaBytes = Pep8IdentityProjection.CreateParameterSchemaProjection(schema);
        var schemaAsset = Asset(ProductCatalogAssetKinds.ProductParameterSchema, schema.SchemaId, schema.Version, schemaBytes);
        var manifest = new ProductComponentManifest
        {
            Schema = ProductCompositionContractParser.ComponentManifestSchema,
            ComponentId = "component.reference.shell",
            Version = "1.0.0",
            ComponentKind = "product-shell",
            Owner = "team.reference",
            Targets = ["windows-x64"],
            Payloads = [new ComponentPayloadReference { ArtifactId = "artifact.shell", Version = "1.0.0", RelativePath = "bin/shell.dll", ContentDigest = "sha256:" + new string('1', 64) }],
            Dependencies = [],
            Conflicts = [],
            ParameterSchema = new ExactAssetReference { AssetId = schema.SchemaId, Version = schema.Version, ContentDigest = schemaAsset.Identity.Digest.Tagged },
            ConformanceProfiles = [new ExactAssetReference { AssetId = "profile.reference", Version = "1.0.0", ContentDigest = "sha256:" + new string('2', 64) }],
            RequiredSignerRoles = []
        };
        var manifestBytes = Pep8IdentityProjection.CreateComponentManifestProjection(manifest);
        var manifestAsset = Asset(ProductCatalogAssetKinds.ProductComponentManifest, manifest.ComponentId, manifest.Version, manifestBytes);
        var hints = new EditorHints
        {
            Schema = ProductCompositionContractParser.EditorHintsSchema,
            TargetParameterSchema = new ExactAssetReference { AssetId = schema.SchemaId, Version = schema.Version, ContentDigest = schemaAsset.Identity.Digest.Tagged },
            Groups = [new EditorHintGroup { GroupId = "general", TitleKey = "group.general", Order = 0,
                Parameters = [new ParameterEditorHint { ParameterId = "operator-enabled", EditorKind = "checkbox", HelpKey = "help.operator-enabled", Order = 0 }] }]
        };
        var hintAsset = Asset(ProductCatalogAssetKinds.EditorHints, "hints.reference.shell", "1.0.0", Pep8IdentityProjection.CreateEditorHintsStorageBytes(hints));
        await assets.PutImmutableAsync(schemaAsset, default); await assets.PutImmutableAsync(manifestAsset, default); await assets.PutImmutableAsync(hintAsset, default);

        var composition = new ProductComposition
        {
            Schema = ProductCompositionContractParser.CompositionSchema,
            CompositionId = "composition.reference.product",
            Version = "1.0.0",
            Instances = [new ProductComponentInstance { InstanceId = "shell", ComponentId = manifest.ComponentId, Version = manifest.Version,
                ManifestDigest = manifestAsset.Identity.Digest.Tagged, ParameterSchemaDigest = schemaAsset.Identity.Digest.Tagged, ParameterValues = [] }],
            Relations = []
        };
        var compositionAsset = Asset(ProductCatalogAssetKinds.ProductComposition, composition.CompositionId, composition.Version, Pep8IdentityProjection.CreateCompositionProjection(composition));
        var ui = new ProductUiComposition
        {
            Schema = ProductCompositionContractParser.UiCompositionSchema,
            UiCompositionId = "ui.reference.product",
            Version = "1.0.0",
            ShellTemplate = new ExactAssetReference { AssetId = "template.shell", Version = "1.0.0", ContentDigest = "sha256:" + new string('3', 64) },
            Pages = [new ProductUiPage { PageId = "home", TitleKey = "page.home", Regions = [] }]
        };
        var uiAsset = Asset(ProductCatalogAssetKinds.ProductUiComposition, ui.UiCompositionId, ui.Version, Pep8IdentityProjection.CreateUiCompositionProjection(ui));
        await assets.PutImmutableAsync(compositionAsset, default); await assets.PutImmutableAsync(uiAsset, default);
        var definition = new ProductDefinitionV02
        {
            Schema = ProductCompositionContractParser.ProductDefinitionSchema,
            Identity = new QiVision.Pep.Domain.Definitions.ProductIdentity { ProductId = "mock.camera-viewer", ProductVersion = "0.2.0", DisplayName = "Reference", Family = "mock", OwnerTeam = "team.reference" },
            PlatformRelease = new QiVision.Pep.Domain.Definitions.PlatformReleaseRequirement { CompatibilityRange = ">=1.0.0 <2.0.0" },
            Capabilities = ["cap.studio.shell"],
            Extensions = [],
            Template = "template.shell",
            Brand = "brand.reference",
            Licensing = new LicensingDefinitionV02 { FeatureMap = [] },
            ProductComposition = new ExactAssetReference { AssetId = composition.CompositionId, Version = composition.Version, ContentDigest = compositionAsset.Identity.Digest.Tagged },
            ProductUiComposition = new ExactAssetReference { AssetId = ui.UiCompositionId, Version = ui.Version, ContentDigest = uiAsset.Identity.Digest.Tagged }
        };
        var definitionBytes = Pep8IdentityProjection.CreateProductDefinitionV02SemanticProjection(definition);
        var semanticDigest = Sha256Digest.Compute(definitionBytes);
        var openedDefinition = new OpenedDefinition(
            new DefinitionSummary(
                definition.Identity.ProductId,
                definition.Identity.ProductVersion,
                definition.Identity.DisplayName,
                semanticDigest,
                DefinitionRevision.ComputeSourceRevision(definitionBytes)),
            definitionBytes,
            new CanonicalDocument(ProjectionVersions.DefinitionSemanticV2, semanticDigest, definitionBytes));
        var bundle = new ProductAssemblyRevisionBundle(openedDefinition, compositionAsset, uiAsset, null, "test", DateTimeOffset.UnixEpoch);
        return new Fixture(manifestAsset, schemaAsset, bundle);
    }
    private static AssetSnapshot Asset(string kind, string id, string version, byte[] bytes) => new(new AssetIdentity(kind, id, version, Sha256Digest.Compute(bytes)), bytes);
}
