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
            Sha256Digest.Compute(exactProjectionBytes.Span),
            IsTrusted: false,
            IsProduction: false));
    }

    public ValueTask<bool> VerifyAsync(
        ReadOnlyMemory<byte> exactProjectionBytes,
        SignatureResult signature,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var expected = SHA256.HashData(exactProjectionBytes.Span);
        var valid = string.Equals(signature.Algorithm, Algorithm, StringComparison.Ordinal) &&
            string.Equals(signature.SignerKeyId, KeyId, StringComparison.Ordinal) &&
            !signature.IsTrusted &&
            !signature.IsProduction &&
            signature.InputDigest == Sha256Digest.Compute(exactProjectionBytes.Span) &&
            CryptographicOperations.FixedTimeEquals(expected, signature.Signature.Span);
        return ValueTask.FromResult(valid);
    }

    public ValueTask<string> DescribeIdentityAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(KeyId);
    }
}
