using System.Text;
using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Catalog;

public static class ReleaseCapabilityIndexProjection
{
    public static ReleaseCapabilityIndexView Project(string catalogSnapshotId, AssetSnapshot release)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(catalogSnapshotId);
        ArgumentNullException.ThrowIfNull(release);
        if (!string.Equals(release.Identity.Kind, "platform-release", StringComparison.Ordinal) ||
            Sha256Digest.Compute(release.Bytes.Span) != release.Identity.Digest ||
            !CanonicalJson.Canonicalize(release.Bytes.Span).AsSpan().SequenceEqual(release.Bytes.Span))
        {
            throw new InvalidDataException("Platform Release bytes, identity, or canonical encoding is invalid.");
        }

        using var document = JsonDocument.Parse(release.Bytes);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !string.Equals(RequiredString(root, "platform_release_id"), release.Identity.Id, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Platform Release document identity disagrees with its Catalog identity.");
        }
        if (!root.TryGetProperty("capabilities", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Platform Release capabilities must be an array.");
        }

        var members = array.EnumerateArray()
            .Select(item =>
            {
                var canonical = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(item.GetRawText()));
                return new ReleaseCapabilityMemberView(
                    RequiredString(item, "capability_id"),
                    RequiredString(item, "version"),
                    Sha256Digest.Compute(canonical),
                    StringArray(item, "requires"),
                    StringArray(item, "excludes"),
                    item.TryGetProperty("contributions", out _) ? StringArray(item, "contributions") : []);
            })
            .OrderBy(item => item.CapabilityId, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ToArray();
        if (members.Select(item => (item.CapabilityId, item.Version)).Distinct().Count() != members.Length)
        {
            throw new InvalidDataException("Platform Release contains duplicate Capability identities.");
        }

        var projectionBytes = CanonicalJson.Serialize(new
        {
            projection = "pep.release-capability-index/v1",
            catalog_snapshot_id = catalogSnapshotId,
            platform_release = new
            {
                kind = release.Identity.Kind,
                id = release.Identity.Id,
                version = release.Identity.Version,
                digest = release.Identity.Digest.Tagged
            },
            capabilities = members.Select(item => new
            {
                capability_id = item.CapabilityId,
                version = item.Version,
                projection_digest = item.ProjectionDigest.Tagged,
                requires = item.Requires,
                excludes = item.Excludes,
                contributions = item.Contributions
            }).ToArray()
        });
        return new ReleaseCapabilityIndexView(
            catalogSnapshotId,
            release.Identity,
            Sha256Digest.Compute(projectionBytes),
            members);
    }

    private static string RequiredString(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw new InvalidDataException($"Platform Release '{property}' must be a non-empty string.");
        }
        return value.GetString()!;
    }

    private static IReadOnlyList<string> StringArray(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"Platform Release '{property}' must be an array.");
        }
        var result = value.EnumerateArray().Select(item => item.GetString() ?? string.Empty)
            .Order(StringComparer.Ordinal).ToArray();
        if (result.Any(string.IsNullOrWhiteSpace) || result.Distinct(StringComparer.Ordinal).Count() != result.Length)
        {
            throw new InvalidDataException($"Platform Release '{property}' contains invalid or duplicate values.");
        }
        return result;
    }
}
