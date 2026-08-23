using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Testing;

public sealed class InMemoryOperationStore(
    Func<DateTimeOffset>? utcNow = null,
    TimeSpan? ownerLeaseDuration = null) : IOperationStore
{
    private sealed class Entry(DerivationOperationSnapshot snapshot)
    {
        public DerivationOperationSnapshot Snapshot { get; set; } = snapshot;
        public long Version { get; set; }
        public Dictionary<EventId, OutboxEvent> PendingOutbox { get; } = [];
        public OwnerLease? Lease { get; set; }
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<OperationId, Entry> _entries = [];
    private readonly Func<DateTimeOffset> _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    private readonly TimeSpan _ownerLeaseDuration = ownerLeaseDuration ?? TimeSpan.FromMinutes(1);
    private readonly Dictionary<OperationId, long> _lastOwnerEpochs = [];

    public ValueTask<bool> CreateIfAbsentAsync(DerivationOperationSnapshot operation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult(_entries.TryAdd(operation.OperationId, new Entry(operation)));
        }
    }

    public ValueTask<Versioned<DerivationOperationSnapshot>?> GetAsync(OperationId operationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult<Versioned<DerivationOperationSnapshot>?>(
                _entries.TryGetValue(operationId, out var entry)
                    ? new Versioned<DerivationOperationSnapshot>(entry.Snapshot, entry.Version)
                    : null);
        }
    }

    public ValueTask<Page<Versioned<DerivationOperationSnapshot>>> ListNonTerminalAsync(
        string? cursor,
        int pageSize,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        lock (_gate)
        {
            var ordered = _entries.Values
                .Where(entry => !entry.Snapshot.State.IsTerminal())
                .Select(entry => new Versioned<DerivationOperationSnapshot>(entry.Snapshot, entry.Version))
                .Where(item => cursor is null || string.CompareOrdinal(item.Value.OperationId.ToString(), cursor) > 0)
                .OrderBy(item => item.Value.OperationId.ToString(), StringComparer.Ordinal)
                .Take(checked(pageSize + 1))
                .ToArray();
            var page = ordered.Take(pageSize).ToArray();
            var next = ordered.Length > pageSize ? page[^1].Value.OperationId.ToString() : null;
            return ValueTask.FromResult(new Page<Versioned<DerivationOperationSnapshot>>(page, next));
        }
    }

    public ValueTask<Page<Versioned<DerivationOperationSnapshot>>> ListAsync(
        string? cursor,
        int pageSize,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        lock (_gate)
        {
            var ordered = _entries.Values
                .Select(entry => new Versioned<DerivationOperationSnapshot>(entry.Snapshot, entry.Version))
                .Where(item => cursor is null || string.CompareOrdinal(item.Value.OperationId.ToString(), cursor) > 0)
                .OrderBy(item => item.Value.OperationId.ToString(), StringComparer.Ordinal)
                .Take(checked(pageSize + 1))
                .ToArray();
            var page = ordered.Take(pageSize).ToArray();
            var next = ordered.Length > pageSize ? page[^1].Value.OperationId.ToString() : null;
            return ValueTask.FromResult(new Page<Versioned<DerivationOperationSnapshot>>(page, next));
        }
    }

    public ValueTask<DerivationCancelRequestResult> RequestCancellationAsync(
        OperationId operationId,
        EventId eventId,
        DateTimeOffset requestedUtc,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RequireUtc(requestedUtc, nameof(requestedUtc));
        lock (_gate)
        {
            if (!_entries.TryGetValue(operationId, out var entry))
            {
                return ValueTask.FromResult(new DerivationCancelRequestResult(
                    DerivationCancelRequestOutcome.OperationNotFound,
                    null));
            }

            if (entry.Snapshot.State.IsTerminal())
            {
                return ValueTask.FromResult(CancelResult(DerivationCancelRequestOutcome.AlreadyTerminal, entry));
            }

            if (entry.Snapshot.State == DerivationState.CancelRequested)
            {
                return ValueTask.FromResult(CancelResult(DerivationCancelRequestOutcome.AlreadyRequested, entry));
            }

            if (entry.Snapshot.State == DerivationState.Running &&
                entry.Snapshot.Stage == DerivationStage.FinalizeRecord)
            {
                return ValueTask.FromResult(CancelResult(DerivationCancelRequestOutcome.SuccessCommitStarted, entry));
            }

            if (entry.Snapshot.State is not (DerivationState.Queued or DerivationState.Running))
            {
                throw new InvalidOperationException("Only queued or running derivations can accept cancellation.");
            }
            if (entry.PendingOutbox.ContainsKey(eventId))
            {
                throw new InvalidOperationException($"Event ID '{eventId}' is already used by this Operation.");
            }

            var now = _utcNow();
            var current = entry.Snapshot;
            var replacement = current with
            {
                State = DerivationState.CancelRequested,
                CancelRequested = true,
                NextEventSequence = checked(current.NextEventSequence + 1),
                UpdatedUtc = now
            };
            var outbox = CancellationOutbox(current, eventId, requestedUtc);
            entry.Snapshot = replacement;
            entry.Version++;
            entry.PendingOutbox.Add(eventId, outbox);
            return ValueTask.FromResult(CancelResult(DerivationCancelRequestOutcome.Requested, entry));
        }
    }

    public ValueTask<bool> CompareExchangeWithOutboxAsync(
        OperationId operationId,
        long expectedVersion,
        DerivationOperationSnapshot replacement,
        OutboxEvent outboxEvent,
        OwnerFence? ownerFence,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_entries.TryGetValue(operationId, out var entry) || entry.Version != expectedVersion)
            {
                return ValueTask.FromResult(false);
            }

            var ownerlessBootstrap = entry.Snapshot.State == DerivationState.Initializing &&
                                     replacement.State == DerivationState.Queued &&
                                     replacement.Stage == DerivationStage.Initialize &&
                                     entry.Lease is null &&
                                     _lastOwnerEpochs.GetValueOrDefault(operationId) == 0;
            if (!ownerlessBootstrap && !HasCurrentUnexpiredFence(entry, ownerFence))
            {
                return ValueTask.FromResult(false);
            }

            if (!OperationStateMachine.CanTransition(entry.Snapshot.State, replacement.State))
            {
                return ValueTask.FromResult(false);
            }

            if (replacement.OperationId != operationId ||
                replacement.BuildRecordId != entry.Snapshot.BuildRecordId ||
                !string.Equals(replacement.RequestDigest, entry.Snapshot.RequestDigest, StringComparison.Ordinal) ||
                replacement.Stage < entry.Snapshot.Stage ||
                replacement.NextEventSequence != checked(entry.Snapshot.NextEventSequence + 1) ||
                outboxEvent.OperationKind != OperationKind.Derivation ||
                !string.Equals(outboxEvent.OperationId, operationId.ToString(), StringComparison.Ordinal) ||
                outboxEvent.Sequence != entry.Snapshot.NextEventSequence)
            {
                return ValueTask.FromResult(false);
            }

            entry.Snapshot = replacement;
            entry.Version++;
            entry.PendingOutbox.Add(outboxEvent.EventId, outboxEvent);
            return ValueTask.FromResult(true);
        }
    }

    public ValueTask<OwnerLeaseObservation?> GetOwnerAsync(OperationId operationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_entries.TryGetValue(operationId, out var entry) || entry.Lease is null)
            {
                return ValueTask.FromResult<OwnerLeaseObservation?>(null);
            }

            return ValueTask.FromResult<OwnerLeaseObservation?>(new OwnerLeaseObservation(
                entry.Lease.OwnerIdentity,
                entry.Lease.ExpiresUtc,
                entry.Lease.Epoch));
        }
    }

    public ValueTask<OwnerLease?> TryAcquireOwnerAsync(OperationId operationId, string ownerIdentity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_entries.TryGetValue(operationId, out var entry) || entry.Lease is not null)
            {
                return ValueTask.FromResult<OwnerLease?>(null);
            }

            var epoch = _lastOwnerEpochs.GetValueOrDefault(operationId) + 1;
            _lastOwnerEpochs[operationId] = epoch;
            entry.Lease = NewLease(ownerIdentity, epoch);
            return ValueTask.FromResult<OwnerLease?>(entry.Lease);
        }
    }

    public ValueTask<OwnerLease?> TryTakeoverExpiredOwnerAsync(
        OperationId operationId,
        long expectedOwnerEpoch,
        string newOwnerIdentity,
        RecoveryAttestation attestation,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(newOwnerIdentity);
        ArgumentNullException.ThrowIfNull(attestation);
        lock (_gate)
        {
            if (!_entries.TryGetValue(operationId, out var entry) ||
                entry.Lease is null ||
                entry.Lease.Epoch != expectedOwnerEpoch ||
                entry.Lease.ExpiresUtc > _utcNow() ||
                entry.Version != attestation.ObservedOperationVersion ||
                entry.Snapshot.State.IsTerminal() ||
                !AttestationMatchesStage(entry.Snapshot.Stage, attestation))
            {
                return ValueTask.FromResult<OwnerLease?>(null);
            }

            var epoch = checked(entry.Lease.Epoch + 1);
            _lastOwnerEpochs[operationId] = epoch;
            entry.Lease = NewLease(newOwnerIdentity, epoch);
            return ValueTask.FromResult<OwnerLease?>(entry.Lease);
        }
    }

    public ValueTask<OwnerLeaseChangeResult> RenewOwnerAsync(
        OperationId operationId,
        OwnerFence ownerFence,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var status = InspectFence(operationId, ownerFence, out var entry);
            if (status != OwnerLeaseChangeOutcome.Succeeded)
            {
                return ValueTask.FromResult(new OwnerLeaseChangeResult(status));
            }

            entry!.Lease = entry.Lease! with { ExpiresUtc = _utcNow().Add(_ownerLeaseDuration) };
            return ValueTask.FromResult(new OwnerLeaseChangeResult(OwnerLeaseChangeOutcome.Succeeded, entry.Lease));
        }
    }

    public ValueTask<OwnerLeaseChangeResult> ReleaseOwnerAsync(
        OperationId operationId,
        OwnerFence ownerFence,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var status = InspectFence(operationId, ownerFence, out var entry);
            if (status != OwnerLeaseChangeOutcome.Succeeded)
            {
                return ValueTask.FromResult(new OwnerLeaseChangeResult(status));
            }

            entry!.Lease = null;
            return ValueTask.FromResult(new OwnerLeaseChangeResult(OwnerLeaseChangeOutcome.Succeeded));
        }
    }

    public ValueTask<IReadOnlyList<OutboxEvent>> ReadPendingOutboxAsync(OperationId operationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            IReadOnlyList<OutboxEvent> result = _entries.TryGetValue(operationId, out var entry)
                ? entry.PendingOutbox.Values.OrderBy(item => item.Sequence).ToArray()
                : [];
            return ValueTask.FromResult(result);
        }
    }

    public ValueTask<bool> AcknowledgeOutboxAsync(OperationId operationId, EventId eventId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult(
                _entries.TryGetValue(operationId, out var entry) && entry.PendingOutbox.Remove(eventId));
        }
    }

    private OwnerLease NewLease(string ownerIdentity, long epoch) =>
        new(ownerIdentity, Guid.NewGuid().ToString("N"), _utcNow().Add(_ownerLeaseDuration), epoch);

    private bool HasCurrentUnexpiredFence(Entry entry, OwnerFence? ownerFence) =>
        ownerFence is not null &&
        entry.Lease is not null &&
        entry.Lease.ExpiresUtc > _utcNow() &&
        string.Equals(entry.Lease.LeaseToken, ownerFence.LeaseToken, StringComparison.Ordinal) &&
        entry.Lease.Epoch == ownerFence.Epoch;

    private OwnerLeaseChangeOutcome InspectFence(OperationId operationId, OwnerFence ownerFence, out Entry? entry)
    {
        if (!_entries.TryGetValue(operationId, out entry))
        {
            return OwnerLeaseChangeOutcome.OperationNotFound;
        }
        if (entry.Lease is null)
        {
            return OwnerLeaseChangeOutcome.NoOwner;
        }
        if (!string.Equals(entry.Lease.LeaseToken, ownerFence.LeaseToken, StringComparison.Ordinal) ||
            entry.Lease.Epoch != ownerFence.Epoch)
        {
            return OwnerLeaseChangeOutcome.FenceMismatch;
        }
        return entry.Lease.ExpiresUtc > _utcNow()
            ? OwnerLeaseChangeOutcome.Succeeded
            : OwnerLeaseChangeOutcome.LeaseExpired;
    }

    private static bool AttestationMatchesStage(DerivationStage stage, RecoveryAttestation attestation) =>
        stage < DerivationStage.Build
            ? attestation is PreBuildNoExecutorAttestation or ExecutorConfirmedExitedAttestation
            : attestation is ExecutorConfirmedExitedAttestation;

    private static DerivationCancelRequestResult CancelResult(
        DerivationCancelRequestOutcome outcome,
        Entry entry) =>
        new(outcome, new Versioned<DerivationOperationSnapshot>(entry.Snapshot, entry.Version));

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
