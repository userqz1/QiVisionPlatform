using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace QiVision.ProductLifecycle;

public sealed partial class ExportVerifier
{
    private const string ManifestName = "distribution-manifest.json";
    private const string SidecarName = "publication-binding.json";
    private const string SignatureEnvelopeName = "signature-envelope.json";
    private readonly LocalArtifactTrustPolicyVerifier? _trustVerifier;

    public ExportVerifier() { }

    internal ExportVerifier(LocalArtifactTrustPolicyVerifier trustVerifier) =>
        _trustVerifier = trustVerifier ?? throw new ArgumentNullException(nameof(trustVerifier));

    internal LocalArtifactTrustState? DescribeLocalTrust() => _trustVerifier?.DescribeLocalTrust();

    internal ValueTask<ArtifactTrustUpdateResult> ApplyTrustUpdateAsync(
        ReadOnlyMemory<byte> trustUpdateBytes,
        CancellationToken cancellationToken) =>
        _trustVerifier?.ApplyUpdateAsync(trustUpdateBytes, cancellationToken)
        ?? ValueTask.FromException<ArtifactTrustUpdateResult>(
            new LifecycleException(LifecycleErrorCodes.TrustFailure, "This lifecycle root has no formal Trust Root."));

    public async ValueTask<VerifiedExport> VerifyAsync(string sourceDirectory, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!Path.IsPathFullyQualified(sourceDirectory)) throw FileSafety.Invalid("The export source must be an absolute local path.");
            var source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourceDirectory));
            FileSafety.RejectRemotePath(source);
            var sourceInfo = new DirectoryInfo(source);
            FileSafety.RejectReparse(sourceInfo);
            FileSafety.RejectReparseTree(source);

            var manifestBytes = await ReadFileAsync(source, ManifestName, cancellationToken).ConfigureAwait(false);
            var sidecarBytes = await ReadFileAsync(source, SidecarName, cancellationToken).ConfigureAwait(false);
            var manifest = ParseManifest(manifestBytes);
            var sidecar = PublicationBindingSidecarCodec.ReadVerified(sidecarBytes);
            var payloads = await VerifyPayloadsAsync(source, manifest, cancellationToken).ConfigureAwait(false);

            var payloadDigest = ComputePayloadDigest(manifest.Payloads);
            if (!string.Equals(manifest.PayloadManifestDigest, payloadDigest, StringComparison.Ordinal))
                throw FileSafety.Integrity("Payload Manifest digest does not match the independently projected payload set.");

            var distributionId = ComputeDistributionId(manifest);
            if (!string.Equals(manifest.DistributionId, distributionId, StringComparison.Ordinal))
                throw FileSafety.Integrity("Distribution identity does not match the frozen projection.");

            var unsignedDigest = ComputeUnsignedManifestDigest(manifestBytes);
            var expectedSignature = "mock-sha256-" + unsignedDigest["sha256:".Length..];
            if (!string.Equals(manifest.SignatureAlgorithm, "mock-sha256/v1", StringComparison.Ordinal) ||
                !string.Equals(manifest.SignerKeyId, "mock.pep3", StringComparison.Ordinal) ||
                !string.Equals(manifest.Signature, expectedSignature, StringComparison.Ordinal))
                throw FileSafety.Integrity("The explicitly untrusted Mock signature is invalid.");

            var candidateId = ComputeCandidateId(distributionId, unsignedDigest, manifest.Signature);
            var manifestDigest = Digest(manifestBytes);
            CrossCheckSidecar(sidecar, candidateId, distributionId, manifestDigest);

            byte[]? signatureEnvelope = null;
            var signatureEnvelopePath = FileSafety.ResolveContained(source, SignatureEnvelopeName);
            if (File.Exists(signatureEnvelopePath))
            {
                signatureEnvelope = await ReadFileAsync(source, SignatureEnvelopeName, cancellationToken).ConfigureAwait(false);
                if (_trustVerifier is null)
                    throw new LifecycleException(LifecycleErrorCodes.TrustFailure, "A formal Signature Envelope requires a target-local Trust Root.");
                var trust = _trustVerifier.Verify(manifestBytes, signatureEnvelope);
                if (!trust.Accepted)
                    throw new LifecycleException(LifecycleErrorCodes.TrustFailure, "Target-local trust rejected the Distribution: " + string.Join(',', trust.Reasons));
            }
            else if (_trustVerifier is not null)
            {
                throw new LifecycleException(LifecycleErrorCodes.TrustFailure, "This formal lifecycle root rejects an internal-pilot Distribution without a Signature Envelope.");
            }

            var files = new Dictionary<string, ReadOnlyMemory<byte>>(PathComparer)
            {
                [ManifestName] = manifestBytes,
                [SidecarName] = sidecarBytes
            };
            if (signatureEnvelope is not null) files[SignatureEnvelopeName] = signatureEnvelope;
            foreach (var payload in payloads)
            {
                if (!files.TryAdd(payload.Key, payload.Value)) throw FileSafety.Integrity("Export paths collide on the target file system.");
            }
            VerifyExactTree(source, files.Keys);
            var treeDigest = ComputeTreeDigest(files);
            return new VerifiedExport(
                manifest.ProductId,
                manifest.ProductVersion,
                candidateId,
                distributionId,
                sidecar.ReleaseKey,
                sidecar.PublicationId,
                manifestDigest,
                treeDigest,
                manifest.Payloads.Where(item => item.Type == "executable")
                    .Select(item => item.Path).Order(StringComparer.Ordinal).ToArray(),
                files);
        }
        catch (LifecycleException) { throw; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LifecycleException(LifecycleErrorCodes.IoFailure, "Export verification could not read the requested local files.", exception);
        }
        catch (Exception exception) when (exception is JsonException or FormatException or OverflowException or ArgumentException)
        {
            throw new LifecycleException(LifecycleErrorCodes.IntegrityFailure, "Export verification rejected malformed content.", exception);
        }
    }

    private static Manifest ParseManifest(byte[] bytes)
    {
        var canonical = CanonicalJson.Canonicalize(bytes);
        if (!canonical.AsSpan().SequenceEqual(bytes)) throw FileSafety.Integrity("Distribution Manifest is not canonical JSON.");
        using var document = JsonDocument.Parse(canonical);
        var root = document.RootElement;
        RequireExact(root,
        [
            "schema", "distribution_projection", "variant_projection", "distribution_id", "product_id",
            "product_version", "release_channel", "variant_id", "platform_release_id", "target",
            "payload_manifest_digest", "packaging_profile_id", "packaging_profile_version", "capabilities",
            "extensions", "payloads", "build_record_locator", "created_utc", "signature_algorithm",
            "signer_key_id", "signature"
        ], "Distribution Manifest");
        Require(root, "schema", "pep.distribution-manifest/v1");
        Require(root, "distribution_projection", "pep.distribution/v1");
        Require(root, "variant_projection", "pep.plan-core/v1");

        var target = Require(root, "target");
        if (!TargetPattern().IsMatch(target)) throw FileSafety.Integrity("Distribution target is invalid.");
        var payloads = new List<ManifestPayload>();
        var targetComparer = target.StartsWith("windows-", StringComparison.Ordinal) ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var paths = new HashSet<string>(targetComparer);
        foreach (var element in root.GetProperty("payloads").EnumerateArray())
        {
            RequireExact(element, ["path", "type", "media_type", "sha256", "size_bytes"], "Manifest payload");
            var path = FileSafety.CanonicalRelativePath(Require(element, "path"));
            if (!paths.Add(path)) throw FileSafety.Integrity("Manifest payload paths collide on the target.");
            var type = Require(element, "type");
            var mediaType = Require(element, "media_type");
            var digest = Require(element, "sha256");
            var size = element.GetProperty("size_bytes").GetInt64();
            if (!MachinePattern().IsMatch(type) || !MediaTypePattern().IsMatch(mediaType) || !DigestPattern().IsMatch(digest) || size < 0)
                throw FileSafety.Integrity("Manifest payload metadata is invalid.");
            payloads.Add(new ManifestPayload(path, type, mediaType, digest, size));
        }
        if (payloads.Count == 0) throw FileSafety.Integrity("Distribution has no payloads.");

        var productId = FileSafety.SafeId(Require(root, "product_id"), "product_id");
        var distributionId = Require(root, "distribution_id");
        var variantId = Require(root, "variant_id");
        var payloadManifestDigest = Require(root, "payload_manifest_digest");
        if (!DistributionPattern().IsMatch(distributionId) || !VariantPattern().IsMatch(variantId) || !DigestPattern().IsMatch(payloadManifestDigest))
            throw FileSafety.Integrity("Manifest identity fields are invalid.");
        return new Manifest(
            productId,
            Require(root, "product_version"),
            distributionId,
            variantId,
            target,
            payloadManifestDigest,
            Require(root, "packaging_profile_id"),
            Require(root, "packaging_profile_version"),
            Require(root, "signature_algorithm"),
            Require(root, "signer_key_id"),
            Require(root, "signature"),
            payloads);
    }

    private static async ValueTask<IReadOnlyDictionary<string, ReadOnlyMemory<byte>>> VerifyPayloadsAsync(
        string source,
        Manifest manifest,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, ReadOnlyMemory<byte>>(PathComparer);
        foreach (var payload in manifest.Payloads.OrderBy(item => item.Path, StringComparer.Ordinal))
        {
            var bytes = await ReadFileAsync(source, payload.Path, cancellationToken).ConfigureAwait(false);
            if (bytes.LongLength != payload.SizeBytes || !string.Equals(Digest(bytes), payload.Digest, StringComparison.Ordinal))
                throw FileSafety.Integrity("Payload bytes do not match Manifest identity: " + payload.Path);
            if (!result.TryAdd(payload.Path, bytes)) throw FileSafety.Integrity("Payload paths collide on the local target.");
        }
        return result;
    }

    private static async ValueTask<byte[]> ReadFileAsync(string root, string relativePath, CancellationToken cancellationToken)
    {
        var canonical = FileSafety.CanonicalRelativePath(relativePath);
        var path = FileSafety.ResolveContained(root, canonical.Replace('/', Path.DirectorySeparatorChar));
        var info = new FileInfo(path);
        FileSafety.RejectReparse(info);
        return await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
    }

    private static string ComputePayloadDigest(IReadOnlyList<ManifestPayload> payloads)
    {
        var array = new JsonArray(payloads.OrderBy(item => item.Path, StringComparer.Ordinal).Select(item => new JsonObject
        {
            ["path"] = item.Path,
            ["type"] = item.Type,
            ["sha256"] = item.Digest,
            ["size_bytes"] = item.SizeBytes
        }).ToArray());
        return Digest(CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(array.ToJsonString())));
    }

    private static string ComputeDistributionId(Manifest manifest)
    {
        var projection = new JsonObject
        {
            ["variant_id"] = manifest.VariantId,
            ["target"] = manifest.Target,
            ["payload_manifest_digest"] = manifest.PayloadManifestDigest,
            ["packaging_profile_id"] = manifest.PackagingProfileId,
            ["packaging_profile_version"] = manifest.PackagingProfileVersion
        };
        return "distribution-sha256-" + Digest(CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(projection.ToJsonString())))["sha256:".Length..];
    }

    private static string ComputeUnsignedManifestDigest(byte[] bytes)
    {
        var node = JsonNode.Parse(bytes) as JsonObject ?? throw FileSafety.Integrity("Distribution Manifest is empty.");
        if (!node.Remove("signature")) throw FileSafety.Integrity("Distribution Manifest lacks a signature.");
        return Digest(CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString())));
    }

    private static string ComputeCandidateId(string distributionId, string unsignedDigest, string signature)
    {
        var projection = new JsonObject
        {
            ["candidate_projection"] = "pep.candidate/v1",
            ["distribution_id"] = distributionId,
            ["unsigned_manifest_digest"] = unsignedDigest,
            ["manifest_signature"] = signature
        };
        return "candidate-sha256-" + Digest(CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(projection.ToJsonString())))["sha256:".Length..];
    }

    private static void CrossCheckSidecar(PublicationBindingSidecar sidecar, string candidateId, string distributionId, string manifestDigest)
    {
        if (!string.Equals(sidecar.CandidateId, candidateId, StringComparison.Ordinal) ||
            !string.Equals(sidecar.DistributionId, distributionId, StringComparison.Ordinal) ||
            !string.Equals(sidecar.DistributionManifestDigest, manifestDigest, StringComparison.Ordinal))
            throw FileSafety.Integrity("Publication sidecar does not bind the verified Manifest identities.");
    }

    private static void VerifyExactTree(string root, IEnumerable<string> expectedPaths)
    {
        var expected = new HashSet<string>(expectedPaths, PathComparer);
        var actual = new HashSet<string>(PathComparer);
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var relative = FileSafety.CanonicalRelativePath(Path.GetRelativePath(root, path).Replace('\\', '/'));
            if (!actual.Add(relative)) throw FileSafety.Integrity("Export paths collide on the local target.");
        }
        if (!actual.SetEquals(expected)) throw FileSafety.Integrity("Export contains missing or unbound extra files.");
    }

    public static string ComputeTreeDigest(IReadOnlyDictionary<string, ReadOnlyMemory<byte>> files)
    {
        var array = new JsonArray(files.OrderBy(item => item.Key, StringComparer.Ordinal).Select(item => new JsonObject
        {
            ["path"] = item.Key,
            ["sha256"] = Digest(item.Value.Span)
        }).ToArray());
        return Digest(CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(array.ToJsonString())));
    }

    private static string Digest(ReadOnlySpan<byte> bytes) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static string Require(JsonElement element, string name, string? expected = null)
    {
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
            throw FileSafety.Integrity(name + " must be a string.");
        var value = property.GetString() ?? string.Empty;
        if (expected is not null && !string.Equals(value, expected, StringComparison.Ordinal))
            throw FileSafety.Integrity(name + " has an unsupported value.");
        return value;
    }

    private static void RequireExact(JsonElement element, IReadOnlyCollection<string> expected, string label)
    {
        if (element.ValueKind != JsonValueKind.Object) throw FileSafety.Integrity(label + " must be an object.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!seen.Add(property.Name) || !expected.Contains(property.Name, StringComparer.Ordinal))
                throw FileSafety.Integrity(label + " has duplicate or unknown fields.");
        }
        if (seen.Count != expected.Count || expected.Any(item => !seen.Contains(item)))
            throw FileSafety.Integrity(label + " is missing required fields.");
    }

    private static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private sealed record Manifest(
        string ProductId, string ProductVersion, string DistributionId, string VariantId, string Target,
        string PayloadManifestDigest, string PackagingProfileId, string PackagingProfileVersion,
        string SignatureAlgorithm, string SignerKeyId, string Signature, IReadOnlyList<ManifestPayload> Payloads);
    private sealed record ManifestPayload(string Path, string Type, string MediaType, string Digest, long SizeBytes);

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)+$", RegexOptions.CultureInvariant)] private static partial Regex TargetPattern();
    [GeneratedRegex("^[a-z0-9]+(?:[._-][a-z0-9]+)*$", RegexOptions.CultureInvariant)] private static partial Regex MachinePattern();
    [GeneratedRegex("^[a-z0-9!#$&^_.+-]+/[a-z0-9!#$&^_.+-]+$", RegexOptions.CultureInvariant)] private static partial Regex MediaTypePattern();
    [GeneratedRegex("^sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant)] private static partial Regex DigestPattern();
    [GeneratedRegex("^distribution-sha256-[0-9a-f]{64}$", RegexOptions.CultureInvariant)] private static partial Regex DistributionPattern();
    [GeneratedRegex("^variant-sha256-[0-9a-f]{64}$", RegexOptions.CultureInvariant)] private static partial Regex VariantPattern();
}
