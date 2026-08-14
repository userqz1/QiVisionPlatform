using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Storage;

public sealed class FilePlanBlobStore : IPlanBlobStore
{
    private readonly string _root;

    public FilePlanBlobStore(string rootPath)
    {
        _root = FileStoreOperations.InitializeRoot(rootPath);
    }

    public async ValueTask<PlanBlobRef> PutIfAbsentAsync(CanonicalDocument planCore, CancellationToken cancellationToken)
    {
        if (!string.Equals(planCore.Projection, ProjectionVersions.PlanCore, StringComparison.Ordinal))
        {
            throw new ArgumentException("Unexpected Plan projection.", nameof(planCore));
        }
        if (Sha256Digest.Compute(planCore.CanonicalBytes.Span) != planCore.Digest)
        {
            throw new ArgumentException("Plan bytes do not match their digest.", nameof(planCore));
        }

        var path = PathFor(planCore.Digest);
        await using var writeLock = await FileStoreOperations.AcquireLockAsync(path + ".lock", cancellationToken).ConfigureAwait(false);
        if (File.Exists(path))
        {
            if (!FileStoreOperations.ReadBytes(path).AsSpan().SequenceEqual(planCore.CanonicalBytes.Span))
            {
                throw new InvalidDataException("Plan digest collision or non-canonical bytes.");
            }
        }
        else
        {
            await FileStoreOperations.WriteNewAsync(path, planCore.CanonicalBytes, cancellationToken).ConfigureAwait(false);
        }

        return Reference(planCore.Digest);
    }

    public ValueTask<CanonicalDocument?> GetAsync(PlanBlobRef reference, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateReference(reference);
        var path = PathFor(reference.Digest);
        if (!File.Exists(path))
        {
            return ValueTask.FromResult<CanonicalDocument?>(null);
        }

        var bytes = FileStoreOperations.ReadBytes(path);
        if (Sha256Digest.Compute(bytes) != reference.Digest)
        {
            throw new InvalidDataException("Plan blob digest verification failed.");
        }
        return ValueTask.FromResult<CanonicalDocument?>(new CanonicalDocument(ProjectionVersions.PlanCore, reference.Digest, bytes));
    }

    public async ValueTask<bool> VerifyAsync(PlanBlobRef reference, CancellationToken cancellationToken) =>
        await GetAsync(reference, cancellationToken).ConfigureAwait(false) is not null;

    private string PathFor(Sha256Digest digest) => FileStoreOperations.Resolve(_root, digest.Hex + ".json");

    private static PlanBlobRef Reference(Sha256Digest digest) =>
        new($"pep://plan-blobs/{ProjectionVersions.PlanCore}/sha256/{digest.Hex}", ProjectionVersions.PlanCore, digest);

    private static void ValidateReference(PlanBlobRef reference)
    {
        var expected = Reference(reference.Digest);
        if (reference != expected)
        {
            throw new ArgumentException("Plan reference is not canonical.", nameof(reference));
        }
    }
}
