using System.Text.Json;
using System.Text.Json.Serialization;
using QiVision.Pep.Domain.Definitions;

namespace QiVision.Pep.Domain.ProductComposition;

public sealed class ExactAssetReference
{
    [JsonPropertyName("asset_id")]
    public required string AssetId { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("content_digest")]
    public required string ContentDigest { get; init; }
}

public sealed class ProductComponentManifest
{
    [JsonPropertyName("schema")]
    public required string Schema { get; init; }

    [JsonPropertyName("component_id")]
    public required string ComponentId { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("component_kind")]
    public required string ComponentKind { get; init; }

    [JsonPropertyName("owner")]
    public required string Owner { get; init; }

    [JsonPropertyName("targets")]
    public required IReadOnlyList<string> Targets { get; init; }

    [JsonPropertyName("payloads")]
    public required IReadOnlyList<ComponentPayloadReference> Payloads { get; init; }

    [JsonPropertyName("dependencies")]
    public required IReadOnlyList<ComponentVersionRequirement> Dependencies { get; init; }

    [JsonPropertyName("conflicts")]
    public required IReadOnlyList<ComponentVersionRequirement> Conflicts { get; init; }

    [JsonPropertyName("parameter_schema")]
    public required ExactAssetReference ParameterSchema { get; init; }

    [JsonPropertyName("conformance_profiles")]
    public required IReadOnlyList<ExactAssetReference> ConformanceProfiles { get; init; }

    [JsonPropertyName("required_signer_roles")]
    public required IReadOnlyList<string> RequiredSignerRoles { get; init; }
}

public sealed class ComponentPayloadReference
{
    [JsonPropertyName("artifact_id")]
    public required string ArtifactId { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("relative_path")]
    public required string RelativePath { get; init; }

    [JsonPropertyName("content_digest")]
    public required string ContentDigest { get; init; }
}

public sealed class ComponentVersionRequirement
{
    [JsonPropertyName("component_id")]
    public required string ComponentId { get; init; }

    [JsonPropertyName("version_range")]
    public required string VersionRange { get; init; }
}

public sealed class ProductParameterSchema
{
    [JsonPropertyName("schema")]
    public required string Schema { get; init; }

    [JsonPropertyName("schema_id")]
    public required string SchemaId { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("owner_component_id")]
    public required string OwnerComponentId { get; init; }

    [JsonPropertyName("parameters")]
    public required IReadOnlyList<ProductParameterDefinition> Parameters { get; init; }
}

public sealed class ProductParameterDefinition
{
    [JsonPropertyName("parameter_id")]
    public required string ParameterId { get; init; }

    [JsonPropertyName("value_type")]
    public required string ValueType { get; init; }

    [JsonPropertyName("required")]
    public required bool Required { get; init; }

    [JsonPropertyName("default_value")]
    public ProductParameterValue? DefaultValue { get; init; }

    [JsonPropertyName("constraints")]
    public required ProductParameterConstraints Constraints { get; init; }

    [JsonPropertyName("unit")]
    public string? Unit { get; init; }

    [JsonPropertyName("exposure")]
    public required string Exposure { get; init; }

    [JsonPropertyName("update_policy")]
    public required string UpdatePolicy { get; init; }
}

public sealed class ProductParameterConstraints
{
    [JsonPropertyName("minimum")]
    public long? Minimum { get; init; }

    [JsonPropertyName("maximum")]
    public long? Maximum { get; init; }

    [JsonPropertyName("min_length")]
    public int? MinLength { get; init; }

    [JsonPropertyName("max_length")]
    public int? MaxLength { get; init; }

    [JsonPropertyName("pattern")]
    public string? Pattern { get; init; }

    [JsonPropertyName("allowed_values")]
    public IReadOnlyList<string>? AllowedValues { get; init; }
}

public sealed class ProductParameterValue
{
    [JsonPropertyName("kind")]
    public required string Kind { get; init; }

    [JsonPropertyName("boolean_value")]
    public bool? BooleanValue { get; init; }

    [JsonPropertyName("integer_value")]
    public long? IntegerValue { get; init; }

    [JsonPropertyName("number_value")]
    public string? NumberValue { get; init; }

    [JsonPropertyName("string_value")]
    public string? StringValue { get; init; }

    [JsonPropertyName("enum_value")]
    public string? EnumValue { get; init; }

    [JsonPropertyName("resource_reference")]
    public ExactContentReference? ResourceReference { get; init; }

    [JsonPropertyName("secret_slot")]
    public string? SecretSlot { get; init; }
}

public sealed class ExactContentReference
{
    [JsonPropertyName("resource_id")]
    public required string ResourceId { get; init; }

    [JsonPropertyName("content_digest")]
    public required string ContentDigest { get; init; }
}

public sealed class ProductComposition
{
    [JsonPropertyName("schema")]
    public required string Schema { get; init; }

    [JsonPropertyName("composition_id")]
    public required string CompositionId { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("instances")]
    public required IReadOnlyList<ProductComponentInstance> Instances { get; init; }

    [JsonPropertyName("relations")]
    public required IReadOnlyList<ProductComponentRelation> Relations { get; init; }
}

public sealed class ProductComponentInstance
{
    [JsonPropertyName("instance_id")]
    public required string InstanceId { get; init; }

    [JsonPropertyName("component_id")]
    public required string ComponentId { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("manifest_digest")]
    public required string ManifestDigest { get; init; }

    [JsonPropertyName("parameter_schema_digest")]
    public required string ParameterSchemaDigest { get; init; }

    [JsonPropertyName("parameter_values")]
    public required IReadOnlyList<ProductParameterAssignment> ParameterValues { get; init; }
}

public sealed class ProductParameterAssignment
{
    [JsonPropertyName("parameter_id")]
    public required string ParameterId { get; init; }

    [JsonPropertyName("value")]
    public required ProductParameterValue Value { get; init; }
}

public sealed class ProductComponentRelation
{
    [JsonPropertyName("source_instance_id")]
    public required string SourceInstanceId { get; init; }

    [JsonPropertyName("target_instance_id")]
    public required string TargetInstanceId { get; init; }

    [JsonPropertyName("relation_kind")]
    public required string RelationKind { get; init; }
}

public sealed class ProductUiComposition
{
    [JsonPropertyName("schema")]
    public required string Schema { get; init; }

    [JsonPropertyName("ui_composition_id")]
    public required string UiCompositionId { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("shell_template")]
    public required ExactAssetReference ShellTemplate { get; init; }

    [JsonPropertyName("pages")]
    public required IReadOnlyList<ProductUiPage> Pages { get; init; }
}

public sealed class ProductUiPage
{
    [JsonPropertyName("page_id")]
    public required string PageId { get; init; }

    [JsonPropertyName("title_key")]
    public required string TitleKey { get; init; }

    [JsonPropertyName("regions")]
    public required IReadOnlyList<ProductUiRegion> Regions { get; init; }
}

public sealed class ProductUiRegion
{
    [JsonPropertyName("region_id")]
    public required string RegionId { get; init; }

    [JsonPropertyName("widgets")]
    public required IReadOnlyList<ProductUiWidget> Widgets { get; init; }
}

public sealed class ProductUiWidget
{
    [JsonPropertyName("widget_id")]
    public required string WidgetId { get; init; }

    [JsonPropertyName("widget_type")]
    public required string WidgetType { get; init; }

    [JsonPropertyName("binding")]
    public required ProductUiBinding Binding { get; init; }

    [JsonPropertyName("access")]
    public required string Access { get; init; }
}

public sealed class ProductUiBinding
{
    [JsonPropertyName("binding_kind")]
    public required string BindingKind { get; init; }

    [JsonPropertyName("source_id")]
    public required string SourceId { get; init; }

    [JsonPropertyName("field_id")]
    public required string FieldId { get; init; }
}

public sealed class EditorHints
{
    [JsonPropertyName("schema")]
    public required string Schema { get; init; }

    [JsonPropertyName("target_parameter_schema")]
    public required ExactAssetReference TargetParameterSchema { get; init; }

    [JsonPropertyName("groups")]
    public required IReadOnlyList<EditorHintGroup> Groups { get; init; }
}

public sealed class EditorHintGroup
{
    [JsonPropertyName("group_id")]
    public required string GroupId { get; init; }

    [JsonPropertyName("title_key")]
    public required string TitleKey { get; init; }

    [JsonPropertyName("order")]
    public required int Order { get; init; }

    [JsonPropertyName("parameters")]
    public required IReadOnlyList<ParameterEditorHint> Parameters { get; init; }
}

public sealed class ParameterEditorHint
{
    [JsonPropertyName("parameter_id")]
    public required string ParameterId { get; init; }

    [JsonPropertyName("editor_kind")]
    public required string EditorKind { get; init; }

    [JsonPropertyName("help_key")]
    public required string HelpKey { get; init; }

    [JsonPropertyName("order")]
    public required int Order { get; init; }
}

public sealed class ProductDefinitionV02
{
    [JsonPropertyName("schema")]
    public required string Schema { get; init; }

    [JsonPropertyName("identity")]
    public required ProductIdentity Identity { get; init; }

    [JsonPropertyName("platform_release")]
    public required PlatformReleaseRequirement PlatformRelease { get; init; }

    [JsonPropertyName("capabilities")]
    public required IReadOnlyList<string> Capabilities { get; init; }

    [JsonPropertyName("extensions")]
    public required IReadOnlyList<ExtensionRequirement> Extensions { get; init; }

    [JsonPropertyName("template")]
    public required string Template { get; init; }

    [JsonPropertyName("brand")]
    public required string Brand { get; init; }

    [JsonPropertyName("licensing")]
    public required LicensingDefinitionV02 Licensing { get; init; }

    [JsonPropertyName("product_composition")]
    public required ExactAssetReference ProductComposition { get; init; }

    [JsonPropertyName("product_ui_composition")]
    public required ExactAssetReference ProductUiComposition { get; init; }
}

public sealed class LicensingDefinitionV02
{
    [JsonPropertyName("feature_map")]
    public required IReadOnlyList<LicenseFeatureBinding> FeatureMap { get; init; }
}

public sealed class LicenseFeatureBinding
{
    [JsonPropertyName("owner_id")]
    public required string OwnerId { get; init; }

    [JsonPropertyName("feature_id")]
    public required string FeatureId { get; init; }
}

public sealed class ResolvedProductComposition
{
    [JsonPropertyName("projection")]
    public required string Projection { get; init; }

    [JsonPropertyName("definition_semantic_digest")]
    public required string DefinitionSemanticDigest { get; init; }

    [JsonPropertyName("composition_digest")]
    public required string CompositionDigest { get; init; }

    [JsonPropertyName("ui_composition_digest")]
    public required string UiCompositionDigest { get; init; }

    [JsonPropertyName("components")]
    public required IReadOnlyList<ResolvedProductComponent> Components { get; init; }
}

public sealed class ResolvedProductComponent
{
    [JsonPropertyName("instance_id")]
    public required string InstanceId { get; init; }

    [JsonPropertyName("component_id")]
    public required string ComponentId { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("manifest_digest")]
    public required string ManifestDigest { get; init; }

    [JsonPropertyName("parameter_schema_digest")]
    public required string ParameterSchemaDigest { get; init; }

    [JsonPropertyName("parameters")]
    public required IReadOnlyList<ProductParameterAssignment> Parameters { get; init; }
}

public sealed class VerifiedProductCompositionResolution
{
    private readonly byte[] _canonicalBytes;

    internal VerifiedProductCompositionResolution(ReadOnlySpan<byte> canonicalBytes)
    {
        _canonicalBytes = canonicalBytes.ToArray();
    }

    public ResolvedProductComposition Value =>
        JsonSerializer.Deserialize<ResolvedProductComposition>(
            _canonicalBytes,
            ProductCompositionContractParser.JsonOptions)
        ?? throw new InvalidOperationException("Verified Resolution bytes are empty.");

    internal byte[] GetCanonicalBytes() => _canonicalBytes.ToArray();
}
