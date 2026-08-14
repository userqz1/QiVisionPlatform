using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Storage;

public sealed class FileStagingArtifactStore : IStagingArtifactStore
{
    private sealed record ScopeEnvelope(string OperationId, string? QuarantineReason);

    private sealed record ArtifactEnvelope(
        string OperationId,
        string RelativePath,
        string ArtifactId,
        string MediaType,
        string Digest);

    private readonly string _root;

    public FileStagingArtifactStore(string rootPath)
    {
        _root = FileStoreOperations.InitializeRoot(rootPath);
    }

    public async ValueTask<bool> PutImmutableAsync(
        OperationId operationId,
        BuildOutputRef reference,
        ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken)
    {
        _ = new StagedArtifactContent(reference, bytes);
        await using var writeLock = await LockAsync(operationId, cancellationToken).ConfigureAwait(false);
        var scope = await GetOrCreateScopeAsync(operationId, cancellationToken).ConfigureAwait(false);
        RejectQuarantined(scope);

        var directory = ArtifactDirectory(operationId, reference.RelativePath);
        if (Directory.Exists(directory))
        {
            var existing = ReadArtifact(operationId, reference.RelativePath, directory);
            if (existing.Reference != reference || !existing.Bytes.Span.SequenceEqual(bytes.Span))
            {
                throw new InvalidOperationException("A staging artifact path cannot be rebound to different content.");
            }
            return false;
        }

        var artifactsRoot = ArtifactsDirectory(operationId);
        Directory.CreateDirectory(artifactsRoot);
        FileStoreOperations.RejectReparsePoint(artifactsRoot);
        var pending = directory + ".pending-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(pending);
        try
        {
            var envelope = new ArtifactEnvelope(
                operationId.ToString(),
                reference.RelativePath.Value,
                reference.Artifact.ArtifactId,
                reference.Artifact.MediaType,
                reference.Artifact.Digest.Tagged);
            await FileStoreOperations.WriteNewAsync(
                Path.Combine(pending, "artifact.bin"),
                bytes,
                cancellationToken).ConfigureAwait(false);
            await FileStoreOperations.WriteNewAsync(
                Path.Combine(pending, "artifact.json"),
                FileStoreOperations.Serialize(envelope),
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
        return true;
    }

    public async ValueTask<StagedArtifactContent?> ReadVerifiedAsync(
        OperationId operationId,
        CanonicalRelativePath relativePath,
        CancellationToken cancellationToken)
    {
        await using var readLock = await LockAsync(operationId, cancellationToken).ConfigureAwait(false);
        var scope = ReadScopeOrNull(operationId);
        if (scope is null)
        {
            return null;
        }
        RejectQuarantined(scope);

        var directory = ArtifactDirectory(operationId, relativePath);
        return Directory.Exists(directory) ? ReadArtifact(operationId, relativePath, directory) : null;
    }

    public async ValueTask<IReadOnlyList<BuildOutputRef>> ListAsync(
        OperationId operationId,
        CancellationToken cancellationToken)
    {
        await using var readLock = await LockAsync(operationId, cancellationToken).ConfigureAwait(false);
        var scope = ReadScopeOrNull(operationId);
        if (scope is null)
        {
            return [];
        }
        RejectQuarantined(scope);

        var artifactsRoot = ArtifactsDirectory(operationId);
        if (!Directory.Exists(artifactsRoot))
        {
            return [];
        }
        FileStoreOperations.RejectReparsePoint(artifactsRoot);
        return Directory.EnumerateDirectories(artifactsRoot)
            .Where(path => !Path.GetFileName(path).Contains(".pending-", StringComparison.Ordinal))
            .Select(path => ReadArtifactDirectory(operationId, path))
            .Select(content => content.Reference)
            .OrderBy(reference => reference.RelativePath.Value, StringComparer.Ordinal)
            .ToArray();
    }

    public async ValueTask<bool> QuarantineAsync(
        OperationId operationId,
        string reasonCode,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);
        await using var writeLock = await LockAsync(operationId, cancellationToken).ConfigureAwait(false);
        var scope = await GetOrCreateScopeAsync(operationId, cancellationToken).ConfigureAwait(false);
        if (scope.QuarantineReason is not null)
        {
            return string.Equals(scope.QuarantineReason, reasonCode, StringComparison.Ordinal);
        }

        scope = scope with { QuarantineReason = reasonCode };
        await FileStoreOperations.ReplaceAsync(
            ScopePath(operationId),
            FileStoreOperations.Serialize(scope),
            cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async ValueTask<ScopeEnvelope> GetOrCreateScopeAsync(
        OperationId operationId,
        CancellationToken cancellationToken)
    {
        var existing = ReadScopeOrNull(operationId);
        if (existing is not null)
        {
            return existing;
        }

        var scopeDirectory = ScopeDirectory(operationId);
        Directory.CreateDirectory(scopeDirectory);
        FileStoreOperations.RejectReparsePoint(scopeDirectory);
        var created = new ScopeEnvelope(operationId.ToString(), null);
        await FileStoreOperations.WriteNewAsync(
            ScopePath(operationId),
            FileStoreOperations.Serialize(created),
            cancellationToken).ConfigureAwait(false);
        return created;
    }

    private ScopeEnvelope? ReadScopeOrNull(OperationId operationId)
    {
        var directory = ScopeDirectory(operationId);
        if (Directory.Exists(directory))
        {
            FileStoreOperations.RejectReparsePoint(directory);
        }
        var path = ScopePath(operationId);
        if (!File.Exists(path))
        {
            return null;
        }
        var scope = FileStoreOperations.Read<ScopeEnvelope>(path);
        if (!string.Equals(scope.OperationId, operationId.ToString(), StringComparison.Ordinal))
        {
            throw new InvalidDataException("Staging scope identity does not match its storage path.");
        }
        return scope;
    }

    private StagedArtifactContent ReadArtifact(
        OperationId operationId,
        CanonicalRelativePath relativePath,
        string directory)
    {
        var content = ReadArtifactDirectory(operationId, directory);
        if (content.Reference.RelativePath != relativePath)
        {
            throw new InvalidDataException("Staging artifact path identity does not match its storage key.");
        }
        return content;
    }

    private StagedArtifactContent ReadArtifactDirectory(OperationId operationId, string directory)
    {
        try
        {
            FileStoreOperations.RejectReparsePoint(directory);
            var envelope = FileStoreOperations.Read<ArtifactEnvelope>(Path.Combine(directory, "artifact.json"));
            if (!string.Equals(envelope.OperationId, operationId.ToString(), StringComparison.Ordinal))
            {
                throw new InvalidDataException("Staging artifact operation identity does not match its scope.");
            }
            var reference = new BuildOutputRef(
                new CanonicalRelativePath(envelope.RelativePath),
                new ArtifactRef(envelope.ArtifactId, envelope.MediaType, new Sha256Digest(envelope.Digest)));
            var expectedDirectory = ArtifactDirectory(operationId, reference.RelativePath);
            if (!string.Equals(
                    Path.GetFullPath(directory),
                    expectedDirectory,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            {
                throw new InvalidDataException("Staging artifact directory does not match its relative path identity.");
            }
            var bytes = FileStoreOperations.ReadBytes(Path.Combine(directory, "artifact.bin"));
            return new StagedArtifactContent(reference, bytes);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("Staging artifact metadata or bytes failed integrity validation.", exception);
        }
    }

    private static void RejectQuarantined(ScopeEnvelope scope)
    {
        if (scope.QuarantineReason is not null)
        {
            throw new InvalidOperationException("A quarantined staging scope cannot be consumed or modified.");
        }
    }

    private string ScopeDirectory(OperationId operationId) =>
        FileStoreOperations.Resolve(_root, "scopes", operationId.Value.ToString("D"));

    private string ScopePath(OperationId operationId) =>
        FileStoreOperations.Resolve(ScopeDirectory(operationId), "scope.json");

    private string ArtifactsDirectory(OperationId operationId) =>
        FileStoreOperations.Resolve(ScopeDirectory(operationId), "artifacts");

    private string ArtifactDirectory(OperationId operationId, CanonicalRelativePath relativePath) =>
        FileStoreOperations.Resolve(ArtifactsDirectory(operationId), FileStoreOperations.Key(relativePath.Value));

    private ValueTask<FileStream> LockAsync(OperationId operationId, CancellationToken cancellationToken) =>
        FileStoreOperations.AcquireLockAsync(
            FileStoreOperations.Resolve(_root, "locks", "staging-" + operationId.Value.ToString("D") + ".lock"),
            cancellationToken);
}
