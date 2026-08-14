using System.Text;
using System.Text.RegularExpressions;

namespace QiVision.Pep.Catalog;

internal static partial class CatalogPathGuard
{
    public static string InitializeRoot(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
        Directory.CreateDirectory(root);
        RejectReparsePoint(root);
        return root;
    }

    public static string Resolve(string root, params string[] components)
    {
        var candidate = components.Aggregate(root, Path.Combine);
        candidate = Path.GetFullPath(candidate);
        var prefix = root + Path.DirectorySeparatorChar;
        if (!candidate.StartsWith(prefix, PathComparison) && !string.Equals(candidate, root, PathComparison))
        {
            throw new CatalogException(CatalogErrorCodes.InvalidPath, "Catalog path escaped its configured root.");
        }

        RejectExistingReparsePoints(root, candidate);
        return candidate;
    }

    public static void ValidateProductId(string value) =>
        Validate(value, ProductIdPattern(), "product ID");

    public static void ValidateVersion(string value) =>
        Validate(value, VersionPattern(), "version");

    public static void ValidateAssetKind(string value) =>
        Validate(value, AssetKindPattern(), "asset kind");

    public static void ValidateAssetId(string value) =>
        Validate(value, AssetIdPattern(), "asset ID");

    public static void RejectReparsePoint(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
        {
            throw new CatalogException(CatalogErrorCodes.InvalidPath, $"Catalog paths must not traverse a reparse point: {path}");
        }
    }

    private static void Validate(string value, Regex pattern, string description)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            value.Length > 200 ||
            !value.IsNormalized(NormalizationForm.FormC) ||
            !pattern.IsMatch(value) ||
            value is "." or ".." ||
            value.EndsWith('.') ||
            value.EndsWith(' '))
        {
            throw new CatalogException(CatalogErrorCodes.InvalidPath, $"Invalid {description}: {value}");
        }
    }

    private static void RejectExistingReparsePoints(string root, string candidate)
    {
        RejectReparsePoint(root);
        var relative = Path.GetRelativePath(root, candidate);
        if (relative == ".")
        {
            return;
        }

        var current = root;
        foreach (var component in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, component);
            if (Directory.Exists(current) || File.Exists(current))
            {
                RejectReparsePoint(current);
            }
            else
            {
                break;
            }
        }
    }

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    [GeneratedRegex("^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex ProductIdPattern();

    [GeneratedRegex("^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z.-]+)?(?:\\+[0-9A-Za-z.-]+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    [GeneratedRegex("^[a-z][a-z0-9-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex AssetKindPattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._+-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex AssetIdPattern();

}
