using System.Text;

namespace QiVision.Pep.Domain.Canonicalization;

public static class DefinitionRevision
{
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    public static Sha256Digest ComputeSourceRevision(ReadOnlySpan<byte> sourceBytes)
    {
        var bytes = sourceBytes.StartsWith(Utf8Bom) ? sourceBytes[Utf8Bom.Length..] : sourceBytes;
        var text = new UTF8Encoding(false, true).GetString(bytes);
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\r", "\n", StringComparison.Ordinal);
        return Sha256Digest.Compute(Encoding.UTF8.GetBytes(normalized));
    }
}
