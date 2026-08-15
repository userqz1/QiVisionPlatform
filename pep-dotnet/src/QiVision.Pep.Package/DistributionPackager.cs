using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Package;

public sealed partial class DistributionPackager
{
    private readonly IStagingArtifactStore _staging;
    private readonly ISigner _signer;

    public DistributionPackager(IStagingArtifactStore staging, ISigner signer)
    {
        ArgumentNullException.ThrowIfNull(staging);
        ArgumentNullException.ThrowIfNull(signer);
        _staging = staging;
        _signer = signer;
    }

    public async ValueTask<PackageResult> PackageAsync(
        PackageRequest request,
        CancellationToken cancellationToken)
    {
        ValidateRequest(request);
        var payloads = await LoadPayloadsAsync(request, cancellationToken).ConfigureAwait(false);

        var payloadManifestBytes = CanonicalJson.Serialize(
            new PayloadManifestProjection(
                ProjectionVersions.PayloadManifest,
                request.Target,
                payloads.Select(ToPayloadProjection).ToArray()),
            JsonOptions);
        var payloadManifestDigest = PepIdentityProjection.ComputePayloadManifestDigest(payloadManifestBytes);
        var payloadManifest = new CanonicalDocument(
            ProjectionVersions.PayloadManifest,
            payloadManifestDigest,
            payloadManifestBytes);

        var manifest = CreateUnsignedManifest(request, payloads, payloadManifestDigest);
        var distributionId = PepIdentityProjection.ComputeDistributionId(Canonicalize(manifest));
        manifest["distribution_id"] = distributionId;

        var unsignedBytes = Canonicalize(manifest);
        var signature = await _signer.SignAsync(unsignedBytes, cancellationToken).ConfigureAwait(false);
        if (signature.IsTrusted ||
            signature.IsProduction ||
            !string.Equals(signature.Algorithm, MockSha256Signer.Algorithm, StringComparison.Ordinal) ||
            !string.Equals(signature.SignerKeyId, MockSha256Signer.KeyId, StringComparison.Ordinal) ||
            signature.Signature.Length != 32 ||
            signature.InputDigest != Sha256Digest.Compute(unsignedBytes) ||
            !await _signer.VerifyAsync(unsignedBytes, signature, cancellationToken).ConfigureAwait(false))
        {
            throw new PackageException(
                PackageErrorCodes.SignerRejected,
                "PEP-3 accepts only a verifiable, explicitly untrusted and non-production Mock Signer result.");
        }

        var signatureText = $"mock-sha256-{Convert.ToHexStringLower(signature.Signature.Span)}";
        manifest["signature"] = signatureText;
        var manifestBytes = Canonicalize(manifest);
        var unsignedManifestDigest = PepIdentityProjection.ComputeUnsignedManifestDigest(manifestBytes);
        if (unsignedManifestDigest != signature.InputDigest)
        {
            throw new PackageException(
                PackageErrorCodes.IntegrityFailure,
                "The signed bytes do not equal the frozen unsigned Manifest projection.");
        }

        var candidateId = PepIdentityProjection.ComputeCandidateId(
            distributionId,
            unsignedManifestDigest,
            signatureText);
        var candidate = new CandidateSnapshot(
            new CandidateId(candidateId),
            new DistributionId(distributionId),
            CandidateStorageState.Sealed,
            request.BuildRecordId,
            unsignedManifestDigest,
            payloadManifestDigest,
            request.CreatedUtc);
        var distributionBytes = PackagedDistributionCodec.Write(
            candidate,
            payloadManifestBytes,
            manifestBytes,
            payloads);

        return new PackageResult(
            candidate,
            payloadManifest,
            new CanonicalDocument(
                ProjectionVersions.DistributionManifest,
                Sha256Digest.Compute(manifestBytes),
                manifestBytes),
            unsignedManifestDigest,
            signature,
            distributionBytes);
    }

    private async Task<IReadOnlyList<PackagedPayload>> LoadPayloadsAsync(
        PackageRequest request,
        CancellationToken cancellationToken)
    {
        var ordered = request.Payloads
            .OrderBy(payload => payload.RelativePath.Value, StringComparer.Ordinal)
            .ToArray();
        var folded = new HashSet<string>(request.Target.StartsWith("windows-", StringComparison.Ordinal)
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal);
        var loaded = new List<PackagedPayload>(ordered.Length);

        foreach (var selected in ordered)
        {
            var path = selected.RelativePath.Value;
            if (!folded.Add(path))
            {
                throw new PackageException(PackageErrorCodes.PayloadConflict, $"Payload path collides on target: {path}");
            }
            if (IsSensitivePath(path))
            {
                throw new PackageException(PackageErrorCodes.SensitivePath, $"Forge-internal path cannot enter a Distribution: {path}");
            }
            if (!PayloadTypePattern().IsMatch(selected.PayloadType))
            {
                throw new PackageException(PackageErrorCodes.InvalidRequest, $"Payload type is not canonical: {selected.PayloadType}");
            }

            var staged = await _staging.ReadVerifiedAsync(
                request.OperationId,
                selected.RelativePath,
                cancellationToken).ConfigureAwait(false);
            if (staged is null)
            {
                throw new PackageException(PackageErrorCodes.MissingPayload, $"Selected staging payload is missing: {path}");
            }
            if (!MediaTypePattern().IsMatch(staged.Reference.Artifact.MediaType))
            {
                throw new PackageException(PackageErrorCodes.InvalidRequest, $"Payload media type is not machine-safe: {path}");
            }

            var actualDigest = Sha256Digest.Compute(staged.Bytes.Span);
            if (actualDigest != staged.Reference.Artifact.Digest)
            {
                throw new PackageException(PackageErrorCodes.IntegrityFailure, $"Staging payload digest changed: {path}");
            }

            loaded.Add(new PackagedPayload(
                selected.RelativePath,
                selected.PayloadType,
                staged.Reference.Artifact.MediaType,
                actualDigest,
                staged.Bytes.ToArray()));
        }

        return loaded;
    }

    private static JsonObject CreateUnsignedManifest(
        PackageRequest request,
        IReadOnlyList<PackagedPayload> payloads,
        Sha256Digest payloadManifestDigest)
    {
        return new JsonObject
        {
            ["schema"] = ProjectionVersions.DistributionManifest,
            ["distribution_projection"] = ProjectionVersions.Distribution,
            ["variant_projection"] = ProjectionVersions.PlanCore,
            ["product_id"] = request.ProductId,
            ["product_version"] = request.ProductVersion,
            ["release_channel"] = request.ReleaseChannel,
            ["variant_id"] = request.VariantId,
            ["platform_release_id"] = request.PlatformReleaseId,
            ["target"] = request.Target,
            ["payload_manifest_digest"] = payloadManifestDigest.Tagged,
            ["packaging_profile_id"] = request.PackagingProfileId,
            ["packaging_profile_version"] = request.PackagingProfileVersion,
            ["capabilities"] = ToArray(request.Capabilities),
            ["extensions"] = ToArray(request.Extensions),
            ["payloads"] = new JsonArray(payloads.Select(ToPayloadNode).ToArray()),
            ["build_record_locator"] = $"pep://build-records/{request.BuildRecordId}",
            ["created_utc"] = request.CreatedUtc.UtcDateTime.ToString("O"),
            ["signature_algorithm"] = MockSha256Signer.Algorithm,
            ["signer_key_id"] = MockSha256Signer.KeyId
        };
    }

    private static void ValidateRequest(PackageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.OperationId.Value == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.BuildRecordId.Value) ||
            request.Capabilities is null ||
            request.Extensions is null ||
            request.Payloads is null ||
            !MachineIdPattern().IsMatch(request.ProductId) ||
            string.IsNullOrWhiteSpace(request.ProductVersion) ||
            !MachineIdPattern().IsMatch(request.ReleaseChannel) ||
            !VariantIdPattern().IsMatch(request.VariantId) ||
            string.IsNullOrWhiteSpace(request.PlatformReleaseId) ||
            !TargetPattern().IsMatch(request.Target) ||
            !string.Equals(request.PackagingProfileId, "mock-directory", StringComparison.Ordinal) ||
            !string.Equals(request.PackagingProfileVersion, "1", StringComparison.Ordinal) ||
            request.CreatedUtc.Offset != TimeSpan.Zero ||
            request.Payloads.Count == 0)
        {
            throw new PackageException(PackageErrorCodes.InvalidRequest, "Package request is outside the approved PEP-3 profile.");
        }

        ValidateSortedIdentitySet(request.Capabilities, "capabilities");
        ValidateSortedIdentitySet(request.Extensions, "extensions");
    }

    private static void ValidateSortedIdentitySet(IReadOnlyList<string> values, string name)
    {
        if (values.Any(string.IsNullOrWhiteSpace) || values.Distinct(StringComparer.Ordinal).Count() != values.Count)
        {
            throw new PackageException(PackageErrorCodes.InvalidRequest, $"{name} contains an empty or duplicate identity.");
        }
    }

    private static bool IsSensitivePath(string path) =>
        path.StartsWith("logs/", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(".forge/", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("internal/", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith("distribution-manifest.json", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith("payload-manifest.json", StringComparison.OrdinalIgnoreCase);

    private static PayloadProjection ToPayloadProjection(PackagedPayload payload) =>
        new(
            payload.RelativePath.Value,
            payload.PayloadType,
            payload.MediaType,
            payload.Digest.Tagged,
            payload.Bytes.Length);

    private static JsonObject ToPayloadNode(PackagedPayload payload) => new()
    {
        ["path"] = payload.RelativePath.Value,
        ["type"] = payload.PayloadType,
        ["media_type"] = payload.MediaType,
        ["sha256"] = payload.Digest.Tagged,
        ["size_bytes"] = payload.Bytes.Length
    };

    private static JsonArray ToArray(IEnumerable<string> values) =>
        new(values
            .OrderBy(value => value, StringComparer.Ordinal)
            .Select(value => (JsonNode?)JsonValue.Create(value))
            .ToArray());

    private static byte[] Canonicalize(JsonNode node) =>
        CanonicalJson.Canonicalize(JsonSerializer.SerializeToUtf8Bytes(node, JsonOptions));

    private sealed record PayloadManifestProjection(
        [property: JsonPropertyName("schema")] string Schema,
        [property: JsonPropertyName("target")] string Target,
        [property: JsonPropertyName("payloads")] IReadOnlyList<PayloadProjection> Payloads);

    private sealed record PayloadProjection(
        [property: JsonPropertyName("path")] string Path,
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("media_type")] string MediaType,
        [property: JsonPropertyName("sha256")] string Sha256,
        [property: JsonPropertyName("size_bytes")] long SizeBytes);

    private static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = null
    };

    [GeneratedRegex("^[a-z0-9]+(?:[._-][a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex MachineIdPattern();

    [GeneratedRegex("^variant-sha256-[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex VariantIdPattern();

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)+$", RegexOptions.CultureInvariant)]
    private static partial Regex TargetPattern();

    [GeneratedRegex("^[a-z0-9]+(?:[._-][a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex PayloadTypePattern();

    [GeneratedRegex("^[a-z0-9!#$&^_.+-]+/[a-z0-9!#$&^_.+-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex MediaTypePattern();
}
