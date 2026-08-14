using System.Text.Json;
using System.Text.Json.Serialization;

namespace QiVision.Pep.Materializer;

internal sealed record PlanCoreModel(
    [property: JsonPropertyName("constraint_model_version")] int ConstraintModelVersion,
    [property: JsonPropertyName("definition")] DefinitionBinding Definition,
    [property: JsonPropertyName("extensions")] IReadOnlyList<ExtensionBinding> Extensions,
    [property: JsonPropertyName("license_features")] IReadOnlyDictionary<string, string> LicenseFeatures,
    [property: JsonPropertyName("platform_release_id")] string PlatformReleaseId,
    [property: JsonPropertyName("resolved_capabilities")] IReadOnlyList<CapabilityBinding> ResolvedCapabilities,
    [property: JsonPropertyName("templates")] IReadOnlyList<TemplateBinding> Templates);

internal sealed record DefinitionBinding(
    [property: JsonPropertyName("definition_semantic_digest")] string DefinitionSemanticDigest,
    [property: JsonPropertyName("product_id")] string ProductId,
    [property: JsonPropertyName("product_version")] string ProductVersion);

internal sealed record CapabilityBinding(
    [property: JsonPropertyName("artifacts")] IReadOnlyList<PlanArtifact> Artifacts,
    [property: JsonPropertyName("capability_id")] string CapabilityId,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("contributions")] IReadOnlyList<string>? Contributions);

internal sealed record ExtensionBinding(
    [property: JsonPropertyName("artifacts")] IReadOnlyList<PlanArtifact> Artifacts,
    [property: JsonPropertyName("extension_id")] string ExtensionId,
    [property: JsonPropertyName("version")] string Version);

internal sealed record TemplateBinding(
    [property: JsonPropertyName("hash")] string Hash,
    [property: JsonPropertyName("template_id")] string TemplateId,
    [property: JsonPropertyName("template_kind")] string TemplateKind,
    [property: JsonPropertyName("version")] string Version);

internal sealed record PlanArtifact(
    [property: JsonPropertyName("hash")] string Hash,
    [property: JsonPropertyName("path")] string Path);

internal sealed record MaterializerTemplateDocument(
    [property: JsonPropertyName("schema")] string Schema,
    [property: JsonPropertyName("template_id")] string TemplateId,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("template_kind")] string TemplateKind,
    [property: JsonPropertyName("artifact_type")] string ArtifactType,
    [property: JsonPropertyName("workspace")] WorkspaceTemplatePayload? Workspace,
    [property: JsonPropertyName("brand")] BrandTemplatePayload? Brand);

internal sealed record WorkspaceTemplatePayload(
    [property: JsonPropertyName("layout_id")] string LayoutId,
    [property: JsonPropertyName("panels")] IReadOnlyList<WorkspacePanel> Panels);

internal sealed record WorkspacePanel(
    [property: JsonPropertyName("panel_id")] string PanelId,
    [property: JsonPropertyName("contribution_id")] string ContributionId,
    [property: JsonPropertyName("dock")] string Dock,
    [property: JsonPropertyName("order")] int Order);

internal sealed record BrandTemplatePayload(
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("resources")] IReadOnlyList<BrandResource> Resources);

internal sealed record BrandResource(
    [property: JsonPropertyName("resource_id")] string ResourceId,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("media_type")] string MediaType,
    [property: JsonPropertyName("sha256")] string Sha256);

internal sealed record InputTemplate(
    TemplateBinding PlanBinding,
    VerifiedMaterializationAsset Input,
    MaterializerTemplateDocument Document);

internal sealed record CompositionManifestDocument(
    [property: JsonPropertyName("schema")] string Schema,
    [property: JsonPropertyName("plan_projection")] string PlanProjection,
    [property: JsonPropertyName("plan_digest")] string PlanDigest,
    [property: JsonPropertyName("product")] ProductDescriptor Product,
    [property: JsonPropertyName("platform_release_id")] string PlatformReleaseId,
    [property: JsonPropertyName("capabilities")] IReadOnlyList<string> Capabilities,
    [property: JsonPropertyName("extensions")] IReadOnlyList<string> Extensions,
    [property: JsonPropertyName("templates")] IReadOnlyList<MaterializedTemplateDescriptor> Templates,
    [property: JsonPropertyName("license_features")] IReadOnlyDictionary<string, string> LicenseFeatures,
    [property: JsonPropertyName("artifacts")] IReadOnlyList<OutputDescriptor> Artifacts);

internal sealed record ProductDescriptor(
    [property: JsonPropertyName("product_id")] string ProductId,
    [property: JsonPropertyName("product_version")] string ProductVersion,
    [property: JsonPropertyName("definition_semantic_digest")] string DefinitionSemanticDigest);

internal sealed record MaterializedTemplateDescriptor(
    [property: JsonPropertyName("template_id")] string TemplateId,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("template_kind")] string TemplateKind,
    [property: JsonPropertyName("plan_hash")] string PlanHash,
    [property: JsonPropertyName("source_bytes_digest")] string SourceBytesDigest);

internal sealed record OutputDescriptor(
    [property: JsonPropertyName("artifact_type")] string ArtifactType,
    [property: JsonPropertyName("path")] string Path);

internal sealed record ModuleRegistrationsDocument(
    [property: JsonPropertyName("schema")] string Schema,
    [property: JsonPropertyName("plan_digest")] string PlanDigest,
    [property: JsonPropertyName("modules")] IReadOnlyList<ModuleDescriptor> Modules,
    [property: JsonPropertyName("registrations")] IReadOnlyList<ContributionRegistration> Registrations);

internal sealed record ModuleDescriptor(
    [property: JsonPropertyName("owner_kind")] string OwnerKind,
    [property: JsonPropertyName("owner_id")] string OwnerId,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("artifacts")] IReadOnlyList<PlanArtifact> Artifacts);

internal sealed record ContributionRegistration(
    [property: JsonPropertyName("contribution_id")] string ContributionId,
    [property: JsonPropertyName("owner_kind")] string OwnerKind,
    [property: JsonPropertyName("owner_id")] string OwnerId);

internal sealed record BrandIndexDocument(
    [property: JsonPropertyName("schema")] string Schema,
    [property: JsonPropertyName("plan_digest")] string PlanDigest,
    [property: JsonPropertyName("template")] MaterializedTemplateDescriptor Template,
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("resources")] IReadOnlyList<BrandResource> Resources);

internal sealed record InstallDescriptorDocument(
    [property: JsonPropertyName("schema")] string Schema,
    [property: JsonPropertyName("plan_digest")] string PlanDigest,
    [property: JsonPropertyName("product")] ProductDescriptor Product,
    [property: JsonPropertyName("items")] IReadOnlyList<InstallItem> Items);

internal sealed record InstallItem(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("hash")] string Hash,
    [property: JsonPropertyName("source_kind")] string SourceKind,
    [property: JsonPropertyName("source_id")] string SourceId,
    [property: JsonPropertyName("source_version")] string SourceVersion);

internal sealed record DefaultWorkspaceDocument(
    [property: JsonPropertyName("schema")] string Schema,
    [property: JsonPropertyName("plan_digest")] string PlanDigest,
    [property: JsonPropertyName("template")] MaterializedTemplateDescriptor Template,
    [property: JsonPropertyName("layout_id")] string LayoutId,
    [property: JsonPropertyName("panels")] IReadOnlyList<WorkspacePanel> Panels);

internal static class MaterializerJson
{
    public const string TemplateSchema = "pep.materializer-template/v1";

    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
}
