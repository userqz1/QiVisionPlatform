using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;

namespace QiVision.Pep.Storage;

public sealed class FileIdempotencyStore : IIdempotencyStore
{
    private readonly string _root;

    public FileIdempotencyStore(string rootPath)
    {
        _root = FileStoreOperations.InitializeRoot(rootPath);
    }

    public async ValueTask<IdempotencyBeginResult> BeginAsync(
        IdempotencyEntry pendingEntry,
        CancellationToken cancellationToken)
    {
        ValidatePending(pendingEntry);
        var path = PathFor(pendingEntry.OperationKind, pendingEntry.Key);
        await using var writeLock = await LockAsync(
            pendingEntry.OperationKind,
            pendingEntry.Key,
            cancellationToken).ConfigureAwait(false);
        var existing = ReadOrNull(pendingEntry.OperationKind, pendingEntry.Key);
        if (existing is null)
        {
            await FileStoreOperations.WriteNewAsync(
                path,
                FileStoreOperations.Serialize(pendingEntry),
                cancellationToken).ConfigureAwait(false);
            return new IdempotencyBeginResult(IdempotencyBeginStatus.Created, pendingEntry);
        }

        var status = string.Equals(existing.RequestDigest, pendingEntry.RequestDigest, StringComparison.Ordinal)
            ? IdempotencyBeginStatus.ExistingSameRequest
            : IdempotencyBeginStatus.Conflict;
        return new IdempotencyBeginResult(status, existing);
    }

    public ValueTask<IdempotencyEntry?> GetAsync(
        OperationKind operationKind,
        string key,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(operationKind))
        {
            throw new ArgumentOutOfRangeException(nameof(operationKind), operationKind, "Unknown operation kind.");
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return ValueTask.FromResult(ReadOrNull(operationKind, key));
    }

    public async ValueTask<bool> CompleteAsync(
        OperationKind operationKind,
        string key,
        string requestDigest,
        string finalResponseJson,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestDigest);
        ArgumentException.ThrowIfNullOrWhiteSpace(finalResponseJson);
        if (!Enum.IsDefined(operationKind))
        {
            throw new ArgumentOutOfRangeException(nameof(operationKind), operationKind, "Unknown operation kind.");
        }
        var path = PathFor(operationKind, key);
        await using var writeLock = await LockAsync(operationKind, key, cancellationToken).ConfigureAwait(false);
        var existing = ReadOrNull(operationKind, key);
        if (existing is null || !string.Equals(existing.RequestDigest, requestDigest, StringComparison.Ordinal))
        {
            return false;
        }
        if (existing.State == IdempotencyState.Completed)
        {
            return string.Equals(existing.FinalResponseJson, finalResponseJson, StringComparison.Ordinal);
        }

        var completed = existing with
        {
            State = IdempotencyState.Completed,
            FinalResponseJson = finalResponseJson
        };
        await FileStoreOperations.ReplaceAsync(
            path,
            FileStoreOperations.Serialize(completed),
            cancellationToken).ConfigureAwait(false);
        return true;
    }

    private IdempotencyEntry? ReadOrNull(OperationKind operationKind, string key)
    {
        var path = PathFor(operationKind, key);
        if (!File.Exists(path))
        {
            return null;
        }
        var entry = FileStoreOperations.Read<IdempotencyEntry>(path);
        if (!Enum.IsDefined(entry.OperationKind) ||
            !Enum.IsDefined(entry.State) ||
            entry.OperationKind != operationKind ||
            !string.Equals(entry.Key, key, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(entry.RequestDigest) ||
            string.IsNullOrWhiteSpace(entry.OperationIdentity) ||
            (entry.State == IdempotencyState.Pending && entry.FinalResponseJson is not null) ||
            (entry.State == IdempotencyState.Completed && string.IsNullOrWhiteSpace(entry.FinalResponseJson)))
        {
            throw new InvalidDataException("Idempotency entry identity or state is corrupt.");
        }
        return entry;
    }

    private static void ValidatePending(IdempotencyEntry entry)
    {
        if (!Enum.IsDefined(entry.OperationKind) ||
            entry.State != IdempotencyState.Pending ||
            string.IsNullOrWhiteSpace(entry.Key) ||
            string.IsNullOrWhiteSpace(entry.RequestDigest) ||
            string.IsNullOrWhiteSpace(entry.OperationIdentity) ||
            entry.FinalResponseJson is not null)
        {
            throw new ArgumentException("A begin request requires a complete pending Idempotency entry.", nameof(entry));
        }
    }

    private string PathFor(OperationKind operationKind, string key) =>
        FileStoreOperations.Resolve(
            _root,
            "idempotency",
            operationKind.ToString().ToLowerInvariant(),
            FileStoreOperations.Key(key) + ".json");

    private ValueTask<FileStream> LockAsync(
        OperationKind operationKind,
        string key,
        CancellationToken cancellationToken) =>
        FileStoreOperations.AcquireLockAsync(
            FileStoreOperations.Resolve(
                _root,
                "locks",
                "idempotency-" + operationKind.ToString().ToLowerInvariant() + "-" + FileStoreOperations.Key(key) + ".lock"),
            cancellationToken);
}
