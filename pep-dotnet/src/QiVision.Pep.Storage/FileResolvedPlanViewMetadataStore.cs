using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Storage;

public sealed class FileResolvedPlanViewMetadataStore : IResolvedPlanViewMetadataStore
{
    private sealed record Envelope(ResolvedPlanViewMetadata Metadata, Sha256Digest ContentDigest);

    private readonly string _root;

    public FileResolvedPlanViewMetadataStore(string rootPath)
    {
        _root = FileStoreOperations.InitializeRoot(rootPath);
    }

    public async ValueTask<bool> PutIfAbsentAsync(
        ResolvedPlanViewMetadata metadata,
        CancellationToken cancellationToken)
    {
        var normalized = metadata with
        {
            ExplicitCapabilityIds = metadata.ExplicitCapabilityIds
                .Order(StringComparer.Ordinal)
                .ToArray()
        };
        Validate(normalized);
        var metadataBytes = FileStoreOperations.Serialize(normalized);
        var bytes = FileStoreOperations.Serialize(new Envelope(normalized, Sha256Digest.Compute(metadataBytes)));
        var path = PathFor(normalized.PlanDigest);
        await using var writeLock = await FileStoreOperations.AcquireLockAsync(
            path + ".lock",
            cancellationToken).ConfigureAwait(false);
        if (File.Exists(path))
        {
            var existing = FileStoreOperations.ReadBytes(path);
            if (!existing.AsSpan().SequenceEqual(bytes))
            {
                throw new InvalidDataException("Plan view metadata is already bound to different source semantics.");
            }
            return false;
        }

        await FileStoreOperations.WriteNewAsync(path, bytes, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public ValueTask<ResolvedPlanViewMetadata?> GetAsync(
        Sha256Digest planDigest,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = PathFor(planDigest);
        if (!File.Exists(path))
        {
            return ValueTask.FromResult<ResolvedPlanViewMetadata?>(null);
        }

        var envelope = FileStoreOperations.Read<Envelope>(path);
        var metadata = envelope.Metadata;
        Validate(metadata);
        if (metadata.PlanDigest != planDigest ||
            Sha256Digest.Compute(FileStoreOperations.Serialize(metadata)) != envelope.ContentDigest)
        {
            throw new InvalidDataException("Plan view metadata path, content digest, and Plan digest disagree.");
        }
        return ValueTask.FromResult<ResolvedPlanViewMetadata?>(metadata with
        {
            ExplicitCapabilityIds = metadata.ExplicitCapabilityIds.ToArray()
        });
    }

    private string PathFor(Sha256Digest digest) =>
        FileStoreOperations.Resolve(_root, digest.Hex + ".json");

    private static void Validate(ResolvedPlanViewMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        if (metadata.ExplicitCapabilityIds is null ||
            metadata.ExplicitCapabilityIds.Any(string.IsNullOrWhiteSpace) ||
            metadata.ExplicitCapabilityIds.Distinct(StringComparer.Ordinal).Count() != metadata.ExplicitCapabilityIds.Count ||
            !metadata.ExplicitCapabilityIds.SequenceEqual(
                metadata.ExplicitCapabilityIds.Order(StringComparer.Ordinal),
                StringComparer.Ordinal))
        {
            throw new InvalidDataException("Plan view metadata capability identities must be non-empty, unique, and Ordinal sorted.");
        }
    }
}
