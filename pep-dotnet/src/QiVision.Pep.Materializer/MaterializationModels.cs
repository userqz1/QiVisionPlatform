using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Materializer;

public static class MaterializedArtifactTypes
{
    public const string CompositionManifest = "composition_manifest";
    public const string ModuleRegistrations = "module_registrations";
    public const string BrandIndex = "brand_index";
    public const string InstallDescriptor = "install_descriptor";
    public const string DefaultWorkspace = "default_workspace";

    public static IReadOnlyList<string> All { get; } =
    [
        CompositionManifest,
        ModuleRegistrations,
        BrandIndex,
        InstallDescriptor,
        DefaultWorkspace
    ];
}

public static class MaterializedArtifactPaths
{
    public const string CompositionManifest = "composition/composition-manifest.json";
    public const string ModuleRegistrations = "composition/module-registrations.json";
    public const string BrandIndex = "composition/brand-index.json";
    public const string InstallDescriptor = "composition/install-descriptor.json";
    public const string DefaultWorkspace = "composition/default-workspace.json";
}

public sealed record MaterializationAssetIdentity(
    string TemplateId,
    string Version,
    string TemplateKind,
    string PlanHash);

public sealed record VerifiedMaterializationAsset(
    MaterializationAssetIdentity Identity,
    Sha256Digest VerifiedBytesDigest,
    ReadOnlyMemory<byte> Bytes);

public sealed record MaterializationRequest(
    CanonicalDocument PlanCore,
    IReadOnlyList<VerifiedMaterializationAsset> TemplateAssets);

public sealed record MaterializedArtifact(
    string ArtifactType,
    CanonicalRelativePath Path,
    string MediaType,
    Sha256Digest Digest,
    ReadOnlyMemory<byte> Bytes);

public sealed record MaterializedComposition(
    Sha256Digest PlanDigest,
    IReadOnlyList<MaterializedArtifact> Artifacts);
