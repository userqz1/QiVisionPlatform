using QiVision.Pep.Catalog;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.ProductComposition;
using QiVision.Pep.Materializer;
using QiVision.Pep.Resolver;
using QiVision.Pep.Validator;

namespace QiVision.Pep.Application;

/// <summary>
/// Result of an explicit, additive installation of the bundled Alpha sample Catalog.
/// Existing byte-identical assets are retained; conflicting identities fail through the Catalog
/// repository rather than being overwritten.
/// </summary>
public sealed record ForgeBundledSampleCatalogResult(int AddedAssets, int ExistingAssets);

/// <summary>
/// Versioned, non-production assets that make the first Workbench walkthrough executable.
/// This is a Host administration helper, not an <see cref="IForgeApplication"/> business operation,
/// not a child product, and never runs implicitly at startup.
/// </summary>
internal static class ForgeBundledSampleCatalog
{
    public const string ProductId = "mock.camera-viewer";
    public const string ProductVersion = "0.1.0";

    public static async ValueTask<ForgeBundledSampleCatalogResult> InstallAsync(
        FileAssetRepository repository,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);

        var added = 0;
        var existing = 0;
        var capabilities = new[]
        {
            Capability("cap.device.acquisition.core"),
            Capability("cap.studio.shell"),
            Capability("cap.viewer.2d.basic")
        };

        await PutAsync(
            ValidatorAssetKinds.PlatformRelease,
            "pep-mock-release-1.0.0+mock.1",
            "1.0.0+mock.1",
            new PlatformReleaseAsset
            {
                PlatformReleaseId = "pep-mock-release-1.0.0+mock.1",
                ConstraintModelVersion = 1,
                Capabilities = capabilities
            }).ConfigureAwait(false);

        foreach (var capability in capabilities)
        {
            await PutAsync(
                ValidatorAssetKinds.Capability,
                capability.CapabilityId,
                capability.Version,
                capability).ConfigureAwait(false);
        }

        await PutAsync(
            ValidatorAssetKinds.Extension,
            "ext.mock.devices-panel",
            "0.1.0",
            new ExtensionAsset
            {
                ExtensionId = "ext.mock.devices-panel",
                Version = "0.1.0",
                CompatibleProducts = [ProductId],
                PlatformReleaseRange = ">=1.0.0 <2.0.0",
                RequiresCapabilities = ["cap.studio.shell"],
                Artifacts = []
            }).ConfigureAwait(false);

        await PutAsync(
            ValidatorAssetKinds.Template,
            "tpl.mock.viewer-workspace",
            "1.0.0",
            new
            {
                template_id = "tpl.mock.viewer-workspace",
                template_kind = "workspace",
                version = "1.0.0",
                hash = "mock-sha256-tpl-viewerws-1000",
                content = new
                {
                    schema = "pep.materializer-template/v1",
                    template_id = "tpl.mock.viewer-workspace",
                    version = "1.0.0",
                    template_kind = "workspace",
                    artifact_type = MaterializedArtifactTypes.DefaultWorkspace,
                    workspace = new { layout_id = "workspace.mock.default", panels = Array.Empty<object>() },
                    brand = (object?)null
                }
            }).ConfigureAwait(false);

        await PutAsync(
            ValidatorAssetKinds.Template,
            "brand.mock.default",
            "1.0.0",
            new
            {
                template_id = "brand.mock.default",
                template_kind = "brand",
                version = "1.0.0",
                hash = "mock-sha256-brand-default-0001",
                content = new
                {
                    schema = "pep.materializer-template/v1",
                    template_id = "brand.mock.default",
                    version = "1.0.0",
                    template_kind = "brand",
                    artifact_type = MaterializedArtifactTypes.BrandIndex,
                    workspace = (object?)null,
                    brand = new { display_name = "Mock Camera Viewer", resources = Array.Empty<object>() }
                }
            }).ConfigureAwait(false);

        await PutAsync(
            ValidatorAssetKinds.Feature,
            "feature.mock.camera-basic",
            "1.0.0",
            new { feature_id = "feature.mock.camera-basic" }).ConfigureAwait(false);

        // PEP8 authoring assets are part of the same explicit, versioned Mock walkthrough.  The
        // first Product Composer user journey must not depend on a test harness privately seeding
        // resources that the real Workbench cannot obtain.
        var parameterSchema = new ProductParameterSchema
        {
            Schema = ProductCompositionContractParser.ParameterSchema,
            SchemaId = "schema.mock.viewer-shell",
            Version = "1.0.0",
            OwnerComponentId = "component.mock.viewer-shell",
            Parameters =
            [
                new ProductParameterDefinition
                {
                    ParameterId = "display-label",
                    ValueType = "string",
                    Required = true,
                    DefaultValue = new ProductParameterValue { Kind = "string", StringValue = "camera" },
                    Constraints = new ProductParameterConstraints { MinLength = 2, MaxLength = 32, Pattern = "^[a-z0-9-]+$" },
                    Exposure = "operator-write",
                    UpdatePolicy = "hot-reloadable"
                },
                new ProductParameterDefinition
                {
                    ParameterId = "frame-rate-limit",
                    ValueType = "integer",
                    Required = true,
                    DefaultValue = new ProductParameterValue { Kind = "integer", IntegerValue = 30 },
                    Constraints = new ProductParameterConstraints { Minimum = 1, Maximum = 120 },
                    Exposure = "operator-write",
                    UpdatePolicy = "hot-reloadable"
                },
                new ProductParameterDefinition
                {
                    ParameterId = "operator-enabled",
                    ValueType = "boolean",
                    Required = true,
                    DefaultValue = new ProductParameterValue { Kind = "boolean", BooleanValue = true },
                    Constraints = new ProductParameterConstraints(),
                    Exposure = "operator-write",
                    UpdatePolicy = "hot-reloadable"
                }
            ]
        };
        var parameterSchemaAsset = Asset(
            ProductCatalogAssetKinds.ProductParameterSchema,
            parameterSchema.SchemaId,
            parameterSchema.Version,
            Pep8IdentityProjection.CreateParameterSchemaProjection(parameterSchema));
        await PutAssetAsync(parameterSchemaAsset).ConfigureAwait(false);

        var componentManifest = new ProductComponentManifest
        {
            Schema = ProductCompositionContractParser.ComponentManifestSchema,
            ComponentId = "component.mock.viewer-shell",
            Version = "1.0.0",
            ComponentKind = "product-shell",
            Owner = "mock-product-team",
            Targets = ["windows-x64"],
            Payloads =
            [
                new ComponentPayloadReference
                {
                    ArtifactId = "artifact.mock.viewer-shell",
                    Version = "1.0.0",
                    RelativePath = "bin/mock-viewer-shell.dll",
                    ContentDigest = "sha256:" + new string('1', 64)
                }
            ],
            Dependencies = [],
            Conflicts = [],
            ParameterSchema = new ExactAssetReference
            {
                AssetId = parameterSchemaAsset.Identity.Id,
                Version = parameterSchemaAsset.Identity.Version,
                ContentDigest = parameterSchemaAsset.Identity.Digest.Tagged
            },
            ConformanceProfiles =
            [
                new ExactAssetReference
                {
                    AssetId = "profile.mock.viewer",
                    Version = "1.0.0",
                    ContentDigest = "sha256:" + new string('2', 64)
                }
            ],
            RequiredSignerRoles = []
        };
        var componentManifestAsset = Asset(
            ProductCatalogAssetKinds.ProductComponentManifest,
            componentManifest.ComponentId,
            componentManifest.Version,
            Pep8IdentityProjection.CreateComponentManifestProjection(componentManifest));
        await PutAssetAsync(componentManifestAsset).ConfigureAwait(false);

        var editorHints = new EditorHints
        {
            Schema = ProductCompositionContractParser.EditorHintsSchema,
            TargetParameterSchema = new ExactAssetReference
            {
                AssetId = parameterSchemaAsset.Identity.Id,
                Version = parameterSchemaAsset.Identity.Version,
                ContentDigest = parameterSchemaAsset.Identity.Digest.Tagged
            },
            Groups =
            [
                new EditorHintGroup
                {
                    GroupId = "general",
                    TitleKey = "group.general",
                    Order = 0,
                    Parameters =
                    [
                        new ParameterEditorHint
                        {
                            ParameterId = "operator-enabled",
                            EditorKind = "checkbox",
                            HelpKey = "help.operator-enabled",
                            Order = 0
                        }
                    ]
                }
            ]
        };
        await PutAssetAsync(Asset(
            ProductCatalogAssetKinds.EditorHints,
            "hints.mock.viewer-shell",
            "1.0.0",
            Pep8IdentityProjection.CreateEditorHintsStorageBytes(editorHints))).ConfigureAwait(false);

        var composition = new ProductComposition
        {
            Schema = ProductCompositionContractParser.CompositionSchema,
            CompositionId = "composition.mock.camera-viewer",
            Version = "1.0.0",
            Instances =
            [
                new ProductComponentInstance
                {
                    InstanceId = "shell",
                    ComponentId = componentManifest.ComponentId,
                    Version = componentManifest.Version,
                    ManifestDigest = componentManifestAsset.Identity.Digest.Tagged,
                    ParameterSchemaDigest = parameterSchemaAsset.Identity.Digest.Tagged,
                    ParameterValues = []
                }
            ],
            Relations = []
        };
        var compositionAsset = Asset(
            ProductCatalogAssetKinds.ProductComposition,
            composition.CompositionId,
            composition.Version,
            Pep8IdentityProjection.CreateCompositionProjection(composition));
        await PutAssetAsync(compositionAsset).ConfigureAwait(false);

        var uiComposition = new ProductUiComposition
        {
            Schema = ProductCompositionContractParser.UiCompositionSchema,
            UiCompositionId = "ui.mock.camera-viewer",
            Version = "1.0.0",
            ShellTemplate = new ExactAssetReference
            {
                AssetId = "tpl.mock.viewer-workspace",
                Version = "1.0.0",
                ContentDigest = "sha256:" + new string('3', 64)
            },
            Pages =
            [
                new ProductUiPage
                {
                    PageId = "home",
                    TitleKey = "product.home.title",
                    Regions = []
                }
            ]
        };
        await PutAssetAsync(Asset(
            ProductCatalogAssetKinds.ProductUiComposition,
            uiComposition.UiCompositionId,
            uiComposition.Version,
            Pep8IdentityProjection.CreateUiCompositionProjection(uiComposition))).ConfigureAwait(false);

        return new ForgeBundledSampleCatalogResult(added, existing);

        async ValueTask PutAsync<T>(string kind, string id, string version, T value)
        {
            var bytes = CanonicalJson.Serialize(value);
            await PutAssetAsync(Asset(kind, id, version, bytes)).ConfigureAwait(false);
        }

        async ValueTask PutAssetAsync(AssetSnapshot asset)
        {
            if (await repository.PutImmutableAsync(asset, cancellationToken).ConfigureAwait(false))
            {
                added++;
            }
            else
            {
                existing++;
            }
        }
    }

    private static AssetSnapshot Asset(string kind, string id, string version, byte[] bytes) =>
        new(new AssetIdentity(kind, id, version, Sha256Digest.Compute(bytes)), bytes);

    private static CapabilityAsset Capability(string id) => new()
    {
        CapabilityId = id,
        Version = "1.0.0",
        Artifacts = [],
        Requires = [],
        Excludes = [],
        Contributions = []
    };
}
