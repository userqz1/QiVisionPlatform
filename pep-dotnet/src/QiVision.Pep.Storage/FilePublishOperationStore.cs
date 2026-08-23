using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Storage;

public sealed class FilePublishOperationStore : IPublishOperationStore
{
    private sealed record Envelope(
        PublishOperationSnapshot Snapshot,
        long Version,
        List<OutboxEvent> PendingOutbox);

    private readonly string _root;

    public FilePublishOperationStore(string rootPath)
    {
        _root = FileStoreOperations.InitializeRoot(rootPath);
    }

    public async ValueTask<bool> CreateIfAbsentAsync(
        PublishOperationSnapshot operation,
        CancellationToken cancellationToken)
    {
        ValidateInitial(operation);
        var path = PathFor(operation.OperationId);
        await using var writeLock = await LockAsync(operation.OperationId, cancellationToken).ConfigureAwait(false);
        if (File.Exists(path))
        {
            return false;
        }
        await FileStoreOperations.WriteNewAsync(
            path,
            FileStoreOperations.Serialize(new Envelope(operation, 0, [])),
            cancellationToken).ConfigureAwait(false);
        return true;
    }

    public ValueTask<Versioned<PublishOperationSnapshot>?> GetAsync(
        PublishOperationId operationId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var envelope = ReadOrNull(operationId);
        return ValueTask.FromResult<Versioned<PublishOperationSnapshot>?>(
            envelope is null ? null : new Versioned<PublishOperationSnapshot>(envelope.Snapshot, envelope.Version));
    }

    public ValueTask<Page<Versioned<PublishOperationSnapshot>>> ListAsync(
        string? cursor,
        int pageSize,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        var directory = FileStoreOperations.Resolve(_root, "publish-operations");
        if (!Directory.Exists(directory))
        {
            return ValueTask.FromResult(new Page<Versioned<PublishOperationSnapshot>>([], null));
        }

        FileStoreOperations.RejectReparsePoint(directory);
        var ordered = Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
            .Select(ReadListedEnvelope)
            .Select(envelope => new Versioned<PublishOperationSnapshot>(envelope.Snapshot, envelope.Version))
            .Where(item => cursor is null || string.CompareOrdinal(item.Value.OperationId.ToString(), cursor) > 0)
            .OrderBy(item => item.Value.OperationId.ToString(), StringComparer.Ordinal)
            .Take(checked(pageSize + 1))
            .ToArray();
        var page = ordered.Take(pageSize).ToArray();
        var next = ordered.Length > pageSize ? page[^1].Value.OperationId.ToString() : null;
        return ValueTask.FromResult(new Page<Versioned<PublishOperationSnapshot>>(page, next));
    }

    public ValueTask<Page<Versioned<PublishOperationSnapshot>>> ListNonTerminalAsync(
        string? cursor,
        int pageSize,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        var directory = FileStoreOperations.Resolve(_root, "publish-operations");
        if (!Directory.Exists(directory))
        {
            return ValueTask.FromResult(new Page<Versioned<PublishOperationSnapshot>>([], null));
        }

        FileStoreOperations.RejectReparsePoint(directory);
        var ordered = Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
            .Select(ReadListedEnvelope)
            .Select(envelope => new Versioned<PublishOperationSnapshot>(envelope.Snapshot, envelope.Version))
            .Where(item => item.Value.State is not (PublishState.Succeeded or PublishState.Failed))
            .Where(item => cursor is null || string.CompareOrdinal(item.Value.OperationId.ToString(), cursor) > 0)
            .OrderBy(item => item.Value.OperationId.ToString(), StringComparer.Ordinal)
            .Take(checked(pageSize + 1)).ToArray();
        var page = ordered.Take(pageSize).ToArray();
        var next = ordered.Length > pageSize ? page[^1].Value.OperationId.ToString() : null;
        return ValueTask.FromResult(new Page<Versioned<PublishOperationSnapshot>>(page, next));
    }

    public async ValueTask<bool> CompareExchangeWithOutboxAsync(
        PublishOperationId operationId,
        long expectedVersion,
        PublishOperationSnapshot replacement,
        OutboxEvent outboxEvent,
        CancellationToken cancellationToken)
    {
        var path = PathFor(operationId);
        await using var writeLock = await LockAsync(operationId, cancellationToken).ConfigureAwait(false);
        var envelope = ReadOrNull(operationId);
        if (envelope is null ||
            envelope.Version != expectedVersion ||
            replacement.OperationId != operationId ||
            replacement.PublicationId != envelope.Snapshot.PublicationId ||
            replacement.CandidateId != envelope.Snapshot.CandidateId ||
            !string.Equals(replacement.ReleaseKey, envelope.Snapshot.ReleaseKey, StringComparison.Ordinal) ||
            !string.Equals(replacement.RequestDigest, envelope.Snapshot.RequestDigest, StringComparison.Ordinal) ||
            replacement.UpdatedUtc < envelope.Snapshot.UpdatedUtc ||
            replacement.NextEventSequence != checked(envelope.Snapshot.NextEventSequence + 1) ||
            !OperationStateMachine.CanTransition(
                envelope.Snapshot.State,
                replacement.State,
                replacement.CommittedBinding is not null) ||
            !BindingMatches(replacement) ||
            outboxEvent.OperationKind != OperationKind.Publish ||
            !string.Equals(outboxEvent.OperationId, operationId.ToString(), StringComparison.Ordinal) ||
            outboxEvent.Sequence != envelope.Snapshot.NextEventSequence ||
            envelope.PendingOutbox.Any(item => item.EventId == outboxEvent.EventId))
        {
            return false;
        }

        envelope = envelope with
        {
            Snapshot = replacement,
            Version = checked(envelope.Version + 1),
            PendingOutbox = [.. envelope.PendingOutbox, outboxEvent]
        };
        await FileStoreOperations.ReplaceAsync(
            path,
            FileStoreOperations.Serialize(envelope),
            cancellationToken).ConfigureAwait(false);
        return true;
    }

    public ValueTask<IReadOnlyList<OutboxEvent>> ReadPendingOutboxAsync(
        PublishOperationId operationId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<OutboxEvent> result = ReadOrNull(operationId)?.PendingOutbox
            .OrderBy(item => item.Sequence)
            .ToArray() ?? [];
        return ValueTask.FromResult(result);
    }

    public async ValueTask<bool> AcknowledgeOutboxAsync(
        PublishOperationId operationId,
        EventId eventId,
        CancellationToken cancellationToken)
    {
        var path = PathFor(operationId);
        await using var writeLock = await LockAsync(operationId, cancellationToken).ConfigureAwait(false);
        var envelope = ReadOrNull(operationId);
        if (envelope is null)
        {
            return false;
        }
        var remaining = envelope.PendingOutbox.Where(item => item.EventId != eventId).ToList();
        if (remaining.Count == envelope.PendingOutbox.Count)
        {
            return false;
        }
        envelope = envelope with { PendingOutbox = remaining };
        await FileStoreOperations.ReplaceAsync(
            path,
            FileStoreOperations.Serialize(envelope),
            cancellationToken).ConfigureAwait(false);
        return true;
    }

    private Envelope? ReadOrNull(PublishOperationId operationId)
    {
        var path = PathFor(operationId);
        if (!File.Exists(path))
        {
            return null;
        }
        var envelope = FileStoreOperations.Read<Envelope>(path);
        ValidateEnvelope(envelope, operationId);
        return envelope;
    }

    private static Envelope ReadListedEnvelope(string path)
    {
        var fileName = Path.GetFileNameWithoutExtension(path);
        if (!Guid.TryParseExact(fileName, "D", out var pathIdentity))
        {
            throw new InvalidDataException("Publish Operation file name is not a canonical identity.");
        }
        var envelope = FileStoreOperations.Read<Envelope>(path);
        var expected = new PublishOperationId(pathIdentity);
        if (envelope.Snapshot.OperationId != expected)
        {
            throw new InvalidDataException("Publish Operation file name and content identity disagree.");
        }
        ValidateEnvelope(envelope, expected);
        return envelope;
    }

    private static void ValidateEnvelope(Envelope envelope, PublishOperationId operationId)
    {
        var bindingPresenceIsValid = envelope.Snapshot.State == PublishState.Succeeded
            ? envelope.Snapshot.CommittedBinding is not null
            : envelope.Snapshot.CommittedBinding is null;
        if (envelope.Snapshot.OperationId != operationId ||
            envelope.Version < 0 ||
            envelope.Snapshot.NextEventSequence != checked(envelope.Version + 1) ||
            !bindingPresenceIsValid ||
            !BindingMatches(envelope.Snapshot) ||
            envelope.PendingOutbox is null ||
            envelope.PendingOutbox.GroupBy(item => item.EventId).Any(group => group.Count() > 1) ||
            envelope.PendingOutbox.GroupBy(item => item.Sequence).Any(group => group.Count() > 1) ||
            envelope.PendingOutbox.Any(item =>
                item.OperationKind != OperationKind.Publish ||
                !string.Equals(item.OperationId, operationId.ToString(), StringComparison.Ordinal) ||
                item.Sequence <= 0 ||
                item.Sequence >= envelope.Snapshot.NextEventSequence))
        {
            throw new InvalidDataException("Publish Operation storage identity, version, or outbox is corrupt.");
        }
    }

    private static bool BindingMatches(PublishOperationSnapshot operation) =>
        operation.CommittedBinding is not { } binding ||
        (binding.ReleaseKey == operation.ReleaseKey &&
         binding.CandidateId == operation.CandidateId &&
         binding.PublicationId == operation.PublicationId);

    private static void ValidateInitial(PublishOperationSnapshot operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (operation.State != PublishState.Initializing ||
            operation.CommittedBinding is not null ||
            operation.NextEventSequence != 1 ||
            string.IsNullOrWhiteSpace(operation.ReleaseKey) ||
            string.IsNullOrWhiteSpace(operation.RequestDigest))
        {
            throw new ArgumentException("A new Publish Operation must be a complete initializing snapshot.", nameof(operation));
        }
    }

    private string PathFor(PublishOperationId operationId) =>
        FileStoreOperations.Resolve(_root, "publish-operations", operationId.Value.ToString("D") + ".json");

    private ValueTask<FileStream> LockAsync(PublishOperationId operationId, CancellationToken cancellationToken) =>
        FileStoreOperations.AcquireLockAsync(
            FileStoreOperations.Resolve(_root, "locks", "publish-operation-" + operationId.Value.ToString("D") + ".lock"),
            cancellationToken);
}
