using System.Text.Json;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.ControlledBuild;

public sealed class FileBuildContractStore
{
    private readonly string _root;

    public FileBuildContractStore(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        _root = Path.GetFullPath(rootPath);
        Directory.CreateDirectory(_root);
        RejectReparse(_root);
    }

    public async ValueTask<StoredBuildInput> CaptureInputAsync(
        string sourceId,
        string sourceRevision,
        string sourceRoot,
        IReadOnlyDictionary<string, string> expectedFiles,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRevision);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRoot);
        ArgumentNullException.ThrowIfNull(expectedFiles);
        var fullSource = Path.GetFullPath(sourceRoot);
        if (!Directory.Exists(fullSource)) throw new DirectoryNotFoundException(fullSource);
        RejectReparse(fullSource);

        var observed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(fullSource, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            RejectPathChain(fullSource, file);
            var relative = Path.GetRelativePath(fullSource, file).Replace('\\', '/');
            _ = new CanonicalRelativePath(relative);
            if (!observed.TryAdd(relative, file))
            {
                throw new ControlledBuildException(ControlledBuildErrorCodes.IntegrityFailure, "Build input paths collide on the Windows target.");
            }
        }
        var expected = expectedFiles.Keys.Order(StringComparer.Ordinal).ToArray();
        var actual = observed.Keys.Order(StringComparer.Ordinal).ToArray();
        if (!expected.SequenceEqual(actual, StringComparer.Ordinal))
        {
            throw new ControlledBuildException(ControlledBuildErrorCodes.IntegrityFailure, "Build input contains missing or undeclared files.");
        }

        var files = new List<(BuildInputFile Entry, byte[] Bytes)>();
        foreach (var path in expected)
        {
            var bytes = await File.ReadAllBytesAsync(observed[path], cancellationToken).ConfigureAwait(false);
            files.Add((new BuildInputFile(new CanonicalRelativePath(path), Sha256Digest.Compute(bytes), bytes.LongLength, expectedFiles[path]), bytes));
        }
        var canonical = CanonicalJson.Serialize(new
        {
            schema = "qivision.build-input/v1",
            source_id = sourceId,
            source_revision = sourceRevision,
            files = files.Select(file => new
            {
                path = file.Entry.Path.Value,
                digest = file.Entry.Digest.Tagged,
                size_bytes = file.Entry.SizeBytes,
                media_type = file.Entry.MediaType
            }).ToArray()
        });
        var parsed = BuildContractParser.ParseInput(canonical);
        var destination = InputDirectory(parsed.Digest);
        await using var writeLock = await AcquireLockAsync("input-" + parsed.Digest.Hex, cancellationToken).ConfigureAwait(false);
        if (Directory.Exists(destination)) return ReadInput(parsed.Digest);

        var pending = destination + ".pending-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(Path.Combine(pending, "blobs"));
        try
        {
            await WriteDurableAsync(Path.Combine(pending, "manifest.json"), canonical, cancellationToken).ConfigureAwait(false);
            foreach (var file in files)
            {
                await WriteDurableAsync(Path.Combine(pending, "blobs", file.Entry.Digest.Hex + ".bin"), file.Bytes, cancellationToken).ConfigureAwait(false);
            }
            Directory.Move(pending, destination);
        }
        finally
        {
            if (Directory.Exists(pending)) Directory.Delete(pending, true);
        }
        return ReadInput(parsed.Digest);
    }

    public async ValueTask<StoredBuildProfile> PutProfileAsync(
        ReadOnlyMemory<byte> canonicalProfile,
        CancellationToken cancellationToken = default)
    {
        var parsed = BuildContractParser.ParseProfile(canonicalProfile);
        var path = ProfilePath(parsed.Digest);
        await using var writeLock = await AcquireLockAsync("profile-" + parsed.Digest.Hex, cancellationToken).ConfigureAwait(false);
        if (File.Exists(path)) return ReadProfile(parsed.Digest);
        await WriteDurableAsync(path, parsed.CanonicalDocument, cancellationToken).ConfigureAwait(false);
        return ReadProfile(parsed.Digest);
    }

    public StoredBuildInput ReadInput(Sha256Digest digest)
    {
        var directory = InputDirectory(digest);
        var manifestPath = Path.Combine(directory, "manifest.json");
        if (!File.Exists(manifestPath)) throw Missing("Build Input", digest);
        RejectPathChain(_root, manifestPath);
        var manifest = File.ReadAllBytes(manifestPath);
        var parsed = BuildContractParser.ParseInput(manifest);
        if (parsed.Digest != digest) throw Integrity("Build Input manifest identity does not match its storage key.");
        foreach (var file in parsed.Files)
        {
            var blobPath = Path.Combine(directory, "blobs", file.Digest.Hex + ".bin");
            if (!File.Exists(blobPath)) throw Integrity("Build Input blob is missing.");
            RejectPathChain(_root, blobPath);
            var bytes = File.ReadAllBytes(blobPath);
            if (bytes.LongLength != file.SizeBytes || Sha256Digest.Compute(bytes) != file.Digest) throw Integrity("Build Input blob failed digest or size verification.");
        }
        return parsed;
    }

    public StoredBuildProfile ReadProfile(Sha256Digest digest)
    {
        var path = ProfilePath(digest);
        if (!File.Exists(path)) throw Missing("Build Profile", digest);
        RejectPathChain(_root, path);
        var parsed = BuildContractParser.ParseProfile(File.ReadAllBytes(path));
        if (parsed.Digest != digest) throw Integrity("Build Profile identity does not match its storage key.");
        return parsed;
    }

    public byte[] ReadInputFile(StoredBuildInput input, BuildInputFile file)
    {
        var path = Path.Combine(InputDirectory(input.Digest), "blobs", file.Digest.Hex + ".bin");
        RejectPathChain(_root, path);
        var bytes = File.ReadAllBytes(path);
        if (bytes.LongLength != file.SizeBytes || Sha256Digest.Compute(bytes) != file.Digest) throw Integrity("Build Input blob changed after verification.");
        return bytes;
    }

    private string InputDirectory(Sha256Digest digest) => Resolve("inputs", digest.Hex);
    private string ProfilePath(Sha256Digest digest) => Resolve("profiles", digest.Hex + ".json");
    private string Resolve(params string[] parts)
    {
        var path = parts.Aggregate(_root, Path.Combine);
        var full = Path.GetFullPath(path);
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw Integrity("Build contract storage path escaped its root.");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        return full;
    }

    private async ValueTask<FileStream> AcquireLockAsync(string key, CancellationToken cancellationToken)
    {
        var path = Resolve("locks", key + ".lock");
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.Asynchronous | FileOptions.WriteThrough); }
            catch (IOException) { await Task.Delay(10, cancellationToken).ConfigureAwait(false); }
        }
    }

    private static async ValueTask WriteDurableAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough);
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Flush(flushToDisk: true);
    }

    private static void RejectPathChain(string root, string path)
    {
        var fullRoot = Path.GetFullPath(root);
        var current = Path.GetFullPath(path);
        if (!current.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && !string.Equals(current, fullRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw Integrity("Path escaped the approved root.");
        }
        while (true)
        {
            if (File.Exists(current) || Directory.Exists(current)) RejectReparse(current);
            if (string.Equals(current, fullRoot, StringComparison.OrdinalIgnoreCase)) break;
            current = Path.GetDirectoryName(current) ?? throw Integrity("Path ancestry is incomplete.");
        }
    }

    private static void RejectReparse(string path)
    {
        ControlledBuildPathSafety.RejectAttributes(File.GetAttributes(path));
    }

    private static ControlledBuildException Missing(string kind, Sha256Digest digest) =>
        new(ControlledBuildErrorCodes.MissingContract, $"{kind} {digest.Tagged} was not found.");
    private static ControlledBuildException Integrity(string message) =>
        new(ControlledBuildErrorCodes.IntegrityFailure, message);
}

public static class ControlledBuildPathSafety
{
    public static void RejectAttributes(FileAttributes attributes)
    {
        if ((attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new ControlledBuildException(ControlledBuildErrorCodes.IntegrityFailure, "Reparse points are forbidden in controlled build storage or input.");
        }
    }
}
