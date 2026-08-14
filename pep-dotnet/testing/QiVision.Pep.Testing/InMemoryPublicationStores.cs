using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Testing;

public sealed class InMemoryCandidateStore : ICandidateStore
{
    private sealed record Entry(CandidateSnapshot Snapshot, byte[] DistributionBytes);

    private readonly Lock _gate = new();
    private readonly Dictionary<CandidateId, Entry> _entries = [];

    public ValueTask<CandidateSnapshot> SealAsync(
        CandidateSnapshot candidate,
        ReadOnlyMemory<byte> distributionBytes,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (candidate.StorageState != CandidateStorageState.Sealed)
        {
            throw new ArgumentException("CandidateStore only exposes a Candidate after it is sealed.", nameof(candidate));
        }

        lock (_gate)
        {
            if (_entries.TryGetValue(candidate.CandidateId, out var existing))
            {
                if (existing.Snapshot != candidate || !existing.DistributionBytes.AsSpan().SequenceEqual(distributionBytes.Span))
                {
                    throw new InvalidOperationException("Candidate identity is immutable and cannot be overwritten.");
                }

                return ValueTask.FromResult(existing.Snapshot);
            }

            _entries.Add(candidate.CandidateId, new Entry(candidate, distributionBytes.ToArray()));
            return ValueTask.FromResult(candidate);
        }
    }

    public ValueTask<CandidateSnapshot?> GetAsync(CandidateId candidateId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult<CandidateSnapshot?>(
                _entries.TryGetValue(candidateId, out var entry) ? entry.Snapshot : null);
        }
    }

    public ValueTask<CandidateContentReadResult> ReadSealedContentAsync(
        CandidateId candidateId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_entries.TryGetValue(candidateId, out var entry))
            {
                return ValueTask.FromResult(new CandidateContentReadResult(CandidateContentReadOutcome.NotFound, null));
            }

            if (entry.Snapshot.StorageState != CandidateStorageState.Sealed)
            {
                return ValueTask.FromResult(new CandidateContentReadResult(CandidateContentReadOutcome.NotSealed, null));
            }

            return ValueTask.FromResult(new CandidateContentReadResult(
                CandidateContentReadOutcome.Available,
                new SealedCandidateContent(entry.Snapshot, entry.DistributionBytes)));
        }
    }

    public ValueTask<bool> QuarantineAsync(CandidateId candidateId, string reasonCode, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);
        lock (_gate)
        {
            if (!_entries.TryGetValue(candidateId, out var entry))
            {
                return ValueTask.FromResult(false);
            }

            if (entry.Snapshot.StorageState == CandidateStorageState.Quarantined)
            {
                return ValueTask.FromResult(true);
            }

            if (!OperationStateMachine.CanTransition(entry.Snapshot.StorageState, CandidateStorageState.Quarantined))
            {
                return ValueTask.FromResult(false);
            }

            _entries[candidateId] = entry with
            {
                Snapshot = entry.Snapshot with { StorageState = CandidateStorageState.Quarantined }
            };
            return ValueTask.FromResult(true);
        }
    }
}

public sealed class InMemoryReleaseRepository(
    Func<DateTimeOffset>? utcNow = null,
    TimeSpan? writerLeaseDuration = null) : IReleaseRepository
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, PublicationBinding> _bindings = new(StringComparer.Ordinal);
    private OwnerLease? _writer;
    private long _lastWriterEpoch;
    private long _nextBindingVersion = 1;
    private readonly Func<DateTimeOffset> _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    private readonly TimeSpan _writerLeaseDuration = ValidateLeaseDuration(writerLeaseDuration);

    public ValueTask<OwnerLease?> TryAcquireWriterAsync(string ownerIdentity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerIdentity);
        lock (_gate)
        {
            if (_writer is not null)
            {
                return ValueTask.FromResult<OwnerLease?>(null);
            }

            _lastWriterEpoch = checked(_lastWriterEpoch + 1);
            _writer = NewWriter(ownerIdentity, _lastWriterEpoch);
            return ValueTask.FromResult<OwnerLease?>(_writer);
        }
    }

    public ValueTask<OwnerLeaseObservation?> GetWriterAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult<OwnerLeaseObservation?>(_writer is null
                ? null
                : new OwnerLeaseObservation(_writer.OwnerIdentity, _writer.ExpiresUtc, _writer.Epoch));
        }
    }

    public ValueTask<OwnerLease?> TryTakeoverExpiredWriterAsync(
        long expectedWriterEpoch,
        string newOwnerIdentity,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(newOwnerIdentity);
        lock (_gate)
        {
            if (_writer is null ||
                _writer.Epoch != expectedWriterEpoch ||
                _writer.ExpiresUtc > _utcNow())
            {
                return ValueTask.FromResult<OwnerLease?>(null);
            }

            _lastWriterEpoch = checked(Math.Max(_lastWriterEpoch, _writer.Epoch) + 1);
            _writer = NewWriter(newOwnerIdentity, _lastWriterEpoch);
            return ValueTask.FromResult<OwnerLease?>(_writer);
        }
    }

    public ValueTask<ReleaseWriterLeaseChangeResult> RenewWriterAsync(
        OwnerFence writerFence,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var failure = ValidateWriter(writerFence);
            if (failure is not null)
            {
                return ValueTask.FromResult(new ReleaseWriterLeaseChangeResult(failure.Value));
            }

            _writer = _writer! with { ExpiresUtc = _utcNow().Add(_writerLeaseDuration) };
            return ValueTask.FromResult(new ReleaseWriterLeaseChangeResult(
                ReleaseWriterLeaseChangeOutcome.Succeeded,
                _writer));
        }
    }

    public ValueTask<ReleaseWriterLeaseChangeResult> ReleaseWriterAsync(
        OwnerFence writerFence,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var failure = ValidateWriter(writerFence);
            if (failure is not null)
            {
                return ValueTask.FromResult(new ReleaseWriterLeaseChangeResult(failure.Value));
            }

            _writer = null;
            return ValueTask.FromResult(new ReleaseWriterLeaseChangeResult(ReleaseWriterLeaseChangeOutcome.Succeeded));
        }
    }

    public ValueTask<PublicationBinding?> ReadBindingAsync(string releaseKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult<PublicationBinding?>(
                _bindings.TryGetValue(releaseKey, out var binding) ? binding : null);
        }
    }

    public ValueTask<PublicationBinding> CommitBindingAsync(
        OwnerFence writerFence,
        PublicationBindingRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (ValidateWriter(writerFence) is not null)
            {
                throw new InvalidOperationException("Release writer lease is not active.");
            }

            if (_bindings.TryGetValue(request.ReleaseKey, out var existing))
            {
                if (existing.CandidateId != request.CandidateId ||
                    existing.DistributionId != request.DistributionId ||
                    existing.PublicationId != request.PublicationId)
                {
                    throw new InvalidOperationException("A release key cannot be rebound to another Candidate.");
                }

                return ValueTask.FromResult(existing);
            }

            var binding = new PublicationBinding(
                request.ReleaseKey,
                request.CandidateId,
                request.DistributionId,
                request.PublicationId,
                _utcNow(),
                _nextBindingVersion++);
            _bindings.Add(binding.ReleaseKey, binding);
            return ValueTask.FromResult(binding);
        }
    }

    public ValueTask<Page<PublicationBinding>> ListAsync(string? filter, string? cursor, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var bindings = _bindings.Values
                .Where(item => string.IsNullOrWhiteSpace(filter) || item.ReleaseKey.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item.ReleaseKey, StringComparer.Ordinal)
                .ToArray();
            return ValueTask.FromResult(new Page<PublicationBinding>(bindings, null));
        }
    }

    private OwnerLease NewWriter(string ownerIdentity, long epoch) =>
        new(ownerIdentity, Guid.NewGuid().ToString("N"), _utcNow().Add(_writerLeaseDuration), epoch);

    private static TimeSpan ValidateLeaseDuration(TimeSpan? duration)
    {
        var value = duration ?? TimeSpan.FromMinutes(1);
        if (value <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration), value, "Release writer lease duration must be positive.");
        }
        return value;
    }

    private ReleaseWriterLeaseChangeOutcome? ValidateWriter(OwnerFence writerFence)
    {
        if (_writer is null)
        {
            return ReleaseWriterLeaseChangeOutcome.NoWriter;
        }

        if (_writer.LeaseToken != writerFence.LeaseToken || _writer.Epoch != writerFence.Epoch)
        {
            return ReleaseWriterLeaseChangeOutcome.FenceMismatch;
        }

        return _writer.ExpiresUtc <= _utcNow()
            ? ReleaseWriterLeaseChangeOutcome.LeaseExpired
            : null;
    }
}
