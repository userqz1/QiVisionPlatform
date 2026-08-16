using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Globalization;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Package;

public static partial class PackagedDistributionCodec
{
    private const string EnvelopeSchema = "pep.packaged-distribution-internal/v1";

    internal static byte[] Write(
        CandidateSnapshot candidate,
        ReadOnlySpan<byte> payloadManifestBytes,
        ReadOnlySpan<byte> distributionManifestBytes,
        IReadOnlyList<PackagedPayload> payloads)
    {
        var envelope = new JsonObject
        {
            ["schema"] = EnvelopeSchema,
            ["candidate_id"] = candidate.CandidateId.ToString(),
            ["distribution_id"] = candidate.DistributionId.ToString(),
            ["payload_manifest"] = JsonNode.Parse(payloadManifestBytes) ?? throw Integrity("Payload Manifest is empty."),
            ["distribution_manifest"] = JsonNode.Parse(distributionManifestBytes) ?? throw Integrity("Distribution Manifest is empty."),
            ["payload_bytes"] = new JsonArray(payloads
                .OrderBy(payload => payload.RelativePath.Value, StringComparer.Ordinal)
                .Select(payload => new JsonObject
                {
                    ["path"] = payload.RelativePath.Value,
                    ["bytes_base64"] = Convert.ToBase64String(payload.Bytes.Span)
                })
                .ToArray())
        };
        return CanonicalJson.Canonicalize(JsonSerializer.SerializeToUtf8Bytes(envelope));
    }

    public static VerifiedPackagedDistribution ReadVerified(ReadOnlySpan<byte> distributionBytes)
    {
        try
        {
            return ReadVerifiedCore(distributionBytes);
        }
        catch (PackageException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or FormatException or OverflowException)
        {
            throw Integrity($"Distribution envelope is malformed: {exception.Message}");
        }
    }

    private static VerifiedPackagedDistribution ReadVerifiedCore(ReadOnlySpan<byte> distributionBytes)
    {
        byte[] canonical;
        try
        {
            canonical = CanonicalJson.Canonicalize(distributionBytes);
        }
        catch (Exception exception)
        {
            throw Integrity($"Distribution envelope is not canonical JSON: {exception.Message}");
        }
        if (!canonical.AsSpan().SequenceEqual(distributionBytes))
        {
            throw Integrity("Distribution envelope is not in canonical byte form.");
        }

        using var document = JsonDocument.Parse(canonical);
        var root = document.RootElement;
        RequireExact(root, ["schema", "candidate_id", "distribution_id", "payload_manifest", "distribution_manifest", "payload_bytes"], "envelope");
        RequireString(root, "schema", EnvelopeSchema);

        var payloadManifestBytes = CanonicalizeElement(root.GetProperty("payload_manifest"));
        var manifestBytes = CanonicalizeElement(root.GetProperty("distribution_manifest"));
        var payloadManifest = ParseManifestPayloads(payloadManifestBytes, isDistributionManifest: false);
        var distributionManifest = ParseManifestPayloads(manifestBytes, isDistributionManifest: true);
        if (!string.Equals(payloadManifest.Target, distributionManifest.Target, StringComparison.Ordinal) ||
            !payloadManifest.Payloads.SequenceEqual(distributionManifest.Payloads))
        {
            throw Integrity("Payload and Distribution Manifests describe different target or payload sets.");
        }

        var bytesByPath = ParsePayloadBytes(root.GetProperty("payload_bytes"));
        if (bytesByPath.Count != payloadManifest.Payloads.Count)
        {
            throw Integrity("Distribution payload bytes do not match the Manifest count.");
        }

        var packagedPayloads = new List<PackagedPayload>(payloadManifest.Payloads.Count);
        foreach (var item in payloadManifest.Payloads)
        {
            if (!bytesByPath.TryGetValue(item.Path, out var bytes) ||
                bytes.LongLength != item.SizeBytes ||
                Sha256Digest.Compute(bytes) != item.Digest)
            {
                throw Integrity($"Distribution payload bytes do not match Manifest identity: {item.Path}");
            }
            packagedPayloads.Add(new PackagedPayload(
                new CanonicalRelativePath(item.Path),
                item.Type,
                item.MediaType,
                item.Digest,
                bytes));
        }

        using var manifestDocument = JsonDocument.Parse(manifestBytes);
        var manifestRoot = manifestDocument.RootElement;
        var payloadDigest = PepIdentityProjection.ComputePayloadManifestDigest(payloadManifestBytes);
        if (!string.Equals(
                manifestRoot.GetProperty("payload_manifest_digest").GetString(),
                payloadDigest.Tagged,
                StringComparison.Ordinal))
        {
            throw Integrity("Payload Manifest digest does not match the Distribution Manifest.");
        }

        var distributionId = PepIdentityProjection.ComputeDistributionId(manifestBytes);
        if (!string.Equals(manifestRoot.GetProperty("distribution_id").GetString(), distributionId, StringComparison.Ordinal) ||
            !string.Equals(root.GetProperty("distribution_id").GetString(), distributionId, StringComparison.Ordinal))
        {
            throw Integrity("Distribution identity does not match its frozen projection.");
        }

        var signature = manifestRoot.GetProperty("signature").GetString() ?? string.Empty;
        if (!signature.StartsWith("mock-sha256-", StringComparison.Ordinal) || signature.Length != "mock-sha256-".Length + 64)
        {
            throw Integrity("Distribution Manifest signature is not the approved Mock shape.");
        }
        var unsignedDigest = PepIdentityProjection.ComputeUnsignedManifestDigest(manifestBytes);
        if (!string.Equals(signature["mock-sha256-".Length..], unsignedDigest.Hex, StringComparison.Ordinal))
        {
            throw Integrity("Mock signature does not verify the exact unsigned Manifest bytes.");
        }
        var candidateId = PepIdentityProjection.ComputeCandidateId(distributionId, unsignedDigest, signature);
        if (!string.Equals(root.GetProperty("candidate_id").GetString(), candidateId, StringComparison.Ordinal))
        {
            throw Integrity("Candidate identity does not match the signed Manifest projection.");
        }

        return new VerifiedPackagedDistribution(
            new CandidateId(candidateId),
            new DistributionId(distributionId),
            new CanonicalDocument(ProjectionVersions.PayloadManifest, payloadDigest, payloadManifestBytes),
            new CanonicalDocument(ProjectionVersions.DistributionManifest, Sha256Digest.Compute(manifestBytes), manifestBytes),
            unsignedDigest,
            packagedPayloads);
    }

    private static ManifestPayloadSet ParseManifestPayloads(
        ReadOnlySpan<byte> manifestBytes,
        bool isDistributionManifest)
    {
        using var document = JsonDocument.Parse(manifestBytes.ToArray());
        var root = document.RootElement;
        if (isDistributionManifest)
        {
            RequireExact(root,
            [
                "schema", "distribution_projection", "variant_projection", "distribution_id", "product_id",
                "product_version", "release_channel", "variant_id", "platform_release_id", "target",
                "payload_manifest_digest", "packaging_profile_id", "packaging_profile_version", "capabilities",
                "extensions", "payloads", "build_record_locator", "created_utc", "signature_algorithm",
                "signer_key_id", "signature"
            ], "distribution_manifest");
            RequireString(root, "schema", ProjectionVersions.DistributionManifest);
            RequireString(root, "distribution_projection", ProjectionVersions.Distribution);
            RequireString(root, "variant_projection", ProjectionVersions.PlanCore);
            RequireString(root, "signature_algorithm", MockSha256Signer.Algorithm);
            RequireString(root, "signer_key_id", MockSha256Signer.KeyId);
            ValidateDistributionScalars(root);
        }
        else
        {
            RequireExact(root, ["schema", "target", "payloads"], "payload_manifest");
            RequireString(root, "schema", ProjectionVersions.PayloadManifest);
        }

        var target = RequireString(root, "target");
        if (!TargetPattern().IsMatch(target))
        {
            throw Integrity("Manifest target is not canonical.");
        }
        var seen = new HashSet<string>(target.StartsWith("windows-", StringComparison.Ordinal)
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal);
        var payloads = new List<PayloadItem>();
        foreach (var element in root.GetProperty("payloads").EnumerateArray())
        {
            RequireExact(element, ["path", "type", "media_type", "sha256", "size_bytes"], "payload");
            var path = RequireString(element, "path");
            _ = new CanonicalRelativePath(path);
            if (!seen.Add(path))
            {
                throw Integrity($"Payload path collides on target: {path}");
            }
            var type = RequireString(element, "type");
            var mediaType = RequireString(element, "media_type");
            var sha256 = RequireString(element, "sha256");
            var sizeBytes = element.GetProperty("size_bytes").GetInt64();
            if (!MachineIdPattern().IsMatch(type) ||
                !MediaTypePattern().IsMatch(mediaType) ||
                !DigestPattern().IsMatch(sha256) ||
                sizeBytes is < 0 or > 9007199254740991)
            {
                throw Integrity($"Payload metadata is outside the v1 Schema: {path}");
            }
            payloads.Add(new PayloadItem(
                path,
                type,
                mediaType,
                new Sha256Digest(sha256),
                sizeBytes));
        }

        return new ManifestPayloadSet(
            target,
            payloads.OrderBy(payload => payload.Path, StringComparer.Ordinal).ToArray());
    }

    private static void ValidateDistributionScalars(JsonElement root)
    {
        if (!DistributionIdPattern().IsMatch(RequireString(root, "distribution_id")) ||
            !MachineIdPattern().IsMatch(RequireString(root, "product_id")) ||
            string.IsNullOrWhiteSpace(RequireString(root, "product_version")) ||
            !MachineIdPattern().IsMatch(RequireString(root, "release_channel")) ||
            !VariantIdPattern().IsMatch(RequireString(root, "variant_id")) ||
            string.IsNullOrWhiteSpace(RequireString(root, "platform_release_id")) ||
            !DigestPattern().IsMatch(RequireString(root, "payload_manifest_digest")) ||
            !MachineIdPattern().IsMatch(RequireString(root, "packaging_profile_id")) ||
            !VersionPattern().IsMatch(RequireString(root, "packaging_profile_version")) ||
            !RequireString(root, "build_record_locator").StartsWith("pep://build-records/", StringComparison.Ordinal) ||
            !DateTimeOffset.TryParse(
                RequireString(root, "created_utc"),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var created) ||
            created.Offset != TimeSpan.Zero)
        {
            throw Integrity("Distribution Manifest scalar fields are outside the v1 Schema.");
        }

        ValidateIdentityArray(root.GetProperty("capabilities"), "capabilities");
        ValidateIdentityArray(root.GetProperty("extensions"), "extensions");
    }

    private static void ValidateIdentityArray(JsonElement array, string name)
    {
        if (array.ValueKind != JsonValueKind.Array)
        {
            throw Integrity($"{name} must be an array.");
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in array.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(element.GetString()) ||
                !seen.Add(element.GetString()!))
            {
                throw Integrity($"{name} contains an invalid or duplicate identity.");
            }
        }
    }

    private static IReadOnlyDictionary<string, byte[]> ParsePayloadBytes(JsonElement array)
    {
        if (array.ValueKind != JsonValueKind.Array)
        {
            throw Integrity("payload_bytes must be an array.");
        }
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var element in array.EnumerateArray())
        {
            RequireExact(element, ["path", "bytes_base64"], "payload_bytes item");
            var path = RequireString(element, "path");
            _ = new CanonicalRelativePath(path);
            try
            {
                if (!result.TryAdd(path, Convert.FromBase64String(RequireString(element, "bytes_base64"))))
                {
                    throw Integrity($"Payload bytes repeat path: {path}");
                }
            }
            catch (FormatException exception)
            {
                throw Integrity($"Payload bytes are not valid Base64: {exception.Message}");
            }
        }
        return result;
    }

    private static void RequireExact(JsonElement element, IReadOnlyCollection<string> expected, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw Integrity($"{name} must be an object.");
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!seen.Add(property.Name) || !expected.Contains(property.Name, StringComparer.Ordinal))
            {
                throw Integrity($"{name} contains a duplicate or unknown field.");
            }
        }
        if (seen.Count != expected.Count || expected.Any(field => !seen.Contains(field)))
        {
            throw Integrity($"{name} is missing a required field.");
        }
    }

    private static string RequireString(JsonElement element, string name, string? exact = null)
    {
        var value = element.GetProperty(name).GetString()
            ?? throw Integrity($"{name} must be a string.");
        if (exact is not null && !string.Equals(value, exact, StringComparison.Ordinal))
        {
            throw Integrity($"{name} has an unsupported value.");
        }
        return value;
    }

    private static byte[] CanonicalizeElement(JsonElement element) =>
        CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(element.GetRawText()));

    private static PackageException Integrity(string message) =>
        new(PackageErrorCodes.IntegrityFailure, message);

    private sealed record PayloadItem(
        string Path,
        string Type,
        string MediaType,
        Sha256Digest Digest,
        long SizeBytes);

    private sealed record ManifestPayloadSet(
        string Target,
        IReadOnlyList<PayloadItem> Payloads);

    [GeneratedRegex("^[a-z0-9]+(?:[._-][a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex MachineIdPattern();

    [GeneratedRegex("^[a-z0-9!#$&^_.+-]+/[a-z0-9!#$&^_.+-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex MediaTypePattern();

    [GeneratedRegex("^sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex DigestPattern();

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)+$", RegexOptions.CultureInvariant)]
    private static partial Regex TargetPattern();

    [GeneratedRegex("^distribution-sha256-[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex DistributionIdPattern();

    [GeneratedRegex("^variant-sha256-[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex VariantIdPattern();

    [GeneratedRegex("^[0-9]+(?:\\.[0-9]+){0,2}$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
