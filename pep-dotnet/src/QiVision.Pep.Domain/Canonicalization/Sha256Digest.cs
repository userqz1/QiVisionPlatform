using System.Security.Cryptography;
using System.Text;

namespace QiVision.Pep.Domain.Canonicalization;

public readonly record struct Sha256Digest
{
    private const int HexLength = 64;

    public Sha256Digest(string hex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hex);
        var normalized = hex.StartsWith("sha256:", StringComparison.Ordinal)
            ? hex["sha256:".Length..]
            : hex;

        if (normalized.Length != HexLength || normalized.Any(character => !Uri.IsHexDigit(character)))
        {
            throw new ArgumentException("SHA-256 digest must contain exactly 64 hexadecimal characters.", nameof(hex));
        }

        Hex = normalized.ToLowerInvariant();
    }

    public string Hex { get; }

    public string Tagged => $"sha256:{Hex}";

    public static Sha256Digest Compute(ReadOnlySpan<byte> bytes) =>
        new(Convert.ToHexStringLower(SHA256.HashData(bytes)));

    public static Sha256Digest ComputeUtf8(string value) =>
        Compute(Encoding.UTF8.GetBytes(value));

    public override string ToString() => Tagged;
}
