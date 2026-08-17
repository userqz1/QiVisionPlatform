using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Catalog;

public sealed class FileAssetRepository : IAssetRepository
{
    private const string AssetExtension = ".asset";
    private readonly string _root;

    public FileAssetRepository(string rootPath)
    {
        _root = CatalogPathGuard.InitializeRoot(rootPath);
    }

    public ValueTask<Page<AssetIdentity>> EnumerateAsync(
        string kind,
        string? range,
        string? cursor,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CatalogPathGuard.ValidateAssetKind(kind);
        var versionRange = SemanticVersionRange.Parse(range);
        var kindDirectory = CatalogPathGuard.Resolve(_root, kind);
        if (!Directory.Exists(kindDirectory))
        {
            return ValueTask.FromResult(new Page<AssetIdentity>([], null));
        }

        var identities = new List<AssetIdentity>();
        foreach (var idDirectory in EnumerateDirectories(kindDirectory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var id = Path.GetFileName(idDirectory);
            ValidateStoredAssetId(id, idDirectory);
            foreach (var versionDirectory in EnumerateDirectories(idDirectory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var version = Path.GetFileName(versionDirectory);
                ValidateStoredVersion(version, versionDirectory);
                if (!versionRange.Includes(version))
                {
                    continue;
                }

                var assetFile = SingleAssetFile(versionDirectory);
                if (assetFile is null)
                {
                    continue;
                }

                var digest = DigestFromFileName(assetFile);
                VerifyFileDigest(assetFile, digest, throwOnMismatch: true);
                identities.Add(new AssetIdentity(kind, id, version, digest));
            }
        }

        var sorted = identities
            .OrderBy(item => item.Id, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ThenBy(item => item.Digest.Hex, StringComparer.Ordinal)
            .ToArray();
        return ValueTask.FromResult(CatalogPaging.Create(sorted, AssetKey, cursor));
    }

    public ValueTask<AssetSnapshot?> GetAsync(AssetIdentity identity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var directory = AssetDirectory(identity);
        if (!Directory.Exists(directory))
        {
            return ValueTask.FromResult<AssetSnapshot?>(null);
        }

        var assetFile = SingleAssetFile(directory);
        if (assetFile is null)
        {
            return ValueTask.FromResult<AssetSnapshot?>(null);
        }

        var storedDigest = DigestFromFileName(assetFile);
        if (storedDigest != identity.Digest)
        {
            return ValueTask.FromResult<AssetSnapshot?>(null);
        }

        var bytes = ReadAndVerify(assetFile, identity.Digest);
        return ValueTask.FromResult<AssetSnapshot?>(new AssetSnapshot(identity, bytes));
    }

    public async ValueTask<bool> PutImmutableAsync(AssetSnapshot asset, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ValidateIdentity(asset.Identity);
        var ownedBytes = asset.Bytes.ToArray();
        var actualDigest = Sha256Digest.Compute(ownedBytes);
        if (actualDigest != asset.Identity.Digest)
        {
            throw new CatalogException(
                CatalogErrorCodes.AssetDigestMismatch,
                $"Asset bytes do not match declared digest {asset.Identity.Digest}.");
        }

        var directory = AssetDirectory(asset.Identity);
        Directory.CreateDirectory(directory);
        CatalogPathGuard.Resolve(_root, asset.Identity.Kind, asset.Identity.Id, asset.Identity.Version);
        await using var writeLock = await CatalogFileOperations.AcquireLockAsync(
            Path.Combine(directory, ".asset.lock"), cancellationToken).ConfigureAwait(false);
        var existing = SingleAssetFile(directory);
        if (existing is not null)
        {
            var existingDigest = DigestFromFileName(existing);
            VerifyFileDigest(existing, existingDigest, throwOnMismatch: true);
            if (existingDigest == asset.Identity.Digest)
            {
                return false;
            }

            throw new CatalogException(
                CatalogErrorCodes.AssetImmutableConflict,
                $"Asset {asset.Identity.Kind}/{asset.Identity.Id}@{asset.Identity.Version} is already bound to {existingDigest}.");
        }

        var destination = Path.Combine(directory, asset.Identity.Digest.Hex + AssetExtension);
        try
        {
            await CatalogFileOperations.WriteNewAsync(destination, ownedBytes, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (IOException) when (File.Exists(destination))
        {
            VerifyFileDigest(destination, asset.Identity.Digest, throwOnMismatch: true);
            return false;
        }
    }

    public ValueTask<bool> VerifyAsync(AssetIdentity identity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var directory = AssetDirectory(identity);
        if (!Directory.Exists(directory))
        {
            return ValueTask.FromResult(false);
        }

        string? assetFile;
        try
        {
            assetFile = SingleAssetFile(directory);
        }
        catch (CatalogException)
        {
            return ValueTask.FromResult(false);
        }

        if (assetFile is null || DigestFromFileName(assetFile) != identity.Digest)
        {
            return ValueTask.FromResult(false);
        }

        return ValueTask.FromResult(VerifyFileDigest(assetFile, identity.Digest, throwOnMismatch: false));
    }

    private string AssetDirectory(AssetIdentity identity)
    {
        ValidateIdentity(identity);
        return CatalogPathGuard.Resolve(_root, identity.Kind, identity.Id, identity.Version);
    }

    private static void ValidateIdentity(AssetIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        CatalogPathGuard.ValidateAssetKind(identity.Kind);
        CatalogPathGuard.ValidateAssetId(identity.Id);
        CatalogPathGuard.ValidateVersion(identity.Version);
    }

    private static string? SingleAssetFile(string directory)
    {
        CatalogPathGuard.RejectReparsePoint(directory);
        var files = Directory.EnumerateFiles(directory, "*" + AssetExtension, SearchOption.TopDirectoryOnly)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (files.Length > 1)
        {
            throw new CatalogException(
                CatalogErrorCodes.StorageCorrupt,
                $"Immutable asset slot contains more than one payload: {directory}");
        }

        return files.SingleOrDefault();
    }

    private static Sha256Digest DigestFromFileName(string path)
    {
        CatalogPathGuard.RejectReparsePoint(path);
        var name = Path.GetFileNameWithoutExtension(path);
        try
        {
            return new Sha256Digest(name);
        }
        catch (ArgumentException exception)
        {
            throw new CatalogException(
                CatalogErrorCodes.StorageCorrupt,
                $"Asset payload filename is not a SHA-256 digest: {path}",
                exception);
        }
    }

    private static byte[] ReadAndVerify(string path, Sha256Digest expectedDigest)
    {
        try
        {
            var bytes = CatalogFileOperations.ReadSnapshotBytes(path);
            if (Sha256Digest.Compute(bytes) != expectedDigest)
            {
                throw new CatalogException(
                    CatalogErrorCodes.AssetDigestMismatch,
                    $"Stored asset bytes do not match digest {expectedDigest}: {path}");
            }

            return bytes;
        }
        catch (CatalogException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new CatalogException(CatalogErrorCodes.StorageCorrupt, $"Asset cannot be read: {path}", exception);
        }
    }

    private static bool VerifyFileDigest(string path, Sha256Digest expectedDigest, bool throwOnMismatch)
    {
        try
        {
            var matches = Sha256Digest.Compute(CatalogFileOperations.ReadSnapshotBytes(path)) == expectedDigest;
            if (!matches && throwOnMismatch)
            {
                throw new CatalogException(
                    CatalogErrorCodes.AssetDigestMismatch,
                    $"Stored asset bytes do not match digest {expectedDigest}: {path}");
            }

            return matches;
        }
        catch (CatalogException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            if (!throwOnMismatch)
            {
                return false;
            }

            throw new CatalogException(CatalogErrorCodes.StorageCorrupt, $"Asset cannot be read: {path}", exception);
        }
    }

    private static IEnumerable<string> EnumerateDirectories(string path)
    {
        CatalogPathGuard.RejectReparsePoint(path);
        return Directory.EnumerateDirectories(path).Order(StringComparer.Ordinal);
    }

    private static void ValidateStoredAssetId(string id, string path)
    {
        try
        {
            CatalogPathGuard.ValidateAssetId(id);
            CatalogPathGuard.RejectReparsePoint(path);
        }
        catch (CatalogException exception)
        {
            throw new CatalogException(CatalogErrorCodes.StorageCorrupt, $"Stored asset ID directory is invalid: {path}", exception);
        }
    }

    private static void ValidateStoredVersion(string version, string path)
    {
        try
        {
            CatalogPathGuard.ValidateVersion(version);
            CatalogPathGuard.RejectReparsePoint(path);
        }
        catch (CatalogException exception)
        {
            throw new CatalogException(CatalogErrorCodes.StorageCorrupt, $"Stored asset version directory is invalid: {path}", exception);
        }
    }

    private static string AssetKey(AssetIdentity item) =>
        $"{item.Id}\u001f{item.Version}\u001f{item.Digest.Hex}";
}
