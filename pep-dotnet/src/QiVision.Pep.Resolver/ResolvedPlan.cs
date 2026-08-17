using System.Text.Json;
using System.Text.Json.Serialization;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Resolver;

public sealed record ResolutionConflict(
    IReadOnlyList<string> ConstraintIds,
    string Explanation);

public sealed record ResolverOutcome(
    ResolvedPlanEnvelope? Plan,
    ResolutionConflict? Conflict)
{
    public bool IsResolved => Plan is not null;

    // The analyzed Definition's semantic digest is stamped by the caller that owns the
    // OpenedDefinition (DR-PEP-009): the Resolver itself never recomputes or reinterprets it.
    public ResolutionResult ToContractResult(Sha256Digest inputSemanticDigest) => Plan is not null
        ? new ResolutionResult(inputSemanticDigest, Plan.PlanCore, [])
        : new ResolutionResult(inputSemanticDigest, null, Conflict?.ConstraintIds ?? []);
}

public sealed record ResolvedPlanEnvelope(
    string PlanProjection,
    string VariantId,
    Sha256Digest PlanDigest,
    CanonicalDocument PlanCore,
    DateTimeOffset ResolvedUtc,
    string ResolvedFromReleaseRange)
{
    public byte[] ToCanonicalJson()
    {
        using var coreDocument = JsonDocument.Parse(PlanCore.CanonicalBytes);
        var envelope = new ResolvedPlanJson(
            PlanProjection,
            VariantId,
            PlanDigest.Tagged,
            coreDocument.RootElement.Clone(),
            new ResolutionMetadata(ResolvedFromReleaseRange, ResolvedUtc.ToUniversalTime()));
        return CanonicalJson.Serialize(envelope, ResolverJson.Options);
    }
}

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
    [property: JsonPropertyName("artifacts")] IReadOnlyList<ResolverArtifact> Artifacts,
    [property: JsonPropertyName("capability_id")] string CapabilityId,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("contributions"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Contributions);

internal sealed record ExtensionBinding(
    [property: JsonPropertyName("artifacts")] IReadOnlyList<ResolverArtifact> Artifacts,
    [property: JsonPropertyName("extension_id")] string ExtensionId,
    [property: JsonPropertyName("version")] string Version);

internal sealed record TemplateBinding(
    [property: JsonPropertyName("hash")] string Hash,
    [property: JsonPropertyName("template_id")] string TemplateId,
    [property: JsonPropertyName("template_kind")] string TemplateKind,
    [property: JsonPropertyName("version")] string Version);

internal sealed record ResolvedPlanJson(
    [property: JsonPropertyName("plan_projection")] string PlanProjection,
    [property: JsonPropertyName("variant_id")] string VariantId,
    [property: JsonPropertyName("plan_digest")] string PlanDigest,
    [property: JsonPropertyName("plan_core")] JsonElement PlanCore,
    [property: JsonPropertyName("resolution_metadata")] ResolutionMetadata ResolutionMetadata);

internal sealed record ResolutionMetadata(
    [property: JsonPropertyName("resolved_from_release_range")] string ResolvedFromReleaseRange,
    [property: JsonPropertyName("resolved_utc")] DateTimeOffset ResolvedUtc);

internal static class ResolverJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };
}
