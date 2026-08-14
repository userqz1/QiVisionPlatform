using System.Text.RegularExpressions;

namespace QiVision.Pep.Resolver;

internal sealed class SemanticVersion : IComparable<SemanticVersion>
{
    private static readonly Regex Pattern = new(
        "^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)(?:-([0-9A-Za-z.-]+))?(?:\\+([0-9A-Za-z.-]+))?$",
        RegexOptions.CultureInvariant);

    private SemanticVersion(string major, string minor, string patch, string? prerelease, string text)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Prerelease = prerelease;
        Text = text;
    }

    public string Major { get; }
    public string Minor { get; }
    public string Patch { get; }
    public string? Prerelease { get; }
    public string Text { get; }

    public static SemanticVersion Parse(string value)
    {
        var match = Pattern.Match(value);
        if (!match.Success ||
            !ValidIdentifiers(match.Groups[4].Value, allowLeadingZero: false) ||
            !ValidIdentifiers(match.Groups[5].Value, allowLeadingZero: true))
        {
            throw new FormatException($"Invalid semantic version '{value}'.");
        }

        return new SemanticVersion(
            match.Groups[1].Value,
            match.Groups[2].Value,
            match.Groups[3].Value,
            match.Groups[4].Success ? match.Groups[4].Value : null,
            value);
    }

    public int CompareTo(SemanticVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var result = CompareNumeric(Major, other.Major);
        if (result != 0) return result;
        result = CompareNumeric(Minor, other.Minor);
        if (result != 0) return result;
        result = CompareNumeric(Patch, other.Patch);
        if (result != 0) return result;

        if (Prerelease is null) return other.Prerelease is null ? 0 : 1;
        if (other.Prerelease is null) return -1;

        var left = Prerelease.Split('.');
        var right = other.Prerelease.Split('.');
        for (var index = 0; index < Math.Min(left.Length, right.Length); index++)
        {
            result = ComparePrereleaseIdentifier(left[index], right[index]);
            if (result != 0) return result;
        }

        return left.Length.CompareTo(right.Length);
    }

    private static int ComparePrereleaseIdentifier(string left, string right)
    {
        var leftNumeric = left.All(char.IsAsciiDigit);
        var rightNumeric = right.All(char.IsAsciiDigit);
        if (leftNumeric && rightNumeric) return CompareNumeric(left, right);
        if (leftNumeric) return -1;
        if (rightNumeric) return 1;
        return string.Compare(left, right, StringComparison.Ordinal);
    }

    private static bool ValidIdentifiers(string value, bool allowLeadingZero)
    {
        if (value.Length == 0)
        {
            return true;
        }

        var identifiers = value.Split('.');
        return identifiers.All(identifier =>
            identifier.Length > 0 &&
            identifier.All(character => char.IsAsciiLetterOrDigit(character) || character == '-') &&
            (allowLeadingZero || !identifier.All(char.IsAsciiDigit) || identifier.Length == 1 || identifier[0] != '0'));
    }

    private static int CompareNumeric(string left, string right) =>
        left.Length != right.Length
            ? left.Length.CompareTo(right.Length)
            : string.Compare(left, right, StringComparison.Ordinal);
}

internal sealed class SemanticVersionRange
{
    private readonly IReadOnlyList<Func<SemanticVersion, bool>> _comparators;

    private SemanticVersionRange(IReadOnlyList<Func<SemanticVersion, bool>> comparators) =>
        _comparators = comparators;

    public static SemanticVersionRange Parse(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var trimmed = text.Trim();
        if (trimmed.Contains("||", StringComparison.Ordinal) ||
            trimmed.Contains(',') ||
            trimmed is "*" or "x" or "X")
        {
            throw new FormatException($"Unsupported semantic version range '{text}'.");
        }

        var tokens = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            throw new FormatException($"Unsupported semantic version range '{text}'.");
        }

        return new SemanticVersionRange(tokens.Select(ParseComparator).ToArray());
    }

    public bool Contains(SemanticVersion version) =>
        _comparators.All(predicate => predicate(version));

    private static Func<SemanticVersion, bool> ParseComparator(string token)
    {
        var operation = token.StartsWith(">=", StringComparison.Ordinal) || token.StartsWith("<=", StringComparison.Ordinal)
            ? token[..2]
            : token.StartsWith('>') || token.StartsWith('<') || token.StartsWith('=')
                ? token[..1]
                : "=";
        var versionText = operation == "=" && !token.StartsWith('=') ? token : token[operation.Length..];
        var expected = SemanticVersion.Parse(versionText);
        return operation switch
        {
            ">=" => actual => actual.CompareTo(expected) >= 0,
            "<=" => actual => actual.CompareTo(expected) <= 0,
            ">" => actual => actual.CompareTo(expected) > 0,
            "<" => actual => actual.CompareTo(expected) < 0,
            "=" => actual => actual.CompareTo(expected) == 0,
            _ => throw new FormatException($"Unsupported semantic version comparator '{operation}'.")
        };
    }
}
