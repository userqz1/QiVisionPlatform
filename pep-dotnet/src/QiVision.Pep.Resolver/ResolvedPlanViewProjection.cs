using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Resolver;

public static class ResolvedPlanViewProjection
{
    public static ResolvedPlanView Project(
        CanonicalDocument plan,
        ResolvedPlanViewMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(metadata);
        if (!string.Equals(plan.Projection, ProjectionVersions.PlanCore, StringComparison.Ordinal) ||
            plan.Digest != metadata.PlanDigest ||
            Sha256Digest.Compute(plan.CanonicalBytes.Span) != plan.Digest ||
            !CanonicalJson.Canonicalize(plan.CanonicalBytes.Span).AsSpan().SequenceEqual(plan.CanonicalBytes.Span))
        {
            throw new InvalidDataException("Resolved Plan bytes, projection, digest, and view metadata disagree.");
        }

        using var document = JsonDocument.Parse(plan.CanonicalBytes);
        var root = document.RootElement;
        RequireObject(root, "Plan Core");
        var definition = RequiredObject(root, "definition");
        var definitionDigest = Digest(RequiredString(definition, "definition_semantic_digest"));
        if (definitionDigest != metadata.DefinitionSemanticDigest)
        {
            throw new InvalidDataException("Plan view metadata is bound to a different Definition semantic digest.");
        }

        var explicitIds = metadata.ExplicitCapabilityIds.ToHashSet(StringComparer.Ordinal);
        var capabilities = RequiredArray(root, "resolved_capabilities")
            .Select(item =>
            {
                var id = RequiredString(item, "capability_id");
                var contributions = OptionalStringArray(item, "contributions");
                return new ResolvedCapabilityView(
                    id,
                    RequiredString(item, "version"),
                    explicitIds.Contains(id) ? CapabilitySelectionKind.Explicit : CapabilitySelectionKind.DependencyClosure,
                    contributions);
            })
            .OrderBy(item => item.CapabilityId, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ToArray();
        if (capabilities.Select(item => item.CapabilityId).Distinct(StringComparer.Ordinal).Count() != capabilities.Length ||
            explicitIds.Except(capabilities.Select(item => item.CapabilityId), StringComparer.Ordinal).Any())
        {
            throw new InvalidDataException("Plan view Capability identities are duplicated or explicit roots are absent from the resolved closure.");
        }

        var extensions = RequiredArray(root, "extensions")
            .Select(item => new ResolvedExtensionView(
                RequiredString(item, "extension_id"),
                RequiredString(item, "version")))
            .OrderBy(item => item.ExtensionId, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ToArray();
        var templates = RequiredArray(root, "templates")
            .Select(item => new ResolvedTemplateView(
                RequiredString(item, "template_id"),
                RequiredString(item, "version"),
                RequiredString(item, "template_kind"),
                RequiredString(item, "hash")))
            .OrderBy(item => item.TemplateId, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ToArray();

        return new ResolvedPlanView(
            plan.Projection,
            plan.Digest,
            "variant-sha256-" + plan.Digest.Hex,
            RequiredInt32(root, "constraint_model_version"),
            new DefinitionIdentity(
                RequiredString(definition, "product_id"),
                RequiredString(definition, "product_version")),
            definitionDigest,
            RequiredString(root, "platform_release_id"),
            capabilities,
            extensions,
            templates);
    }

    private static JsonElement RequiredObject(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var value))
        {
            throw new InvalidDataException($"Plan Core is missing '{property}'.");
        }
        RequireObject(value, property);
        return value;
    }

    private static void RequireObject(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"Plan Core '{name}' must be an object.");
        }
    }

    private static IReadOnlyList<JsonElement> RequiredArray(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"Plan Core '{property}' must be an array.");
        }
        return value.EnumerateArray().Select(item => item.Clone()).ToArray();
    }

    private static IReadOnlyList<string> OptionalStringArray(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var value))
        {
            return [];
        }
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"Plan Core '{property}' must be an array.");
        }
        var result = value.EnumerateArray().Select(item => item.GetString() ?? string.Empty)
            .Order(StringComparer.Ordinal).ToArray();
        if (result.Any(string.IsNullOrWhiteSpace) || result.Distinct(StringComparer.Ordinal).Count() != result.Length)
        {
            throw new InvalidDataException($"Plan Core '{property}' contains invalid or duplicate values.");
        }
        return result;
    }

    private static string RequiredString(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw new InvalidDataException($"Plan Core '{property}' must be a non-empty string.");
        }
        return value.GetString()!;
    }

    private static int RequiredInt32(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var value) || !value.TryGetInt32(out var result) || result < 0)
        {
            throw new InvalidDataException($"Plan Core '{property}' must be a non-negative integer.");
        }
        return result;
    }

    private static Sha256Digest Digest(string tagged)
    {
        if (!tagged.StartsWith("sha256:", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Plan Core digest is not tagged SHA-256.");
        }
        try
        {
            return new Sha256Digest(tagged["sha256:".Length..]);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("Plan Core digest is invalid.", exception);
        }
    }
}
