using System.Globalization;
using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;

namespace QiVision.Pep.Storage;

public sealed class FileEventStore : IEventStore
{
    private sealed record Envelope(List<OperationEvent> Events);

    private static readonly JsonSerializerOptions EventJsonOptions = FileStoreOperations.JsonOptions;

    private readonly string _root;
    private readonly string _path;

    public FileEventStore(string rootPath)
    {
        _root = FileStoreOperations.InitializeRoot(rootPath);
        _path = FileStoreOperations.Resolve(_root, "events", "events.json");
    }

    public async ValueTask<bool> AppendIfAbsentAsync(
        OperationEvent operationEvent,
        CancellationToken cancellationToken)
    {
        ValidateEvent(operationEvent);
        await using var writeLock = await LockAsync(cancellationToken).ConfigureAwait(false);
        var envelope = Read();
        var sameId = envelope.Events.SingleOrDefault(item => item.EventId == operationEvent.EventId);
        if (sameId is not null)
        {
            if (!Serialize(sameId).AsSpan().SequenceEqual(Serialize(operationEvent)))
            {
                throw new InvalidOperationException("An Event ID cannot be rebound to a different payload.");
            }
            return false;
        }

        var operationEvents = envelope.Events
            .Where(item => item.OperationKind == operationEvent.OperationKind &&
                           string.Equals(item.OperationId, operationEvent.OperationId, StringComparison.Ordinal))
            .ToArray();
        var expectedSequence = operationEvents.Length == 0
            ? 1
            : checked(operationEvents.Max(item => item.Sequence) + 1);
        if (operationEvent.Sequence != expectedSequence)
        {
            throw new InvalidOperationException("Operation events must append in strict sequence without reuse or gaps.");
        }

        envelope.Events.Add(operationEvent);
        var bytes = Serialize(envelope);
        if (File.Exists(_path))
        {
            await FileStoreOperations.ReplaceAsync(_path, bytes, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await FileStoreOperations.WriteNewAsync(_path, bytes, cancellationToken).ConfigureAwait(false);
        }
        return true;
    }

    public ValueTask<Page<OperationEvent>> ReadAfterAsync(
        OperationKind operationKind,
        string operationId,
        long afterSequence,
        int pageSize,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        ArgumentOutOfRangeException.ThrowIfNegative(afterSequence);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        if (pageSize == int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, "Page size is too large.");
        }
        var matching = Read().Events
            .Where(item => item.OperationKind == operationKind &&
                           string.Equals(item.OperationId, operationId, StringComparison.Ordinal) &&
                           item.Sequence > afterSequence)
            .OrderBy(item => item.Sequence)
            .Take(checked(pageSize + 1))
            .ToArray();
        var hasMore = matching.Length > pageSize;
        var page = matching.Take(pageSize).ToArray();
        var cursor = hasMore ? page[^1].Sequence.ToString(CultureInfo.InvariantCulture) : null;
        return ValueTask.FromResult(new Page<OperationEvent>(page, cursor));
    }

    private Envelope Read()
    {
        if (!File.Exists(_path))
        {
            return new Envelope([]);
        }
        Envelope envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<Envelope>(
                FileStoreOperations.ReadBytes(_path),
                EventJsonOptions) ?? throw new InvalidDataException("Event Store envelope is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Event Store envelope is not valid JSON.", exception);
        }
        if (envelope.Events is null ||
            envelope.Events.GroupBy(item => item.EventId).Any(group => group.Count() > 1))
        {
            throw new InvalidDataException("Event Store contains duplicate identities or a missing event collection.");
        }
        try
        {
            foreach (var operationEvent in envelope.Events)
            {
                ValidateEvent(operationEvent);
            }
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("Event Store contains an invalid event payload.", exception);
        }
        foreach (var group in envelope.Events.GroupBy(item => (item.OperationKind, item.OperationId)))
        {
            var sequences = group.Select(item => item.Sequence).Order().ToArray();
            if (sequences.Where((value, index) => value != index + 1).Any())
            {
                throw new InvalidDataException("Event Store contains a reused or non-contiguous operation sequence.");
            }
        }
        return envelope;
    }

    private static void ValidateEvent(OperationEvent operationEvent)
    {
        ArgumentNullException.ThrowIfNull(operationEvent);
        if (operationEvent.EventId.Value == Guid.Empty ||
            !Enum.IsDefined(operationEvent.OperationKind) ||
            string.IsNullOrWhiteSpace(operationEvent.OperationId) ||
            operationEvent.Sequence <= 0 ||
            string.IsNullOrWhiteSpace(operationEvent.EventType) ||
            operationEvent.Progress is < 0 or > 100 ||
            operationEvent.ArtifactRefs is null ||
            operationEvent.ArtifactRefs.Any(artifact =>
                string.IsNullOrWhiteSpace(artifact.ArtifactId) ||
                string.IsNullOrWhiteSpace(artifact.MediaType) ||
                string.IsNullOrWhiteSpace(artifact.Digest.Hex)))
        {
            throw new ArgumentException("Operation Event is incomplete or outside its public value domain.", nameof(operationEvent));
        }
    }

    private ValueTask<FileStream> LockAsync(CancellationToken cancellationToken) =>
        FileStoreOperations.AcquireLockAsync(
            FileStoreOperations.Resolve(_root, "locks", "events.lock"),
            cancellationToken);

    private static byte[] Serialize<T>(T value) =>
        JsonSerializer.SerializeToUtf8Bytes(value, EventJsonOptions);
}
