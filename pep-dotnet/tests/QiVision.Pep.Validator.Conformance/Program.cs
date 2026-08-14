using System.Text.Json.Nodes;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Validator;

var scenarios = new (string Name, Func<ValueTask> Run)[]
{
    ("approved_definition_is_valid", ApprovedDefinitionIsValidAsync),
    ("all_missing_references_are_reported_in_stable_order", AllMissingReferencesAreReportedAsync),
    ("referenced_asset_integrity_is_required", ReferencedAssetIntegrityIsRequiredAsync),
    ("direct_typed_objects_reuse_pep0_shape_validation", DirectTypedObjectsReusePep0ShapeValidationAsync),
    ("unknown_and_forbidden_fields_are_rejected", UnknownAndForbiddenFieldsAreRejectedAsync),
    ("opened_definition_snapshot_integrity_is_checked", OpenedDefinitionSnapshotIntegrityIsCheckedAsync),
    ("validator_does_not_solve_dependencies", ValidatorDoesNotSolveDependenciesAsync)
};

var failures = new List<string>();
foreach (var scenario in scenarios)
{
    try
    {
        await scenario.Run();
        Console.WriteLine($"PASS {scenario.Name}");
    }
    catch (Exception exception)
    {
        failures.Add($"FAIL {scenario.Name}: {exception.Message}");
        Console.Error.WriteLine(failures[^1]);
    }
}

Console.WriteLine($"RESULT {scenarios.Length - failures.Count}/{scenarios.Length} PASS");
return failures.Count == 0 ? 0 : 1;

static async ValueTask ApprovedDefinitionIsValidAsync()
{
    var source = await ReadVectorAsync("valid", "minimal.json");
    var repository = CreateApprovedRepository(pageSize: 2, reversePages: true);
    var validator = new ProductDefinitionValidator(repository);

    var result = await validator.ValidateAsync(CreateOpenedDefinition(source));

    Equal(0, result.Findings.Count, "approved Product Definition findings");
    Contains(repository.Queries, query => query == (ValidatorAssetKinds.PlatformRelease, ">=1.0.0 <2.0.0"), "platform release range query");
    Contains(repository.Queries, query => query == (ValidatorAssetKinds.Extension, ">=0.1.0 <0.2.0"), "extension range query");
    Contains(repository.Queries, query => query == (ValidatorAssetKinds.Capability, null), "capability existence query");
}

static async ValueTask AllMissingReferencesAreReportedAsync()
{
    var source = await ReadVectorAsync("valid", "minimal.json");
    var definition = ProductDefinitionParser.Parse(source);
    var validator = new ProductDefinitionValidator(new FakeAssetRepository([]));

    var first = await validator.ValidateAsync(definition);
    var second = await validator.ValidateAsync(definition);

    Equal(9, first.Findings.Count, "complete missing-reference finding count");
    True(first.Findings.All(finding => finding.RuleId == ValidatorRuleIds.AssetReferenceExists), "all findings use the missing-reference rule");
    SequenceEqual(
        first.Findings.Select(FormatFinding),
        second.Findings.Select(FormatFinding),
        "repeated validation finding order");
    SequenceEqual(
        first.Findings.Select(FormatFinding),
        first.Findings
            .OrderBy(finding => finding.RuleId, StringComparer.Ordinal)
            .ThenBy(finding => finding.Location, StringComparer.Ordinal)
            .ThenBy(finding => finding.Message, StringComparer.Ordinal)
            .Select(FormatFinding),
        "contract sorting rule");
    Contains(first.Findings, finding => finding.Location == "$.extensions[0].extension_id", "missing extension location");
    Contains(first.Findings, finding => finding.Location == "$.licensing.feature_map[\"cap.device.acquisition.core\"]", "missing feature location");
}

static async ValueTask ReferencedAssetIntegrityIsRequiredAsync()
{
    var source = await ReadVectorAsync("valid", "minimal.json");
    var repository = CreateApprovedRepository(
        integrityFailures: [(ValidatorAssetKinds.Extension, "ext.mock.devices-panel", "0.1.0")]);
    var validator = new ProductDefinitionValidator(repository);

    var result = await validator.ValidateAsync(ProductDefinitionParser.Parse(source));

    Equal(1, result.Findings.Count, "integrity finding count");
    Equal(ValidatorRuleIds.AssetIntegrity, result.Findings[0].RuleId, "integrity rule");
    Equal("$.extensions[0].extension_id", result.Findings[0].Location, "integrity location");
    True(result.Findings[0].Message.Contains("ext.mock.devices-panel@0.1.0", StringComparison.Ordinal), "integrity evidence identity");
}

static async ValueTask DirectTypedObjectsReusePep0ShapeValidationAsync()
{
    var source = await ReadVectorAsync("valid", "minimal.json");
    var approved = ProductDefinitionParser.Parse(source);
    var invalid = new ProductDefinition
    {
        Schema = approved.Schema,
        Identity = approved.Identity,
        PlatformRelease = approved.PlatformRelease,
        Capabilities = [],
        Extensions = approved.Extensions,
        Template = approved.Template,
        Brand = approved.Brand,
        Licensing = approved.Licensing
    };
    var repository = CreateApprovedRepository();
    var validator = new ProductDefinitionValidator(repository);

    var result = await validator.ValidateAsync(invalid);

    Equal(1, result.Findings.Count, "typed shape finding count");
    Equal(ValidatorRuleIds.DefinitionShape, result.Findings[0].RuleId, "typed shape rule");
    Equal(0, repository.Queries.Count, "invalid typed object must not query Catalog");
}

static async ValueTask UnknownAndForbiddenFieldsAreRejectedAsync()
{
    var unknownSource = await ReadVectorAsync("invalid", "unknown-field.json");
    var repository = CreateApprovedRepository();
    var validator = new ProductDefinitionValidator(repository);

    var unknown = await validator.ValidateAsync(CreateUnparsedOpenedDefinition(unknownSource));
    Equal(1, unknown.Findings.Count, "unknown-field finding count");
    Equal(ValidatorRuleIds.DefinitionShape, unknown.Findings[0].RuleId, "unknown-field rule");

    var validSource = await ReadVectorAsync("valid", "minimal.json");
    var node = JsonNode.Parse(validSource)!.AsObject();
    node["device_address"] = "192.0.2.10";
    node["process_threshold"] = 42;
    node["api_key"] = "forbidden-test-value";
    node["customer_data"] = "forbidden-test-value";
    node["absolute_path"] = "C:/forbidden";
    node["repository_commit"] = "0123456789012345678901234567890123456789";
    var forbiddenSource = System.Text.Encoding.UTF8.GetBytes(node.ToJsonString());

    var forbidden = await validator.ValidateAsync(CreateUnparsedOpenedDefinition(forbiddenSource));
    Equal(7, forbidden.Findings.Count, "forbidden fields plus structural finding count");
    Equal(1, forbidden.Findings.Count(finding => finding.RuleId == ValidatorRuleIds.DefinitionShape), "forbidden document structural rejection");
    Equal(6, forbidden.Findings.Count(finding => finding.RuleId == ValidatorRuleIds.ForbiddenProductContent), "all forbidden content fields");
    Contains(forbidden.Findings, finding => finding.Location == "$[\"device_address\"]", "device address location");
    Contains(forbidden.Findings, finding => finding.Location == "$[\"process_threshold\"]", "threshold location");
    Contains(forbidden.Findings, finding => finding.Location == "$[\"api_key\"]", "secret location");
    Contains(forbidden.Findings, finding => finding.Location == "$[\"customer_data\"]", "customer data location");
    Contains(forbidden.Findings, finding => finding.Location == "$[\"absolute_path\"]", "absolute path location");
    Contains(forbidden.Findings, finding => finding.Location == "$[\"repository_commit\"]", "repository commit location");
}

static async ValueTask OpenedDefinitionSnapshotIntegrityIsCheckedAsync()
{
    var source = await ReadVectorAsync("valid", "minimal.json");
    var correct = CreateOpenedDefinition(source);
    var wrongDigest = Sha256Digest.ComputeUtf8("wrong");
    var opened = new OpenedDefinition(
        correct.Summary with
        {
            ProductId = "other.product",
            ProductVersion = "9.9.9",
            DisplayName = "Other",
            SemanticDigest = wrongDigest,
            SourceRevision = wrongDigest
        },
        source,
        new CanonicalDocument("pep.definition-semantic/v999", wrongDigest, new byte[] { 1, 2, 3 }));
    var validator = new ProductDefinitionValidator(CreateApprovedRepository());

    var result = await validator.ValidateAsync(opened);

    Equal(8, result.Findings.Count, "snapshot integrity finding count");
    True(result.Findings.All(finding => finding.RuleId == ValidatorRuleIds.DefinitionSnapshotIntegrity), "snapshot integrity rules");
    Contains(result.Findings, finding => finding.Location == "$.semantic_projection.canonical_bytes", "projection byte integrity location");
    Contains(result.Findings, finding => finding.Location == "$.summary.source_revision", "source revision integrity location");
}

static async ValueTask ValidatorDoesNotSolveDependenciesAsync()
{
    var source = await ReadVectorAsync("valid", "minimal.json");
    var approved = ProductDefinitionParser.Parse(source);
    var definition = new ProductDefinition
    {
        Schema = approved.Schema,
        Identity = approved.Identity,
        PlatformRelease = approved.PlatformRelease,
        Capabilities = ["cap.workflow.engine"],
        Extensions = approved.Extensions,
        Template = approved.Template,
        Brand = approved.Brand,
        Licensing = new LicensingDefinition { FeatureMap = new Dictionary<string, string>() }
    };
    var assets = CreateApprovedRepository(additionalAssets:
    [
        Asset(ValidatorAssetKinds.Capability, "cap.workflow.engine", "1.0.0")
    ]);
    var validator = new ProductDefinitionValidator(assets);

    var result = await validator.ValidateAsync(definition);

    Equal(0, result.Findings.Count, "dependency closure remains Resolver responsibility");
    True(!assets.Queries.Any(query => query.Kind.Contains("requires", StringComparison.Ordinal)), "no dependency lookup");
}

static OpenedDefinition CreateOpenedDefinition(byte[] source)
{
    var definition = ProductDefinitionParser.Parse(source);
    var semanticBytes = ProductDefinitionParser.CreateSemanticProjection(definition);
    var semanticDigest = Sha256Digest.Compute(semanticBytes);
    var summary = new DefinitionSummary(
        definition.Identity.ProductId,
        definition.Identity.ProductVersion,
        definition.Identity.DisplayName,
        semanticDigest,
        DefinitionRevision.ComputeSourceRevision(source));
    return new OpenedDefinition(
        summary,
        source,
        new CanonicalDocument(ProjectionVersions.DefinitionSemantic, semanticDigest, semanticBytes));
}

static OpenedDefinition CreateUnparsedOpenedDefinition(byte[] source)
{
    var digest = Sha256Digest.Compute(source);
    return new OpenedDefinition(
        new DefinitionSummary("invalid.document", "0.0.0", "Invalid", digest, digest),
        source,
        new CanonicalDocument(ProjectionVersions.DefinitionSemantic, digest, source));
}

static FakeAssetRepository CreateApprovedRepository(
    IReadOnlyCollection<(string Kind, string Id, string Version)>? integrityFailures = null,
    int pageSize = int.MaxValue,
    bool reversePages = false,
    IReadOnlyList<AssetIdentity>? additionalAssets = null)
{
    var assets = new List<AssetIdentity>
    {
        Asset(ValidatorAssetKinds.PlatformRelease, "pep-mock-release-1.0.0+mock.1", "1.0.0+mock.1"),
        Asset(ValidatorAssetKinds.Capability, "cap.device.acquisition.core", "1.0.0"),
        Asset(ValidatorAssetKinds.Capability, "cap.studio.shell", "1.0.0"),
        Asset(ValidatorAssetKinds.Capability, "cap.viewer.2d.basic", "1.0.0"),
        Asset(ValidatorAssetKinds.Extension, "ext.mock.devices-panel", "0.1.0"),
        Asset(ValidatorAssetKinds.Template, "tpl.mock.viewer-workspace", "1.0.0"),
        Asset(ValidatorAssetKinds.Template, "brand.mock.default", "1.0.0"),
        Asset(ValidatorAssetKinds.Feature, "feature.mock.camera-basic", "1.0.0")
    };
    if (additionalAssets is not null)
    {
        assets.AddRange(additionalAssets);
    }

    return new FakeAssetRepository(assets, integrityFailures, pageSize, reversePages);
}

static AssetIdentity Asset(string kind, string id, string version) =>
    new(kind, id, version, Sha256Digest.ComputeUtf8($"{kind}:{id}:{version}"));

static async ValueTask<byte[]> ReadVectorAsync(string outcome, string fileName)
{
    var path = Path.Combine(
        AppContext.BaseDirectory,
        "contracts",
        "product-definition",
        "v0.1",
        "vectors",
        outcome,
        fileName);
    return await File.ReadAllBytesAsync(path);
}

static string FormatFinding(ValidationFinding finding) =>
    $"{finding.RuleId}|{finding.Location}|{finding.Message}";

static void Equal<T>(T expected, T actual, string label)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"{label}: expected '{expected}', actual '{actual}'");
    }
}

static void True(bool condition, string label)
{
    if (!condition)
    {
        throw new InvalidOperationException(label);
    }
}

static void Contains<T>(IEnumerable<T> values, Func<T, bool> predicate, string label)
{
    if (!values.Any(predicate))
    {
        throw new InvalidOperationException(label);
    }
}

static void SequenceEqual(IEnumerable<string> expected, IEnumerable<string> actual, string label)
{
    if (!expected.SequenceEqual(actual, StringComparer.Ordinal))
    {
        throw new InvalidOperationException(label);
    }
}

internal sealed class FakeAssetRepository : IAssetRepository
{
    private readonly IReadOnlyList<AssetIdentity> assets;
    private readonly HashSet<(string Kind, string Id, string Version)> integrityFailures;
    private readonly int pageSize;
    private readonly bool reversePages;

    public FakeAssetRepository(
        IReadOnlyList<AssetIdentity> assets,
        IReadOnlyCollection<(string Kind, string Id, string Version)>? integrityFailures = null,
        int pageSize = int.MaxValue,
        bool reversePages = false)
    {
        this.assets = assets;
        this.integrityFailures = integrityFailures is null ? [] : new(integrityFailures);
        this.pageSize = pageSize;
        this.reversePages = reversePages;
    }

    public List<(string Kind, string? Range)> Queries { get; } = [];

    public ValueTask<Page<AssetIdentity>> EnumerateAsync(
        string kind,
        string? range,
        string? cursor,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Queries.Add((kind, range));
        var matching = assets.Where(asset => asset.Kind == kind).ToArray();
        if (reversePages)
        {
            Array.Reverse(matching);
        }

        var offset = cursor is null ? 0 : int.Parse(cursor, System.Globalization.CultureInfo.InvariantCulture);
        var items = matching.Skip(offset).Take(pageSize).ToArray();
        var nextOffset = offset + items.Length;
        var nextCursor = nextOffset < matching.Length
            ? nextOffset.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : null;
        return ValueTask.FromResult(new Page<AssetIdentity>(items, nextCursor));
    }

    public ValueTask<AssetSnapshot?> GetAsync(AssetIdentity identity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var match = assets.FirstOrDefault(asset => asset == identity);
        return ValueTask.FromResult(match is null ? null : new AssetSnapshot(match, ReadOnlyMemory<byte>.Empty));
    }

    public ValueTask<bool> PutImmutableAsync(AssetSnapshot asset, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Validator conformance fake is read-only.");

    public ValueTask<bool> VerifyAsync(AssetIdentity identity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(!integrityFailures.Contains((identity.Kind, identity.Id, identity.Version)));
    }
}
