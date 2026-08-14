using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Storage;

public sealed class FileCandidateStore : ICandidateStore
{
    private sealed record CandidateEnvelope(
        string CandidateId,
        string DistributionId,
        CandidateStorageState StorageState,
        string BuildRecordId,
        string UnsignedManifestDigest,
        string PayloadManifestDigest,
        string DistributionBytesDigest,
        DateTimeOffset SealedUtc,
        string? QuarantineReason);

    private readonly string _root;

    public FileCandidateStore(string rootPath)
    {
        _root = FileStoreOperations.InitializeRoot(rootPath);
    }

    public async ValueTask<CandidateSnapshot> SealAsync(
        CandidateSnapshot candidate,
        ReadOnlyMemory<byte> distributionBytes,
        CancellationToken cancellationToken)
    {
        if (candidate.StorageState != CandidateStorageState.Sealed)
        {
            throw new ArgumentException("CandidateStore only exposes a Candidate after it is sealed.", nameof(candidate));
        }
        var directory = DirectoryFor(candidate.CandidateId);
        await using var writeLock = await LockAsync(candidate.CandidateId, cancellationToken).ConfigureAwait(false);
        if (Directory.Exists(directory))
        {
            var existing = ReadEntry(candidate.CandidateId, directory);
            if (existing.Snapshot != candidate || !existing.DistributionBytes.AsSpan().SequenceEqual(distributionBytes.Span))
            {
                throw new InvalidOperationException("Candidate identity is immutable and cannot be overwritten.");
            }
            return existing.Snapshot;
        }

        var parent = Path.GetDirectoryName(directory)!;
        Directory.CreateDirectory(parent);
        var pending = directory + ".pending-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(pending);
        try
        {
            await FileStoreOperations.WriteNewAsync(Path.Combine(pending, "distribution.bin"), distributionBytes, cancellationToken).ConfigureAwait(false);
            await FileStoreOperations.WriteNewAsync(
                Path.Combine(pending, "candidate.json"),
                FileStoreOperations.Serialize(ToEnvelope(candidate, Sha256Digest.Compute(distributionBytes.Span), null)),
                cancellationToken).ConfigureAwait(false);
            Directory.Move(pending, directory);
        }
        finally
        {
            if (Directory.Exists(pending))
            {
                Directory.Delete(pending, recursive: true);
            }
        }
        return candidate;
    }

    public ValueTask<CandidateSnapshot?> GetAsync(CandidateId candidateId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var directory = DirectoryFor(candidateId);
        return ValueTask.FromResult<CandidateSnapshot?>(Directory.Exists(directory) ? ReadEntry(candidateId, directory).Snapshot : null);
    }

    public async ValueTask<CandidateContentReadResult> ReadSealedContentAsync(
        CandidateId candidateId,
        CancellationToken cancellationToken)
    {
        var directory = DirectoryFor(candidateId);
        await using var readLock = await LockAsync(candidateId, cancellationToken).ConfigureAwait(false);
        if (!Directory.Exists(directory))
        {
            return new CandidateContentReadResult(CandidateContentReadOutcome.NotFound, null);
        }

        try
        {
            var entry = ReadEntry(candidateId, directory);
            if (entry.Snapshot.StorageState != CandidateStorageState.Sealed)
            {
                return new CandidateContentReadResult(CandidateContentReadOutcome.NotSealed, null);
            }

            return new CandidateContentReadResult(
                CandidateContentReadOutcome.Available,
                new SealedCandidateContent(entry.Snapshot, entry.DistributionBytes));
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new CandidateContentReadResult(CandidateContentReadOutcome.IntegrityFailure, null);
        }
    }

    public async ValueTask<bool> QuarantineAsync(CandidateId candidateId, string reasonCode, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);
        var directory = DirectoryFor(candidateId);
        await using var writeLock = await LockAsync(candidateId, cancellationToken).ConfigureAwait(false);
        if (!Directory.Exists(directory))
        {
            return false;
        }
        var envelopePath = Path.Combine(directory, "candidate.json");
        var envelope = FileStoreOperations.Read<CandidateEnvelope>(envelopePath);
        if (envelope.StorageState == CandidateStorageState.Quarantined)
        {
            return string.Equals(envelope.QuarantineReason, reasonCode, StringComparison.Ordinal);
        }
        if (!OperationStateMachine.CanTransition(envelope.StorageState, CandidateStorageState.Quarantined))
        {
            return false;
        }
        envelope = envelope with { StorageState = CandidateStorageState.Quarantined, QuarantineReason = reasonCode };
        await FileStoreOperations.ReplaceAsync(envelopePath, FileStoreOperations.Serialize(envelope), cancellationToken).ConfigureAwait(false);
        return true;
    }

    private (CandidateSnapshot Snapshot, byte[] DistributionBytes) ReadEntry(CandidateId candidateId, string directory)
    {
        FileStoreOperations.RejectReparsePoint(directory);
        var envelope = FileStoreOperations.Read<CandidateEnvelope>(Path.Combine(directory, "candidate.json"));
        if (!string.Equals(envelope.CandidateId, candidateId.Value, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Candidate path identity does not match its content.");
        }
        var distributionPath = Path.Combine(directory, "distribution.bin");
        if (!File.Exists(distributionPath))
        {
            throw new InvalidDataException("Sealed Candidate payload is missing.");
        }
        var distributionBytes = FileStoreOperations.ReadBytes(distributionPath);
        var expectedDigest = new Sha256Digest(envelope.DistributionBytesDigest);
        if (Sha256Digest.Compute(distributionBytes) != expectedDigest)
        {
            throw new InvalidDataException("Sealed Candidate payload digest does not match its storage envelope.");
        }
        var snapshot = new CandidateSnapshot(
            new CandidateId(envelope.CandidateId),
            new DistributionId(envelope.DistributionId),
            envelope.StorageState,
            new BuildRecordId(envelope.BuildRecordId),
            new Sha256Digest(envelope.UnsignedManifestDigest),
            new Sha256Digest(envelope.PayloadManifestDigest),
            envelope.SealedUtc);
        return (snapshot, distributionBytes);
    }

    private static CandidateEnvelope ToEnvelope(CandidateSnapshot candidate, Sha256Digest distributionBytesDigest, string? reason) => new(
        candidate.CandidateId.Value,
        candidate.DistributionId.Value,
        candidate.StorageState,
        candidate.BuildRecordId.Value,
        candidate.UnsignedManifestDigest.Tagged,
        candidate.PayloadManifestDigest.Tagged,
        distributionBytesDigest.Tagged,
        candidate.SealedUtc,
        reason);

    private string DirectoryFor(CandidateId candidateId) =>
        FileStoreOperations.Resolve(_root, "candidates", FileStoreOperations.Key(candidateId.Value));

    private ValueTask<FileStream> LockAsync(CandidateId candidateId, CancellationToken cancellationToken) =>
        FileStoreOperations.AcquireLockAsync(
            FileStoreOperations.Resolve(_root, "locks", "candidate-" + FileStoreOperations.Key(candidateId.Value) + ".lock"),
            cancellationToken);
}
