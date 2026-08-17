using System.Text;
using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Materializer;
using QiVision.Pep.Pipeline;
using QiVision.Pep.Validator;

namespace QiVision.Pep.Application;

/// <summary>
/// Production materialization input adapter (PEP4-A): resolves the Plan's template bindings
/// against the Catalog's <c>template</c>-kind assets instead of fabricating fixture bytes.
///
/// First-phase catalog convention: a template asset stores its Resolver metadata
/// (<c>template_id</c>/<c>template_kind</c>/<c>version</c>/<c>hash</c>) plus a nested
/// <c>content</c> node carrying the exact <c>pep.materializer-template/v1</c> document. This
/// adapter verifies every metadata field against the Plan binding, extracts the content node,
/// canonicalizes it and hands it to F-MATERIALIZER, which independently re-validates the document
/// identity against the Plan. Missing, ambiguous, or mismatched assets fail closed.
/// </summary>
public sealed class CatalogMaterializationInputAdapter(IAssetRepository assets) : IMaterializationInputAdapter
{
    private readonly IAssetRepository _assets = assets ?? throw new ArgumentNullException(nameof(assets));

    public async ValueTask<IReadOnlyList<VerifiedMaterializationAsset>> LoadAsync(
        CanonicalDocument planCore,
        CancellationToken cancellationToken)
    {
        var bindings = ReadPlanTemplateBindings(planCore);
        var identities = await EnumerateTemplateIdentitiesAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<VerifiedMaterializationAsset>(bindings.Count);
        foreach (var binding in bindings)
        {
            var matches = identities
                .Where(identity => string.Equals(identity.Id, binding.TemplateId, StringComparison.Ordinal) &&
                                   string.Equals(identity.Version, binding.Version, StringComparison.Ordinal))
                .ToArray();
            if (matches.Length == 0)
            {
                throw new MaterializationException(
                    MaterializerErrorCodes.MissingAsset,
                    $"Catalog has no template asset for Plan binding '{binding.TemplateId}@{binding.Version}'.");
            }
            if (matches.Length > 1)
            {
                throw new MaterializationException(
                    MaterializerErrorCodes.InputIntegrity,
                    $"Catalog resolves Plan binding '{binding.TemplateId}@{binding.Version}' ambiguously.");
            }

            var snapshot = await _assets.GetAsync(matches[0], cancellationToken).ConfigureAwait(false)
                ?? throw new MaterializationException(
                    MaterializerErrorCodes.MissingAsset,
                    $"Template asset '{binding.TemplateId}@{binding.Version}' disappeared during materialization.");
            result.Add(ExtractContent(snapshot.Bytes, binding));
        }

        return result;
    }

    private async ValueTask<IReadOnlyList<AssetIdentity>> EnumerateTemplateIdentitiesAsync(
        CancellationToken cancellationToken)
    {
        var identities = new List<AssetIdentity>();
        var observedCursors = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            var page = await _assets.EnumerateAsync(ValidatorAssetKinds.Template, null, cursor, cancellationToken)
                .ConfigureAwait(false);
            identities.AddRange(page.Items);
            cursor = page.NextCursor;
            if (cursor is not null && !observedCursors.Add(cursor))
            {
                throw new MaterializationException(
                    MaterializerErrorCodes.InputIntegrity,
                    $"Catalog repeated cursor '{cursor}' while enumerating template assets.");
            }
        } while (cursor is not null);
        return identities;
    }

    private static VerifiedMaterializationAsset ExtractContent(ReadOnlyMemory<byte> assetBytes, PlanTemplateBinding binding)
    {
        using var document = ParseObject(assetBytes.Span, $"template asset '{binding.TemplateId}@{binding.Version}'");
        var root = document.RootElement;
        RequireMetadata(root, "template_id", binding.TemplateId, binding);
        RequireMetadata(root, "template_kind", binding.TemplateKind, binding);
        RequireMetadata(root, "version", binding.Version, binding);
        RequireMetadata(root, "hash", binding.Hash, binding);

        if (!root.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Object)
        {
            throw new MaterializationException(
                MaterializerErrorCodes.MissingAsset,
                $"Template asset '{binding.TemplateId}@{binding.Version}' has no materializer content node.");
        }

        byte[] contentBytes;
        try
        {
            contentBytes = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(content.GetRawText()));
        }
        catch (PepCanonicalizationException exception)
        {
            throw new MaterializationException(
                MaterializerErrorCodes.InputIntegrity,
                $"Template asset '{binding.TemplateId}@{binding.Version}' content is not canonicalizable: {exception.Message}");
        }

        return new VerifiedMaterializationAsset(
            new MaterializationAssetIdentity(binding.TemplateId, binding.Version, binding.TemplateKind, binding.Hash),
            Sha256Digest.Compute(contentBytes),
            contentBytes);
    }

    private static void RequireMetadata(JsonElement root, string property, string expected, PlanTemplateBinding binding)
    {
        if (!root.TryGetProperty(property, out var value) ||
            value.ValueKind != JsonValueKind.String ||
            !string.Equals(value.GetString(), expected, StringComparison.Ordinal))
        {
            throw new MaterializationException(
                MaterializerErrorCodes.InputIntegrity,
                $"Template asset '{binding.TemplateId}@{binding.Version}' field '{property}' does not match its Plan binding.");
        }
    }

    private static IReadOnlyList<PlanTemplateBinding> ReadPlanTemplateBindings(CanonicalDocument planCore)
    {
        using var document = ParseObject(planCore.CanonicalBytes.Span, "Plan Core");
        if (!document.RootElement.TryGetProperty("templates", out var templates) ||
            templates.ValueKind != JsonValueKind.Array)
        {
            throw new MaterializationException(
                MaterializerErrorCodes.InvalidPlan,
                "Plan Core has no template binding array.");
        }

        var bindings = templates.EnumerateArray()
            .Select(item => new PlanTemplateBinding(
                ReadRequiredString(item, "template_id"),
                ReadRequiredString(item, "template_kind"),
                ReadRequiredString(item, "version"),
                ReadRequiredString(item, "hash")))
            .OrderBy(item => item.TemplateId, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ToArray();
        if (bindings.Length == 0)
        {
            throw new MaterializationException(
                MaterializerErrorCodes.InvalidPlan,
                "Plan Core declares no templates to materialize.");
        }
        return bindings;
    }

    private static string ReadRequiredString(JsonElement element, string property)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(property, out var value) ||
            value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { Length: > 0 } text)
        {
            throw new MaterializationException(
                MaterializerErrorCodes.InvalidPlan,
                $"Plan template binding field '{property}' is missing or empty.");
        }
        return text;
    }

    private static JsonDocument ParseObject(ReadOnlySpan<byte> bytes, string what)
    {
        try
        {
            var document = JsonDocument.Parse(bytes.ToArray());
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                document.Dispose();
                throw new MaterializationException(
                    MaterializerErrorCodes.InputIntegrity,
                    $"{what} is not a JSON object.");
            }
            return document;
        }
        catch (JsonException exception)
        {
            throw new MaterializationException(
                MaterializerErrorCodes.InputIntegrity,
                $"{what} is not valid JSON: {exception.Message}");
        }
    }

    private sealed record PlanTemplateBinding(string TemplateId, string TemplateKind, string Version, string Hash);
}
