using System.Text;
using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Resolver;

var tests = new (string Name, Func<Task> Run)[]
{
    ("plan_core_schema_vectors_are_enforced", PlanCoreSchemaVectorsAreEnforced),
    ("approved_fixture_reproduces_frozen_plan_digest", ApprovedFixtureReproducesFrozenPlanDigest),
    ("requires_transitive_closure_is_resolved", RequiresTransitiveClosureIsResolved),
    ("resolved_plan_view_preserves_explicit_and_closure_identity", ResolvedPlanViewPreservesExplicitAndClosureIdentity),
    ("semver_and_full_version_tie_break_are_deterministic", VersionTieBreakIsDeterministic),
    ("shared_version_range_contract_is_enforced", SharedVersionRangeContractIsEnforced),
    ("extension_compatibility_and_tie_break_are_enforced", ExtensionCompatibilityAndTieBreakAreEnforced),
    ("subset_minimal_conflict_is_stable", SubsetMinimalConflictIsStable),
    ("asset_integrity_failure_is_not_downgraded", AssetIntegrityFailureIsNotDowngraded)
};

static Task ResolvedPlanViewPreservesExplicitAndClosureIdentity()
{
    var root = FindRepositoryRoot();
    var bytes = File.ReadAllBytes(Path.Combine(root, "pep-dotnet", "contracts", "plan-core", "v1", "vectors", "valid", "minimal.json"));
    var canonical = CanonicalJson.Canonicalize(bytes);
    var digest = Sha256Digest.Compute(canonical);
    using var json = JsonDocument.Parse(canonical);
    var definitionDigest = new Sha256Digest(json.RootElement.GetProperty("definition")
        .GetProperty("definition_semantic_digest").GetString()!["sha256:".Length..]);
    var first = json.RootElement.GetProperty("resolved_capabilities")[0].GetProperty("capability_id").GetString()!;
    var view = ResolvedPlanViewProjection.Project(
        new CanonicalDocument(ProjectionVersions.PlanCore, digest, canonical),
        new ResolvedPlanViewMetadata(digest, definitionDigest, [first]));
    Assert(view.Capabilities.Count >= 2, "Plan vector must contain an explicit root and closure member.");
    Assert(view.Capabilities.Single(item => item.CapabilityId == first).SelectionKind == CapabilitySelectionKind.Explicit,
        "Explicit Capability was not preserved by the Owner projection.");
    Assert(view.Capabilities.Where(item => item.CapabilityId != first)
        .All(item => item.SelectionKind == CapabilitySelectionKind.DependencyClosure),
        "Dependency-closure Capability was mislabeled as explicit.");
    return Task.CompletedTask;
}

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

Console.WriteLine($"RESULT {tests.Length - failures}/{tests.Length} PASS");
return failures == 0 ? 0 : 1;

static Task SharedVersionRangeContractIsEnforced()
{
    using var vectors = JsonDocument.Parse(File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "version-range-v1-vectors.json")));
    foreach (var accepted in vectors.RootElement.GetProperty("accepted").EnumerateArray())
    {
        var rangeText = accepted.GetProperty("range").GetString()
            ?? throw new InvalidDataException("Version range vector is missing a range.");
        var range = SemanticVersionRange.Parse(rangeText);
        foreach (var item in accepted.GetProperty("cases").EnumerateArray())
        {
            var version = item.GetProperty("version").GetString()
                ?? throw new InvalidDataException("Version range vector is missing a version.");
            Assert(
                range.Contains(SemanticVersion.Parse(version)) == item.GetProperty("matches").GetBoolean(),
                $"Range '{rangeText}' produced the wrong result for '{version}'.");
        }
    }

    foreach (var rejected in vectors.RootElement.GetProperty("rejected").EnumerateArray())
    {
        var rangeText = rejected.GetString() ?? "";
        AssertThrows<Exception>(
            () => _ = SemanticVersionRange.Parse(rangeText),
            $"Resolver accepted forbidden version range '{rangeText}'.");
    }

    return Task.CompletedTask;
}

static Task PlanCoreSchemaVectorsAreEnforced()
{
    var root = FindRepositoryRoot();
    var contractRoot = Path.Combine(root, "pep-dotnet", "contracts", "plan-core", "v1");
    using (var schema = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(contractRoot, "schema.json"))))
    {
        Assert(schema.RootElement.GetProperty("$schema").GetString() == "https://json-schema.org/draft/2020-12/schema", "Plan Core schema must declare Draft 2020-12.");
        Assert(!schema.RootElement.GetProperty("additionalProperties").GetBoolean(), "Plan Core schema must reject identity field expansion.");
    }

    foreach (var path in Directory.GetFiles(Path.Combine(contractRoot, "vectors", "valid"), "*.json"))
    {
        PlanCoreVectorValidator.Validate(File.ReadAllBytes(path));
    }

    foreach (var path in Directory.GetFiles(Path.Combine(contractRoot, "vectors", "invalid"), "*.json"))
    {
        AssertThrows<InvalidDataException>(() => PlanCoreVectorValidator.Validate(File.ReadAllBytes(path)), $"Invalid vector was accepted: {Path.GetFileName(path)}");
    }

    return Task.CompletedTask;
}

static async Task ApprovedFixtureReproducesFrozenPlanDigest()
{
    const string expectedDigest = "070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e";
    var root = FindRepositoryRoot();
    var definitionBytes = File.ReadAllBytes(Path.Combine(root, "pep-dotnet", "contracts", "product-definition", "v0.1", "vectors", "valid", "minimal.json"));
    var definition = ProductDefinitionParser.Parse(definitionBytes);
    var semanticBytes = ProductDefinitionParser.CreateSemanticProjection(definition);
    var semanticDigest = ProductDefinitionParser.ComputeSemanticDigest(definition);
    var openedDefinition = new OpenedDefinition(
        new DefinitionSummary(
            definition.Identity.ProductId,
            definition.Identity.ProductVersion,
            definition.Identity.DisplayName,
            semanticDigest,
            DefinitionRevision.ComputeSourceRevision(definitionBytes)),
        definitionBytes,
        new CanonicalDocument(ProjectionVersions.DefinitionSemantic, semanticDigest, semanticBytes));
    var repository = ApprovedFixtureLoader.Load(root);
    var resolver = new ProductResolver(repository, new FixedTimeProvider(DateTimeOffset.Parse("2026-08-13T02:01:00Z")));

    var outcome = await resolver.ResolveAsync(openedDefinition);
    Assert(outcome.IsResolved, outcome.Conflict?.Explanation ?? "Approved fixture did not resolve.");
    var plan = outcome.Plan!;
    Assert(plan.PlanDigest.Hex == expectedDigest, $"Frozen digest mismatch: {plan.PlanDigest.Hex}");
    Assert(plan.VariantId == $"variant-sha256-{expectedDigest}", "Variant ID must be derived from the Plan Core digest.");
    Assert(plan.PlanProjection == ProjectionVersions.PlanCore, "Plan projection mismatch.");

    var golden = TrimFinalLineEnding(File.ReadAllBytes(Path.Combine(root, "docs", "pep", "examples", "canonicalization", "plan-core.canonical.json")));
    Assert(plan.PlanCore.CanonicalBytes.Span.SequenceEqual(golden), "Resolver Plan Core differs byte-for-byte from the approved Golden.");
    var publicResult = outcome.ToContractResult(openedDefinition.Summary.SemanticDigest);
    Assert(publicResult.Plan is not null && publicResult.Plan.Digest.Hex == expectedDigest, "Existing Forge API ResolutionResult did not carry the resolved canonical Plan Core.");
    Assert(publicResult.MinimalConflictSet.Count == 0, "Successful resolution returned conflicts.");
    Assert(publicResult.InputSemanticDigest == openedDefinition.Summary.SemanticDigest,
        "ResolutionResult did not carry the analyzed Definition's semantic digest.");

    var envelopeBytes = plan.ToCanonicalJson();
    Assert(PepIdentityProjection.ComputePlanDigest(envelopeBytes) == plan.PlanDigest, "PEP-0 identity code disagrees with the Resolver Plan digest.");
    Assert(PepIdentityProjection.ComputeVariantId(envelopeBytes) == plan.VariantId, "PEP-0 identity code disagrees with the Resolver variant ID.");
    using var envelope = JsonDocument.Parse(envelopeBytes);
    Assert(!envelope.RootElement.GetProperty("plan_core").TryGetProperty("target", out _), "Build target leaked into target-neutral Plan Core.");
    Assert(envelope.RootElement.GetProperty("resolution_metadata").GetProperty("resolved_utc").GetString() == "2026-08-13T02:01:00+00:00", "Resolved time must remain envelope metadata.");
}

static async Task RequiresTransitiveClosureIsResolved()
{
    var root = FindRepositoryRoot();
    var repository = ApprovedFixtureLoader.Load(root);
    AddBasicTemplates(repository);
    var definition = CreateDefinition(["cap.workflow.engine"], []);
    var outcome = await new ProductResolver(repository).ResolveAsync(definition, ProductDefinitionParser.ComputeSemanticDigest(definition));
    Assert(outcome.IsResolved, outcome.Conflict?.Explanation ?? "Dependency closure did not resolve.");
    using var core = JsonDocument.Parse(outcome.Plan!.PlanCore.CanonicalBytes);
    var ids = core.RootElement.GetProperty("resolved_capabilities").EnumerateArray()
        .Select(item => item.GetProperty("capability_id").GetString())
        .ToArray();
    Assert(ids.SequenceEqual(new[] { "cap.runtime.core", "cap.workflow.engine" }), "Transitive requires closure is incomplete or unstable.");
}

static async Task VersionTieBreakIsDeterministic()
{
    var repository = new MemoryAssetRepository();
    repository.Add(ResolverAssetKinds.PlatformRelease, "release-z", "1.2.0+z", CreateRelease("release-z", "1.2.0+z"));
    repository.Add(ResolverAssetKinds.PlatformRelease, "release-a", "1.2.0+a", CreateRelease("release-a", "1.2.0+a"));
    repository.Add(ResolverAssetKinds.PlatformRelease, "release-old", "1.1.9", CreateRelease("release-old", "1.1.9"));
    AddBasicTemplates(repository);
    var definition = CreateDefinition(["cap.root"], []);

    var first = await new ProductResolver(repository).ResolveAsync(definition, ProductDefinitionParser.ComputeSemanticDigest(definition));
    repository.ReverseEnumeration = true;
    var second = await new ProductResolver(repository).ResolveAsync(definition, ProductDefinitionParser.ComputeSemanticDigest(definition));
    Assert(first.IsResolved && second.IsResolved, "Version-selection fixture did not resolve.");
    Assert(first.Plan!.PlanDigest == second.Plan!.PlanDigest, "Repository enumeration order changed Plan identity.");
    using var core = JsonDocument.Parse(first.Plan.PlanCore.CanonicalBytes);
    Assert(core.RootElement.GetProperty("platform_release_id").GetString() == "release-a", "Full version string ascending tie-break was not applied after equal SemVer precedence.");
    Assert(core.RootElement.GetProperty("resolved_capabilities")[0].GetProperty("version").GetString() == "1.0.0+a", "Capability version tie-break was not deterministic.");
    Assert(
        core.RootElement.GetProperty("resolved_capabilities")[0].GetProperty("contributions").EnumerateArray().Select(item => item.GetString()).SequenceEqual(new[] { "contribution.a", "contribution.z" }),
        "Capability contribution set was not complete and canonical.");
}

static async Task ExtensionCompatibilityAndTieBreakAreEnforced()
{
    var repository = new MemoryAssetRepository();
    repository.Add(ResolverAssetKinds.PlatformRelease, "release-extension", "1.0.0", new PlatformReleaseAsset
    {
        PlatformReleaseId = "release-extension",
        ConstraintModelVersion = 1,
        Capabilities = [Capability("cap.root", "1.0.0")]
    });
    repository.Add(ResolverAssetKinds.Extension, "ext.test.panel", "1.2.0", Extension("1.2.0", ["other.product"]));
    repository.Add(ResolverAssetKinds.Extension, "ext.test.panel", "1.1.0+z", Extension("1.1.0+z", ["mock.resolver-test"]));
    repository.Add(ResolverAssetKinds.Extension, "ext.test.panel", "1.1.0+a", Extension("1.1.0+a", ["mock.resolver-test"]));
    AddBasicTemplates(repository);
    var definition = CreateDefinition(
        ["cap.root"],
        [new ExtensionRequirement { ExtensionId = "ext.test.panel", VersionRange = ">=1.0.0 <2.0.0" }]);

    var outcome = await new ProductResolver(repository).ResolveAsync(definition, ProductDefinitionParser.ComputeSemanticDigest(definition));
    Assert(outcome.IsResolved, outcome.Conflict?.Explanation ?? "Compatible Extension did not resolve.");
    using var core = JsonDocument.Parse(outcome.Plan!.PlanCore.CanonicalBytes);
    Assert(core.RootElement.GetProperty("extensions")[0].GetProperty("version").GetString() == "1.1.0+a", "Resolver ignored product compatibility or the full-version tie-break.");

    var incompatibleRepository = new MemoryAssetRepository();
    incompatibleRepository.Add(ResolverAssetKinds.PlatformRelease, "release-extension", "1.0.0", new PlatformReleaseAsset
    {
        PlatformReleaseId = "release-extension",
        ConstraintModelVersion = 1,
        Capabilities = [Capability("cap.root", "1.0.0")]
    });
    incompatibleRepository.Add(ResolverAssetKinds.Extension, "ext.test.panel", "1.2.0", Extension("1.2.0", ["other.product"]));
    AddBasicTemplates(incompatibleRepository);
    var conflict = await new ProductResolver(incompatibleRepository).ResolveAsync(definition, ProductDefinitionParser.ComputeSemanticDigest(definition));
    Assert(!conflict.IsResolved && conflict.Conflict!.ConstraintIds.SequenceEqual(new[] { "extension:resolution:ext.test.panel" }), "Extension incompatibility did not return a stable subset-minimal conflict.");
}

static async Task SubsetMinimalConflictIsStable()
{
    var repository = new MemoryAssetRepository();
    var release = new PlatformReleaseAsset
    {
        PlatformReleaseId = "release-conflict",
        ConstraintModelVersion = 1,
        Capabilities =
        [
            Capability("cap.a", "1.0.0", excludes: ["cap.b"]),
            Capability("cap.b", "1.0.0"),
            Capability("cap.c", "1.0.0", excludes: ["cap.d"]),
            Capability("cap.d", "1.0.0")
        ]
    };
    repository.Add(ResolverAssetKinds.PlatformRelease, "release-conflict", "1.0.0", release);
    AddBasicTemplates(repository);
    var definition = CreateDefinition(["cap.d", "cap.c", "cap.b", "cap.a"], []);
    var digest = ProductDefinitionParser.ComputeSemanticDigest(definition);

    var first = await new ProductResolver(repository).ResolveAsync(definition, digest);
    repository.ReverseEnumeration = true;
    var second = await new ProductResolver(repository).ResolveAsync(definition, digest);
    Assert(!first.IsResolved && !second.IsResolved, "Conflicting roots were accepted.");
    var expected = new[]
    {
        "capability:excludes:cap.a->cap.b",
        "capability:root:cap.a",
        "capability:root:cap.b"
    };
    Assert(first.Conflict!.ConstraintIds.SequenceEqual(expected), "Resolver did not select the lexicographically first subset-minimal conflict.");
    Assert(second.Conflict!.ConstraintIds.SequenceEqual(expected), "Conflict selection changed with repository order.");
    Assert(first.ToContractResult(digest).MinimalConflictSet.SequenceEqual(expected), "Conflict did not map to the existing Forge API DTO.");
}

static async Task AssetIntegrityFailureIsNotDowngraded()
{
    var repository = new MemoryAssetRepository { FailVerification = true };
    repository.Add(ResolverAssetKinds.PlatformRelease, "release-integrity", "1.0.0", CreateRelease("release-integrity", "1.0.0"));
    AddBasicTemplates(repository);
    var definition = CreateDefinition(["cap.root"], []);
    await AssertThrowsAsync<InvalidDataException>(
        () => new ProductResolver(repository).ResolveAsync(definition, ProductDefinitionParser.ComputeSemanticDigest(definition)).AsTask(),
        "Repository integrity failure was treated as ordinary unsatisfiability.");
}

static ProductDefinition CreateDefinition(IReadOnlyList<string> capabilities, IReadOnlyList<ExtensionRequirement> extensions) => new()
{
    Schema = ProductDefinitionParser.SchemaVersion,
    Identity = new ProductIdentity
    {
        ProductId = "mock.resolver-test",
        ProductVersion = "1.0.0",
        DisplayName = "Resolver Test",
        Family = "mock",
        OwnerTeam = "mock-team"
    },
    PlatformRelease = new PlatformReleaseRequirement { CompatibilityRange = ">=1.0.0 <2.0.0" },
    Capabilities = capabilities,
    Extensions = extensions,
    Template = "tpl.test.workspace",
    Brand = "brand.test.default",
    Licensing = new LicensingDefinition { FeatureMap = new Dictionary<string, string>() }
};

static PlatformReleaseAsset CreateRelease(string id, string version) => new()
{
    PlatformReleaseId = id,
    ConstraintModelVersion = 1,
    Capabilities =
    [
        Capability("cap.root", "1.0.0+z") with { Contributions = ["contribution.z", "contribution.a"] },
        Capability("cap.root", "1.0.0+a") with { Contributions = ["contribution.z", "contribution.a"] }
    ]
};

static ExtensionAsset Extension(string version, IReadOnlyList<string> products) => new()
{
    ExtensionId = "ext.test.panel",
    Version = version,
    CompatibleProducts = products,
    PlatformReleaseRange = ">=1.0.0 <2.0.0",
    RequiresCapabilities = ["cap.root"],
    Artifacts = [new ResolverArtifact { Path = "extensions/test-panel.zip", Hash = $"mock-ext-{version}" }]
};

static CapabilityAsset Capability(
    string id,
    string version,
    IReadOnlyList<string>? requires = null,
    IReadOnlyList<string>? excludes = null) =>
    new()
    {
        CapabilityId = id,
        Version = version,
        Artifacts = [new ResolverArtifact { Path = $"bin/{id}.dll", Hash = $"mock-{id}-{version}" }],
        Requires = requires ?? [],
        Excludes = excludes ?? [],
        Contributions = []
    };

static void AddBasicTemplates(MemoryAssetRepository repository)
{
    repository.Add(ResolverAssetKinds.Template, "tpl.test.workspace", "1.0.0", new TemplateAsset
    {
        TemplateId = "tpl.test.workspace",
        TemplateKind = "workspace",
        Version = "1.0.0",
        Hash = "mock-workspace"
    });
    repository.Add(ResolverAssetKinds.Template, "brand.test.default", "1.0.0", new TemplateAsset
    {
        TemplateId = "brand.test.default",
        TemplateKind = "brand",
        Version = "1.0.0",
        Hash = "mock-brand"
    });
}

static string FindRepositoryRoot()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null)
    {
        if (File.Exists(Path.Combine(directory.FullName, "decisions", "DR-PEP-002.md")))
        {
            return directory.FullName;
        }

        directory = directory.Parent;
    }

    throw new DirectoryNotFoundException("Could not locate the QiVision repository root.");
}

static byte[] TrimFinalLineEnding(byte[] bytes)
{
    var length = bytes.Length;
    if (length > 0 && bytes[length - 1] == (byte)'\n') length--;
    if (length > 0 && bytes[length - 1] == (byte)'\r') length--;
    return bytes[..length];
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

static async Task AssertThrowsAsync<T>(Func<Task> action, string message) where T : Exception
{
    try
    {
        await action();
    }
    catch (T)
    {
        return;
    }

    throw new InvalidOperationException(message);
}

sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => value;
}

sealed class MemoryAssetRepository : IAssetRepository
{
    private readonly List<AssetSnapshot> _assets = [];

    public bool ReverseEnumeration { get; set; }
    public bool FailVerification { get; set; }

    public void Add<T>(string kind, string id, string version, T value)
    {
        var bytes = CanonicalJson.Serialize(value);
        _assets.Add(new AssetSnapshot(new AssetIdentity(kind, id, version, Sha256Digest.Compute(bytes)), bytes));
    }

    public ValueTask<Page<AssetIdentity>> EnumerateAsync(string kind, string? range, string? cursor, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var items = _assets.Where(item => item.Identity.Kind == kind).Select(item => item.Identity);
        if (ReverseEnumeration) items = items.Reverse();
        return ValueTask.FromResult(new Page<AssetIdentity>(items.ToArray(), null));
    }

    public ValueTask<AssetSnapshot?> GetAsync(AssetIdentity identity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<AssetSnapshot?>(_assets.SingleOrDefault(item => item.Identity == identity));
    }

    public ValueTask<bool> PutImmutableAsync(AssetSnapshot asset, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Resolver conformance repository is read-only.");

    public ValueTask<bool> VerifyAsync(AssetIdentity identity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var asset = _assets.SingleOrDefault(item => item.Identity == identity);
        return ValueTask.FromResult(!FailVerification && asset is not null && Sha256Digest.Compute(asset.Bytes.Span) == identity.Digest);
    }
}

static class ApprovedFixtureLoader
{
    public static MemoryAssetRepository Load(string root)
    {
        var repository = new MemoryAssetRepository();
        var examples = Path.Combine(root, "docs", "pep", "examples");
        var release = ParseCatalog(File.ReadAllLines(Path.Combine(examples, "capability-catalog.example.yaml"), Encoding.UTF8));
        repository.Add(ResolverAssetKinds.PlatformRelease, release.PlatformReleaseId, "1.0.0+mock.1", release);
        var extension = ParseExtension(File.ReadAllLines(Path.Combine(examples, "product-extension.example.yaml"), Encoding.UTF8));
        repository.Add(ResolverAssetKinds.Extension, extension.ExtensionId, extension.Version, extension);
        foreach (var template in ParseTemplates(File.ReadAllLines(Path.Combine(examples, "asset-library.example.yaml"), Encoding.UTF8)))
        {
            repository.Add(ResolverAssetKinds.Template, template.TemplateId, template.Version, template);
        }

        return repository;
    }

    private static PlatformReleaseAsset ParseCatalog(IReadOnlyList<string> lines)
    {
        var releaseId = Scalar(lines, "platform_release_id:");
        var modelVersion = int.Parse(Scalar(lines, "constraint_model_version:"), System.Globalization.CultureInfo.InvariantCulture);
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
        return new PlatformReleaseAsset { PlatformReleaseId = releaseId, ConstraintModelVersion = modelVersion, Capabilities = capabilities };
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
        if (!text.StartsWith('[') || !text.EndsWith(']')) throw new InvalidDataException($"Expected inline YAML list, got '{text}'.");
        return text[1..^1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Unquote).ToArray();
    }

    private static string Unquote(string text) => text.Length >= 2 && text[0] == '"' && text[^1] == '"' ? text[1..^1] : text;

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

static class PlanCoreVectorValidator
{
    private static readonly HashSet<string> RootProperties =
    [
        "constraint_model_version", "definition", "extensions", "license_features",
        "platform_release_id", "resolved_capabilities", "templates"
    ];

    public static void Validate(ReadOnlySpan<byte> json)
    {
        _ = CanonicalJson.Canonicalize(json);
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        RequireObject(root, RootProperties);
        foreach (var required in RootProperties) Require(root.TryGetProperty(required, out _), $"Missing '{required}'.");
        Require(root.GetProperty("constraint_model_version").TryGetInt64(out var model) && model is >= 0 and <= 9_007_199_254_740_991, "Unsafe constraint model version.");
        ValidateDefinition(root.GetProperty("definition"));
        ValidateBindings(root.GetProperty("extensions"), "extension_id");
        ValidateLicenseFeatures(root.GetProperty("license_features"));
        Require(root.GetProperty("platform_release_id").GetString() is { Length: > 0 }, "Platform Release ID is empty.");
        ValidateBindings(root.GetProperty("resolved_capabilities"), "capability_id");
        Require(root.GetProperty("resolved_capabilities").GetArrayLength() > 0, "Capability closure is empty.");
        ValidateTemplates(root.GetProperty("templates"));
    }

    private static void ValidateDefinition(JsonElement value)
    {
        var allowed = new HashSet<string>(["definition_semantic_digest", "product_id", "product_version"], StringComparer.Ordinal);
        RequireObject(value, allowed);
        foreach (var property in allowed) Require(value.TryGetProperty(property, out _), $"Definition missing '{property}'.");
        var digest = value.GetProperty("definition_semantic_digest").GetString() ?? "";
        Require(digest.StartsWith("sha256:", StringComparison.Ordinal) && digest.Length == 71 && digest[7..].All(Uri.IsHexDigit), "Definition digest is invalid.");
    }

    private static void ValidateBindings(JsonElement array, string idProperty)
    {
        Require(array.ValueKind == JsonValueKind.Array, $"'{idProperty}' bindings must be an array.");
        string? previous = null;
        foreach (var item in array.EnumerateArray())
        {
            var allowed = idProperty == "capability_id"
                ? new HashSet<string>(["artifacts", "capability_id", "version", "contributions"], StringComparer.Ordinal)
                : new HashSet<string>(["artifacts", "extension_id", "version"], StringComparer.Ordinal);
            RequireObject(item, allowed);
            Require(item.TryGetProperty("artifacts", out _), $"Incomplete '{idProperty}' binding.");
            Require(item.TryGetProperty(idProperty, out _), $"Incomplete '{idProperty}' binding.");
            Require(item.TryGetProperty("version", out _), $"Incomplete '{idProperty}' binding.");
            var artifacts = item.GetProperty("artifacts");
            var id = item.GetProperty(idProperty);
            var version = item.GetProperty("version");
            ValidateArtifacts(artifacts);
            var key = $"{id.GetString()}\0{version.GetString()}";
            Require(previous is null || string.Compare(previous, key, StringComparison.Ordinal) < 0, $"'{idProperty}' bindings are not canonical or contain a duplicate key.");
            previous = key;
            if (item.TryGetProperty("contributions", out var contributions))
            {
                var values = contributions.EnumerateArray().Select(entry => entry.GetString() ?? "").ToArray();
                Require(values.SequenceEqual(values.Order(StringComparer.Ordinal)) && values.Distinct(StringComparer.Ordinal).Count() == values.Length, "Contributions are not a canonical set.");
            }
        }
    }

    private static void ValidateArtifacts(JsonElement array)
    {
        string? previous = null;
        foreach (var artifact in array.EnumerateArray())
        {
            RequireObject(artifact, new HashSet<string>(["hash", "path"], StringComparer.Ordinal));
            var path = artifact.GetProperty("path").GetString() ?? "";
            _ = new CanonicalRelativePath(path);
            Require(artifact.GetProperty("hash").GetString() is { Length: > 0 }, "Artifact hash is empty.");
            Require(previous is null || string.Compare(previous, path, StringComparison.Ordinal) < 0, "Artifacts are not sorted by canonical path.");
            previous = path;
        }
    }

    private static void ValidateLicenseFeatures(JsonElement value)
    {
        Require(value.ValueKind == JsonValueKind.Object, "License mapping must be an object.");
        foreach (var property in value.EnumerateObject()) Require(property.Name.Length > 0 && property.Value.GetString() is { Length: > 0 }, "License mapping contains an empty key/value.");
    }

    private static void ValidateTemplates(JsonElement array)
    {
        string? previous = null;
        foreach (var item in array.EnumerateArray())
        {
            RequireObject(item, new HashSet<string>(["hash", "template_id", "template_kind", "version"], StringComparer.Ordinal));
            var key = $"{item.GetProperty("template_id").GetString()}\0{item.GetProperty("version").GetString()}\0{item.GetProperty("hash").GetString()}";
            Require(previous is null || string.Compare(previous, key, StringComparison.Ordinal) < 0, "Templates are not a canonical set.");
            previous = key;
            Require(item.GetProperty("template_kind").GetString() is "brand" or "workspace", "Unknown Template subtype.");
        }
    }

    private static void RequireObject(JsonElement value, IReadOnlySet<string> allowed)
    {
        Require(value.ValueKind == JsonValueKind.Object, "Expected object.");
        foreach (var property in value.EnumerateObject()) Require(allowed.Contains(property.Name), $"Unknown identity property '{property.Name}'.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
