using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Errors;

namespace QiVision.Pep.Domain.Identity;

public static class PepIdentityProjection
{
    public static Sha256Digest ComputePlanDigest(ReadOnlySpan<byte> resolvedPlanJson)
    {
        _ = CanonicalJson.Canonicalize(resolvedPlanJson);
        using var document = JsonDocument.Parse(resolvedPlanJson.ToArray());
        var planCore = document.RootElement.GetProperty("plan_core");
        return Sha256Digest.Compute(CanonicalizeElement(planCore));
    }

    public static string ComputeVariantId(ReadOnlySpan<byte> resolvedPlanJson) =>
        $"variant-sha256-{ComputePlanDigest(resolvedPlanJson).Hex}";

    public static Sha256Digest ComputePayloadManifestDigest(ReadOnlySpan<byte> distributionManifestJson)
    {
        _ = CanonicalJson.Canonicalize(distributionManifestJson);
        using var document = JsonDocument.Parse(distributionManifestJson.ToArray());
        var target = document.RootElement.GetProperty("target").GetString()
            ?? throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaRequired, "Distribution target is required.");
        var payloads = document.RootElement.GetProperty("payloads")
            .EnumerateArray()
            .Select(CreatePayloadIdentity)
            .OrderBy(item => item.Path, StringComparer.Ordinal)
            .ToArray();
        RejectPayloadPathConflicts(payloads, target);
        return Sha256Digest.Compute(CanonicalJson.Serialize(payloads, IdentityJson.Options));
    }

    public static string ComputeDistributionId(ReadOnlySpan<byte> distributionManifestJson)
    {
        _ = CanonicalJson.Canonicalize(distributionManifestJson);
        using var document = JsonDocument.Parse(distributionManifestJson.ToArray());
        var root = document.RootElement;
        var projection = new DistributionIdentity(
            root.GetProperty("variant_id").GetString()!,
            root.GetProperty("target").GetString()!,
            root.GetProperty("payload_manifest_digest").GetString()!,
            root.GetProperty("packaging_profile_id").GetString()!,
            root.GetProperty("packaging_profile_version").GetString()!);
        var digest = Sha256Digest.Compute(CanonicalJson.Serialize(projection, IdentityJson.Options));
        return $"distribution-sha256-{digest.Hex}";
    }

    public static Sha256Digest ComputeUnsignedManifestDigest(ReadOnlySpan<byte> distributionManifestJson)
    {
        _ = CanonicalJson.Canonicalize(distributionManifestJson);
        var node = JsonNode.Parse(distributionManifestJson)
            ?? throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaEmpty, "Distribution Manifest is empty.");
        if (node is not JsonObject manifest || !manifest.Remove("signature"))
        {
            throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaRequired, "Distribution Manifest must contain signature.");
        }

        return Sha256Digest.Compute(CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(manifest.ToJsonString())));
    }

    public static string ComputeCandidateId(
        string distributionId,
        Sha256Digest unsignedManifestDigest,
        string manifestSignature)
    {
        var projection = new CandidateIdentity(
            ProjectionVersions.Candidate,
            distributionId,
            $"sha256:{unsignedManifestDigest.Hex}",
            manifestSignature);
        var digest = Sha256Digest.Compute(CanonicalJson.Serialize(projection, IdentityJson.Options));
        return $"candidate-sha256-{digest.Hex}";
    }

    public static Sha256Digest ComputeBuildRecordHash(ReadOnlySpan<byte> finalizedRecordJson)
    {
        _ = CanonicalJson.Canonicalize(finalizedRecordJson);
        var node = JsonNode.Parse(finalizedRecordJson)
            ?? throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaEmpty, "Build Record is empty.");
        if (node is not JsonObject record || !record.Remove("record_hash"))
        {
            throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaRequired, "Finalized Build Record must contain record_hash.");
        }

        return Sha256Digest.Compute(CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(record.ToJsonString())));
    }

    private static byte[] CanonicalizeElement(JsonElement element) =>
        CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(element.GetRawText()));

    private static PayloadIdentity CreatePayloadIdentity(JsonElement item)
    {
        var path = item.GetProperty("path").GetString()
            ?? throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaRequired, "Payload path is required.");
        CanonicalRelativePath canonicalPath;
        try
        {
            canonicalPath = new CanonicalRelativePath(path);
        }
        catch (ArgumentException exception)
        {
            throw new PepCanonicalizationException(
                PepDomainErrorCodes.PayloadInvalidPath,
                $"Payload path is not canonical: {exception.Message}");
        }

        return new PayloadIdentity(
            canonicalPath.Value,
            item.GetProperty("type").GetString()!,
            item.GetProperty("sha256").GetString()!,
            item.GetProperty("size_bytes").GetInt64());
    }

    private static void RejectPayloadPathConflicts(IReadOnlyList<PayloadIdentity> payloads, string target)
    {
        for (var index = 1; index < payloads.Count; index++)
        {
            if (string.Equals(payloads[index - 1].Path, payloads[index].Path, StringComparison.Ordinal))
            {
                throw new PepCanonicalizationException(
                    PepDomainErrorCodes.PayloadPathConflict,
                    $"Payload path appears more than once: {payloads[index].Path}");
            }
        }

        if (!target.StartsWith("windows-", StringComparison.Ordinal))
        {
            return;
        }

        var foldedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var payload in payloads)
        {
            if (!foldedPaths.Add(payload.Path))
            {
                throw new PepCanonicalizationException(
                    PepDomainErrorCodes.PayloadPathConflict,
                    $"Payload paths collide on the case-insensitive target '{target}': {payload.Path}");
            }
        }
    }

    private sealed record PayloadIdentity(
        [property: System.Text.Json.Serialization.JsonPropertyName("path")] string Path,
        [property: System.Text.Json.Serialization.JsonPropertyName("type")] string Type,
        [property: System.Text.Json.Serialization.JsonPropertyName("sha256")] string Sha256,
        [property: System.Text.Json.Serialization.JsonPropertyName("size_bytes")] long SizeBytes);

    private sealed record DistributionIdentity(
        [property: System.Text.Json.Serialization.JsonPropertyName("variant_id")] string VariantId,
        [property: System.Text.Json.Serialization.JsonPropertyName("target")] string Target,
        [property: System.Text.Json.Serialization.JsonPropertyName("payload_manifest_digest")] string PayloadManifestDigest,
        [property: System.Text.Json.Serialization.JsonPropertyName("packaging_profile_id")] string PackagingProfileId,
        [property: System.Text.Json.Serialization.JsonPropertyName("packaging_profile_version")] string PackagingProfileVersion);

    private sealed record CandidateIdentity(
        [property: System.Text.Json.Serialization.JsonPropertyName("candidate_projection")] string CandidateProjection,
        [property: System.Text.Json.Serialization.JsonPropertyName("distribution_id")] string DistributionId,
        [property: System.Text.Json.Serialization.JsonPropertyName("unsigned_manifest_digest")] string UnsignedManifestDigest,
        [property: System.Text.Json.Serialization.JsonPropertyName("manifest_signature")] string ManifestSignature);

    private static class IdentityJson
    {
        public static JsonSerializerOptions Options { get; } = new()
        {
            PropertyNamingPolicy = null
        };
    }
}
