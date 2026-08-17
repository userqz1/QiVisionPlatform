using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Validator;

public static class ValidatorAssetKinds
{
    public const string PlatformRelease = "platform-release";
    public const string Capability = "capability";
    public const string Extension = "extension";
    public const string Template = "template";
    public const string Feature = "feature";
}

public static class ValidatorRuleIds
{
    public const string DefinitionShape = "PEP-VAL-001";
    public const string ForbiddenProductContent = "PEP-VAL-002";
    public const string DefinitionSnapshotIntegrity = "PEP-VAL-003";
    public const string AssetReferenceExists = "PEP-VAL-101";
    public const string AssetIntegrity = "PEP-VAL-102";
}

public sealed class ProductDefinitionValidator(IAssetRepository assets)
{
    private static readonly HashSet<string> ForbiddenPropertyNames = new(StringComparer.Ordinal)
    {
        "absolutepath",
        "apikey",
        "commitsha",
        "customerdata",
        "customerid",
        "customername",
        "deviceaddress",
        "deviceendpoint",
        "deviceip",
        "deviceuri",
        "gitcommit",
        "inspectionthreshold",
        "password",
        "privatekey",
        "processthreshold",
        "project",
        "recipe",
        "repocommit",
        "repositorycommit",
        "secret",
        "secrets",
        "threshold"
    };

    public async ValueTask<ValidationResult> ValidateAsync(
        ProductDefinition definition,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var findings = new List<ValidationFinding>();
        Sha256Digest inputSemanticDigest;
        try
        {
            // The projection digest is the analysis input identity (DR-PEP-009). The public API
            // path never reaches the catch below: OpenedDefinition validation parses first and
            // stamps the summary's own semantic digest.
            inputSemanticDigest = Sha256Digest.Compute(ProductDefinitionParser.CreateSemanticProjection(definition));
        }
        catch (PepCanonicalizationException exception)
        {
            findings.Add(new ValidationFinding(
                ValidatorRuleIds.DefinitionShape,
                "$",
                $"Product Definition is not a valid {ProductDefinitionParser.SchemaVersion} object: {exception.Message}",
                ValidationSeverity.Error));
            // A shape-invalid typed Definition has no semantic projection to digest. The result
            // still identifies its input deterministically via the empty-input digest, which can
            // never collide with the projection digest of any well-formed Definition.
            return CreateResult(Sha256Digest.Compute(ReadOnlySpan<byte>.Empty), findings);
        }

        await ValidateReferenceAsync(
            ValidatorAssetKinds.PlatformRelease,
            id: null,
            definition.PlatformRelease.CompatibilityRange,
            "$.platform_release.compat_range",
            findings,
            cancellationToken);

        for (var index = 0; index < definition.Capabilities.Count; index++)
        {
            await ValidateReferenceAsync(
                ValidatorAssetKinds.Capability,
                definition.Capabilities[index],
                range: null,
                $"$.capabilities[{index}]",
                findings,
                cancellationToken);
        }

        for (var index = 0; index < definition.Extensions.Count; index++)
        {
            var extension = definition.Extensions[index];
            await ValidateReferenceAsync(
                ValidatorAssetKinds.Extension,
                extension.ExtensionId,
                extension.VersionRange,
                $"$.extensions[{index}].extension_id",
                findings,
                cancellationToken);
        }

        await ValidateReferenceAsync(
            ValidatorAssetKinds.Template,
            definition.Template,
            range: null,
            "$.template",
            findings,
            cancellationToken);

        await ValidateReferenceAsync(
            ValidatorAssetKinds.Template,
            definition.Brand,
            range: null,
            "$.brand",
            findings,
            cancellationToken);

        foreach (var pair in definition.Licensing.FeatureMap.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            await ValidateReferenceAsync(
                ValidatorAssetKinds.Capability,
                pair.Key,
                range: null,
                FeatureMapLocation(pair.Key),
                findings,
                cancellationToken);
            await ValidateReferenceAsync(
                ValidatorAssetKinds.Feature,
                pair.Value,
                range: null,
                FeatureMapLocation(pair.Key),
                findings,
                cancellationToken);
        }

        return CreateResult(inputSemanticDigest, findings);
    }

    public async ValueTask<ValidationResult> ValidateAsync(
        OpenedDefinition openedDefinition,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(openedDefinition);

        // The result identifies the analyzed input by the OpenedDefinition's own semantic digest
        // (DR-PEP-009). A lying summary digest still yields PEP-VAL-003 integrity findings below.
        var inputSemanticDigest = openedDefinition.Summary.SemanticDigest;
        var findings = FindForbiddenProductContent(openedDefinition.SourceBytes.Span);
        ProductDefinition definition;
        try
        {
            definition = ProductDefinitionParser.Parse(openedDefinition.SourceBytes.Span);
        }
        catch (Exception exception) when (exception is PepCanonicalizationException or JsonException)
        {
            findings.Add(new ValidationFinding(
                ValidatorRuleIds.DefinitionShape,
                "$",
                $"Product Definition is not a valid {ProductDefinitionParser.SchemaVersion} document: {exception.Message}",
                ValidationSeverity.Error));
            return CreateResult(inputSemanticDigest, findings);
        }

        ValidateSnapshotIntegrity(openedDefinition, definition, findings);
        var semanticResult = await ValidateAsync(definition, cancellationToken);
        findings.AddRange(semanticResult.Findings);
        return CreateResult(inputSemanticDigest, findings);
    }

    private async ValueTask ValidateReferenceAsync(
        string kind,
        string? id,
        string? range,
        string location,
        ICollection<ValidationFinding> findings,
        CancellationToken cancellationToken)
    {
        var candidates = await FindCandidatesAsync(kind, id, range, cancellationToken);
        if (candidates.Count == 0)
        {
            var reference = id is null ? $"range '{range}'" : $"'{id}'";
            findings.Add(new ValidationFinding(
                ValidatorRuleIds.AssetReferenceExists,
                location,
                $"No {kind} asset resolves reference {reference}.",
                ValidationSeverity.Error));
            return;
        }

        foreach (var candidate in candidates)
        {
            if (await assets.VerifyAsync(candidate, cancellationToken))
            {
                return;
            }
        }

        var identityList = string.Join(", ", candidates.Select(FormatIdentity));
        findings.Add(new ValidationFinding(
            ValidatorRuleIds.AssetIntegrity,
            location,
            $"No integrity-valid {kind} asset resolves the reference; candidates: {identityList}.",
            ValidationSeverity.Error));
    }

    private async ValueTask<IReadOnlyList<AssetIdentity>> FindCandidatesAsync(
        string kind,
        string? id,
        string? range,
        CancellationToken cancellationToken)
    {
        var candidates = new HashSet<AssetIdentity>();
        var observedCursors = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;

        do
        {
            var page = await assets.EnumerateAsync(kind, range, cursor, cancellationToken);
            foreach (var item in page.Items)
            {
                if (string.Equals(item.Kind, kind, StringComparison.Ordinal) &&
                    (id is null || string.Equals(item.Id, id, StringComparison.Ordinal)))
                {
                    candidates.Add(item);
                }
            }

            cursor = page.NextCursor;
            if (cursor is not null && !observedCursors.Add(cursor))
            {
                throw new InvalidOperationException($"Asset repository repeated cursor '{cursor}' for kind '{kind}'.");
            }
        }
        while (cursor is not null);

        return candidates
            .OrderBy(static candidate => candidate.Id, StringComparer.Ordinal)
            .ThenBy(static candidate => candidate.Version, StringComparer.Ordinal)
            .ThenBy(static candidate => candidate.Digest.Hex, StringComparer.Ordinal)
            .ToArray();
    }

    private static void ValidateSnapshotIntegrity(
        OpenedDefinition openedDefinition,
        ProductDefinition definition,
        ICollection<ValidationFinding> findings)
    {
        AddDigestMismatch(
            DefinitionRevision.ComputeSourceRevision(openedDefinition.SourceBytes.Span),
            openedDefinition.Summary.SourceRevision,
            "$.summary.source_revision",
            findings);

        var semanticBytes = ProductDefinitionParser.CreateSemanticProjection(definition);
        var semanticDigest = Sha256Digest.Compute(semanticBytes);
        AddDigestMismatch(
            semanticDigest,
            openedDefinition.Summary.SemanticDigest,
            "$.summary.semantic_digest",
            findings);
        AddDigestMismatch(
            semanticDigest,
            openedDefinition.SemanticProjection.Digest,
            "$.semantic_projection.digest",
            findings);

        if (!semanticBytes.AsSpan().SequenceEqual(openedDefinition.SemanticProjection.CanonicalBytes.Span))
        {
            findings.Add(new ValidationFinding(
                ValidatorRuleIds.DefinitionSnapshotIntegrity,
                "$.semantic_projection.canonical_bytes",
                "Semantic projection bytes do not match the parsed Product Definition.",
                ValidationSeverity.Error));
        }

        if (!string.Equals(openedDefinition.SemanticProjection.Projection, ProjectionVersions.DefinitionSemantic, StringComparison.Ordinal))
        {
            findings.Add(new ValidationFinding(
                ValidatorRuleIds.DefinitionSnapshotIntegrity,
                "$.semantic_projection.projection",
                $"Semantic projection must be '{ProjectionVersions.DefinitionSemantic}'.",
                ValidationSeverity.Error));
        }

        CompareSummaryValue(openedDefinition.Summary.ProductId, definition.Identity.ProductId, "$.summary.product_id", findings);
        CompareSummaryValue(openedDefinition.Summary.ProductVersion, definition.Identity.ProductVersion, "$.summary.product_version", findings);
        CompareSummaryValue(openedDefinition.Summary.DisplayName, definition.Identity.DisplayName, "$.summary.display_name", findings);
    }

    private static void AddDigestMismatch(
        Sha256Digest actual,
        Sha256Digest claimed,
        string location,
        ICollection<ValidationFinding> findings)
    {
        if (actual == claimed)
        {
            return;
        }

        findings.Add(new ValidationFinding(
            ValidatorRuleIds.DefinitionSnapshotIntegrity,
            location,
            $"Claimed digest {claimed.Tagged} does not match computed digest {actual.Tagged}.",
            ValidationSeverity.Error));
    }

    private static void CompareSummaryValue(
        string claimed,
        string actual,
        string location,
        ICollection<ValidationFinding> findings)
    {
        if (string.Equals(claimed, actual, StringComparison.Ordinal))
        {
            return;
        }

        findings.Add(new ValidationFinding(
            ValidatorRuleIds.DefinitionSnapshotIntegrity,
            location,
            $"Summary value '{claimed}' does not match parsed value '{actual}'.",
            ValidationSeverity.Error));
    }

    private static List<ValidationFinding> FindForbiddenProductContent(ReadOnlySpan<byte> sourceBytes)
    {
        var findings = new List<ValidationFinding>();
        try
        {
            using var document = JsonDocument.Parse(sourceBytes.ToArray());
            FindForbiddenProductContent(document.RootElement, "$", findings);
        }
        catch (JsonException)
        {
            // ProductDefinitionParser reports the authoritative structural finding.
        }

        return findings;
    }

    private static void FindForbiddenProductContent(
        JsonElement element,
        string location,
        ICollection<ValidationFinding> findings)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                var propertyLocation = PropertyLocation(location, property.Name);
                if (ForbiddenPropertyNames.Contains(NormalizePropertyName(property.Name)))
                {
                    findings.Add(new ValidationFinding(
                        ValidatorRuleIds.ForbiddenProductContent,
                        propertyLocation,
                        $"Product Definition must not contain forbidden product/customer field '{property.Name}'.",
                        ValidationSeverity.Error));
                }

                FindForbiddenProductContent(property.Value, propertyLocation, findings);
            }

            return;
        }

        if (element.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var index = 0;
        foreach (var item in element.EnumerateArray())
        {
            FindForbiddenProductContent(item, $"{location}[{index}]", findings);
            index++;
        }
    }

    private static string NormalizePropertyName(string propertyName) =>
        string.Concat(propertyName.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static string PropertyLocation(string parent, string propertyName) =>
        $"{parent}[{JsonSerializer.Serialize(propertyName)}]";

    private static string FeatureMapLocation(string capabilityId) =>
        $"$.licensing.feature_map[{JsonSerializer.Serialize(capabilityId)}]";

    private static string FormatIdentity(AssetIdentity identity) =>
        $"{identity.Kind}:{identity.Id}@{identity.Version}#{identity.Digest.Tagged}";

    private static ValidationResult CreateResult(Sha256Digest inputSemanticDigest, IEnumerable<ValidationFinding> findings) =>
        new(inputSemanticDigest, findings
            .OrderBy(static finding => finding.RuleId, StringComparer.Ordinal)
            .ThenBy(static finding => finding.Location, StringComparer.Ordinal)
            .ThenBy(static finding => finding.Message, StringComparer.Ordinal)
            .ToArray());
}
