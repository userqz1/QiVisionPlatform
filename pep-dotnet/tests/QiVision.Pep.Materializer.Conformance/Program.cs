using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Materializer;

var tests = new (string Name, Action Run)[]
{
    ("approved_plan_generates_five_deterministic_artifacts", ApprovedPlanGeneratesFiveDeterministicArtifacts),
    ("plan_projection_digest_and_canonical_bytes_are_enforced", PlanProjectionDigestAndCanonicalBytesAreEnforced),
    ("template_identity_and_verified_digest_are_enforced", TemplateIdentityAndVerifiedDigestAreEnforced),
    ("missing_or_extra_template_assets_are_rejected", MissingOrExtraTemplateAssetsAreRejected),
    ("closed_artifact_type_list_is_enforced", ClosedArtifactTypeListIsEnforced),
    ("missing_contribution_is_rejected", MissingContributionIsRejected),
    ("plan_and_brand_paths_are_canonical_and_unique", PlanAndBrandPathsAreCanonicalAndUnique),
    ("contributions_and_workspace_panels_are_materialized_canonically", ContributionsAndWorkspacePanelsAreMaterializedCanonically),
    ("factory_internal_fields_are_rejected", FactoryInternalFieldsAreRejected)
};

var failed = 0;
foreach (var test in tests)
{
    try
    {
        test.Run();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception exception)
    {
        failed++;
        Console.Error.WriteLine($"FAIL {test.Name}: {exception}");
    }
}

Console.WriteLine($"RESULT {tests.Length - failed}/{tests.Length} PASS");
return failed == 0 ? 0 : 1;

static void ApprovedPlanGeneratesFiveDeterministicArtifacts()
{
    var root = FindRepositoryRoot();
    var plan = ReadApprovedPlan(root);
    var inputs = CreateApprovedInputs();
    var materializer = new CompositionMaterializer();
    var first = materializer.Materialize(new MaterializationRequest(plan, inputs));
    var second = materializer.Materialize(new MaterializationRequest(plan, inputs.Reverse().ToArray()));

    Assert(first.PlanDigest.Hex == "070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e", "Approved Plan digest changed.");
    Assert(first.Artifacts.Count == 5, "Materializer must produce exactly five artifacts.");
    Assert(
        first.Artifacts.Select(item => item.ArtifactType).Order(StringComparer.Ordinal).SequenceEqual(MaterializedArtifactTypes.All.Order(StringComparer.Ordinal)),
        "Materializer output differs from the closed artifact type list.");

    var expectedPaths = new[]
    {
        MaterializedArtifactPaths.BrandIndex,
        MaterializedArtifactPaths.CompositionManifest,
        MaterializedArtifactPaths.DefaultWorkspace,
        MaterializedArtifactPaths.InstallDescriptor,
        MaterializedArtifactPaths.ModuleRegistrations
    };
    Assert(first.Artifacts.Select(item => item.Path.Value).SequenceEqual(expectedPaths), "Materialized output paths are incomplete or unstable.");
    Assert(first.Artifacts.Select(item => item.Path.Value).Distinct(StringComparer.Ordinal).Count() == 5, "Materialized output paths are not unique.");
    Assert(
        File.ReadAllText(Path.Combine(root, "docs", "pep", "examples", "expected-distribution-tree.md"), Encoding.UTF8)
            is var tree && expectedPaths.All(path => tree.Contains(path, StringComparison.Ordinal)),
        "Closed output paths differ from the approved expected distribution tree.");
    var approvedAssets = File.ReadAllText(Path.Combine(root, "docs", "pep", "examples", "asset-library.example.yaml"), Encoding.UTF8);
    Assert(
        inputs.All(input => approvedAssets.Contains($"template_id: {input.Identity.TemplateId}", StringComparison.Ordinal) &&
                            approvedAssets.Contains($"hash: {input.Identity.PlanHash}", StringComparison.Ordinal)),
        "Materializer inputs do not match the approved Template/Brand fixture identities.");

    for (var index = 0; index < first.Artifacts.Count; index++)
    {
        var left = first.Artifacts[index];
        var right = second.Artifacts[index];
        Assert(left.ArtifactType == right.ArtifactType && left.Path == right.Path, "Input enumeration order changed output identity.");
        Assert(left.Bytes.Span.SequenceEqual(right.Bytes.Span), $"Input enumeration order changed bytes for {left.Path}.");
        Assert(left.Digest == right.Digest && left.Digest == Sha256Digest.Compute(left.Bytes.Span), $"Output digest mismatch for {left.Path}.");
        Assert(CanonicalJson.Canonicalize(left.Bytes.Span).AsSpan().SequenceEqual(left.Bytes.Span), $"Output is not canonical JSON: {left.Path}.");
        Assert(left.MediaType == "application/json", "Materialized declarative artifacts must use JSON media type.");
        AssertNoFactoryOrAbsolutePathFields(left.Bytes.Span);
    }

    using var composition = JsonDocument.Parse(Find(first, MaterializedArtifactTypes.CompositionManifest).Bytes);
    Assert(composition.RootElement.GetProperty("plan_digest").GetString() == plan.Digest.Tagged, "Composition Manifest does not bind the Plan digest.");
    Assert(composition.RootElement.GetProperty("templates").EnumerateArray().All(item => item.GetProperty("source_bytes_digest").GetString()!.StartsWith("sha256:", StringComparison.Ordinal)), "Composition Manifest does not bind exact source bytes.");
    using var install = JsonDocument.Parse(Find(first, MaterializedArtifactTypes.InstallDescriptor).Bytes);
    Assert(
        install.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("path").GetString()).SequenceEqual(new[]
        {
            "bin/device-acquisition-core.dll",
            "bin/studio-shell.dll",
            "bin/viewer2d-basic.dll",
            "extensions/devices-panel/devices-panel.contribution.zip"
        }),
        "Install descriptor is not the exact selected Plan artifact set.");
}

static void PlanProjectionDigestAndCanonicalBytesAreEnforced()
{
    var root = FindRepositoryRoot();
    var plan = ReadApprovedPlan(root);
    var inputs = CreateApprovedInputs();
    var materializer = new CompositionMaterializer();

    ExpectCode(
        MaterializerErrorCodes.InvalidPlan,
        () => materializer.Materialize(new MaterializationRequest(plan with { Projection = "pep.plan-core/v2" }, inputs)));
    ExpectCode(
        MaterializerErrorCodes.InvalidPlan,
        () => materializer.Materialize(new MaterializationRequest(plan with { Digest = Sha256Digest.ComputeUtf8("wrong") }, inputs)));

    using var parsed = JsonDocument.Parse(plan.CanonicalBytes);
    var pretty = JsonSerializer.SerializeToUtf8Bytes(parsed.RootElement, new JsonSerializerOptions { WriteIndented = true });
    ExpectCode(
        MaterializerErrorCodes.InvalidPlan,
        () => materializer.Materialize(new MaterializationRequest(
            new CanonicalDocument(ProjectionVersions.PlanCore, Sha256Digest.Compute(pretty), pretty),
            inputs)));
}

static void TemplateIdentityAndVerifiedDigestAreEnforced()
{
    var root = FindRepositoryRoot();
    var plan = ReadApprovedPlan(root);
    var inputs = CreateApprovedInputs().ToArray();
    var materializer = new CompositionMaterializer();
    inputs[0] = inputs[0] with { VerifiedBytesDigest = Sha256Digest.ComputeUtf8("wrong") };
    ExpectCode(
        MaterializerErrorCodes.InputIntegrity,
        () => materializer.Materialize(new MaterializationRequest(plan, inputs)));

    inputs = CreateApprovedInputs().ToArray();
    var workspace = inputs.Single(item => item.Identity.TemplateKind == "workspace");
    var wrongDocument = CreateWorkspaceBytes(templateId: "tpl.other.workspace");
    inputs[Array.IndexOf(inputs, workspace)] = workspace with
    {
        Bytes = wrongDocument,
        VerifiedBytesDigest = Sha256Digest.Compute(wrongDocument)
    };
    ExpectCode(
        MaterializerErrorCodes.InputIntegrity,
        () => materializer.Materialize(new MaterializationRequest(plan, inputs)));

    const string wrongPlanHash = "sha256:ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff";
    var cryptographicPlan = MutateApprovedPlan(root, node => node["templates"]![0]!["hash"] = wrongPlanHash);
    inputs = CreateApprovedInputs().ToArray();
    var brandIndex = Array.FindIndex(inputs, item => item.Identity.TemplateKind == "brand");
    inputs[brandIndex] = inputs[brandIndex] with
    {
        Identity = inputs[brandIndex].Identity with { PlanHash = wrongPlanHash }
    };
    ExpectCode(
        MaterializerErrorCodes.InputIntegrity,
        () => materializer.Materialize(new MaterializationRequest(cryptographicPlan, inputs)));
}

static void MissingOrExtraTemplateAssetsAreRejected()
{
    var plan = ReadApprovedPlan(FindRepositoryRoot());
    var inputs = CreateApprovedInputs();
    var materializer = new CompositionMaterializer();
    ExpectCode(
        MaterializerErrorCodes.MissingAsset,
        () => materializer.Materialize(new MaterializationRequest(plan, inputs.Take(1).ToArray())));

    var bytes = CreateWorkspaceBytes(templateId: "tpl.extra.workspace");
    var extra = new VerifiedMaterializationAsset(
        new MaterializationAssetIdentity("tpl.extra.workspace", "1.0.0", "workspace", "mock-extra"),
        Sha256Digest.Compute(bytes),
        bytes);
    ExpectCode(
        MaterializerErrorCodes.InputIntegrity,
        () => materializer.Materialize(new MaterializationRequest(plan, inputs.Append(extra).ToArray())));
}

static void ClosedArtifactTypeListIsEnforced()
{
    var plan = ReadApprovedPlan(FindRepositoryRoot());
    var inputs = CreateApprovedInputs().ToArray();
    var workspaceIndex = Array.FindIndex(inputs, item => item.Identity.TemplateKind == "workspace");
    var bytes = CreateWorkspaceBytes(artifactType: "business_source_code");
    inputs[workspaceIndex] = inputs[workspaceIndex] with
    {
        Bytes = bytes,
        VerifiedBytesDigest = Sha256Digest.Compute(bytes)
    };
    ExpectCode(
        MaterializerErrorCodes.UnsupportedArtifactType,
        () => new CompositionMaterializer().Materialize(new MaterializationRequest(plan, inputs)));
}

static void MissingContributionIsRejected()
{
    var plan = ReadApprovedPlan(FindRepositoryRoot());
    var inputs = CreateApprovedInputs().ToArray();
    var workspaceIndex = Array.FindIndex(inputs, item => item.Identity.TemplateKind == "workspace");
    var bytes = CreateWorkspaceBytes(
        panels:
        [
            new { panel_id = "panel.missing", contribution_id = "contribution.not.in.plan", dock = "left", order = 0 }
        ]);
    inputs[workspaceIndex] = inputs[workspaceIndex] with
    {
        Bytes = bytes,
        VerifiedBytesDigest = Sha256Digest.Compute(bytes)
    };
    ExpectCode(
        MaterializerErrorCodes.MissingContribution,
        () => new CompositionMaterializer().Materialize(new MaterializationRequest(plan, inputs)));
}

static void PlanAndBrandPathsAreCanonicalAndUnique()
{
    var root = FindRepositoryRoot();
    var inputs = CreateApprovedInputs();
    var invalidPathPlan = MutateApprovedPlan(root, node =>
        node["resolved_capabilities"]![0]!["artifacts"]![0]!["path"] = "C:/factory/secret.dll");
    ExpectCode(
        MaterializerErrorCodes.InvalidPlan,
        () => new CompositionMaterializer().Materialize(new MaterializationRequest(invalidPathPlan, inputs)));

    var collisionPlan = MutateApprovedPlan(root, node =>
    {
        var capabilities = node["resolved_capabilities"]!.AsArray();
        capabilities[1]!["artifacts"]![0]!["path"] = capabilities[0]!["artifacts"]![0]!["path"]!.GetValue<string>();
    });
    ExpectCode(
        MaterializerErrorCodes.PathConflict,
        () => new CompositionMaterializer().Materialize(new MaterializationRequest(collisionPlan, inputs)));

    var brandInputs = CreateApprovedInputs().ToArray();
    var brandIndex = Array.FindIndex(brandInputs, item => item.Identity.TemplateKind == "brand");
    var badBrand = CreateBrandBytes(resourcePath: "../factory/logo.svg");
    brandInputs[brandIndex] = brandInputs[brandIndex] with
    {
        Bytes = badBrand,
        VerifiedBytesDigest = Sha256Digest.Compute(badBrand)
    };
    ExpectCode(
        MaterializerErrorCodes.InputIntegrity,
        () => new CompositionMaterializer().Materialize(new MaterializationRequest(ReadApprovedPlan(root), brandInputs)));
}

static void ContributionsAndWorkspacePanelsAreMaterializedCanonically()
{
    var root = FindRepositoryRoot();
    var plan = MutateApprovedPlan(root, node =>
        node["resolved_capabilities"]![1]!["contributions"] = new JsonArray("contribution.panel.a", "contribution.panel.b"));
    var inputs = CreateApprovedInputs().ToArray();
    var workspaceIndex = Array.FindIndex(inputs, item => item.Identity.TemplateKind == "workspace");
    var bytes = CreateWorkspaceBytes(
        panels:
        [
            new { panel_id = "panel.b", contribution_id = "contribution.panel.b", dock = "right", order = 2 },
            new { panel_id = "panel.a", contribution_id = "contribution.panel.a", dock = "left", order = 1 }
        ]);
    inputs[workspaceIndex] = inputs[workspaceIndex] with
    {
        Bytes = bytes,
        VerifiedBytesDigest = Sha256Digest.Compute(bytes)
    };

    var result = new CompositionMaterializer().Materialize(new MaterializationRequest(plan, inputs));
    using var registrations = JsonDocument.Parse(Find(result, MaterializedArtifactTypes.ModuleRegistrations).Bytes);
    Assert(
        registrations.RootElement.GetProperty("registrations").EnumerateArray()
            .Select(item => item.GetProperty("contribution_id").GetString())
            .SequenceEqual(new[] { "contribution.panel.a", "contribution.panel.b" }),
        "Contribution registrations are incomplete or unstable.");
    using var workspace = JsonDocument.Parse(Find(result, MaterializedArtifactTypes.DefaultWorkspace).Bytes);
    Assert(
        workspace.RootElement.GetProperty("panels").EnumerateArray()
            .Select(item => item.GetProperty("panel_id").GetString())
            .SequenceEqual(new[] { "panel.a", "panel.b" }),
        "Workspace panels are not ordered by explicit order and stable ID.");
}

static void FactoryInternalFieldsAreRejected()
{
    var plan = ReadApprovedPlan(FindRepositoryRoot());
    var inputs = CreateApprovedInputs().ToArray();
    var workspaceIndex = Array.FindIndex(inputs, item => item.Identity.TemplateKind == "workspace");
    var node = JsonNode.Parse(CreateWorkspaceBytes())!.AsObject();
    node["factory_path"] = "C:/internal/factory/repository";
    var bytes = Encoding.UTF8.GetBytes(node.ToJsonString());
    inputs[workspaceIndex] = inputs[workspaceIndex] with
    {
        Bytes = bytes,
        VerifiedBytesDigest = Sha256Digest.Compute(bytes)
    };
    ExpectCode(
        MaterializerErrorCodes.InputIntegrity,
        () => new CompositionMaterializer().Materialize(new MaterializationRequest(plan, inputs)));
}

static CanonicalDocument ReadApprovedPlan(string root)
{
    var bytes = TrimFinalLineEnding(File.ReadAllBytes(Path.Combine(root, "docs", "pep", "examples", "canonicalization", "plan-core.canonical.json")));
    return new CanonicalDocument(ProjectionVersions.PlanCore, Sha256Digest.Compute(bytes), bytes);
}

static CanonicalDocument MutateApprovedPlan(string root, Action<JsonObject> mutation)
{
    var node = JsonNode.Parse(ReadApprovedPlan(root).CanonicalBytes.ToArray())!.AsObject();
    mutation(node);
    var bytes = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString()));
    return new CanonicalDocument(ProjectionVersions.PlanCore, Sha256Digest.Compute(bytes), bytes);
}

static IReadOnlyList<VerifiedMaterializationAsset> CreateApprovedInputs()
{
    var workspace = CreateWorkspaceBytes();
    var brand = CreateBrandBytes();
    return
    [
        new VerifiedMaterializationAsset(
            new MaterializationAssetIdentity(
                "tpl.mock.viewer-workspace",
                "1.0.0",
                "workspace",
                "mock-sha256-tpl-viewerws-1000"),
            Sha256Digest.Compute(workspace),
            workspace),
        new VerifiedMaterializationAsset(
            new MaterializationAssetIdentity(
                "brand.mock.default",
                "1.0.0",
                "brand",
                "mock-sha256-brand-default-0001"),
            Sha256Digest.Compute(brand),
            brand)
    ];
}

static byte[] CreateWorkspaceBytes(
    string templateId = "tpl.mock.viewer-workspace",
    string artifactType = MaterializedArtifactTypes.DefaultWorkspace,
    IReadOnlyList<object>? panels = null) =>
    CanonicalJson.Serialize(new
    {
        schema = "pep.materializer-template/v1",
        template_id = templateId,
        version = "1.0.0",
        template_kind = "workspace",
        artifact_type = artifactType,
        workspace = new
        {
            layout_id = "workspace.mock.default",
            panels = panels ?? []
        },
        brand = (object?)null
    });

static byte[] CreateBrandBytes(string resourcePath = "branding/mock-logo.svg") =>
    CanonicalJson.Serialize(new
    {
        schema = "pep.materializer-template/v1",
        template_id = "brand.mock.default",
        version = "1.0.0",
        template_kind = "brand",
        artifact_type = MaterializedArtifactTypes.BrandIndex,
        workspace = (object?)null,
        brand = new
        {
            display_name = "Mock Camera Viewer",
            resources = new[]
            {
                new
                {
                    resource_id = "logo.primary",
                    path = resourcePath,
                    media_type = "image/svg+xml",
                    sha256 = "sha256:0000000000000000000000000000000000000000000000000000000000000000"
                }
            }
        }
    });

static MaterializedArtifact Find(MaterializedComposition composition, string artifactType) =>
    composition.Artifacts.Single(item => item.ArtifactType == artifactType);

static void AssertNoFactoryOrAbsolutePathFields(ReadOnlySpan<byte> bytes)
{
    using var document = JsonDocument.Parse(bytes.ToArray());
    Walk(document.RootElement);

    static void Walk(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                Assert(!property.Name.Contains("factory", StringComparison.OrdinalIgnoreCase), $"Factory-internal field escaped: {property.Name}.");
                Walk(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) Walk(item);
        }
        else if (element.ValueKind == JsonValueKind.String)
        {
            var value = element.GetString()!;
            Assert(!value.Contains(":\\", StringComparison.Ordinal) && !value.StartsWith("/", StringComparison.Ordinal), $"Absolute path escaped into output: {value}.");
        }
    }
}

static void ExpectCode(string expectedCode, Action action)
{
    try
    {
        action();
    }
    catch (MaterializationException exception)
    {
        Assert(exception.Code == expectedCode, $"Expected {expectedCode}, got {exception.Code}: {exception.Message}");
        return;
    }

    throw new InvalidOperationException($"Expected MaterializationException '{expectedCode}'.");
}

static string FindRepositoryRoot()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null)
    {
        if (File.Exists(Path.Combine(directory.FullName, "decisions", "DR-PEP-003.md"))) return directory.FullName;
        directory = directory.Parent;
    }

    throw new DirectoryNotFoundException("Could not locate repository root.");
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
