using System.Text;
using QiVision.Pep.Catalog;
using QiVision.Pep.ComponentCatalog;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.ProductComposition;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;

var tests = new (string Name, Func<Task> Run)[]
{
    ("catalog_snapshot_v2_and_component_bundle_are_restart_stable", CatalogAsync),
    ("catalog_snapshot_v2_rejects_mid_read_catalog_change", CatalogRaceAsync),
    ("assembly_revision_bundle_is_atomic_conditional_and_durable", AssemblyAsync),
    ("assembly_revision_cannot_rebind_audit_bytes", AssemblyRevisionCollisionAsync)
};
var passed = 0;
foreach (var test in tests)
{
    try { await test.Run(); Console.WriteLine($"PASS {test.Name}"); passed++; }
    catch (Exception ex) { Console.WriteLine($"FAIL {test.Name}: {ex}"); }
}

static async Task CatalogRaceAsync()
{
    var root = Temp();
    try
    {
        var assets = new FileAssetRepository(Path.Combine(root, "assets"));
        var fixture = await Fixture.CreateAsync(assets);
        var mutating = new MutatingAssetRepository(assets);
        var catalog = new ProductComponentCatalog(mutating);
        var snapshot = await catalog.GetSnapshotAsync(default);
        mutating.MutateOnGetNumber(1, async cancellationToken =>
        {
            var bytes = fixture.Schema.Bytes.ToArray();
            await assets.PutImmutableAsync(new AssetSnapshot(
                new AssetIdentity(ProductCatalogAssetKinds.ProductParameterSchema,
                    "schema.concurrent.catalog", "1.0.0", Sha256Digest.Compute(bytes)), bytes), cancellationToken);
        });
        await ThrowsAsync<ProductCatalogSnapshotMismatchException>(
            () => catalog.ListAsync(snapshot.SnapshotId, null, null, default).AsTask(),
            "A list result must not carry an old Snapshot ID after a mid-read Catalog change.");
    }
    finally { Directory.Delete(root, true); }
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

static async Task AssemblyRevisionCollisionAsync()
{
    var root = Temp();
    try
    {
        var assets = new FileAssetRepository(Path.Combine(root, "assets"));
        var fixture = await Fixture.CreateAsync(assets);
        var repository = new FileProductAssemblyRepository(Path.Combine(root, "assemblies"));
        True(await repository.CreateIfAbsentAsync(fixture.Bundle, default), "Initial assembly create must succeed.");
        var identity = new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0");
        var before = await repository.OpenAsync(identity, default) ?? throw new Exception("Assembly missing.");
        var beforeBytes = CanonicalJson.Serialize(before, QiVision.Pep.Contracts.Serialization.PepContractJson.Options);

        var replay = await repository.ConditionalSaveAsync(
            identity, before.AssemblyRevision, fixture.Bundle, default);
        Equal(ProductAssemblySaveOutcome.Saved, replay.Outcome,
            "Exact canonical replay must be idempotent.");

        var reboundAudit = new ProductAssemblyRevisionBundle(
            fixture.Bundle.Definition,
            fixture.Bundle.Composition,
            fixture.Bundle.UiComposition,
            fixture.Bundle.EditorHints,
            "different-actor",
            DateTimeOffset.UnixEpoch.AddSeconds(1));
        Equal(before.AssemblyRevision, ProductAssemblyRevisionIdentity.Compute(reboundAudit),
            "The review probe requires equal semantic revision identity.");
        await ThrowsAsync<InvalidDataException>(
            () => repository.ConditionalSaveAsync(
                identity, before.AssemblyRevision, reboundAudit, default).AsTask(),
            "Equal revision with different audit bytes must be rejected.");
        await ThrowsAsync<InvalidDataException>(
            () => repository.CreateIfAbsentAsync(reboundAudit, default).AsTask(),
            "Create replay must reject an equal revision rebound to different audit bytes.");

        var restarted = await new FileProductAssemblyRepository(Path.Combine(root, "assemblies"))
            .OpenAsync(identity, default) ?? throw new Exception("Assembly missing after restart.");
        True(beforeBytes.AsSpan().SequenceEqual(
                CanonicalJson.Serialize(restarted, QiVision.Pep.Contracts.Serialization.PepContractJson.Options)),
            "Rejected audit-byte rewrite must have zero durable effect.");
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
        var exactReplayWithStaleExpected = await repository.ConditionalSaveAsync(
            identity, new Sha256Digest(new string('0', 64)), fixture.Bundle, default);
        Equal(ProductAssemblySaveOutcome.Saved, exactReplayWithStaleExpected.Outcome,
            "Exact replay must converge before expected-revision CAS.");
        var changedHints = new EditorHints
        {
            Schema = ProductCompositionContractParser.EditorHintsSchema,
            TargetParameterSchema = new ExactAssetReference
            {
                AssetId = fixture.Schema.Identity.Id,
                Version = fixture.Schema.Identity.Version,
                ContentDigest = fixture.Schema.Identity.Digest.Tagged
            },
            Groups = []
        };
        var changedHintBytes = Pep8IdentityProjection.CreateEditorHintsStorageBytes(changedHints);
        var changedHintAsset = new AssetSnapshot(
            new AssetIdentity(ProductCatalogAssetKinds.EditorHints, "hints.changed", "1.0.0",
                Sha256Digest.Compute(changedHintBytes)), changedHintBytes);
        var changedBundle = new ProductAssemblyRevisionBundle(
            fixture.Bundle.Definition, fixture.Bundle.Composition, fixture.Bundle.UiComposition,
            changedHintAsset, fixture.Bundle.Actor, fixture.Bundle.SavedUtc);
        var stale = await repository.ConditionalSaveAsync(
            identity, new Sha256Digest(new string('0', 64)), changedBundle, default);
        Equal(ProductAssemblySaveOutcome.RevisionConflict, stale.Outcome,
            "A different revision with stale expected revision must remain distinguishable.");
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
static async Task ThrowsAsync<T>(Func<Task> action, string message) where T : Exception
{
    try { await action(); }
    catch (T) { return; }
    throw new Exception(message);
}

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
            Parameters =
            [
                new ProductParameterDefinition
                {
                    ParameterId = "enum-mode", ValueType = "enum", Required = true,
                    DefaultValue = new ProductParameterValue { Kind = "enum", EnumValue = "auto" },
                    Constraints = new ProductParameterConstraints { AllowedValues = ["auto", "manual"] },
                    Exposure = "operator-write", UpdatePolicy = "hot-reloadable"
                },
                new ProductParameterDefinition
                {
                    ParameterId = "integer-threshold", ValueType = "integer", Required = true,
                    DefaultValue = new ProductParameterValue { Kind = "integer", IntegerValue = 5 },
                    Constraints = new ProductParameterConstraints { Minimum = 1, Maximum = 10 },
                    Exposure = "operator-write", UpdatePolicy = "hot-reloadable"
                },
                new ProductParameterDefinition
                {
                    ParameterId = "operator-enabled", ValueType = "boolean", Required = true,
                    DefaultValue = new ProductParameterValue { Kind = "boolean", BooleanValue = true },
                    Constraints = new ProductParameterConstraints(), Exposure = "operator-write", UpdatePolicy = "hot-reloadable"
                },
                new ProductParameterDefinition
                {
                    ParameterId = "string-label", ValueType = "string", Required = true,
                    DefaultValue = new ProductParameterValue { Kind = "string", StringValue = "ok" },
                    Constraints = new ProductParameterConstraints { MinLength = 2, MaxLength = 5, Pattern = "^[a-z]+$" },
                    Exposure = "operator-write", UpdatePolicy = "hot-reloadable"
                }
            ]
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

public sealed class MutatingAssetRepository : IAssetRepository
{
    private readonly IAssetRepository _inner;
    private int _getCount;
    private int _mutateAt = int.MaxValue;
    private Func<CancellationToken, ValueTask>? _mutation;

    public MutatingAssetRepository(IAssetRepository inner) =>
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));

    public void MutateOnGetNumber(int getNumber, Func<CancellationToken, ValueTask> mutation)
    {
        _getCount = 0;
        _mutateAt = getNumber;
        _mutation = mutation ?? throw new ArgumentNullException(nameof(mutation));
    }

    public ValueTask<Page<AssetIdentity>> EnumerateAsync(
        string kind, string? range, string? cursor, CancellationToken cancellationToken) =>
        _inner.EnumerateAsync(kind, range, cursor, cancellationToken);

    public async ValueTask<AssetSnapshot?> GetAsync(
        AssetIdentity identity, CancellationToken cancellationToken)
    {
        if (Interlocked.Increment(ref _getCount) == _mutateAt && _mutation is not null)
        {
            await _mutation(cancellationToken).ConfigureAwait(false);
        }
        return await _inner.GetAsync(identity, cancellationToken).ConfigureAwait(false);
    }

    public ValueTask<bool> PutImmutableAsync(AssetSnapshot asset, CancellationToken cancellationToken) =>
        _inner.PutImmutableAsync(asset, cancellationToken);

    public ValueTask<bool> VerifyAsync(AssetIdentity identity, CancellationToken cancellationToken) =>
        _inner.VerifyAsync(identity, cancellationToken);
}
