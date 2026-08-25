using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.ControlledBuild;
using QiVision.Pep.Deployment;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Application;

/// <summary>
/// Loads an independently pinned, signed production-candidate Host profile. Distribution bytes
/// cannot bootstrap this authority: the expected profile signer thumbprint is supplied separately
/// by the operator/enterprise launch configuration.
/// </summary>
public static class ProductionCandidateHostProfile
{
    public static ForgeHostOptions Apply(ForgeHostOptions options, string profilePath, string expectedSignerThumbprint)
        => ApplyCore(
            options,
            profilePath,
            expectedSignerThumbprint,
            thumbprint => WindowsCertificateStoreSigner.FindCertificate(thumbprint, requirePrivateKey: false),
            (keyId, thumbprint) => new WindowsCertificateStoreSigner(keyId, thumbprint));

    internal static ForgeHostOptions ApplyForConformance(
        ForgeHostOptions options,
        string profilePath,
        string expectedSignerThumbprint,
        Func<string, X509Certificate2> certificateResolver,
        Func<string, string, ISigner> signerFactory)
        => ApplyCore(options, profilePath, expectedSignerThumbprint, certificateResolver, signerFactory);

    private static ForgeHostOptions ApplyCore(
        ForgeHostOptions options,
        string profilePath,
        string expectedSignerThumbprint,
        Func<string, X509Certificate2> certificateResolver,
        Func<string, string, ISigner> signerFactory)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(profilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedSignerThumbprint);
        var bytes = File.ReadAllBytes(Path.GetFullPath(profilePath));
        var canonical = CanonicalJson.Canonicalize(bytes);
        if (!canonical.AsSpan().SequenceEqual(bytes)) throw new InvalidDataException("Host profile must be canonical JCS bytes.");
        using var document = JsonDocument.Parse(canonical);
        var root = document.RootElement;
        Exact(root, ["schema", "payload", "profile_signature"]);
        Require(root, "schema", "qivision.production-candidate-host-profile/v1");
        var payload = root.GetProperty("payload");
        Exact(payload, ["build_contract_root", "build_input_digest", "build_profile_digest", "build_profile_path", "toolchain_closure_path", "adapter_assembly_path", "sdk_version", "workspace_root", "dotnet_path", "trust_domain", "root_generation", "role", "signers"]);
        var signature = root.GetProperty("profile_signature");
        Exact(signature, ["certificate_thumbprint", "algorithm", "signature_base64"]);

        var expected = WindowsCertificateStoreSigner.NormalizeThumbprint(expectedSignerThumbprint);
        var declared = WindowsCertificateStoreSigner.NormalizeThumbprint(Require(signature, "certificate_thumbprint"));
        if (!string.Equals(expected, declared, StringComparison.Ordinal)) throw new CryptographicException("Host profile signer does not match the independently pinned thumbprint.");
        var payloadBytes = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(payload.GetRawText()));
        var signatureBytes = Convert.FromBase64String(Require(signature, "signature_base64"));
        using var certificate = certificateResolver(expected);
        var algorithm = Require(signature, "algorithm");
        var verified = algorithm switch
        {
            "ecdsa-p256-sha256" when certificate.GetECDsaPublicKey() is { } ecdsa => Verify(ecdsa, payloadBytes, signatureBytes),
            "rsa-pkcs1-sha256" when certificate.GetRSAPublicKey() is { } rsa => Verify(rsa, payloadBytes, signatureBytes),
            _ => false
        };
        if (!verified) throw new CryptographicException("Host profile signature verification failed.");

        var inputDigest = new Sha256Digest(Require(payload, "build_input_digest"));
        var profileDigest = new Sha256Digest(Require(payload, "build_profile_digest"));
        var dotnetPath = Require(payload, "dotnet_path");
        var sdkVersion = Require(payload, "sdk_version");
        var authorized = TrustedBuildBootstrapVerifier.Verify(
            Require(payload, "build_profile_path"),
            profileDigest,
            Require(payload, "toolchain_closure_path"),
            Require(payload, "adapter_assembly_path"),
            dotnetPath,
            sdkVersion);
        // ControlledBuild code is instantiated only after the verifier above has authorized the
        // Adapter assembly and every dotnet closure byte without launching a tool.
        var loadedAdapterDigest = Sha256Digest.Compute(File.ReadAllBytes(typeof(FixedDotnetBuildToolAdapter).Assembly.Location));
        if (loadedAdapterDigest != authorized.AdapterDigest)
            throw new InvalidDataException("The loaded controlled-build Adapter differs from the independently authorized assembly bytes.");
        var store = new FileBuildContractStore(Require(payload, "build_contract_root"));
        _ = store.ReadInput(inputDigest);
        _ = store.ReadProfile(profileDigest);
        var adapter = new FixedDotnetBuildToolAdapter(dotnetPath, sdkVersion, authorized.Toolchain, authorized.AdapterDigest);
        var signers = payload.GetProperty("signers").EnumerateArray().Select(item =>
        {
            Exact(item, ["key_id", "certificate_thumbprint"]);
            return signerFactory(Require(item, "key_id"), Require(item, "certificate_thumbprint"));
        }).ToArray();
        if (signers.Length == 0) throw new InvalidDataException("Host profile must bind at least one Distribution signer.");
        return options with
        {
            ControlledBuild = new ControlledBuildHostConfiguration(store, adapter, inputDigest, profileDigest, Require(payload, "workspace_root")),
            DistributionSignatureEnvelopeProvider = new AcceptanceSignatureEnvelopeProvider(
                Require(payload, "trust_domain"), payload.GetProperty("root_generation").GetInt64(), Require(payload, "role"), signers)
        };
    }

    private static bool Verify(ECDsa key, byte[] payload, byte[] signature) { using (key) return key.VerifyData(payload, signature, HashAlgorithmName.SHA256); }
    private static bool Verify(RSA key, byte[] payload, byte[] signature) { using (key) return key.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1); }
    private static string Require(JsonElement value, string name, string? exact = null)
    {
        if (!value.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String) throw new InvalidDataException(name + " must be a string.");
        var result = property.GetString()!;
        if (exact is not null && !string.Equals(result, exact, StringComparison.Ordinal)) throw new InvalidDataException(name + " is unsupported.");
        return result;
    }
    private static void Exact(JsonElement value, string[] names)
    {
        var actual = value.EnumerateObject().Select(item => item.Name).ToArray();
        if (actual.Length != names.Length || actual.Distinct(StringComparer.Ordinal).Count() != actual.Length || actual.Any(name => !names.Contains(name, StringComparer.Ordinal)))
            throw new InvalidDataException("Host profile object has missing, duplicate or unknown fields.");
    }
}
