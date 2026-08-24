using System.Security.Cryptography;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Package;

public sealed class MockSha256Signer : ISigner
{
    public const string Algorithm = "mock-sha256/v1";
    public const string KeyId = "mock.pep3";

    public ValueTask<SignatureResult> SignAsync(
        ReadOnlyMemory<byte> exactProjectionBytes,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var signature = SHA256.HashData(exactProjectionBytes.Span);
        return ValueTask.FromResult(new SignatureResult(
            Algorithm,
            KeyId,
            signature,
            Sha256Digest.Compute(exactProjectionBytes.Span)));
    }

    public static bool VerifySignature(
        ReadOnlyMemory<byte> exactProjectionBytes,
        SignatureResult signature)
    {
        var expected = SHA256.HashData(exactProjectionBytes.Span);
        return string.Equals(signature.Algorithm, Algorithm, StringComparison.Ordinal) &&
            string.Equals(signature.SignerKeyId, KeyId, StringComparison.Ordinal) &&
            signature.InputDigest == Sha256Digest.Compute(exactProjectionBytes.Span) &&
            CryptographicOperations.FixedTimeEquals(expected, signature.Signature.Span);
    }

    public ValueTask<string> DescribeIdentityAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(KeyId);
    }
}
