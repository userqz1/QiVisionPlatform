using System.Text;

namespace QiVision.Pep.Domain.Canonicalization;

public readonly record struct CanonicalRelativePath
{
    public CanonicalRelativePath(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (!value.IsNormalized(NormalizationForm.FormC) ||
            value.StartsWith("/", StringComparison.Ordinal) ||
            value.Contains('\\') ||
            (value.Length >= 2 && char.IsAsciiLetter(value[0]) && value[1] == ':'))
        {
            throw new ArgumentException("Path must be NFC, relative, slash-separated and must not contain a drive prefix.", nameof(value));
        }

        var segments = value.Split('/');
        if (segments.Any(segment => segment.Length == 0 || segment is "." or ".."))
        {
            throw new ArgumentException("Path must not contain empty, '.' or '..' segments.", nameof(value));
        }

        Value = value;
    }

    public string Value { get; }

    public override string ToString() => Value;
}
