using System.Text.Json.Serialization;

namespace QiVision.Pep.Domain.Definitions;

public sealed class ProductDefinition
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
    public required LicensingDefinition Licensing { get; init; }
}

public sealed class ProductIdentity
{
    [JsonPropertyName("product_id")]
    public required string ProductId { get; init; }

    [JsonPropertyName("product_version")]
    public required string ProductVersion { get; init; }

    [JsonPropertyName("display_name")]
    public required string DisplayName { get; init; }

    [JsonPropertyName("family")]
    public required string Family { get; init; }

    [JsonPropertyName("owner_team")]
    public required string OwnerTeam { get; init; }
}

public sealed class PlatformReleaseRequirement
{
    [JsonPropertyName("compat_range")]
    public required string CompatibilityRange { get; init; }
}

public sealed class ExtensionRequirement
{
    [JsonPropertyName("extension_id")]
    public required string ExtensionId { get; init; }

    [JsonPropertyName("version_range")]
    public required string VersionRange { get; init; }
}

public sealed class LicensingDefinition
{
    [JsonPropertyName("feature_map")]
    public required IReadOnlyDictionary<string, string> FeatureMap { get; init; }
}
