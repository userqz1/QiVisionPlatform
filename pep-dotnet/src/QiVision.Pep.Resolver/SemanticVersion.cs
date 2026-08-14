using System.Globalization;
using System.Text.RegularExpressions;

namespace QiVision.Pep.Resolver;

internal sealed class SemanticVersion : IComparable<SemanticVersion>
{
    private static readonly Regex Pattern = new(
        "^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)(?:-([0-9A-Za-z.-]+))?(?:\\+([0-9A-Za-z.-]+))?$",
        RegexOptions.CultureInvariant);

    private SemanticVersion(long major, long minor, long patch, string? prerelease, string text)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Prerelease = prerelease;
        Text = text;
    }

    public long Major { get; }
    public long Minor { get; }
    public long Patch { get; }
    public string? Prerelease { get; }
    public string Text { get; }

    public static SemanticVersion Parse(string value)
    {
        var match = Pattern.Match(value);
        if (!match.Success ||
            !long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var major) ||
            !long.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minor) ||
            !long.TryParse(match.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var patch))
        {
            throw new FormatException($"Invalid semantic version '{value}'.");
        }

        return new SemanticVersion(major, minor, patch, match.Groups[4].Success ? match.Groups[4].Value : null, value);
    }

    public int CompareTo(SemanticVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var result = Major.CompareTo(other.Major);
        if (result != 0) return result;
        result = Minor.CompareTo(other.Minor);
        if (result != 0) return result;
        result = Patch.CompareTo(other.Patch);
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
        var leftNumeric = long.TryParse(left, NumberStyles.None, CultureInfo.InvariantCulture, out var leftNumber);
        var rightNumeric = long.TryParse(right, NumberStyles.None, CultureInfo.InvariantCulture, out var rightNumber);
        if (leftNumeric && rightNumeric) return leftNumber.CompareTo(rightNumber);
        if (leftNumeric) return -1;
        if (rightNumeric) return 1;
        return string.Compare(left, right, StringComparison.Ordinal);
    }
}

internal sealed class SemanticVersionRange
{
    private readonly IReadOnlyList<IReadOnlyList<Func<SemanticVersion, bool>>> _alternatives;

    private SemanticVersionRange(IReadOnlyList<IReadOnlyList<Func<SemanticVersion, bool>>> alternatives) =>
        _alternatives = alternatives;

    public static SemanticVersionRange Parse(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var alternatives = text.Split("||", StringSplitOptions.TrimEntries)
            .Select(ParseConjunction)
            .ToArray();
        return new SemanticVersionRange(alternatives);
    }

    public bool Contains(SemanticVersion version) =>
        _alternatives.Any(alternative => alternative.All(predicate => predicate(version)));

    private static IReadOnlyList<Func<SemanticVersion, bool>> ParseConjunction(string text)
    {
        var tokens = text.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0 || (tokens.Length == 1 && tokens[0] is "*" or "x" or "X"))
        {
            return [static _ => true];
        }

        return tokens.Select(ParseComparator).ToArray();
    }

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
