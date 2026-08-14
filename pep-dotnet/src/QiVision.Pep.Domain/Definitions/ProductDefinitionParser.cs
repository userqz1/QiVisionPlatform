using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Errors;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Domain.Definitions;

public static partial class ProductDefinitionParser
{
    public const string SchemaVersion = "pep.product-definition/v0.1";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static ProductDefinition Parse(ReadOnlySpan<byte> utf8Json)
    {
        // Validate the identity-contract JSON invariants before binding to CLR types.
        // System.Text.Json object binding alone would otherwise accept duplicate keys
        // with a last-value-wins interpretation.
        _ = CanonicalJson.Canonicalize(utf8Json);

        ProductDefinition definition;
        try
        {
            definition = JsonSerializer.Deserialize<ProductDefinition>(utf8Json, SerializerOptions)
                ?? throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaEmpty, "Product Definition is empty.");
        }
        catch (JsonException exception)
        {
            throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaInvalid, exception.Message);
        }

        Validate(definition);
        return definition;
    }

    public static byte[] CreateSemanticProjection(ProductDefinition definition)
    {
        Validate(definition);
        var projection = new ProductDefinition
        {
            Schema = definition.Schema,
            Identity = definition.Identity,
            PlatformRelease = definition.PlatformRelease,
            Capabilities = definition.Capabilities.Order(StringComparer.Ordinal).ToArray(),
            Extensions = definition.Extensions
                .OrderBy(extension => extension.ExtensionId, StringComparer.Ordinal)
                .ThenBy(extension => extension.VersionRange, StringComparer.Ordinal)
                .ToArray(),
            Template = definition.Template,
            Brand = definition.Brand,
            Licensing = new LicensingDefinition
            {
                FeatureMap = new SortedDictionary<string, string>(
                    definition.Licensing.FeatureMap.ToDictionary(static pair => pair.Key, static pair => pair.Value),
                    StringComparer.Ordinal)
            }
        };

        return CanonicalJson.Serialize(projection, SerializerOptions);
    }

    public static Sha256Digest ComputeSemanticDigest(ProductDefinition definition) =>
        Sha256Digest.Compute(CreateSemanticProjection(definition));

    private static void Validate(ProductDefinition definition)
    {
        if (!string.Equals(definition.Schema, SchemaVersion, StringComparison.Ordinal))
        {
            throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaVersion, $"Expected schema {SchemaVersion}.");
        }

        ValidateId(definition.Identity.ProductId, nameof(definition.Identity.ProductId));
        ValidateId(definition.Identity.Family, nameof(definition.Identity.Family));
        ValidateId(definition.Identity.OwnerTeam, nameof(definition.Identity.OwnerTeam));
        ValidateSemVer(definition.Identity.ProductVersion);
        ValidateId(definition.Template, nameof(definition.Template));
        ValidateId(definition.Brand, nameof(definition.Brand));

        if (string.IsNullOrWhiteSpace(definition.Identity.DisplayName) ||
            string.IsNullOrWhiteSpace(definition.PlatformRelease.CompatibilityRange))
        {
            throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaRequired, "Display name and release compatibility range are required.");
        }

        if (definition.Capabilities.Count == 0 || definition.Capabilities.Distinct(StringComparer.Ordinal).Count() != definition.Capabilities.Count)
        {
            throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaCapabilities, "Capabilities must be non-empty and unique.");
        }

        foreach (var capability in definition.Capabilities)
        {
            ValidateId(capability, "capability");
        }

        foreach (var extension in definition.Extensions)
        {
            ValidateId(extension.ExtensionId, nameof(extension.ExtensionId));
            if (string.IsNullOrWhiteSpace(extension.VersionRange))
            {
                throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaExtensionRange, "Extension version range is required.");
            }
        }

        foreach (var (featureOwner, feature) in definition.Licensing.FeatureMap)
        {
            ValidateId(featureOwner, "feature owner");
            ValidateId(feature, "feature");
        }
    }

    private static void ValidateId(string value, string field)
    {
        if (!DottedIdPattern().IsMatch(value))
        {
            throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaId, $"Invalid {field}: {value}");
        }
    }

    private static void ValidateSemVer(string value)
    {
        if (!SemVerPattern().IsMatch(value))
        {
            throw new PepCanonicalizationException(PepDomainErrorCodes.SchemaSemVer, $"Invalid semantic version: {value}");
        }
    }

    [GeneratedRegex("^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex DottedIdPattern();

    [GeneratedRegex("^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z.-]+)?(?:\\+[0-9A-Za-z.-]+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex SemVerPattern();
}
