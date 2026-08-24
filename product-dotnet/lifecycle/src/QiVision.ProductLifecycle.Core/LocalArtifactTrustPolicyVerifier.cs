using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace QiVision.ProductLifecycle;

/// <summary>
/// Target-local, offline artifact trust policy. Only public keys and policy metadata are persisted.
/// The implementation intentionally has no PEP assembly dependency.
/// </summary>
public sealed partial class LocalArtifactTrustPolicyVerifier
{
    private const string TrustDirectoryName = "trust";
    private const string CurrentRootName = "current-root.json";
    private readonly string _rootPath;
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private TrustRoot _root;

    private LocalArtifactTrustPolicyVerifier(string rootPath, TrustRoot root, Func<DateTimeOffset> utcNow)
    {
        _rootPath = rootPath;
        _root = root;
        _utcNow = utcNow;
    }

    public static async ValueTask<LocalArtifactTrustPolicyVerifier> BootstrapAsync(
        string lifecycleRoot,
        ReadOnlyMemory<byte> initialRootBytes,
        Func<DateTimeOffset> utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(utcNow);
        var parsed = ParseRoot(initialRootBytes.Span);
        if (parsed.Generation != 1 || parsed.PreviousRootDigest is not null)
            throw Trust("An initial Trust Root must be generation 1 with no predecessor.");
        EnsureRootIsUsable(parsed, utcNow());
        var trustDirectory = FileSafety.ResolveContained(lifecycleRoot, TrustDirectoryName);
        Directory.CreateDirectory(trustDirectory);
        FileSafety.RejectReparse(new DirectoryInfo(trustDirectory));
        var path = FileSafety.ResolveContained(trustDirectory, CurrentRootName);
        if (File.Exists(path))
        {
            var existing = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            if (!existing.AsSpan().SequenceEqual(parsed.CanonicalBytes))
                throw Trust("A different target-local Trust Root already exists.");
        }
        else
        {
            await WriteNewThroughAsync(path, parsed.CanonicalBytes, cancellationToken).ConfigureAwait(false);
        }
        return new LocalArtifactTrustPolicyVerifier(path, parsed, utcNow);
    }

    public static async ValueTask<LocalArtifactTrustPolicyVerifier?> OpenOrNullAsync(
        string lifecycleRoot,
        Func<DateTimeOffset> utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(utcNow);
        var trustDirectory = FileSafety.ResolveContained(lifecycleRoot, TrustDirectoryName);
        var path = FileSafety.ResolveContained(trustDirectory, CurrentRootName);
        if (!Directory.Exists(trustDirectory)) return null;
        FileSafety.RejectReparse(new DirectoryInfo(trustDirectory));
        if (!File.Exists(path)) throw Trust("The formal trust directory has no current Trust Root.");
        FileSafety.RejectReparse(new FileInfo(path));
        var root = ParseRoot(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false));
        return new LocalArtifactTrustPolicyVerifier(path, root, utcNow);
    }

    public LocalArtifactTrustState DescribeLocalTrust() => ToState(_root);

    public ArtifactTrustVerification Verify(
        ReadOnlySpan<byte> exactProjectionBytes,
        ReadOnlySpan<byte> signatureEnvelopeBytes)
    {
        SignatureEnvelope? envelope = null;
        var reasons = new SortedSet<string>(StringComparer.Ordinal);
        var cryptographicStatus = "not_checked";
        var authorization = "not_checked";
        var temporal = TemporalStatus(_root, _utcNow());
        try
        {
            envelope = ParseEnvelope(signatureEnvelopeBytes);
            if (!string.Equals(envelope.TrustDomain, _root.TrustDomain, StringComparison.Ordinal)) reasons.Add("trust_domain_mismatch");
            if (envelope.RootGeneration != _root.Generation) reasons.Add("root_generation_mismatch");
            if (!string.Equals(envelope.Projection, "pep.distribution-manifest/v1", StringComparison.Ordinal)) reasons.Add("projection_not_authorized");
            var digest = Digest(exactProjectionBytes);
            if (!FixedEquals(digest, envelope.Digest)) reasons.Add("projection_digest_mismatch");
            if (temporal != "current") reasons.Add(temporal == "expired" ? "root_expired" : "root_not_yet_valid");

            if (reasons.Count == 0)
            {
                var threshold = EvaluateThreshold(_root, "targets", exactProjectionBytes, envelope.Signatures);
                cryptographicStatus = threshold.ValidCryptographicSignatures > 0 ? "valid" : "invalid";
                authorization = threshold.Accepted ? "authorized" : "denied";
                if (!threshold.Accepted) reasons.Add("targets_threshold_not_met");
            }
        }
        catch (Exception exception) when (exception is JsonException or FormatException or CryptographicException or InvalidDataException or ArgumentException)
        {
            reasons.Add("signature_envelope_invalid");
        }

        var accepted = reasons.Count == 0;
        var subjectProjection = envelope?.Projection ?? "pep.distribution-manifest/v1";
        var subjectDigest = envelope?.Digest ?? Digest(exactProjectionBytes);
        var report = WriteReport(
            _root,
            subjectProjection,
            subjectDigest,
            cryptographicStatus,
            authorization,
            accepted ? "trusted" : "untrusted",
            temporal,
            accepted,
            reasons,
            _utcNow());
        return new ArtifactTrustVerification(
            accepted,
            accepted ? "accept" : "reject",
            reasons.ToArray(),
            _root.Generation,
            report);
    }

    public async ValueTask<ArtifactTrustUpdateResult> ApplyUpdateAsync(
        ReadOnlyMemory<byte> trustUpdateBytes,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var updateLock = await AcquireUpdateLockAsync(_rootPath + ".lock", cancellationToken).ConfigureAwait(false);
            _root = ParseRoot(await File.ReadAllBytesAsync(_rootPath, cancellationToken).ConfigureAwait(false));
            var update = ParseUpdate(trustUpdateBytes.Span);
            var reasons = new SortedSet<string>(StringComparer.Ordinal);
            if (!string.Equals(update.TrustDomain, _root.TrustDomain, StringComparison.Ordinal)) reasons.Add("trust_domain_mismatch");
            if (update.PreviousGeneration != _root.Generation || !FixedEquals(update.PreviousDigest, _root.Digest))
                reasons.Add("previous_root_mismatch");
            if (update.NextRoot.Generation != _root.Generation + 1) reasons.Add("generation_not_next");
            if (!string.Equals(update.NextRoot.PreviousRootDigest, _root.Digest, StringComparison.Ordinal)) reasons.Add("root_chain_mismatch");
            if (!string.Equals(update.NextRoot.TrustDomain, _root.TrustDomain, StringComparison.Ordinal)) reasons.Add("next_root_domain_mismatch");
            if (!FixedEquals(update.NextDigest, update.NextRoot.Digest)) reasons.Add("next_root_digest_mismatch");
            var temporal = TemporalStatus(update.NextRoot, _utcNow());
            if (temporal != "current") reasons.Add(temporal == "expired" ? "next_root_expired" : "next_root_not_yet_valid");

            var projectionBytes = WriteUpdateProjection(update);
            var projectionDigest = Digest(projectionBytes);
            if (!FixedEquals(projectionDigest, update.SignedProjectionDigest)) reasons.Add("update_projection_digest_mismatch");
            if (reasons.Count == 0 && !EvaluateThreshold(_root, "root", projectionBytes, update.OldSignatures).Accepted)
                reasons.Add("old_root_threshold_not_met");
            if (reasons.Count == 0 && !EvaluateThreshold(update.NextRoot, "root", projectionBytes, update.NewSignatures).Accepted)
                reasons.Add("new_root_threshold_not_met");

            if (reasons.Count == 0)
            {
                await ReplaceThroughAsync(_rootPath, update.NextRoot.CanonicalBytes, cancellationToken).ConfigureAwait(false);
                _root = update.NextRoot;
            }
            var accepted = reasons.Count == 0;
            var report = WriteReport(
                _root,
                "qivision.trust-update/v1",
                projectionDigest,
                accepted ? "valid" : "invalid",
                accepted ? "authorized" : "denied",
                accepted ? "trusted" : "untrusted",
                TemporalStatus(_root, _utcNow()),
                accepted,
                reasons,
                _utcNow());
            return new ArtifactTrustUpdateResult(accepted, reasons.ToArray(), ToState(_root), report);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static TrustRoot ParseRoot(ReadOnlySpan<byte> bytes)
    {
        var canonical = CanonicalJson.Canonicalize(bytes);
        if (!canonical.AsSpan().SequenceEqual(bytes)) throw new InvalidDataException("Trust Root is not canonical JSON.");
        using var document = JsonDocument.Parse(canonical);
        var root = document.RootElement;
        RequireExact(root, ["schema", "trust_domain", "root_generation", "previous_root_digest", "valid_from_utc", "expires_utc", "keys", "roles"], "Trust Root");
        Require(root, "schema", "qivision.trust-root/v1");
        var domain = RequireMachine(root, "trust_domain");
        var generation = RequirePositiveInt64(root, "root_generation");
        var previous = RequireNullableDigest(root, "previous_root_digest");
        var validFrom = RequireUtc(root, "valid_from_utc");
        var expires = RequireUtc(root, "expires_utc");
        if (validFrom >= expires) throw new InvalidDataException("Trust Root validity interval is empty.");

        var keys = new Dictionary<string, TrustKey>(StringComparer.Ordinal);
        foreach (var item in root.GetProperty("keys").EnumerateArray())
        {
            RequireExact(item, ["key_id", "algorithm", "public_key_format", "public_key_base64", "status"], "Trust key");
            var id = RequireMachine(item, "key_id");
            var algorithm = RequireMachine(item, "algorithm");
            Require(item, "public_key_format", "spki-der");
            var publicKey = Convert.FromBase64String(Require(item, "public_key_base64"));
            var status = Require(item, "status");
            if (status is not ("active" or "revoked")) throw new InvalidDataException("Trust key status is invalid.");
            ValidatePublicKey(algorithm, publicKey);
            if (!keys.TryAdd(id, new TrustKey(id, algorithm, publicKey, status))) throw new InvalidDataException("Trust key IDs must be unique.");
        }
        if (keys.Count == 0) throw new InvalidDataException("Trust Root has no keys.");

        var roles = new Dictionary<string, TrustRole>(StringComparer.Ordinal);
        foreach (var item in root.GetProperty("roles").EnumerateArray())
        {
            RequireExact(item, ["role", "threshold", "key_ids"], "Trust role");
            var name = RequireMachine(item, "role");
            var threshold = checked((int)RequirePositiveInt64(item, "threshold"));
            var ids = item.GetProperty("key_ids").EnumerateArray().Select(value => value.GetString() ?? string.Empty).ToArray();
            if (ids.Length == 0 || ids.Any(id => !MachinePattern().IsMatch(id)) || ids.Distinct(StringComparer.Ordinal).Count() != ids.Length || ids.Any(id => !keys.ContainsKey(id)) || threshold > ids.Length)
                throw new InvalidDataException("Trust role key set or threshold is invalid.");
            if (!roles.TryAdd(name, new TrustRole(name, threshold, ids))) throw new InvalidDataException("Trust roles must be unique.");
        }
        if (!roles.ContainsKey("root") || !roles.ContainsKey("targets")) throw new InvalidDataException("Trust Root requires root and targets roles.");
        return new TrustRoot(domain, generation, previous, validFrom, expires, keys, roles, canonical, Digest(canonical));
    }

    private static SignatureEnvelope ParseEnvelope(ReadOnlySpan<byte> bytes)
    {
        var canonical = CanonicalJson.Canonicalize(bytes);
        if (!canonical.AsSpan().SequenceEqual(bytes)) throw new InvalidDataException("Signature Envelope is not canonical JSON.");
        using var document = JsonDocument.Parse(canonical);
        var root = document.RootElement;
        RequireExact(root, ["schema", "trust_domain", "root_generation", "signed_projection", "signatures", "verification_material"], "Signature Envelope");
        Require(root, "schema", "qivision.signature-envelope/v1");
        var material = root.GetProperty("verification_material");
        if (material.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Verification material must be an array.");
        foreach (var item in material.EnumerateArray())
        {
            RequireExact(item, ["kind", "material_id", "digest", "content_base64"], "Verification material");
            var kind = Require(item, "kind");
            if (kind is not ("certificate-chain" or "public-key" or "timestamp-evidence")) throw new InvalidDataException("Verification material kind is invalid.");
            _ = RequireMachine(item, "material_id");
            var content = Convert.FromBase64String(Require(item, "content_base64"));
            if (!FixedEquals(RequireDigest(item, "digest"), Digest(content))) throw new InvalidDataException("Verification material digest is invalid.");
        }
        var signed = root.GetProperty("signed_projection");
        RequireExact(signed, ["projection", "digest"], "Signed projection");
        var signatures = ParseSignatures(root.GetProperty("signatures"), hasRole: true);
        if (signatures.Count == 0) throw new InvalidDataException("Signature Envelope has no signatures.");
        return new SignatureEnvelope(RequireMachine(root, "trust_domain"), RequirePositiveInt64(root, "root_generation"), Require(signed, "projection"), RequireDigest(signed, "digest"), signatures);
    }

    private static TrustUpdate ParseUpdate(ReadOnlySpan<byte> bytes)
    {
        var canonical = CanonicalJson.Canonicalize(bytes);
        if (!canonical.AsSpan().SequenceEqual(bytes)) throw new InvalidDataException("Trust Update is not canonical JSON.");
        using var document = JsonDocument.Parse(canonical);
        var root = document.RootElement;
        RequireExact(root, ["schema", "trust_domain", "previous_root", "next_root", "reason", "signed_projection", "old_root_signatures", "new_root_signatures"], "Trust Update");
        Require(root, "schema", "qivision.trust-update/v1");
        var previous = root.GetProperty("previous_root");
        RequireExact(previous, ["generation", "digest"], "Previous root reference");
        var next = root.GetProperty("next_root");
        RequireExact(next, ["generation", "digest", "canonical_bytes_base64"], "Next root reference");
        var nextBytes = Convert.FromBase64String(Require(next, "canonical_bytes_base64"));
        var nextRoot = ParseRoot(nextBytes);
        var nextGeneration = RequirePositiveInt64(next, "generation");
        if (nextGeneration != nextRoot.Generation) throw new InvalidDataException("Next Root generation reference is inconsistent.");
        var signed = root.GetProperty("signed_projection");
        RequireExact(signed, ["projection", "digest"], "Trust update projection");
        Require(signed, "projection", "qivision.trust-update/v1");
        var reason = Require(root, "reason");
        if (reason is not ("rotation" or "revocation" or "expiry-replacement" or "emergency")) throw new InvalidDataException("Trust update reason is invalid.");
        return new TrustUpdate(
            RequireMachine(root, "trust_domain"),
            RequirePositiveInt64(previous, "generation"),
            RequireDigest(previous, "digest"),
            nextGeneration,
            RequireDigest(next, "digest"),
            nextRoot,
            reason,
            RequireDigest(signed, "digest"),
            ParseSignatures(root.GetProperty("old_root_signatures"), hasRole: false),
            ParseSignatures(root.GetProperty("new_root_signatures"), hasRole: false));
    }

    private static IReadOnlyList<TrustSignature> ParseSignatures(JsonElement array, bool hasRole)
    {
        if (array.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Signatures must be an array.");
        var result = new List<TrustSignature>();
        var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in array.EnumerateArray())
        {
            RequireExact(item, hasRole ? ["role", "key_id", "algorithm", "signature_base64"] : ["key_id", "algorithm", "signature_base64"], "Signature");
            var role = hasRole ? RequireMachine(item, "role") : "root";
            var key = RequireMachine(item, "key_id");
            if (!unique.Add(role + "\0" + key)) throw new InvalidDataException("Signature role/key pairs must be unique.");
            result.Add(new TrustSignature(role, key, RequireMachine(item, "algorithm"), Convert.FromBase64String(Require(item, "signature_base64"))));
        }
        if (result.Count == 0) throw new InvalidDataException("At least one signature is required.");
        return result;
    }

    private static ThresholdResult EvaluateThreshold(TrustRoot root, string roleName, ReadOnlySpan<byte> bytes, IReadOnlyList<TrustSignature> signatures)
    {
        if (!root.Roles.TryGetValue(roleName, out var role)) return new ThresholdResult(false, 0);
        var valid = new HashSet<string>(StringComparer.Ordinal);
        var crypto = 0;
        foreach (var signature in signatures.Where(value => value.Role == roleName))
        {
            if (!role.KeyIds.Contains(signature.KeyId, StringComparer.Ordinal) || !root.Keys.TryGetValue(signature.KeyId, out var key) || key.Status != "active" || !string.Equals(key.Algorithm, signature.Algorithm, StringComparison.Ordinal) || !valid.Add(key.KeyId)) continue;
            if (VerifySignature(key, bytes, signature.Bytes)) crypto++;
            else valid.Remove(key.KeyId);
        }
        return new ThresholdResult(valid.Count >= role.Threshold, crypto);
    }

    private static bool VerifySignature(TrustKey key, ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> signature)
    {
        if (key.Algorithm == "ecdsa-p256-sha256")
        {
            using var verifier = ECDsa.Create();
            verifier.ImportSubjectPublicKeyInfo(key.PublicKey, out _);
            return verifier.VerifyData(bytes, signature, HashAlgorithmName.SHA256);
        }
        if (key.Algorithm == "rsa-pkcs1-sha256")
        {
            using var verifier = RSA.Create();
            verifier.ImportSubjectPublicKeyInfo(key.PublicKey, out _);
            return verifier.VerifyData(bytes, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        return false;
    }

    private static void ValidatePublicKey(string algorithm, byte[] bytes)
    {
        if (algorithm == "ecdsa-p256-sha256")
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(bytes, out var consumed);
            if (consumed != bytes.Length || key.KeySize != 256) throw new InvalidDataException("ECDSA public key is invalid.");
            return;
        }
        if (algorithm == "rsa-pkcs1-sha256")
        {
            using var key = RSA.Create();
            key.ImportSubjectPublicKeyInfo(bytes, out var consumed);
            if (consumed != bytes.Length || key.KeySize < 2048) throw new InvalidDataException("RSA public key is invalid.");
            return;
        }
        throw new InvalidDataException("Trust key algorithm is unsupported.");
    }

    private static void EnsureRootIsUsable(TrustRoot root, DateTimeOffset now)
    {
        var status = TemporalStatus(root, now);
        if (status != "current") throw Trust("The initial Trust Root is not currently valid.");
    }

    private static string TemporalStatus(TrustRoot root, DateTimeOffset now) =>
        now < root.ValidFromUtc ? "not_yet_valid" : now >= root.ExpiresUtc ? "expired" : "current";

    private static byte[] WriteUpdateProjection(TrustUpdate update)
    {
        var node = new JsonObject
        {
            ["projection"] = "qivision.trust-update/v1",
            ["trust_domain"] = update.TrustDomain,
            ["previous_root"] = new JsonObject { ["generation"] = update.PreviousGeneration, ["digest"] = update.PreviousDigest },
            ["next_root"] = new JsonObject { ["generation"] = update.NextGeneration, ["digest"] = update.NextDigest },
            ["reason"] = update.Reason
        };
        return CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString()));
    }

    private static byte[] WriteReport(TrustRoot root, string projection, string digest, string crypto, string authorization, string policy, string temporal, bool accepted, IEnumerable<string> reasons, DateTimeOffset verifiedUtc)
    {
        var node = new JsonObject
        {
            ["schema"] = "qivision.verification-report/v1",
            ["trust_domain"] = root.TrustDomain,
            ["subject"] = new JsonObject { ["projection"] = projection, ["digest"] = digest },
            ["local_root"] = new JsonObject { ["generation"] = root.Generation, ["digest"] = root.Digest },
            ["cryptographic_status"] = crypto,
            ["role_authorization"] = authorization,
            ["policy_trust"] = policy,
            ["temporal_status"] = temporal,
            ["authenticode_status"] = "not_applicable",
            ["decision"] = accepted ? "accept" : "reject",
            ["reasons"] = new JsonArray(reasons.Order(StringComparer.Ordinal).Select(value => (JsonNode?)JsonValue.Create(value)).ToArray()),
            ["verified_utc"] = verifiedUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", System.Globalization.CultureInfo.InvariantCulture)
        };
        return CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString()));
    }

    private static LocalArtifactTrustState ToState(TrustRoot root) => new(root.TrustDomain, root.Generation, root.Digest, root.ValidFromUtc, root.ExpiresUtc);
    private static string Digest(ReadOnlySpan<byte> bytes) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool FixedEquals(string left, string right) => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(left), Encoding.ASCII.GetBytes(right));
    private static LifecycleException Trust(string message) => new(LifecycleErrorCodes.TrustFailure, message);

    private static async ValueTask WriteNewThroughAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.WriteThrough);
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Flush(true);
    }

    private static async ValueTask ReplaceThroughAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        var temporary = path + ".pending-" + Guid.NewGuid().ToString("N");
        await WriteNewThroughAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
        File.Move(temporary, path, true);
    }

    private static async ValueTask<FileStream> AcquireUpdateLockAsync(string path, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.Asynchronous | FileOptions.WriteThrough);
            }
            catch (IOException exception)
            {
                if (attempt == 99)
                    throw new LifecycleException(LifecycleErrorCodes.IoFailure, "The target-local Trust Root update lock could not be acquired.", exception);
                await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken).ConfigureAwait(false);
            }
        }
        throw new InvalidOperationException("Unreachable Trust Root lock state.");
    }

    private static string Require(JsonElement element, string name, string? expected = null)
    {
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String) throw new InvalidDataException(name + " must be a string.");
        var value = property.GetString() ?? string.Empty;
        if (expected is not null && !string.Equals(value, expected, StringComparison.Ordinal)) throw new InvalidDataException(name + " is unsupported.");
        return value;
    }
    private static string RequireMachine(JsonElement element, string name) { var value = Require(element, name); if (!MachinePattern().IsMatch(value)) throw new InvalidDataException(name + " is not machine-safe."); return value; }
    private static string RequireDigest(JsonElement element, string name) { var value = Require(element, name); if (!DigestPattern().IsMatch(value)) throw new InvalidDataException(name + " is not a digest."); return value; }
    private static string? RequireNullableDigest(JsonElement element, string name) { var value = element.GetProperty(name); if (value.ValueKind == JsonValueKind.Null) return null; if (value.ValueKind != JsonValueKind.String) throw new InvalidDataException(name + " must be null or digest."); var text = value.GetString() ?? string.Empty; if (!DigestPattern().IsMatch(text)) throw new InvalidDataException(name + " is not a digest."); return text; }
    private static long RequirePositiveInt64(JsonElement element, string name) { var value = element.GetProperty(name); if (!value.TryGetInt64(out var result) || result < 1) throw new InvalidDataException(name + " must be a positive integer."); return result; }
    private static DateTimeOffset RequireUtc(JsonElement element, string name) { var text = Require(element, name); if (!text.EndsWith('Z') || !DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var result) || result.Offset != TimeSpan.Zero) throw new InvalidDataException(name + " must be UTC."); return result; }
    private static void RequireExact(JsonElement element, IReadOnlyCollection<string> expected, string label) { if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException(label + " must be an object."); var names = element.EnumerateObject().Select(value => value.Name).ToArray(); if (names.Distinct(StringComparer.Ordinal).Count() != names.Length || names.Length != expected.Count || names.Any(name => !expected.Contains(name, StringComparer.Ordinal))) throw new InvalidDataException(label + " fields are not exact."); }

    private sealed record TrustKey(string KeyId, string Algorithm, byte[] PublicKey, string Status);
    private sealed record TrustRole(string Name, int Threshold, string[] KeyIds);
    private sealed record TrustRoot(string TrustDomain, long Generation, string? PreviousRootDigest, DateTimeOffset ValidFromUtc, DateTimeOffset ExpiresUtc, IReadOnlyDictionary<string, TrustKey> Keys, IReadOnlyDictionary<string, TrustRole> Roles, byte[] CanonicalBytes, string Digest);
    private sealed record TrustSignature(string Role, string KeyId, string Algorithm, byte[] Bytes);
    private sealed record SignatureEnvelope(string TrustDomain, long RootGeneration, string Projection, string Digest, IReadOnlyList<TrustSignature> Signatures);
    private sealed record TrustUpdate(string TrustDomain, long PreviousGeneration, string PreviousDigest, long NextGeneration, string NextDigest, TrustRoot NextRoot, string Reason, string SignedProjectionDigest, IReadOnlyList<TrustSignature> OldSignatures, IReadOnlyList<TrustSignature> NewSignatures);
    private sealed record ThresholdResult(bool Accepted, int ValidCryptographicSignatures);

    [GeneratedRegex("^[a-z0-9]+(?:[._-][a-z0-9]+)*$", RegexOptions.CultureInvariant)] private static partial Regex MachinePattern();
    [GeneratedRegex("^sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant)] private static partial Regex DigestPattern();
}
