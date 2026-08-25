using System.Text.Json;
using QiVision.Pep.ControlledBuild;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Application;

/// <summary>
/// Minimal verifier that runs outside the controlled-build Adapter.  It validates every signed
/// Adapter/toolchain byte without launching dotnet and only then constructs Adapter-owned models.
/// </summary>
internal static class TrustedBuildBootstrapVerifier
{
    public static (ToolchainClosure Toolchain, Sha256Digest AdapterDigest) Verify(
        string buildProfilePath,
        Sha256Digest expectedProfileDigest,
        string toolchainClosurePath,
        string adapterAssemblyPath,
        string dotnetPath,
        string sdkVersion)
    {
        var profileBytes = ReadCanonical(buildProfilePath, "Build Profile");
        if (Sha256Digest.Compute(profileBytes) != expectedProfileDigest)
            throw new InvalidDataException("Signed Build Profile path does not match its digest.");
        using var profileDocument = JsonDocument.Parse(profileBytes);
        var adapter = profileDocument.RootElement.GetProperty("adapter");
        var toolchain = profileDocument.RootElement.GetProperty("toolchain");
        var expectedAdapter = new Sha256Digest(adapter.GetProperty("assembly_digest").GetString()!);
        var expectedClosure = new Sha256Digest(toolchain.GetProperty("closure_digest").GetString()!);
        var expectedExecutable = new Sha256Digest(toolchain.GetProperty("executable_digest").GetString()!);
        if (!string.Equals(toolchain.GetProperty("version").GetString(), sdkVersion, StringComparison.Ordinal))
            throw new InvalidDataException("Signed SDK version differs from the Build Profile.");

        var adapterBytes = File.ReadAllBytes(Path.GetFullPath(adapterAssemblyPath));
        var adapterDigest = Sha256Digest.Compute(adapterBytes);
        if (adapterDigest != expectedAdapter)
            throw new InvalidDataException("Adapter assembly failed pre-load authorization.");

        var closureBytes = ReadCanonical(toolchainClosurePath, "Toolchain closure");
        if (Sha256Digest.Compute(closureBytes) != expectedClosure)
            throw new InvalidDataException("Toolchain closure document does not match the Build Profile.");
        using var closureDocument = JsonDocument.Parse(closureBytes);
        var root = closureDocument.RootElement;
        Exact(root, ["schema", "version", "executable_path", "files"]);
        if (root.GetProperty("schema").GetString() != "qivision.dotnet-toolchain-closure/v1" ||
            root.GetProperty("version").GetString() != sdkVersion)
            throw new InvalidDataException("Toolchain closure version is not authorized by the signed Host Profile.");

        var dotnet = Path.GetFullPath(dotnetPath);
        var dotnetRoot = Path.GetDirectoryName(dotnet)!;
        var requiredRoots = new[]
        {
            Path.Combine(dotnetRoot, "sdk", sdkVersion),
            Path.Combine(dotnetRoot, "host", "fxr"),
            Path.Combine(dotnetRoot, "shared", "Microsoft.NETCore.App"),
            Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Ref"),
            Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Host.win-x64")
        };
        foreach (var required in requiredRoots)
            if (!Directory.Exists(required)) throw new InvalidDataException("A signed toolchain root is missing: " + required);

        var declared = new Dictionary<string, ToolchainClosureFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in root.GetProperty("files").EnumerateArray())
        {
            Exact(item, ["path", "digest", "size_bytes"]);
            var relative = new CanonicalRelativePath(item.GetProperty("path").GetString()!);
            var digest = new Sha256Digest(item.GetProperty("digest").GetString()!);
            var size = item.GetProperty("size_bytes").GetInt64();
            if (size < 0 || !declared.TryAdd(relative.Value, new ToolchainClosureFile(relative, digest, size)))
                throw new InvalidDataException("Toolchain closure contains an invalid or duplicate file.");
        }

        var actualPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { dotnet };
        foreach (var required in requiredRoots)
        {
            RejectReparse(required);
            foreach (var file in Directory.EnumerateFiles(required, "*", SearchOption.AllDirectories))
            {
                RejectReparse(file);
                actualPaths.Add(Path.GetFullPath(file));
            }
        }
        var actualRelative = actualPaths.Select(path => Path.GetRelativePath(dotnetRoot, path).Replace('\\', '/'))
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (!actualRelative.SequenceEqual(declared.Keys.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Observed toolchain file set differs from the signed closure.");

        foreach (var path in actualPaths)
        {
            var relative = Path.GetRelativePath(dotnetRoot, path).Replace('\\', '/');
            var expected = declared[relative];
            var bytes = File.ReadAllBytes(path);
            if (bytes.LongLength != expected.SizeBytes || Sha256Digest.Compute(bytes) != expected.Digest)
                throw new InvalidDataException("Toolchain file failed pre-execution authorization: " + relative);
        }
        var executableRelative = Path.GetRelativePath(dotnetRoot, dotnet).Replace('\\', '/');
        if (!string.Equals(root.GetProperty("executable_path").GetString(), executableRelative, StringComparison.OrdinalIgnoreCase) ||
            declared[executableRelative].Digest != expectedExecutable)
            throw new InvalidDataException("dotnet executable identity differs from the signed closure.");

        var files = declared.Values.OrderBy(file => file.Path.Value, StringComparer.Ordinal).ToArray();
        return (new ToolchainClosure(expectedClosure, closureBytes, sdkVersion, expectedExecutable, files), adapterDigest);
    }

    private static byte[] ReadCanonical(string path, string name)
    {
        var bytes = File.ReadAllBytes(Path.GetFullPath(path));
        try
        {
            var canonical = CanonicalJson.Canonicalize(bytes);
            if (!canonical.AsSpan().SequenceEqual(bytes)) throw new InvalidDataException(name + " must be canonical JCS bytes.");
            return bytes;
        }
        catch (Exception exception) when (exception is JsonException or PepCanonicalizationException)
        {
            throw new InvalidDataException(name + " is not valid canonical JSON.", exception);
        }
    }

    private static void RejectReparse(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Toolchain authorization rejects reparse points: " + path);
    }

    private static void Exact(JsonElement value, string[] expected)
    {
        var actual = value.EnumerateObject().Select(property => property.Name).ToArray();
        if (value.ValueKind != JsonValueKind.Object || actual.Length != expected.Length ||
            actual.Distinct(StringComparer.Ordinal).Count() != actual.Length ||
            actual.Any(name => !expected.Contains(name, StringComparer.Ordinal)))
            throw new InvalidDataException("Authorized toolchain object has missing, duplicate or unknown fields.");
    }
}
