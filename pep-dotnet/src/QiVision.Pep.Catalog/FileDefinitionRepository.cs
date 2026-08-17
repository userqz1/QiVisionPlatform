using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Catalog;

public sealed class FileDefinitionRepository : IDefinitionRepository
{
    public const string DefinitionFileName = "product-definition.json";

    private readonly string _root;

    public FileDefinitionRepository(string rootPath)
    {
        _root = CatalogPathGuard.InitializeRoot(rootPath);
    }

    public ValueTask<Page<DefinitionSummary>> ListAsync(string? filter, string? cursor, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var definitions = new List<DefinitionSummary>();
        foreach (var productDirectory in EnumerateDirectories(_root))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var productId = Path.GetFileName(productDirectory);
            try
            {
                CatalogPathGuard.ValidateProductId(productId);
            }
            catch (CatalogException exception)
            {
                throw CorruptDirectory("product", productDirectory, exception);
            }

            foreach (var versionDirectory in EnumerateDirectories(productDirectory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var productVersion = Path.GetFileName(versionDirectory);
                try
                {
                    CatalogPathGuard.ValidateVersion(productVersion);
                }
                catch (CatalogException exception)
                {
                    throw CorruptDirectory("Definition version", versionDirectory, exception);
                }

                var definitionPath = CatalogPathGuard.Resolve(_root, productId, productVersion, DefinitionFileName);
                if (!File.Exists(definitionPath))
                {
                    continue;
                }

                var opened = ReadDefinition(definitionPath);
                EnsureIdentity(opened, productId, productVersion, definitionPath);

                if (string.IsNullOrWhiteSpace(filter) ||
                    opened.Summary.ProductId.Contains(filter, StringComparison.OrdinalIgnoreCase))
                {
                    definitions.Add(opened.Summary);
                }
            }
        }

        var sorted = definitions
            .OrderBy(item => item.ProductId, StringComparer.Ordinal)
            .ThenBy(item => item.ProductVersion, StringComparer.Ordinal)
            .ToArray();
        return ValueTask.FromResult(CatalogPaging.Create(sorted, DefinitionKey, cursor));
    }

    public ValueTask<OpenedDefinition?> OpenAsync(
        string productId,
        string productVersion,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var definitionPath = DefinitionPath(productId, productVersion);
        if (!File.Exists(definitionPath))
        {
            return ValueTask.FromResult<OpenedDefinition?>(null);
        }

        var opened = ReadDefinition(definitionPath);
        EnsureIdentity(opened, productId, productVersion, definitionPath);

        return ValueTask.FromResult<OpenedDefinition?>(opened);
    }

    public async ValueTask<bool> CreateIfAbsentAsync(OpenedDefinition definition, CancellationToken cancellationToken)
    {
        var verified = DefinitionCatalog.VerifySnapshot(definition);
        var productId = verified.Summary.ProductId;
        var productVersion = verified.Summary.ProductVersion;
        var directory = DefinitionDirectory(productId, productVersion);
        Directory.CreateDirectory(directory);
        CatalogPathGuard.Resolve(_root, productId, productVersion);
        var definitionPath = Path.Combine(directory, DefinitionFileName);
        await using var writeLock = await CatalogFileOperations.AcquireLockAsync(
            Path.Combine(directory, ".definition.lock"), cancellationToken).ConfigureAwait(false);
        if (File.Exists(definitionPath))
        {
            EnsureIdentity(ReadDefinition(definitionPath), productId, productVersion, definitionPath);
            return false;
        }

        try
        {
            await CatalogFileOperations.WriteNewAsync(definitionPath, verified.SourceBytes, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (IOException) when (File.Exists(definitionPath))
        {
            return false;
        }
    }

    public async ValueTask<DefinitionConditionalSaveResult> ConditionalSaveAsync(
        string productId,
        string productVersion,
        Sha256Digest expectedSourceRevision,
        ReadOnlyMemory<byte> sourceBytes,
        CancellationToken cancellationToken)
    {
        var replacement = DefinitionCatalog.CreateSnapshot(sourceBytes);
        CatalogPathGuard.ValidateProductId(productId);
        CatalogPathGuard.ValidateVersion(productVersion);
        if (!string.Equals(replacement.Summary.ProductId, productId, StringComparison.Ordinal) ||
            !string.Equals(replacement.Summary.ProductVersion, productVersion, StringComparison.Ordinal))
        {
            throw new CatalogException(
                CatalogErrorCodes.DefinitionIdentityMismatch,
                "Conditional save cannot change the Definition identity.");
        }

        var directory = DefinitionDirectory(productId, productVersion);
        if (!Directory.Exists(directory))
        {
            return new DefinitionConditionalSaveResult(DefinitionSaveOutcome.NotFound, null);
        }

        var definitionPath = Path.Combine(directory, DefinitionFileName);
        await using var writeLock = await CatalogFileOperations.AcquireLockAsync(
            Path.Combine(directory, ".definition.lock"), cancellationToken).ConfigureAwait(false);
        if (!File.Exists(definitionPath))
        {
            return new DefinitionConditionalSaveResult(DefinitionSaveOutcome.NotFound, null);
        }

        var existing = ReadDefinition(definitionPath);
        EnsureIdentity(existing, productId, productVersion, definitionPath);
        if (existing.Summary.SourceRevision != expectedSourceRevision)
        {
            return new DefinitionConditionalSaveResult(DefinitionSaveOutcome.RevisionConflict, null);
        }

        await CatalogFileOperations.ReplaceAsync(definitionPath, replacement.SourceBytes, cancellationToken).ConfigureAwait(false);
        return new DefinitionConditionalSaveResult(
            DefinitionSaveOutcome.Saved,
            new DefinitionSaveResult(replacement.Summary.SemanticDigest, replacement.Summary.SourceRevision));
    }

    private string DefinitionPath(string productId, string productVersion)
    {
        var directory = DefinitionDirectory(productId, productVersion);
        return CatalogPathGuard.Resolve(_root, productId, productVersion, DefinitionFileName);
    }

    private string DefinitionDirectory(string productId, string productVersion)
    {
        CatalogPathGuard.ValidateProductId(productId);
        CatalogPathGuard.ValidateVersion(productVersion);
        return CatalogPathGuard.Resolve(_root, productId, productVersion);
    }

    private static OpenedDefinition ReadDefinition(string path)
    {
        CatalogPathGuard.RejectReparsePoint(path);
        try
        {
            return DefinitionCatalog.CreateSnapshot(CatalogFileOperations.ReadSnapshotBytes(path));
        }
        catch (CatalogException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new CatalogException(CatalogErrorCodes.StorageCorrupt, $"Definition cannot be read: {path}", exception);
        }
    }

    private static IEnumerable<string> EnumerateDirectories(string path) =>
        Directory.EnumerateDirectories(path).Order(StringComparer.Ordinal);

    private static CatalogException CorruptDirectory(string description, string path, CatalogException inner) =>
        new(CatalogErrorCodes.StorageCorrupt, $"Catalog contains an invalid {description} directory: {path}", inner);

    private static void EnsureIdentity(OpenedDefinition opened, string productId, string productVersion, string path)
    {
        if (!string.Equals(opened.Summary.ProductId, productId, StringComparison.Ordinal) ||
            !string.Equals(opened.Summary.ProductVersion, productVersion, StringComparison.Ordinal))
        {
            throw new CatalogException(
                CatalogErrorCodes.DefinitionIdentityMismatch,
                $"Definition path identity does not match its content: {path}");
        }
    }

    private static string DefinitionKey(DefinitionSummary item) =>
        $"{item.ProductId}\u001f{item.ProductVersion}";
}
