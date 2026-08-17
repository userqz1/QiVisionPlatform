using System.Text.Json;
using System.Text.Json.Serialization;

namespace QiVision.Pep.Resolver;

public static class ResolverAssetKinds
{
    public const string PlatformRelease = "platform-release";
    public const string Extension = "extension";
    public const string Template = "template";
}

public sealed record PlatformReleaseAsset
{
    [JsonPropertyName("platform_release_id")]
    public required string PlatformReleaseId { get; init; }

    [JsonPropertyName("constraint_model_version")]
    public required int ConstraintModelVersion { get; init; }

    [JsonPropertyName("capabilities")]
    public required IReadOnlyList<CapabilityAsset> Capabilities { get; init; }
}

public sealed record CapabilityAsset
{
    [JsonPropertyName("capability_id")]
    public required string CapabilityId { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("artifacts")]
    public required IReadOnlyList<ResolverArtifact> Artifacts { get; init; }

    [JsonPropertyName("requires")]
    public required IReadOnlyList<string> Requires { get; init; }

    [JsonPropertyName("excludes")]
    public required IReadOnlyList<string> Excludes { get; init; }

    [JsonPropertyName("contributions")]
    public IReadOnlyList<string> Contributions { get; init; } = [];
}

public sealed record ExtensionAsset
{
    [JsonPropertyName("extension_id")]
    public required string ExtensionId { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("compatible_products")]
    public required IReadOnlyList<string> CompatibleProducts { get; init; }

    [JsonPropertyName("platform_release_range")]
    public required string PlatformReleaseRange { get; init; }

    [JsonPropertyName("requires_capabilities")]
    public required IReadOnlyList<string> RequiresCapabilities { get; init; }

    [JsonPropertyName("artifacts")]
    public required IReadOnlyList<ResolverArtifact> Artifacts { get; init; }
}

public sealed record TemplateAsset
{
    [JsonPropertyName("template_id")]
    public required string TemplateId { get; init; }

    [JsonPropertyName("template_kind")]
    public required string TemplateKind { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("hash")]
    public required string Hash { get; init; }

    // Optional nested materializer-template payload (PEP4-A). The Resolver never reads it:
    // resolution and Plan Core bindings continue to use only the metadata properties above,
    // so Plan bytes for existing metadata-only assets are unchanged. The production
    // CatalogMaterializationInputAdapter extracts and verifies this node.
    [JsonPropertyName("content")]
    public JsonElement? Content { get; init; }
}

public sealed record ResolverArtifact
{
    [JsonPropertyName("path")]
    public required string Path { get; init; }

    [JsonPropertyName("hash")]
    public required string Hash { get; init; }
}
