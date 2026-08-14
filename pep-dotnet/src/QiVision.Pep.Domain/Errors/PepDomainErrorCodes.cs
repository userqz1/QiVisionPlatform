namespace QiVision.Pep.Domain.Errors;

public static class PepDomainErrorCodes
{
    public const string CanonicalDuplicateKey = "PEP.CANONICAL.DUPLICATE_KEY";
    public const string CanonicalInvalidUnicode = "PEP.CANONICAL.INVALID_UNICODE";
    public const string CanonicalNonIntegerNumber = "PEP.CANONICAL.NON_INTEGER_NUMBER";
    public const string CanonicalUnsafeInteger = "PEP.CANONICAL.UNSAFE_INTEGER";
    public const string CanonicalUnsupportedJsonKind = "PEP.CANONICAL.UNSUPPORTED_JSON_KIND";
    public const string PayloadInvalidPath = "PEP.PAYLOAD.INVALID_PATH";
    public const string PayloadPathConflict = "PEP.PAYLOAD.PATH_CONFLICT";
    public const string SchemaCapabilities = "PEP.SCHEMA.CAPABILITIES";
    public const string SchemaEmpty = "PEP.SCHEMA.EMPTY";
    public const string SchemaExtensionRange = "PEP.SCHEMA.EXTENSION_RANGE";
    public const string SchemaId = "PEP.SCHEMA.ID";
    public const string SchemaInvalid = "PEP.SCHEMA.INVALID";
    public const string SchemaRequired = "PEP.SCHEMA.REQUIRED";
    public const string SchemaSemVer = "PEP.SCHEMA.SEMVER";
    public const string SchemaVersion = "PEP.SCHEMA.VERSION";

    public static IReadOnlySet<string> All { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        CanonicalDuplicateKey,
        CanonicalInvalidUnicode,
        CanonicalNonIntegerNumber,
        CanonicalUnsafeInteger,
        CanonicalUnsupportedJsonKind,
        PayloadInvalidPath,
        PayloadPathConflict,
        SchemaCapabilities,
        SchemaEmpty,
        SchemaExtensionRange,
        SchemaId,
        SchemaInvalid,
        SchemaRequired,
        SchemaSemVer,
        SchemaVersion
    };
}
