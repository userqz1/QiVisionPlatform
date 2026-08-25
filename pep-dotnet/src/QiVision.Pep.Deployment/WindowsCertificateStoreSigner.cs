using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Deployment;

/// <summary>Acceptance/enterprise boundary that keeps the private key in the Windows certificate store.</summary>
public sealed class WindowsCertificateStoreSigner : ISigner
{
    private readonly string _keyId;
    private readonly string _thumbprint;

    public WindowsCertificateStoreSigner(string keyId, string certificateThumbprint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);
        ArgumentException.ThrowIfNullOrWhiteSpace(certificateThumbprint);
        _keyId = keyId;
        _thumbprint = NormalizeThumbprint(certificateThumbprint);
    }

    public ValueTask<string> DescribeIdentityAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(_keyId);
    }

    public ValueTask<SignatureResult> SignAsync(ReadOnlyMemory<byte> exactProjectionBytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var certificate = FindCertificate(_thumbprint, requirePrivateKey: true);
        byte[] signature;
        string algorithm;
        if (certificate.GetECDsaPrivateKey() is { } ecdsa)
        {
            using (ecdsa) signature = ecdsa.SignData(exactProjectionBytes.Span, HashAlgorithmName.SHA256);
            algorithm = "ecdsa-p256-sha256";
        }
        else if (certificate.GetRSAPrivateKey() is { } rsa)
        {
            using (rsa) signature = rsa.SignData(exactProjectionBytes.Span, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            algorithm = "rsa-pkcs1-sha256";
        }
        else throw new CryptographicException("The configured certificate has no supported private signing key.");
        return ValueTask.FromResult(new SignatureResult(
            algorithm, _keyId, signature, Sha256Digest.Compute(exactProjectionBytes.Span)));
    }

    public static X509Certificate2 FindCertificate(string thumbprint, bool requirePrivateKey)
    {
        var normalized = NormalizeThumbprint(thumbprint);
        foreach (var location in new[] { StoreName.My, StoreName.TrustedPeople })
        {
            using var store = new X509Store(location, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly);
            var found = store.Certificates.Find(X509FindType.FindByThumbprint, normalized, validOnly: false)
                .OfType<X509Certificate2>().FirstOrDefault(certificate => !requirePrivateKey || certificate.HasPrivateKey);
            if (found is not null) return new X509Certificate2(found);
        }
        throw new CryptographicException("The configured certificate thumbprint was not found in the CurrentUser certificate stores.");
    }

    public static string NormalizeThumbprint(string value) =>
        new(value.Where(Uri.IsHexDigit).Select(char.ToUpperInvariant).ToArray());
}
