using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace QiVision.ProductLifecycle;

public static partial class PublicationBindingSidecarCodec
{
    public const string Schema = "qivision.publication-binding/v1";

    public static byte[] WriteCanonical(PublicationBindingSidecar sidecar)
    {
        Validate(sidecar);
        return CanonicalJson.Canonicalize(JsonSerializer.SerializeToUtf8Bytes(sidecar, Options));
    }

    public static PublicationBindingSidecar ReadVerified(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var canonical = CanonicalJson.Canonicalize(bytes);
            if (!canonical.AsSpan().SequenceEqual(bytes)) throw FileSafety.Integrity("Publication sidecar is not canonical JSON.");
            using var document = JsonDocument.Parse(canonical);
            RequireExact(document.RootElement,
            [
                "schema", "release_key", "candidate_id", "distribution_id", "publication_id",
                "published_utc", "binding_version", "distribution_manifest_digest"
            ]);
            var sidecar = JsonSerializer.Deserialize<PublicationBindingSidecar>(canonical, Options)
                ?? throw FileSafety.Integrity("Publication sidecar is empty.");
            Validate(sidecar);
            return sidecar;
        }
        catch (LifecycleException) { throw; }
        catch (Exception exception) when (exception is JsonException or FormatException or OverflowException)
        {
            throw new LifecycleException(LifecycleErrorCodes.IntegrityFailure, "Publication sidecar is malformed.", exception);
        }
    }

    private static void Validate(PublicationBindingSidecar sidecar)
    {
        ArgumentNullException.ThrowIfNull(sidecar);
        if (!string.Equals(sidecar.Schema, Schema, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(sidecar.ReleaseKey) ||
            !CandidatePattern().IsMatch(sidecar.CandidateId) ||
            !DistributionPattern().IsMatch(sidecar.DistributionId) ||
            !PublicationPattern().IsMatch(sidecar.PublicationId) ||
            sidecar.PublishedUtc.Offset != TimeSpan.Zero ||
            sidecar.BindingVersion <= 0 ||
            !DigestPattern().IsMatch(sidecar.DistributionManifestDigest))
        {
            throw FileSafety.Integrity("Publication sidecar fields are outside the approved v1 profile.");
        }
    }

    private static void RequireExact(JsonElement root, IReadOnlyCollection<string> expected)
    {
        if (root.ValueKind != JsonValueKind.Object) throw FileSafety.Integrity("Publication sidecar must be an object.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in root.EnumerateObject())
        {
            if (!seen.Add(property.Name) || !expected.Contains(property.Name, StringComparer.Ordinal))
                throw FileSafety.Integrity("Publication sidecar has duplicate or unknown fields.");
        }
        if (seen.Count != expected.Count || expected.Any(field => !seen.Contains(field)))
            throw FileSafety.Integrity("Publication sidecar is missing required fields.");
    }

    private static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    [GeneratedRegex("^candidate-sha256-[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex CandidatePattern();
    [GeneratedRegex("^distribution-sha256-[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex DistributionPattern();
    [GeneratedRegex("^publication-sha256-[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex PublicationPattern();
    [GeneratedRegex("^sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex DigestPattern();
}
