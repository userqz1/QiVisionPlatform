using System.Text.Json;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Storage;

public sealed class FileRecordStore : IRecordStore
{
    private sealed record Envelope(
        string RecordId,
        Guid OperationId,
        string RequestDigest,
        SortedDictionary<string, string> Facts,
        string? Outcome,
        string? FinalRecordJson);

    private readonly string _root;

    public FileRecordStore(string rootPath)
    {
        _root = FileStoreOperations.InitializeRoot(rootPath);
    }

    public async ValueTask<bool> CreateDraftIfAbsentAsync(
        BuildRecordId recordId,
        OperationId operationId,
        string requestDigest,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recordId.Value);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestDigest);
        var path = PathFor(recordId);
        await using var writeLock = await LockAsync(recordId, cancellationToken).ConfigureAwait(false);
        if (File.Exists(path))
        {
            return false;
        }

        var envelope = new Envelope(recordId.Value, operationId.Value, requestDigest, new(StringComparer.Ordinal), null, null);
        await FileStoreOperations.WriteNewAsync(path, FileStoreOperations.Serialize(envelope), cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<bool> AppendFactOnceAsync(
        BuildRecordId recordId,
        string factId,
        string factJson,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(factId);
        using var parsed = JsonDocument.Parse(factJson);
        var path = PathFor(recordId);
        await using var writeLock = await LockAsync(recordId, cancellationToken).ConfigureAwait(false);
        if (!File.Exists(path))
        {
            return false;
        }
        var envelope = Read(recordId, path);
        if (envelope.FinalRecordJson is not null)
        {
            return false;
        }
        if (envelope.Facts.TryGetValue(factId, out var existing))
        {
            return string.Equals(existing, factJson, StringComparison.Ordinal);
        }

        envelope.Facts.Add(factId, factJson);
        await FileStoreOperations.ReplaceAsync(path, FileStoreOperations.Serialize(envelope), cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<bool> FinalizeOnceAsync(
        BuildRecordId recordId,
        string outcome,
        string finalRecordJson,
        CancellationToken cancellationToken)
    {
        if (outcome is not ("succeeded" or "failed" or "canceled"))
        {
            throw new ArgumentException("Unknown Build Record outcome.", nameof(outcome));
        }
        using var parsed = JsonDocument.Parse(finalRecordJson);
        var path = PathFor(recordId);
        await using var writeLock = await LockAsync(recordId, cancellationToken).ConfigureAwait(false);
        if (!File.Exists(path))
        {
            return false;
        }
        var envelope = Read(recordId, path);
        if (envelope.FinalRecordJson is not null)
        {
            return string.Equals(envelope.Outcome, outcome, StringComparison.Ordinal) &&
                   string.Equals(envelope.FinalRecordJson, finalRecordJson, StringComparison.Ordinal);
        }

        envelope = envelope with { Outcome = outcome, FinalRecordJson = finalRecordJson };
        await FileStoreOperations.ReplaceAsync(path, FileStoreOperations.Serialize(envelope), cancellationToken).ConfigureAwait(false);
        return true;
    }

    public ValueTask<string?> GetAsync(BuildRecordId recordId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = PathFor(recordId);
        if (!File.Exists(path))
        {
            return ValueTask.FromResult<string?>(null);
        }
        var envelope = Read(recordId, path);
        if (envelope.FinalRecordJson is not null)
        {
            return ValueTask.FromResult<string?>(envelope.FinalRecordJson);
        }

        var facts = envelope.Facts.ToDictionary(
            item => item.Key,
            item => JsonSerializer.Deserialize<JsonElement>(item.Value),
            StringComparer.Ordinal);
        return ValueTask.FromResult<string?>(JsonSerializer.Serialize(new { record_state = "draft", facts }, FileStoreOperations.JsonOptions));
    }

    private Envelope Read(BuildRecordId recordId, string path)
    {
        var envelope = FileStoreOperations.Read<Envelope>(path);
        if (!string.Equals(envelope.RecordId, recordId.Value, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Build Record path identity does not match its content.");
        }
        return envelope with { Facts = new SortedDictionary<string, string>(envelope.Facts, StringComparer.Ordinal) };
    }

    private string PathFor(BuildRecordId recordId) =>
        FileStoreOperations.Resolve(_root, "records", FileStoreOperations.Key(recordId.Value) + ".json");

    private ValueTask<FileStream> LockAsync(BuildRecordId recordId, CancellationToken cancellationToken) =>
        FileStoreOperations.AcquireLockAsync(
            FileStoreOperations.Resolve(_root, "locks", "record-" + FileStoreOperations.Key(recordId.Value) + ".lock"),
            cancellationToken);
}
