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
            var existing = Read(candidate.CandidateId, directory);
            if (existing != candidate || !FileStoreOperations.ReadBytes(Path.Combine(directory, "distribution.bin")).AsSpan().SequenceEqual(distributionBytes.Span))
            {
                throw new InvalidOperationException("Candidate identity is immutable and cannot be overwritten.");
            }
            return existing;
        }

        var parent = Path.GetDirectoryName(directory)!;
        Directory.CreateDirectory(parent);
        var pending = directory + ".pending-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(pending);
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(pending, "distribution.bin"), distributionBytes, cancellationToken).ConfigureAwait(false);
            await File.WriteAllBytesAsync(Path.Combine(pending, "candidate.json"), FileStoreOperations.Serialize(ToEnvelope(candidate, null)), cancellationToken).ConfigureAwait(false);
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
        return ValueTask.FromResult<CandidateSnapshot?>(Directory.Exists(directory) ? Read(candidateId, directory) : null);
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

    private CandidateSnapshot Read(CandidateId candidateId, string directory)
    {
        FileStoreOperations.RejectReparsePoint(directory);
        var envelope = FileStoreOperations.Read<CandidateEnvelope>(Path.Combine(directory, "candidate.json"));
        if (!string.Equals(envelope.CandidateId, candidateId.Value, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Candidate path identity does not match its content.");
        }
        if (!File.Exists(Path.Combine(directory, "distribution.bin")))
        {
            throw new InvalidDataException("Sealed Candidate payload is missing.");
        }
        FileStoreOperations.RejectReparsePoint(Path.Combine(directory, "distribution.bin"));
        return new CandidateSnapshot(
            new CandidateId(envelope.CandidateId),
            new DistributionId(envelope.DistributionId),
            envelope.StorageState,
            new BuildRecordId(envelope.BuildRecordId),
            new Sha256Digest(envelope.UnsignedManifestDigest),
            new Sha256Digest(envelope.PayloadManifestDigest),
            envelope.SealedUtc);
    }

    private static CandidateEnvelope ToEnvelope(CandidateSnapshot candidate, string? reason) => new(
        candidate.CandidateId.Value,
        candidate.DistributionId.Value,
        candidate.StorageState,
        candidate.BuildRecordId.Value,
        candidate.UnsignedManifestDigest.Tagged,
        candidate.PayloadManifestDigest.Tagged,
        candidate.SealedUtc,
        reason);

    private string DirectoryFor(CandidateId candidateId) =>
        FileStoreOperations.Resolve(_root, "candidates", FileStoreOperations.Key(candidateId.Value));

    private ValueTask<FileStream> LockAsync(CandidateId candidateId, CancellationToken cancellationToken) =>
        FileStoreOperations.AcquireLockAsync(
            FileStoreOperations.Resolve(_root, "locks", "candidate-" + FileStoreOperations.Key(candidateId.Value) + ".lock"),
            cancellationToken);
}
