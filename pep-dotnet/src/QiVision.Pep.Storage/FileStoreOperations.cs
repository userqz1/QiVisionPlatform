using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Storage;

internal static class FileStoreOperations
{
    private const int ReplaceRetryLimit = 100;
    private static readonly TimeSpan ReplaceRetryDelay = TimeSpan.FromMilliseconds(10);

    internal static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    public static string InitializeRoot(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        var root = Path.GetFullPath(rootPath);
        Directory.CreateDirectory(root);
        RejectReparsePoint(root);
        return root;
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = false
        };
        options.Converters.Add(new StoredSha256DigestJsonConverter());
        return options;
    }

    private sealed class StoredSha256DigestJsonConverter : JsonConverter<Sha256Digest>
    {
        public override Sha256Digest Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                return ParseTagged(reader.GetString());
            }
            if (reader.TokenType != JsonTokenType.StartObject)
            {
                throw new JsonException("Stored SHA-256 digest must be a tagged string or the legacy object shape.");
            }

            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (!root.TryGetProperty("hex", out var hexElement) || hexElement.ValueKind != JsonValueKind.String)
            {
                throw new JsonException("Legacy stored SHA-256 digest is missing its hex value.");
            }

            Sha256Digest digest;
            try
            {
                digest = new Sha256Digest(hexElement.GetString()!);
            }
            catch (ArgumentException exception)
            {
                throw new JsonException("Legacy stored SHA-256 digest is invalid.", exception);
            }
            if (root.TryGetProperty("tagged", out var taggedElement) &&
                (taggedElement.ValueKind != JsonValueKind.String ||
                 !string.Equals(taggedElement.GetString(), digest.Tagged, StringComparison.Ordinal)))
            {
                throw new JsonException("Legacy stored SHA-256 digest fields disagree.");
            }
            return digest;
        }

        public override void Write(Utf8JsonWriter writer, Sha256Digest value, JsonSerializerOptions options)
        {
            if (string.IsNullOrWhiteSpace(value.Hex))
            {
                throw new JsonException("A default SHA-256 digest cannot be persisted.");
            }
            writer.WriteStringValue(value.Tagged);
        }

        private static Sha256Digest ParseTagged(string? value)
        {
            if (value is null || !value.StartsWith("sha256:", StringComparison.Ordinal))
            {
                throw new JsonException("Stored SHA-256 digest is not tagged.");
            }
            try
            {
                return new Sha256Digest(value["sha256:".Length..]);
            }
            catch (ArgumentException exception)
            {
                throw new JsonException("Stored SHA-256 digest is invalid.", exception);
            }
        }
    }

    public static string Key(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static string Resolve(string root, params string[] segments)
    {
        var path = Path.GetFullPath(Path.Combine([root, .. segments]));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, comparison))
        {
            throw new InvalidDataException("Storage path escaped its configured root.");
        }
        return path;
    }

    public static async ValueTask<FileStream> AcquireLockAsync(string lockPath, CancellationToken cancellationToken)
        => await AcquireLockAsync(lockPath, cancellationToken, OpenLock).ConfigureAwait(false);

    internal static async ValueTask<FileStream> AcquireLockAsync(
        string lockPath,
        CancellationToken cancellationToken,
        Func<string, FileStream> openLock)
    {
        ArgumentNullException.ThrowIfNull(openLock);
        Directory.CreateDirectory(Path.GetDirectoryName(lockPath)!);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (File.Exists(lockPath))
                {
                    RejectReparsePoint(lockPath);
                }
                return openLock(lockPath);
            }
            catch (IOException exception) when (IsTransientSharingFailure(exception))
            {
                await Task.Delay(10, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static FileStream OpenLock(string lockPath) =>
        new(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.Asynchronous);

    public static async ValueTask WriteNewAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await WriteTemporaryAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: false);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public static async ValueTask ReplaceAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await WriteTemporaryAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
            await ReplaceWithTransientSharingRetryAsync(temporary, path, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static async ValueTask ReplaceWithTransientSharingRetryAsync(
        string temporary,
        string destination,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                File.Move(temporary, destination, overwrite: true);
                return;
            }
            catch (IOException exception) when (attempt < ReplaceRetryLimit && IsTransientSharingFailure(exception))
            {
                await Task.Delay(ReplaceRetryDelay, cancellationToken).ConfigureAwait(false);
            }
            catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows() && attempt < ReplaceRetryLimit)
            {
                // MoveFileEx reports a short-lived destination sharing conflict
                // as ERROR_ACCESS_DENIED on some Windows file-system stacks.
                await Task.Delay(ReplaceRetryDelay, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    internal static bool IsTransientSharingFailure(IOException exception)
    {
        var nativeCode = exception.HResult & 0xFFFF;
        return nativeCode is 11 or 13 or 32 or 33;
    }

    private static async ValueTask WriteTemporaryAsync(
        string path,
        ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.WriteThrough);

        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Flush(flushToDisk: true);
    }

    public static byte[] Serialize<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions);

    public static T Read<T>(string path)
    {
        RejectReparsePoint(path);
        try
        {
            return JsonSerializer.Deserialize<T>(ReadSnapshotBytes(path), JsonOptions)
                ?? throw new InvalidDataException($"Storage document is empty: {path}");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Storage document is invalid: {path}", exception);
        }
    }

    public static byte[] ReadBytes(string path)
    {
        RejectReparsePoint(path);
        return ReadSnapshotBytes(path);
    }

    private static byte[] ReadSnapshotBytes(string path)
    {
        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    public static void RejectReparsePoint(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
        {
            throw new InvalidDataException($"Reparse points are not allowed in managed storage: {path}");
        }
    }
}
