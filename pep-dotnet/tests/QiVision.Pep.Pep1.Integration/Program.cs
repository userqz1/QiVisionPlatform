using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using QiVision.Pep.Catalog;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Resolver;
using QiVision.Pep.Validator;

const string FrozenPlanDigest = "sha256:070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e";

var tests = new (string Name, Func<Task> Run)[]
{
    ("approved_sources_cross_real_catalog_and_reproduce_frozen_plan", ApprovedSourcesCrossRealCatalogAsync),
    ("materializer_rejects_embedded_capability_drift", MaterializerRejectsCapabilityDriftAsync),
    ("license_owner_split_is_observable", LicenseOwnerSplitIsObservableAsync)
};

var failures = 0;
foreach (var test in tests)
{
    try
    {
        await test.Run();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {test.Name}: {exception}");
    }
}

Console.WriteLine($"PEP-1 integration: {tests.Length - failures}/{tests.Length} PASS");
return failures == 0 ? 0 : 1;

static async Task ApprovedSourcesCrossRealCatalogAsync()
{
    var repositoryRoot = FindRepositoryRoot();
    using var sandbox = IntegrationSandbox.Create();
    var assets = new FileAssetRepository(Path.Combine(sandbox.Path, "assets"));
    var definitions = new FileDefinitionRepository(Path.Combine(sandbox.Path, "definitions"));
    var source = ApprovedSourceSet.Load(repositoryRoot);
    var materialized = await ApprovedCatalogMaterializer.MaterializeAsync(assets, source, default);

    Assert(materialized.AssetCount == 10, "Approved source set must materialize one Release, five Capabilities, one Extension, two Templates, and one Feature.");
    foreach (var kind in new[]
             {
                 ValidatorAssetKinds.PlatformRelease,
                 ValidatorAssetKinds.Capability,
                 ValidatorAssetKinds.Extension,
                 ValidatorAssetKinds.Template,
                 ValidatorAssetKinds.Feature
             })
    {
        var page = await assets.EnumerateAsync(kind, null, null, default);
        Assert(page.Items.Count > 0, $"Materialized Catalog is missing required kind '{kind}'.");
    }

    await ApprovedCatalogMaterializer.VerifyCapabilityConsistencyAsync(assets, materialized.ReleaseIdentity, default);

    var definitionBytes = File.ReadAllBytes(source.DefinitionPath);
    var definition = DefinitionCatalog.CreateSnapshot(definitionBytes);
    Assert(await definitions.CreateIfAbsentAsync(definition, default), "Approved Product Definition was not written through F-CATALOG.");

    var forge = new ForgeEnginePep1Slice(definitions, assets, materialized.CatalogSnapshotId);
    var opened = await forge.OpenDefinitionAsync(
        new OpenDefinitionQuery(new DefinitionIdentity(definition.Summary.ProductId, definition.Summary.ProductVersion)),
        default);
    var validation = await forge.ValidateDefinitionAsync(new ValidateDefinitionQuery(opened), default);
    Assert(validation.Findings.Count == 0, "Approved Product Definition did not pass F-VALIDATOR through the Forge API slice.");

    var resolution = await forge.ResolveDefinitionAsync(
        new ResolveDefinitionQuery(opened, materialized.CatalogSnapshotId),
        default);
    var plan = resolution.Plan
        ?? throw new InvalidOperationException("Approved Product Definition did not resolve through the Forge API slice.");
    Assert(resolution.MinimalConflictSet.Count == 0, "Resolved Product Definition unexpectedly returned conflicts.");
    Assert(plan.Digest.Tagged == FrozenPlanDigest, "PEP-1 integration changed the approved Plan digest.");
}

static Task MaterializerRejectsCapabilityDriftAsync()
{
    var source = ApprovedSourceSet.Load(FindRepositoryRoot());
    var first = source.Release.Capabilities[0];
    var drifted = source.Release.Capabilities
        .Select(capability => capability == first
            ? capability with { Requires = ["cap.nonexistent"] }
            : capability)
        .ToArray();

    AssertThrows<InvalidDataException>(
        () => ApprovedCatalogMaterializer.EnsureCapabilityConsistency(source.Release.Capabilities, drifted),
        "A duplicated Capability fact diverged from its Release-embedded source without being rejected.");
    return Task.CompletedTask;
}

static async Task LicenseOwnerSplitIsObservableAsync()
{
    var repositoryRoot = FindRepositoryRoot();
    using var sandbox = IntegrationSandbox.Create();
    var assets = new FileAssetRepository(Path.Combine(sandbox.Path, "assets"));
    var definitions = new FileDefinitionRepository(Path.Combine(sandbox.Path, "definitions"));
    var source = ApprovedSourceSet.Load(repositoryRoot);
    var materialized = await ApprovedCatalogMaterializer.MaterializeAsync(assets, source, default);

    var approvedText = File.ReadAllText(source.DefinitionPath, Encoding.UTF8);
    var ownerSplitText = approvedText.Replace(
        "[\"cap.device.acquisition.core\", \"cap.studio.shell\", \"cap.viewer.2d.basic\"]",
        "[\"cap.studio.shell\"]",
        StringComparison.Ordinal);
    Assert(!string.Equals(approvedText, ownerSplitText, StringComparison.Ordinal),
        "License-owner fixture mutation did not change the root Capability set.");
    var definition = DefinitionCatalog.CreateSnapshot(Encoding.UTF8.GetBytes(ownerSplitText));
    Assert(await definitions.CreateIfAbsentAsync(definition, default),
        "License-owner Definition was not written through the real Catalog.");

    var forge = new ForgeEnginePep1Slice(definitions, assets, materialized.CatalogSnapshotId);
    var opened = await forge.OpenDefinitionAsync(
        new OpenDefinitionQuery(new DefinitionIdentity(definition.Summary.ProductId, definition.Summary.ProductVersion)),
        default);
    var validation = await forge.ValidateDefinitionAsync(new ValidateDefinitionQuery(opened), default);
    Assert(validation.Findings.Count == 0,
        "Validator exceeded its approved existence/integrity ownership boundary.");

    var first = await forge.ResolveDefinitionAsync(
        new ResolveDefinitionQuery(opened, materialized.CatalogSnapshotId),
        default);
    var second = await forge.ResolveDefinitionAsync(
        new ResolveDefinitionQuery(opened, materialized.CatalogSnapshotId),
        default);
    var expected = new[] { "license-feature:owner:cap.device.acquisition.core" };
    Assert(first.Plan is null && first.MinimalConflictSet.SequenceEqual(expected, StringComparer.Ordinal),
        "Resolver did not own the out-of-closure License mapping conflict.");
    Assert(second.Plan is null && second.MinimalConflictSet.SequenceEqual(first.MinimalConflictSet, StringComparer.Ordinal),
        "License mapping conflict set changed between identical runs.");
}

static string FindRepositoryRoot()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null)
    {
        if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md")) &&
            Directory.Exists(Path.Combine(directory.FullName, "docs", "pep")))
        {
            return directory.FullName;
        }

        directory = directory.Parent;
    }

    throw new DirectoryNotFoundException("Could not locate QiVisionPlatform repository root.");
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void AssertThrows<T>(Action action, string message) where T : Exception
{
    try
    {
        action();
    }
    catch (T)
    {
        return;
    }

    throw new InvalidOperationException(message);
}

file sealed class ForgeEnginePep1Slice(
    IDefinitionRepository definitions,
    IAssetRepository assets,
    string catalogSnapshotId)
{
    private readonly ProductDefinitionValidator _validator = new(assets);
    private readonly ProductResolver _resolver = new(assets, new FixedTimeProvider(DateTimeOffset.Parse("2026-08-13T02:01:00Z", CultureInfo.InvariantCulture)));

    public async ValueTask<OpenedDefinition> OpenDefinitionAsync(OpenDefinitionQuery query, CancellationToken cancellationToken) =>
        await definitions.OpenAsync(query.Identity.ProductId, query.Identity.ProductVersion, cancellationToken)
        ?? throw new InvalidDataException("Product Definition does not exist.");

    public ValueTask<ValidationResult> ValidateDefinitionAsync(ValidateDefinitionQuery query, CancellationToken cancellationToken) =>
        _validator.ValidateAsync(query.Definition, cancellationToken);

    public async ValueTask<ResolutionResult> ResolveDefinitionAsync(ResolveDefinitionQuery query, CancellationToken cancellationToken)
    {
        if (!string.Equals(query.CatalogSnapshotId, catalogSnapshotId, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Resolve request does not bind the materialized Catalog snapshot.");
        }

        return (await _resolver.ResolveAsync(query.Definition, cancellationToken))
            .ToContractResult(query.Definition.Summary.SemanticDigest);
    }
}

file sealed record ApprovedSourceSet(
    string DefinitionPath,
    PlatformReleaseAsset Release,
    ExtensionAsset Extension,
    IReadOnlyList<TemplateAsset> Templates,
    IReadOnlyDictionary<string, string> Features)
{
    public static ApprovedSourceSet Load(string repositoryRoot)
    {
        var examples = Path.Combine(repositoryRoot, "docs", "pep", "examples");
        var definitionPath = Path.Combine(repositoryRoot, "pep-dotnet", "contracts", "product-definition", "v0.1", "vectors", "valid", "minimal.json");
        var definition = QiVision.Pep.Domain.Definitions.ProductDefinitionParser.Parse(File.ReadAllBytes(definitionPath));
        return new ApprovedSourceSet(
            definitionPath,
            ParseCatalog(File.ReadAllLines(Path.Combine(examples, "capability-catalog.example.yaml"), Encoding.UTF8)),
            ParseExtension(File.ReadAllLines(Path.Combine(examples, "product-extension.example.yaml"), Encoding.UTF8)),
            ParseTemplates(File.ReadAllLines(Path.Combine(examples, "asset-library.example.yaml"), Encoding.UTF8)),
            definition.Licensing.FeatureMap);
    }

    private static PlatformReleaseAsset ParseCatalog(IReadOnlyList<string> lines)
    {
        var releaseId = Scalar(lines, "platform_release_id:");
        var modelVersion = int.Parse(Scalar(lines, "constraint_model_version:"), CultureInfo.InvariantCulture);
        var capabilities = new List<CapabilityAsset>();
        CapabilityBuilder? current = null;
        for (var index = 0; index < lines.Count; index++)
        {
            var text = lines[index].Trim();
            if (text.StartsWith("- capability_id:", StringComparison.Ordinal))
            {
                if (current is not null) capabilities.Add(current.Build());
                current = new CapabilityBuilder(text["- capability_id:".Length..].Trim());
            }
            else if (current is not null && text.StartsWith("version:", StringComparison.Ordinal))
            {
                current.Version = Unquote(text["version:".Length..].Trim());
            }
            else if (current is not null && text.StartsWith("- path:", StringComparison.Ordinal))
            {
                var path = text["- path:".Length..].Trim();
                var hash = lines[++index].Trim()["hash:".Length..].Trim();
                current.Artifacts.Add(new ResolverArtifact { Path = path, Hash = hash });
            }
            else if (current is not null && text.StartsWith("requires:", StringComparison.Ordinal))
            {
                current.Requires = InlineList(text["requires:".Length..]);
            }
            else if (current is not null && text.StartsWith("excludes:", StringComparison.Ordinal))
            {
                current.Excludes = InlineList(text["excludes:".Length..]);
            }
        }

        if (current is not null) capabilities.Add(current.Build());
        return new PlatformReleaseAsset
        {
            PlatformReleaseId = releaseId,
            ConstraintModelVersion = modelVersion,
            Capabilities = capabilities
        };
    }

    private static ExtensionAsset ParseExtension(IReadOnlyList<string> lines)
    {
        var artifacts = new List<ResolverArtifact>();
        for (var index = 0; index < lines.Count; index++)
        {
            var text = lines[index].Trim();
            if (text.StartsWith("- path:", StringComparison.Ordinal))
            {
                artifacts.Add(new ResolverArtifact
                {
                    Path = text["- path:".Length..].Trim(),
                    Hash = lines[++index].Trim()["hash:".Length..].Trim()
                });
            }
        }

        return new ExtensionAsset
        {
            ExtensionId = Scalar(lines, "extension_id:"),
            Version = Scalar(lines, "version:"),
            CompatibleProducts = InlineList(Scalar(lines, "products:")),
            PlatformReleaseRange = Scalar(lines, "platform_release_range:"),
            RequiresCapabilities = InlineList(Scalar(lines, "requires_capabilities:")),
            Artifacts = artifacts
        };
    }

    private static IReadOnlyList<TemplateAsset> ParseTemplates(IReadOnlyList<string> lines)
    {
        var templates = new List<TemplateAsset>();
        Dictionary<string, string>? current = null;
        foreach (var line in lines)
        {
            var text = line.Trim();
            if (text.StartsWith("- template_id:", StringComparison.Ordinal))
            {
                if (current is not null) templates.Add(BuildTemplate(current));
                current = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["template_id"] = text["- template_id:".Length..].Trim()
                };
            }
            else if (current is not null && text.Contains(':'))
            {
                var split = text.IndexOf(':');
                current[text[..split]] = text[(split + 1)..].Trim();
            }
        }

        if (current is not null) templates.Add(BuildTemplate(current));
        return templates;
    }

    private static TemplateAsset BuildTemplate(IReadOnlyDictionary<string, string> values) => new()
    {
        TemplateId = values["template_id"],
        TemplateKind = values["template_kind"],
        Version = values["version"],
        Hash = values["hash"]
    };

    private static string Scalar(IReadOnlyList<string> lines, string key)
    {
        var line = lines.Select(item => item.Trim()).First(item => item.StartsWith(key, StringComparison.Ordinal));
        return Unquote(line[key.Length..].Trim());
    }

    private static string[] InlineList(string text)
    {
        text = Unquote(text.Trim());
        if (text == "[]") return [];
        if (!text.StartsWith('[') || !text.EndsWith(']'))
        {
            throw new InvalidDataException($"Expected inline YAML list, got '{text}'.");
        }

        return text[1..^1]
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Unquote)
            .ToArray();
    }

    private static string Unquote(string text) =>
        text.Length >= 2 && text[0] == '"' && text[^1] == '"' ? text[1..^1] : text;

    private sealed class CapabilityBuilder(string id)
    {
        public string Id { get; } = id;
        public string Version { get; set; } = "";
        public List<ResolverArtifact> Artifacts { get; } = [];
        public IReadOnlyList<string> Requires { get; set; } = [];
        public IReadOnlyList<string> Excludes { get; set; } = [];

        public CapabilityAsset Build() => new()
        {
            CapabilityId = Id,
            Version = Version,
            Artifacts = Artifacts,
            Requires = Requires,
            Excludes = Excludes,
            Contributions = []
        };
    }
}

file static class ApprovedCatalogMaterializer
{
    private const string ReleaseVersionPrefix = "pep-mock-release-";

    public static async Task<MaterializedCatalog> MaterializeAsync(
        FileAssetRepository repository,
        ApprovedSourceSet source,
        CancellationToken cancellationToken)
    {
        EnsureCapabilityConsistency(source.Release.Capabilities, source.Release.Capabilities);
        var identities = new List<AssetIdentity>();
        var releaseVersion = source.Release.PlatformReleaseId.StartsWith(ReleaseVersionPrefix, StringComparison.Ordinal)
            ? source.Release.PlatformReleaseId[ReleaseVersionPrefix.Length..]
            : throw new InvalidDataException("Approved mock Release ID does not carry its exact version.");

        identities.Add(await PutAsync(repository, ValidatorAssetKinds.PlatformRelease, source.Release.PlatformReleaseId, releaseVersion, source.Release, cancellationToken));
        foreach (var capability in source.Release.Capabilities)
        {
            identities.Add(await PutAsync(repository, ValidatorAssetKinds.Capability, capability.CapabilityId, capability.Version, capability, cancellationToken));
        }

        identities.Add(await PutAsync(repository, ValidatorAssetKinds.Extension, source.Extension.ExtensionId, source.Extension.Version, source.Extension, cancellationToken));
        foreach (var template in source.Templates)
        {
            identities.Add(await PutAsync(repository, ValidatorAssetKinds.Template, template.TemplateId, template.Version, template, cancellationToken));
        }

        foreach (var feature in source.Features.Values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            identities.Add(await PutAsync(
                repository,
                ValidatorAssetKinds.Feature,
                feature,
                "1.0.0",
                new FeatureAsset(feature),
                cancellationToken));
        }

        var snapshotProjection = identities
            .OrderBy(item => item.Kind, StringComparer.Ordinal)
            .ThenBy(item => item.Id, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ThenBy(item => item.Digest.Hex, StringComparer.Ordinal)
            .Select(item => new CatalogIdentityProjection(item.Kind, item.Id, item.Version, item.Digest.Tagged))
            .ToArray();
        var snapshotId = "catalog-" + Sha256Digest.Compute(CanonicalJson.Serialize(snapshotProjection)).Hex;
        return new MaterializedCatalog(identities.Count, identities[0], snapshotId);
    }

    public static void EnsureCapabilityConsistency(
        IReadOnlyList<CapabilityAsset> embedded,
        IReadOnlyList<CapabilityAsset> individual)
    {
        var embeddedByKey = ToCapabilityMap(embedded, "Release-embedded");
        var individualByKey = ToCapabilityMap(individual, "individual");
        if (!embeddedByKey.Keys.SequenceEqual(individualByKey.Keys, StringComparer.Ordinal))
        {
            throw new InvalidDataException("Release-embedded and individual Capability identities differ.");
        }

        foreach (var key in embeddedByKey.Keys)
        {
            var left = CanonicalJson.Serialize(embeddedByKey[key]);
            var right = CanonicalJson.Serialize(individualByKey[key]);
            if (!left.AsSpan().SequenceEqual(right))
            {
                throw new InvalidDataException($"Capability '{key}' differs between Release and individual asset projections.");
            }
        }
    }

    public static async Task VerifyCapabilityConsistencyAsync(
        FileAssetRepository repository,
        AssetIdentity releaseIdentity,
        CancellationToken cancellationToken)
    {
        var releaseSnapshot = await repository.GetAsync(releaseIdentity, cancellationToken)
            ?? throw new InvalidDataException("Materialized Platform Release disappeared.");
        var release = JsonSerializer.Deserialize<PlatformReleaseAsset>(releaseSnapshot.Bytes.Span, StrictJson.Options)
            ?? throw new InvalidDataException("Materialized Platform Release is empty.");
        var individual = new List<CapabilityAsset>();
        string? cursor = null;
        do
        {
            var page = await repository.EnumerateAsync(ValidatorAssetKinds.Capability, null, cursor, cancellationToken);
            foreach (var identity in page.Items)
            {
                var snapshot = await repository.GetAsync(identity, cancellationToken)
                    ?? throw new InvalidDataException($"Materialized Capability '{identity.Id}' disappeared.");
                individual.Add(JsonSerializer.Deserialize<CapabilityAsset>(snapshot.Bytes.Span, StrictJson.Options)
                    ?? throw new InvalidDataException($"Materialized Capability '{identity.Id}' is empty."));
            }

            cursor = page.NextCursor;
        } while (cursor is not null);

        EnsureCapabilityConsistency(release.Capabilities, individual);
    }

    private static SortedDictionary<string, CapabilityAsset> ToCapabilityMap(
        IReadOnlyList<CapabilityAsset> capabilities,
        string source)
    {
        var result = new SortedDictionary<string, CapabilityAsset>(StringComparer.Ordinal);
        foreach (var capability in capabilities)
        {
            var key = $"{capability.CapabilityId}@{capability.Version}";
            if (!result.TryAdd(key, capability))
            {
                throw new InvalidDataException($"{source} Capability set contains duplicate identity '{key}'.");
            }
        }

        return result;
    }

    private static async Task<AssetIdentity> PutAsync<T>(
        FileAssetRepository repository,
        string kind,
        string id,
        string version,
        T value,
        CancellationToken cancellationToken)
    {
        var bytes = CanonicalJson.Serialize(value, StrictJson.Options);
        var identity = new AssetIdentity(kind, id, version, Sha256Digest.Compute(bytes));
        if (!await repository.PutImmutableAsync(new AssetSnapshot(identity, bytes), cancellationToken))
        {
            throw new InvalidDataException($"Materializer encountered a pre-existing asset '{kind}:{id}@{version}'.");
        }

        return identity;
    }
}

file sealed record MaterializedCatalog(int AssetCount, AssetIdentity ReleaseIdentity, string CatalogSnapshotId);

file sealed record FeatureAsset([property: JsonPropertyName("feature_id")] string FeatureId);

file sealed record CatalogIdentityProjection(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("digest")] string Digest);

file static class StrictJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };
}

file sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => value;
}

file sealed class IntegrationSandbox : IDisposable
{
    private static readonly string BasePath = System.IO.Path.GetFullPath(
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qivision-pep1-integration"));

    private IntegrationSandbox(string path) => Path = path;

    public string Path { get; }

    public static IntegrationSandbox Create()
    {
        var path = System.IO.Path.Combine(BasePath, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return new IntegrationSandbox(path);
    }

    public void Dispose()
    {
        var resolved = System.IO.Path.GetFullPath(Path);
        if (!resolved.StartsWith(BasePath + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Refusing to remove an integration directory outside the test root.");
        }

        if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
    }
}
