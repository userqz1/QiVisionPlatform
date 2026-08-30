using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.ProductComposition;

namespace QiVision.Pep.ComponentCatalog;

public sealed class ProductComponentCatalog
{
    private const int PageSize = 64;
    private readonly IAssetRepository _assets;

    public ProductComponentCatalog(IAssetRepository assets) =>
        _assets = assets ?? throw new ArgumentNullException(nameof(assets));

    public async ValueTask<CatalogSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        var identities = new List<AssetIdentity>();
        foreach (var kind in ProductCatalogAssetKinds.SnapshotV2Kinds.Order(StringComparer.Ordinal))
        {
            identities.AddRange(await EnumerateAllAsync(kind, null, cancellationToken).ConfigureAwait(false));
        }
        return ProductCatalogSnapshotIdentity.Create(identities);
    }

    public async ValueTask<ProductComponentPage> ListAsync(
        string catalogSnapshotId,
        string? filter,
        string? cursor,
        CancellationToken cancellationToken)
    {
        await RequireSnapshotAsync(catalogSnapshotId, cancellationToken).ConfigureAwait(false);
        var manifests = await EnumerateAllAsync(
            ProductCatalogAssetKinds.ProductComponentManifest,
            null,
            cancellationToken).ConfigureAwait(false);
        var filtered = manifests
            .Where(item => string.IsNullOrWhiteSpace(filter) ||
                item.Id.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Id, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ThenBy(item => item.Digest.Hex, StringComparer.Ordinal)
            .ToArray();
        var offset = DecodeCursor(cursor, filtered.Length);
        var pageIdentities = filtered.Skip(offset).Take(PageSize).ToArray();
        var items = new List<ProductComponentReadBundle>(pageIdentities.Length);
        foreach (var identity in pageIdentities)
        {
            items.Add(await ReadBundleAsync(identity, cancellationToken).ConfigureAwait(false));
        }
        var next = offset + items.Count < filtered.Length ? EncodeCursor(offset + items.Count) : null;
        await RequireSnapshotAsync(catalogSnapshotId, cancellationToken).ConfigureAwait(false);
        return new ProductComponentPage(catalogSnapshotId, items, next);
    }

    public async ValueTask<ProductComponentReadBundle> ReadBundleAsync(
        AssetIdentity manifestIdentity,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(manifestIdentity.Kind, ProductCatalogAssetKinds.ProductComponentManifest, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Component bundle lookup requires a Product Component Manifest identity.");
        }
        var manifestAsset = await _assets.GetAsync(manifestIdentity, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Component Manifest {manifestIdentity.Id}@{manifestIdentity.Version} was not found.");
        var manifest = ProductCompositionContractParser.ParseComponentManifest(manifestAsset.Bytes.Span);
        var schemaIdentity = new AssetIdentity(
            ProductCatalogAssetKinds.ProductParameterSchema,
            manifest.ParameterSchema.AssetId,
            manifest.ParameterSchema.Version,
            new QiVision.Pep.Domain.Canonicalization.Sha256Digest(manifest.ParameterSchema.ContentDigest));
        var schemaAsset = await _assets.GetAsync(schemaIdentity, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("Component Manifest references a missing Parameter Schema.");
        var hint = await FindHintAsync(schemaIdentity, cancellationToken).ConfigureAwait(false);
        return new ProductComponentReadBundle(manifestAsset, schemaAsset, hint);
    }

    public async ValueTask RequireSnapshotAsync(string expected, CancellationToken cancellationToken)
    {
        var current = await GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (!string.Equals(current.SnapshotId, expected, StringComparison.Ordinal))
        {
            throw new ProductCatalogSnapshotMismatchException(expected, current.SnapshotId);
        }
    }

    public ValueTask<AssetSnapshot?> GetAssetAsync(AssetIdentity identity, CancellationToken cancellationToken) =>
        _assets.GetAsync(identity, cancellationToken);

    public ValueTask<Page<AssetIdentity>> EnumerateAsync(
        string kind,
        string? range,
        string? cursor,
        CancellationToken cancellationToken) =>
        _assets.EnumerateAsync(kind, range, cursor, cancellationToken);

    private async ValueTask<AssetSnapshot?> FindHintAsync(
        AssetIdentity schemaIdentity,
        CancellationToken cancellationToken)
    {
        AssetSnapshot? found = null;
        foreach (var identity in await EnumerateAllAsync(ProductCatalogAssetKinds.EditorHints, null, cancellationToken).ConfigureAwait(false))
        {
            var candidate = await _assets.GetAsync(identity, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException("Enumerated Editor Hints asset cannot be read.");
            var hints = ProductCompositionContractParser.ParseEditorHints(candidate.Bytes.Span);
            if (hints.TargetParameterSchema.AssetId == schemaIdentity.Id &&
                hints.TargetParameterSchema.Version == schemaIdentity.Version &&
                hints.TargetParameterSchema.ContentDigest == schemaIdentity.Digest.Tagged)
            {
                if (found is not null)
                {
                    throw new InvalidDataException("More than one Editor Hints asset targets the same Parameter Schema.");
                }
                found = candidate;
            }
        }
        return found;
    }

    private async ValueTask<IReadOnlyList<AssetIdentity>> EnumerateAllAsync(
        string kind,
        string? range,
        CancellationToken cancellationToken)
    {
        var result = new List<AssetIdentity>();
        var seenCursors = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            var page = await _assets.EnumerateAsync(kind, range, cursor, cancellationToken).ConfigureAwait(false);
            result.AddRange(page.Items);
            cursor = page.NextCursor;
            if (cursor is not null && !seenCursors.Add(cursor))
            {
                throw new InvalidDataException("Catalog paging repeated a cursor.");
            }
        } while (cursor is not null);
        return result;
    }

    private static int DecodeCursor(string? cursor, int count)
    {
        if (cursor is null) return 0;
        const string prefix = "component-offset:";
        if (!cursor.StartsWith(prefix, StringComparison.Ordinal) ||
            !int.TryParse(cursor.AsSpan(prefix.Length), out var offset) ||
            offset < 0 || offset > count)
        {
            throw new ArgumentException("Component cursor is invalid.", nameof(cursor));
        }
        return offset;
    }

    private static string EncodeCursor(int offset) => $"component-offset:{offset}";
}

public sealed class ProductCatalogSnapshotMismatchException : Exception
{
    public ProductCatalogSnapshotMismatchException(string expected, string actual)
        : base($"Product Catalog Snapshot mismatch: expected {expected}, current {actual}.")
    {
        Expected = expected;
        Actual = actual;
    }

    public string Expected { get; }
    public string Actual { get; }
}
