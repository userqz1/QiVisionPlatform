namespace QiVision.Pep.Catalog;

public static class CatalogErrorCodes
{
    public const string InvalidPath = "PEP.CATALOG.INVALID_PATH";
    public const string InvalidCursor = "PEP.CATALOG.INVALID_CURSOR";
    public const string InvalidVersionRange = "PEP.CATALOG.INVALID_VERSION_RANGE";
    public const string DefinitionIntegrity = "PEP.CATALOG.DEFINITION_INTEGRITY";
    public const string DefinitionIdentityMismatch = "PEP.CATALOG.DEFINITION_IDENTITY_MISMATCH";
    public const string DefinitionNotFound = "PEP.DEFINITION.NOT_FOUND";
    public const string AssetDigestMismatch = "PEP.CATALOG.ASSET_DIGEST_MISMATCH";
    public const string AssetImmutableConflict = "PEP.CATALOG.ASSET_IMMUTABLE_CONFLICT";
    public const string StorageCorrupt = "PEP.CATALOG.STORAGE_CORRUPT";
}

public sealed class CatalogException : Exception
{
    public CatalogException(string code, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
    }

    public string Code { get; }
}
