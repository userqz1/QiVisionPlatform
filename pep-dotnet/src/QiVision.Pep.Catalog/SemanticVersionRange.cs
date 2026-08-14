namespace QiVision.Pep.Catalog;

internal sealed class SemanticVersionRange
{
    private readonly SemanticVersion? _exact;
    private readonly IReadOnlyList<(string Operator, SemanticVersion Version)> _comparators;

    private SemanticVersionRange(SemanticVersion? exact, IReadOnlyList<(string Operator, SemanticVersion Version)> comparators)
    {
        _exact = exact;
        _comparators = comparators;
    }

    public static SemanticVersionRange Parse(string? range)
    {
        if (string.IsNullOrWhiteSpace(range))
        {
            return new SemanticVersionRange(null, []);
        }

        var trimmed = range.Trim();
        if (!trimmed.Contains(' ') && trimmed[0] is not '<' and not '>' and not '=')
        {
            return new SemanticVersionRange(SemanticVersion.Parse(trimmed), []);
        }

        var comparators = new List<(string Operator, SemanticVersion Version)>();
        foreach (var token in trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var operatorLength = token.StartsWith(">=", StringComparison.Ordinal) ||
                token.StartsWith("<=", StringComparison.Ordinal)
                ? 2
                : token.StartsWith('>') || token.StartsWith('<') || token.StartsWith('=')
                    ? 1
                    : 0;
            if (operatorLength == 0 || token.Length == operatorLength)
            {
                throw InvalidRange(range);
            }

            comparators.Add((token[..operatorLength], SemanticVersion.Parse(token[operatorLength..])));
        }

        if (comparators.Count == 0)
        {
            throw InvalidRange(range);
        }

        return new SemanticVersionRange(null, comparators);
    }

    public bool Includes(string versionText)
    {
        if (_exact is not null)
        {
            return ParseStoredVersion(versionText).CompareTo(_exact) == 0;
        }

        if (_comparators.Count == 0)
        {
            return true;
        }

        var version = ParseStoredVersion(versionText);

        return _comparators.All(comparator => comparator.Operator switch
        {
            ">" => version.CompareTo(comparator.Version) > 0,
            ">=" => version.CompareTo(comparator.Version) >= 0,
            "<" => version.CompareTo(comparator.Version) < 0,
            "<=" => version.CompareTo(comparator.Version) <= 0,
            "=" => version.CompareTo(comparator.Version) == 0,
            _ => false
        });
    }

    private static CatalogException InvalidRange(string? range) =>
        new(CatalogErrorCodes.InvalidVersionRange, $"Unsupported semantic version range: {range}");

    private static SemanticVersion ParseStoredVersion(string versionText)
    {
        try
        {
            return SemanticVersion.Parse(versionText);
        }
        catch (CatalogException exception)
        {
            throw new CatalogException(
                CatalogErrorCodes.StorageCorrupt,
                $"Stored asset version is not semantic versioning: {versionText}",
                exception);
        }
    }

    private sealed record SemanticVersion(string Major, string Minor, string Patch, IReadOnlyList<string> Prerelease) : IComparable<SemanticVersion>
    {
        public static SemanticVersion Parse(string text)
        {
            var versionAndBuild = text.Split('+', 2);
            if (versionAndBuild.Length == 2 && !ValidIdentifiers(versionAndBuild[1], allowLeadingZero: true))
            {
                throw InvalidRange(text);
            }

            var withoutBuild = versionAndBuild[0];
            var releaseAndPrerelease = withoutBuild.Split('-', 2);
            var release = releaseAndPrerelease[0].Split('.');
            if (release.Length != 3 ||
                !ValidNumeric(release[0]) ||
                !ValidNumeric(release[1]) ||
                !ValidNumeric(release[2]))
            {
                throw InvalidRange(text);
            }

            var prerelease = releaseAndPrerelease.Length == 1
                ? []
                : releaseAndPrerelease[1].Split('.');
            if (releaseAndPrerelease.Length == 2 && !ValidIdentifiers(releaseAndPrerelease[1], allowLeadingZero: false))
            {
                throw InvalidRange(text);
            }

            return new SemanticVersion(release[0], release[1], release[2], prerelease);
        }

        public int CompareTo(SemanticVersion? other)
        {
            if (other is null)
            {
                return 1;
            }

            var release = CompareNumeric(Major, other.Major);
            if (release == 0)
            {
                release = CompareNumeric(Minor, other.Minor);
            }

            if (release == 0)
            {
                release = CompareNumeric(Patch, other.Patch);
            }

            if (release != 0)
            {
                return release;
            }

            if (Prerelease.Count == 0 || other.Prerelease.Count == 0)
            {
                return Prerelease.Count == other.Prerelease.Count ? 0 : Prerelease.Count == 0 ? 1 : -1;
            }

            for (var index = 0; index < Math.Min(Prerelease.Count, other.Prerelease.Count); index++)
            {
                var left = Prerelease[index];
                var right = other.Prerelease[index];
                var leftNumeric = left.All(char.IsAsciiDigit);
                var rightNumeric = right.All(char.IsAsciiDigit);
                var comparison = leftNumeric && rightNumeric
                    ? CompareNumeric(left, right)
                    : leftNumeric
                        ? -1
                        : rightNumeric
                            ? 1
                            : StringComparer.Ordinal.Compare(left, right);
                if (comparison != 0)
                {
                    return comparison;
                }
            }

            return Prerelease.Count.CompareTo(other.Prerelease.Count);
        }

        private static bool ValidNumeric(string value) =>
            value.Length > 0 &&
            value.All(char.IsAsciiDigit) &&
            (value.Length == 1 || value[0] != '0');

        private static bool ValidIdentifiers(string value, bool allowLeadingZero)
        {
            var identifiers = value.Split('.');
            return identifiers.All(identifier =>
                identifier.Length > 0 &&
                identifier.All(character => char.IsAsciiLetterOrDigit(character) || character == '-') &&
                (allowLeadingZero || !identifier.All(char.IsAsciiDigit) || identifier.Length == 1 || identifier[0] != '0'));
        }

        private static int CompareNumeric(string left, string right) =>
            left.Length != right.Length
                ? left.Length.CompareTo(right.Length)
                : StringComparer.Ordinal.Compare(left, right);
    }
}
