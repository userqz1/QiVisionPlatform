using System.Text.RegularExpressions;

namespace QiVision.ProductLifecycle;

internal static partial class FileSafety
{
    public static string NormalizeNewRoot(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (!Path.IsPathFullyQualified(value)) throw Invalid("The lifecycle root must be an absolute local path.");
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(value));
        RejectRemotePath(full);
        var root = Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full) ?? string.Empty);
        if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase)) throw Invalid("The lifecycle root cannot be a volume root.");
        if (File.Exists(full) || Directory.Exists(full)) throw Invalid("The initial lifecycle root must not already exist.");
        var parent = Directory.GetParent(full) ?? throw Invalid("The lifecycle root must have an existing parent.");
        if (!parent.Exists) throw Invalid("The lifecycle root parent does not exist.");
        RejectReparseAncestors(parent);
        return full;
    }

    public static string NormalizeExistingRoot(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (!Path.IsPathFullyQualified(value)) throw Invalid("The lifecycle root must be absolute.");
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(value));
        RejectRemotePath(full);
        var info = new DirectoryInfo(full);
        if (!info.Exists) throw NotFound("The lifecycle root does not exist.");
        RejectReparseAncestors(info);
        return full;
    }

    public static string SafeId(string value, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || !SafeIdPattern().IsMatch(value))
        {
            throw Integrity($"{name} is not a path-safe machine identity.");
        }
        return value;
    }

    public static string CanonicalRelativePath(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || Path.IsPathFullyQualified(value) || value.Contains('\\'))
        {
            throw Integrity("A payload path is not canonical.");
        }
        var parts = value.Split('/');
        if (parts.Any(part => string.IsNullOrEmpty(part) || part is "." or ".." || part.Contains(':')))
        {
            throw Integrity("A payload path escapes or ambiguously addresses the version root.");
        }
        return string.Join('/', parts);
    }

    public static string ResolveContained(string root, params string[] parts)
    {
        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var path = Path.GetFullPath(Path.Combine([fullRoot, .. parts]));
        var prefix = fullRoot + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            throw Invalid("A lifecycle path escaped its authorized root.");
        }
        return path;
    }

    public static void RejectRemotePath(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            var root = Path.GetPathRoot(path) ?? string.Empty;
            if (root.StartsWith("\\\\", StringComparison.Ordinal) ||
                (root.Length >= 2 && new DriveInfo(root).DriveType == DriveType.Network))
                throw Invalid("Lifecycle paths must be on a local file system.");
        }
    }

    public static void EnsureSafeDirectoryChain(string root, string target)
    {
        var relative = Path.GetRelativePath(root, target);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathFullyQualified(relative))
        {
            throw Invalid("A lifecycle directory escaped its root.");
        }
        var current = root;
        RejectReparse(new DirectoryInfo(current));
        if (relative == ".") return;
        foreach (var segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            if (!Directory.Exists(current)) Directory.CreateDirectory(current);
            RejectReparse(new DirectoryInfo(current));
        }
    }

    public static void RejectReparseTree(string root)
    {
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(root));
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            RejectReparse(directory);
            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                RejectReparse(entry);
                if (entry is DirectoryInfo child) pending.Push(child);
            }
        }
    }

    public static void RejectReparse(FileSystemInfo info)
    {
        info.Refresh();
        if (!info.Exists) throw NotFound("Required lifecycle path is missing: " + info.FullName);
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0) throw Invalid("Reparse points are forbidden in lifecycle paths: " + info.FullName);
    }

    private static void RejectReparseAncestors(DirectoryInfo directory)
    {
        for (DirectoryInfo? current = directory; current is not null; current = current.Parent) RejectReparse(current);
    }

    public static LifecycleException Invalid(string message) => new(LifecycleErrorCodes.InvalidRequest, message);
    public static LifecycleException Integrity(string message) => new(LifecycleErrorCodes.IntegrityFailure, message);
    public static LifecycleException NotFound(string message) => new(LifecycleErrorCodes.NotFound, message);
    public static LifecycleException Conflict(string message) => new(LifecycleErrorCodes.VersionConflict, message);

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeIdPattern();
}
