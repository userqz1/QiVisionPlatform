using QiVision.Pep.Catalog;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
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

        return new ForgeBundledSampleCatalogResult(added, existing);

        async ValueTask PutAsync<T>(string kind, string id, string version, T value)
        {
            var bytes = CanonicalJson.Serialize(value);
            var identity = new AssetIdentity(kind, id, version, Sha256Digest.Compute(bytes));
            if (await repository.PutImmutableAsync(
                    new AssetSnapshot(identity, bytes),
                    cancellationToken).ConfigureAwait(false))
            {
                added++;
            }
            else
            {
                existing++;
            }
        }
    }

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
