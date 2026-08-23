using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Storage;

public sealed class FileOperationStore : IOperationStore
{
    private sealed record Envelope(
        DerivationOperationSnapshot Snapshot,
        long Version,
        OwnerLease? Owner,
        long LastOwnerEpoch,
        List<OutboxEvent> PendingOutbox);

    private readonly string _root;
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly TimeSpan _ownerLeaseDuration;

    public FileOperationStore(
        string rootPath,
        Func<DateTimeOffset>? utcNow = null,
        TimeSpan? ownerLeaseDuration = null)
    {
        _root = FileStoreOperations.InitializeRoot(rootPath);
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        _ownerLeaseDuration = ownerLeaseDuration ?? TimeSpan.FromMinutes(1);
    }

    public async ValueTask<bool> CreateIfAbsentAsync(
        DerivationOperationSnapshot operation,
        CancellationToken cancellationToken)
    {
        var path = PathFor(operation.OperationId);
        await using var writeLock = await LockAsync(operation.OperationId, cancellationToken).ConfigureAwait(false);
        if (File.Exists(path))
        {
            return false;
        }
        var envelope = new Envelope(operation, 0, null, 0, []);
        await FileStoreOperations.WriteNewAsync(path, FileStoreOperations.Serialize(envelope), cancellationToken).ConfigureAwait(false);
        return true;
    }

    public ValueTask<Versioned<DerivationOperationSnapshot>?> GetAsync(
        OperationId operationId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var envelope = ReadOrNull(operationId);
        return ValueTask.FromResult<Versioned<DerivationOperationSnapshot>?>(
            envelope is null ? null : new Versioned<DerivationOperationSnapshot>(envelope.Snapshot, envelope.Version));
    }

    public ValueTask<Page<Versioned<DerivationOperationSnapshot>>> ListNonTerminalAsync(
        string? cursor,
        int pageSize,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        var directory = FileStoreOperations.Resolve(_root, "operations");
        if (!Directory.Exists(directory))
        {
            return ValueTask.FromResult(new Page<Versioned<DerivationOperationSnapshot>>([], null));
        }

        FileStoreOperations.RejectReparsePoint(directory);
        var ordered = Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
            .Select(ReadListedEnvelope)
            .Where(envelope => !envelope.Snapshot.State.IsTerminal())
            .Select(envelope => new Versioned<DerivationOperationSnapshot>(envelope.Snapshot, envelope.Version))
            .Where(item => cursor is null || string.CompareOrdinal(item.Value.OperationId.ToString(), cursor) > 0)
            .OrderBy(item => item.Value.OperationId.ToString(), StringComparer.Ordinal)
            .Take(checked(pageSize + 1))
            .ToArray();
        var page = ordered.Take(pageSize).ToArray();
        var next = ordered.Length > pageSize ? page[^1].Value.OperationId.ToString() : null;
        return ValueTask.FromResult(new Page<Versioned<DerivationOperationSnapshot>>(page, next));
    }

    public ValueTask<Page<Versioned<DerivationOperationSnapshot>>> ListAsync(
        string? cursor,
        int pageSize,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        var directory = FileStoreOperations.Resolve(_root, "operations");
        if (!Directory.Exists(directory))
        {
            return ValueTask.FromResult(new Page<Versioned<DerivationOperationSnapshot>>([], null));
        }

        FileStoreOperations.RejectReparsePoint(directory);
        var ordered = Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
            .Select(ReadListedEnvelope)
            .Select(envelope => new Versioned<DerivationOperationSnapshot>(envelope.Snapshot, envelope.Version))
            .Where(item => cursor is null || string.CompareOrdinal(item.Value.OperationId.ToString(), cursor) > 0)
            .OrderBy(item => item.Value.OperationId.ToString(), StringComparer.Ordinal)
            .Take(checked(pageSize + 1))
            .ToArray();
        var page = ordered.Take(pageSize).ToArray();
        var next = ordered.Length > pageSize ? page[^1].Value.OperationId.ToString() : null;
        return ValueTask.FromResult(new Page<Versioned<DerivationOperationSnapshot>>(page, next));
    }

    public async ValueTask<DerivationCancelRequestResult> RequestCancellationAsync(
        OperationId operationId,
        EventId eventId,
        DateTimeOffset requestedUtc,
        CancellationToken cancellationToken)
    {
        RequireUtc(requestedUtc, nameof(requestedUtc));
        var path = PathFor(operationId);
        await using var writeLock = await LockAsync(operationId, cancellationToken).ConfigureAwait(false);
        var envelope = ReadOrNull(operationId);
        if (envelope is null)
        {
            return new DerivationCancelRequestResult(DerivationCancelRequestOutcome.OperationNotFound, null);
        }
        if (envelope.Snapshot.State.IsTerminal())
        {
            return CancelResult(DerivationCancelRequestOutcome.AlreadyTerminal, envelope);
        }
        if (envelope.Snapshot.State == DerivationState.CancelRequested)
        {
            return CancelResult(DerivationCancelRequestOutcome.AlreadyRequested, envelope);
        }
        if (envelope.Snapshot.State == DerivationState.Running &&
            envelope.Snapshot.Stage == DerivationStage.FinalizeRecord)
        {
            return CancelResult(DerivationCancelRequestOutcome.SuccessCommitStarted, envelope);
        }
        if (envelope.Snapshot.State is not (DerivationState.Queued or DerivationState.Running))
        {
            throw new InvalidOperationException("Only queued or running derivations can accept cancellation.");
        }
        if (envelope.PendingOutbox.Any(item => item.EventId == eventId))
        {
            throw new InvalidOperationException($"Event ID '{eventId}' is already used by this Operation.");
        }

        var current = envelope.Snapshot;
        var replacement = current with
        {
            State = DerivationState.CancelRequested,
            CancelRequested = true,
            NextEventSequence = checked(current.NextEventSequence + 1),
            UpdatedUtc = _utcNow()
        };
        envelope = envelope with
        {
            Snapshot = replacement,
            Version = checked(envelope.Version + 1),
            PendingOutbox = [.. envelope.PendingOutbox, CancellationOutbox(current, eventId, requestedUtc)]
        };
        await FileStoreOperations.ReplaceAsync(path, FileStoreOperations.Serialize(envelope), cancellationToken).ConfigureAwait(false);
        return CancelResult(DerivationCancelRequestOutcome.Requested, envelope);
    }

    public async ValueTask<bool> CompareExchangeWithOutboxAsync(
        OperationId operationId,
        long expectedVersion,
        DerivationOperationSnapshot replacement,
        OutboxEvent outboxEvent,
        OwnerFence? ownerFence,
        CancellationToken cancellationToken)
    {
        var path = PathFor(operationId);
        await using var writeLock = await LockAsync(operationId, cancellationToken).ConfigureAwait(false);
        var envelope = ReadOrNull(operationId);
        if (envelope is null || envelope.Version != expectedVersion)
        {
            return false;
        }
        var ownerlessBootstrap = envelope.Snapshot.State == DerivationState.Initializing &&
                                 replacement.State == DerivationState.Queued &&
                                 replacement.Stage == DerivationStage.Initialize &&
                                 envelope.Owner is null &&
                                 envelope.LastOwnerEpoch == 0;
        if (!ownerlessBootstrap && !HasCurrentUnexpiredFence(envelope, ownerFence))
        {
            return false;
        }
        if (!OperationStateMachine.CanTransition(envelope.Snapshot.State, replacement.State) ||
            replacement.OperationId != operationId ||
            replacement.BuildRecordId != envelope.Snapshot.BuildRecordId ||
            !string.Equals(replacement.RequestDigest, envelope.Snapshot.RequestDigest, StringComparison.Ordinal) ||
            replacement.Stage < envelope.Snapshot.Stage ||
            replacement.NextEventSequence != checked(envelope.Snapshot.NextEventSequence + 1) ||
            outboxEvent.OperationKind != OperationKind.Derivation ||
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
        await FileStoreOperations.ReplaceAsync(path, FileStoreOperations.Serialize(envelope), cancellationToken).ConfigureAwait(false);
        return true;
    }

    public ValueTask<OwnerLeaseObservation?> GetOwnerAsync(OperationId operationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var owner = ReadOrNull(operationId)?.Owner;
        return ValueTask.FromResult<OwnerLeaseObservation?>(owner is null
            ? null
            : new OwnerLeaseObservation(owner.OwnerIdentity, owner.ExpiresUtc, owner.Epoch));
    }

    public async ValueTask<OwnerLease?> TryAcquireOwnerAsync(
        OperationId operationId,
        string ownerIdentity,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerIdentity);
        var path = PathFor(operationId);
        await using var writeLock = await LockAsync(operationId, cancellationToken).ConfigureAwait(false);
        var envelope = ReadOrNull(operationId);
        if (envelope is null || envelope.Owner is not null || envelope.Snapshot.State.IsTerminal())
        {
            return null;
        }
        var epoch = checked(envelope.LastOwnerEpoch + 1);
        var lease = NewLease(ownerIdentity, epoch);
        envelope = envelope with { Owner = lease, LastOwnerEpoch = epoch };
        await FileStoreOperations.ReplaceAsync(path, FileStoreOperations.Serialize(envelope), cancellationToken).ConfigureAwait(false);
        return lease;
    }

    public async ValueTask<OwnerLease?> TryTakeoverExpiredOwnerAsync(
        OperationId operationId,
        long expectedOwnerEpoch,
        string newOwnerIdentity,
        RecoveryAttestation attestation,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newOwnerIdentity);
        ArgumentNullException.ThrowIfNull(attestation);
        var path = PathFor(operationId);
        await using var writeLock = await LockAsync(operationId, cancellationToken).ConfigureAwait(false);
        var envelope = ReadOrNull(operationId);
        if (envelope is null ||
            envelope.Owner is null ||
            envelope.Owner.Epoch != expectedOwnerEpoch ||
            envelope.Owner.ExpiresUtc > _utcNow() ||
            envelope.Version != attestation.ObservedOperationVersion ||
            envelope.Snapshot.State.IsTerminal() ||
            !AttestationMatchesStage(envelope.Snapshot.Stage, attestation))
        {
            return null;
        }
        var epoch = checked(Math.Max(envelope.LastOwnerEpoch, envelope.Owner.Epoch) + 1);
        var lease = NewLease(newOwnerIdentity, epoch);
        envelope = envelope with { Owner = lease, LastOwnerEpoch = epoch };
        await FileStoreOperations.ReplaceAsync(path, FileStoreOperations.Serialize(envelope), cancellationToken).ConfigureAwait(false);
        return lease;
    }

    public async ValueTask<OwnerLeaseChangeResult> RenewOwnerAsync(
        OperationId operationId,
        OwnerFence ownerFence,
        CancellationToken cancellationToken)
    {
        var path = PathFor(operationId);
        await using var writeLock = await LockAsync(operationId, cancellationToken).ConfigureAwait(false);
        var envelope = ReadOrNull(operationId);
        var outcome = InspectFence(envelope, ownerFence);
        if (outcome != OwnerLeaseChangeOutcome.Succeeded)
        {
            return new OwnerLeaseChangeResult(outcome);
        }
        var lease = envelope!.Owner! with { ExpiresUtc = _utcNow().Add(_ownerLeaseDuration) };
        envelope = envelope with { Owner = lease };
        await FileStoreOperations.ReplaceAsync(path, FileStoreOperations.Serialize(envelope), cancellationToken).ConfigureAwait(false);
        return new OwnerLeaseChangeResult(OwnerLeaseChangeOutcome.Succeeded, lease);
    }

    public async ValueTask<OwnerLeaseChangeResult> ReleaseOwnerAsync(
        OperationId operationId,
        OwnerFence ownerFence,
        CancellationToken cancellationToken)
    {
        var path = PathFor(operationId);
        await using var writeLock = await LockAsync(operationId, cancellationToken).ConfigureAwait(false);
        var envelope = ReadOrNull(operationId);
        var outcome = InspectFence(envelope, ownerFence);
        if (outcome != OwnerLeaseChangeOutcome.Succeeded)
        {
            return new OwnerLeaseChangeResult(outcome);
        }
        envelope = envelope! with { Owner = null };
        await FileStoreOperations.ReplaceAsync(path, FileStoreOperations.Serialize(envelope), cancellationToken).ConfigureAwait(false);
        return new OwnerLeaseChangeResult(OwnerLeaseChangeOutcome.Succeeded);
    }

    public ValueTask<IReadOnlyList<OutboxEvent>> ReadPendingOutboxAsync(
        OperationId operationId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<OutboxEvent> result = ReadOrNull(operationId)?.PendingOutbox
            .OrderBy(item => item.Sequence)
            .ToArray() ?? [];
        return ValueTask.FromResult(result);
    }

    public async ValueTask<bool> AcknowledgeOutboxAsync(
        OperationId operationId,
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
        await FileStoreOperations.ReplaceAsync(path, FileStoreOperations.Serialize(envelope), cancellationToken).ConfigureAwait(false);
        return true;
    }

    private Envelope? ReadOrNull(OperationId operationId)
    {
        var path = PathFor(operationId);
        if (!File.Exists(path))
        {
            return null;
        }
        var envelope = FileStoreOperations.Read<Envelope>(path);
        envelope = ValidateEnvelope(envelope);
        if (envelope.Snapshot.OperationId != operationId)
        {
            throw new InvalidDataException("Operation storage path and identity disagree.");
        }
        return envelope;
    }

    private OwnerLease NewLease(string ownerIdentity, long epoch) =>
        new(ownerIdentity, Guid.NewGuid().ToString("N"), _utcNow().Add(_ownerLeaseDuration), epoch);

    private bool HasCurrentUnexpiredFence(Envelope envelope, OwnerFence? ownerFence) =>
        ownerFence is not null &&
        envelope.Owner is not null &&
        envelope.Owner.ExpiresUtc > _utcNow() &&
        envelope.Owner.Epoch == ownerFence.Epoch &&
        string.Equals(envelope.Owner.LeaseToken, ownerFence.LeaseToken, StringComparison.Ordinal);

    private OwnerLeaseChangeOutcome InspectFence(Envelope? envelope, OwnerFence ownerFence)
    {
        if (envelope is null)
        {
            return OwnerLeaseChangeOutcome.OperationNotFound;
        }
        if (envelope.Owner is null)
        {
            return OwnerLeaseChangeOutcome.NoOwner;
        }
        if (envelope.Owner.Epoch != ownerFence.Epoch ||
            !string.Equals(envelope.Owner.LeaseToken, ownerFence.LeaseToken, StringComparison.Ordinal))
        {
            return OwnerLeaseChangeOutcome.FenceMismatch;
        }
        return envelope.Owner.ExpiresUtc > _utcNow()
            ? OwnerLeaseChangeOutcome.Succeeded
            : OwnerLeaseChangeOutcome.LeaseExpired;
    }

    private static bool AttestationMatchesStage(DerivationStage stage, RecoveryAttestation attestation) =>
        stage < DerivationStage.Build
            ? attestation is PreBuildNoExecutorAttestation or ExecutorConfirmedExitedAttestation
            : attestation is ExecutorConfirmedExitedAttestation;

    private string PathFor(OperationId operationId) =>
        FileStoreOperations.Resolve(_root, "operations", operationId.Value.ToString("D") + ".json");

    private ValueTask<FileStream> LockAsync(OperationId operationId, CancellationToken cancellationToken) =>
        FileStoreOperations.AcquireLockAsync(
            FileStoreOperations.Resolve(_root, "locks", "operation-" + operationId.Value.ToString("D") + ".lock"),
            cancellationToken);

    private static Envelope ValidateEnvelope(Envelope envelope)
    {
        if (envelope.Snapshot.OperationId.Value == Guid.Empty ||
            envelope.LastOwnerEpoch < (envelope.Owner?.Epoch ?? 0) ||
            envelope.PendingOutbox is null ||
            envelope.PendingOutbox.Any(item =>
                item.OperationKind != OperationKind.Derivation ||
                !string.Equals(item.OperationId, envelope.Snapshot.OperationId.ToString(), StringComparison.Ordinal)))
        {
            throw new InvalidDataException("Operation storage identity, owner epoch or outbox is corrupt.");
        }
        return envelope;
    }

    private static Envelope ReadListedEnvelope(string path)
    {
        var fileName = Path.GetFileNameWithoutExtension(path);
        if (!Guid.TryParseExact(fileName, "D", out var pathIdentity))
        {
            throw new InvalidDataException("Operation storage file name is not a canonical Operation identity.");
        }
        var envelope = ValidateEnvelope(FileStoreOperations.Read<Envelope>(path));
        if (envelope.Snapshot.OperationId.Value != pathIdentity)
        {
            throw new InvalidDataException("Operation storage file name and content identity disagree.");
        }
        return envelope;
    }

    private static DerivationCancelRequestResult CancelResult(
        DerivationCancelRequestOutcome outcome,
        Envelope envelope) =>
        new(outcome, new Versioned<DerivationOperationSnapshot>(envelope.Snapshot, envelope.Version));

    private static OutboxEvent CancellationOutbox(
        DerivationOperationSnapshot current,
        EventId eventId,
        DateTimeOffset requestedUtc) =>
        new(new OperationEvent(
            eventId,
            OperationKind.Derivation,
            current.OperationId.ToString(),
            current.NextEventSequence,
            "operation.cancel_requested",
            requestedUtc,
            current.Stage,
            "cancel_requested",
            null,
            null,
            [],
            null));

    private static void RequireUtc(DateTimeOffset value, string parameterName)
    {
        if (value.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Cancellation audit time must be UTC.", parameterName);
        }
    }
}
