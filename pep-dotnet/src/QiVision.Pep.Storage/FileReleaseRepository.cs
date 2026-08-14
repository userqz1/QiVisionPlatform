using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;

namespace QiVision.Pep.Storage;

public sealed class FileReleaseRepository : IReleaseRepository
{
    private sealed record Envelope(
        OwnerLease? Writer,
        long LastWriterEpoch,
        long NextBindingVersion,
        List<PublicationBinding> Bindings);

    private readonly string _root;
    private readonly string _path;
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly TimeSpan _writerLeaseDuration;

    public FileReleaseRepository(
        string rootPath,
        Func<DateTimeOffset>? utcNow = null,
        TimeSpan? writerLeaseDuration = null)
    {
        _root = FileStoreOperations.InitializeRoot(rootPath);
        _path = FileStoreOperations.Resolve(_root, "release", "repository.json");
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        _writerLeaseDuration = writerLeaseDuration ?? TimeSpan.FromMinutes(1);
        if (_writerLeaseDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(writerLeaseDuration), _writerLeaseDuration, "Release writer lease duration must be positive.");
        }
    }

    public async ValueTask<OwnerLease?> TryAcquireWriterAsync(
        string ownerIdentity,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerIdentity);
        await using var writeLock = await LockAsync(cancellationToken).ConfigureAwait(false);
        var envelope = Read();
        if (envelope.Writer is not null)
        {
            return null;
        }
        var epoch = checked(envelope.LastWriterEpoch + 1);
        var lease = NewWriter(ownerIdentity, epoch);
        envelope = envelope with { Writer = lease, LastWriterEpoch = epoch };
        await WriteAsync(envelope, cancellationToken).ConfigureAwait(false);
        return lease;
    }

    public ValueTask<OwnerLeaseObservation?> GetWriterAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var writer = Read().Writer;
        return ValueTask.FromResult<OwnerLeaseObservation?>(writer is null
            ? null
            : new OwnerLeaseObservation(writer.OwnerIdentity, writer.ExpiresUtc, writer.Epoch));
    }

    public async ValueTask<OwnerLease?> TryTakeoverExpiredWriterAsync(
        long expectedWriterEpoch,
        string newOwnerIdentity,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newOwnerIdentity);
        await using var writeLock = await LockAsync(cancellationToken).ConfigureAwait(false);
        var envelope = Read();
        if (envelope.Writer is null ||
            envelope.Writer.Epoch != expectedWriterEpoch ||
            envelope.Writer.ExpiresUtc > _utcNow())
        {
            return null;
        }
        var epoch = checked(Math.Max(envelope.LastWriterEpoch, envelope.Writer.Epoch) + 1);
        var lease = NewWriter(newOwnerIdentity, epoch);
        envelope = envelope with { Writer = lease, LastWriterEpoch = epoch };
        await WriteAsync(envelope, cancellationToken).ConfigureAwait(false);
        return lease;
    }

    public async ValueTask<ReleaseWriterLeaseChangeResult> RenewWriterAsync(
        OwnerFence writerFence,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(writerFence);
        await using var writeLock = await LockAsync(cancellationToken).ConfigureAwait(false);
        var envelope = Read();
        var outcome = InspectFence(envelope.Writer, writerFence);
        if (outcome != ReleaseWriterLeaseChangeOutcome.Succeeded)
        {
            return new ReleaseWriterLeaseChangeResult(outcome);
        }
        var writer = envelope.Writer! with { ExpiresUtc = _utcNow().Add(_writerLeaseDuration) };
        envelope = envelope with { Writer = writer };
        await WriteAsync(envelope, cancellationToken).ConfigureAwait(false);
        return new ReleaseWriterLeaseChangeResult(ReleaseWriterLeaseChangeOutcome.Succeeded, writer);
    }

    public async ValueTask<ReleaseWriterLeaseChangeResult> ReleaseWriterAsync(
        OwnerFence writerFence,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(writerFence);
        await using var writeLock = await LockAsync(cancellationToken).ConfigureAwait(false);
        var envelope = Read();
        var outcome = InspectFence(envelope.Writer, writerFence);
        if (outcome != ReleaseWriterLeaseChangeOutcome.Succeeded)
        {
            return new ReleaseWriterLeaseChangeResult(outcome);
        }
        envelope = envelope with { Writer = null };
        await WriteAsync(envelope, cancellationToken).ConfigureAwait(false);
        return new ReleaseWriterLeaseChangeResult(ReleaseWriterLeaseChangeOutcome.Succeeded);
    }

    public ValueTask<PublicationBinding?> ReadBindingAsync(
        string releaseKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(releaseKey);
        return ValueTask.FromResult<PublicationBinding?>(
            Read().Bindings.SingleOrDefault(item => string.Equals(item.ReleaseKey, releaseKey, StringComparison.Ordinal)));
    }

    public async ValueTask<PublicationBinding> CommitBindingAsync(
        OwnerFence writerFence,
        PublicationBindingRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(writerFence);
        ValidateRequest(request);
        await using var writeLock = await LockAsync(cancellationToken).ConfigureAwait(false);
        var envelope = Read();
        if (InspectFence(envelope.Writer, writerFence) != ReleaseWriterLeaseChangeOutcome.Succeeded)
        {
            throw new InvalidOperationException("Release writer lease is not active.");
        }

        var existing = envelope.Bindings.SingleOrDefault(item =>
            string.Equals(item.ReleaseKey, request.ReleaseKey, StringComparison.Ordinal));
        if (existing is not null)
        {
            if (existing.CandidateId != request.CandidateId ||
                existing.DistributionId != request.DistributionId ||
                existing.PublicationId != request.PublicationId)
            {
                throw new InvalidOperationException("A Release key is already bound to another publication identity.");
            }
            return existing;
        }
        if (envelope.Bindings.Any(item => item.PublicationId == request.PublicationId))
        {
            throw new InvalidOperationException("A Publication identity cannot be rebound to another Release key.");
        }

        var binding = new PublicationBinding(
            request.ReleaseKey,
            request.CandidateId,
            request.DistributionId,
            request.PublicationId,
            _utcNow(),
            envelope.NextBindingVersion);
        envelope = envelope with
        {
            NextBindingVersion = checked(envelope.NextBindingVersion + 1),
            Bindings = [.. envelope.Bindings, binding]
        };
        await WriteAsync(envelope, cancellationToken).ConfigureAwait(false);
        return binding;
    }

    public ValueTask<Page<PublicationBinding>> ListAsync(
        string? filter,
        string? cursor,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var bindings = Read().Bindings
            .Where(item => string.IsNullOrWhiteSpace(filter) || item.ReleaseKey.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .Where(item => string.IsNullOrWhiteSpace(cursor) || string.CompareOrdinal(item.ReleaseKey, cursor) > 0)
            .OrderBy(item => item.ReleaseKey, StringComparer.Ordinal)
            .ToArray();
        return ValueTask.FromResult(new Page<PublicationBinding>(bindings, null));
    }

    private Envelope Read()
    {
        if (!File.Exists(_path))
        {
            return new Envelope(null, 0, 1, []);
        }
        var envelope = FileStoreOperations.Read<Envelope>(_path);
        if (envelope.Bindings is null)
        {
            throw new InvalidDataException("Release Repository binding collection is missing.");
        }
        var maxBindingVersion = envelope.Bindings.Count == 0 ? 0 : envelope.Bindings.Max(item => item.BindingVersion);
        if (envelope.LastWriterEpoch < 0 ||
            envelope.NextBindingVersion <= 0 ||
            envelope.LastWriterEpoch < (envelope.Writer?.Epoch ?? 0) ||
            (envelope.Writer is not null &&
             (envelope.Writer.Epoch <= 0 ||
              string.IsNullOrWhiteSpace(envelope.Writer.OwnerIdentity) ||
              string.IsNullOrWhiteSpace(envelope.Writer.LeaseToken))) ||
            envelope.NextBindingVersion <= maxBindingVersion ||
            envelope.Bindings.GroupBy(item => item.ReleaseKey, StringComparer.Ordinal).Any(group => group.Count() > 1) ||
            envelope.Bindings.GroupBy(item => item.BindingVersion).Any(group => group.Count() > 1) ||
            envelope.Bindings.GroupBy(item => item.PublicationId).Any(group => group.Count() > 1) ||
            envelope.Bindings.Any(item =>
                item.BindingVersion <= 0 ||
                string.IsNullOrWhiteSpace(item.ReleaseKey) ||
                string.IsNullOrWhiteSpace(item.CandidateId.Value) ||
                string.IsNullOrWhiteSpace(item.DistributionId.Value) ||
                string.IsNullOrWhiteSpace(item.PublicationId.Value)))
        {
            throw new InvalidDataException("Release Repository writer epoch, binding identity, or version is corrupt.");
        }
        return envelope;
    }

    private async ValueTask WriteAsync(Envelope envelope, CancellationToken cancellationToken)
    {
        var bytes = FileStoreOperations.Serialize(envelope);
        if (File.Exists(_path))
        {
            await FileStoreOperations.ReplaceAsync(_path, bytes, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await FileStoreOperations.WriteNewAsync(_path, bytes, cancellationToken).ConfigureAwait(false);
        }
    }

    private OwnerLease NewWriter(string ownerIdentity, long epoch) =>
        new(ownerIdentity, Guid.NewGuid().ToString("N"), _utcNow().Add(_writerLeaseDuration), epoch);

    private ReleaseWriterLeaseChangeOutcome InspectFence(OwnerLease? writer, OwnerFence writerFence)
    {
        if (writer is null)
        {
            return ReleaseWriterLeaseChangeOutcome.NoWriter;
        }
        if (writer.Epoch != writerFence.Epoch ||
            !string.Equals(writer.LeaseToken, writerFence.LeaseToken, StringComparison.Ordinal))
        {
            return ReleaseWriterLeaseChangeOutcome.FenceMismatch;
        }
        return writer.ExpiresUtc > _utcNow()
            ? ReleaseWriterLeaseChangeOutcome.Succeeded
            : ReleaseWriterLeaseChangeOutcome.LeaseExpired;
    }

    private static void ValidateRequest(PublicationBindingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ReleaseKey);
        if (string.IsNullOrWhiteSpace(request.CandidateId.Value) ||
            string.IsNullOrWhiteSpace(request.DistributionId.Value) ||
            string.IsNullOrWhiteSpace(request.PublicationId.Value))
        {
            throw new ArgumentException("Publication binding identities are required.", nameof(request));
        }
    }

    private ValueTask<FileStream> LockAsync(CancellationToken cancellationToken) =>
        FileStoreOperations.AcquireLockAsync(
            FileStoreOperations.Resolve(_root, "locks", "release-writer.lock"),
            cancellationToken);
}
