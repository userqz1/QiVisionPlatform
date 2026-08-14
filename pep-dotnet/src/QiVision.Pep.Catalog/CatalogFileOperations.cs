namespace QiVision.Pep.Catalog;

internal static class CatalogFileOperations
{
    public static async ValueTask<FileStream> AcquireLockAsync(string lockPath, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(
                    lockPath,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    bufferSize: 1,
                    FileOptions.WriteThrough);
            }
            catch (IOException exception) when (IsLockContention(exception))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken).ConfigureAwait(false);
            }
            catch (IOException exception)
            {
                throw new CatalogException(
                    CatalogErrorCodes.StorageCorrupt,
                    $"Catalog write lock cannot be opened: {lockPath}",
                    exception);
            }
        }
    }

    public static async ValueTask WriteNewAsync(string destination, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        var temporary = PendingPath(destination);
        try
        {
            await WriteTemporaryAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, destination, overwrite: false);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public static async ValueTask ReplaceAsync(string destination, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        var temporary = PendingPath(destination);
        try
        {
            await WriteTemporaryAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static async ValueTask WriteTemporaryAsync(string temporary, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            temporary,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Flush(flushToDisk: true);
    }

    private static string PendingPath(string destination) =>
        Path.Combine(
            Path.GetDirectoryName(destination)!,
            $".{Path.GetFileName(destination)}.pending-{Guid.NewGuid():N}");

    private static bool IsLockContention(IOException exception)
    {
        var nativeCode = exception.HResult & 0xFFFF;
        return nativeCode is 11 or 13 or 32 or 33;
    }
}
