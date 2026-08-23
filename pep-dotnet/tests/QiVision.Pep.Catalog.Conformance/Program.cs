using System.Text;
using System.Text.Json;
using QiVision.Pep.Catalog;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;

var scenarios = new (string Name, Func<Task> Run)[]
{
    ("definition_create_open_list_and_conditional_save", DefinitionLifecycleAsync),
    ("definition_concurrent_compare_and_swap_has_one_winner", DefinitionConcurrencyAsync),
    ("definition_replace_retries_transient_windows_sharing_conflicts", DefinitionReplaceRetriesTransientWindowsSharingConflictsAsync),
    ("definition_rejects_mismatched_snapshot_and_identity_change", DefinitionIntegrityAsync),
    ("asset_put_get_verify_and_immutable_conflict", AssetLifecycleAsync),
    ("asset_concurrent_immutable_put_has_one_winner", AssetConcurrencyAsync),
    ("asset_enumeration_is_stable_paged_and_range_filtered", AssetEnumerationAsync),
    ("shared_version_range_contract_is_enforced", SharedVersionRangeContractAsync),
    ("asset_tampering_is_never_returned", AssetTamperingAsync),
    ("release_capability_index_is_sorted_and_change_sensitive", ReleaseCapabilityIndexIsSortedAndChangeSensitiveAsync),
    ("repository_paths_are_contained", PathContainmentAsync),
    ("recovery_temporary_files_are_not_visible", RecoveryTemporaryFilesAsync)
};

static Task ReleaseCapabilityIndexIsSortedAndChangeSensitiveAsync()
{
    var firstBytes = CanonicalJson.Serialize(new
    {
        platform_release_id = "release-a",
        capabilities = new[]
        {
            new { capability_id = "cap.z", version = "1.0.0", artifacts = Array.Empty<object>(), requires = Array.Empty<string>(), excludes = Array.Empty<string>(), contributions = Array.Empty<string>() },
            new { capability_id = "cap.a", version = "1.0.0", artifacts = Array.Empty<object>(), requires = Array.Empty<string>(), excludes = Array.Empty<string>(), contributions = Array.Empty<string>() }
        }
    });
    var first = new AssetSnapshot(
        new AssetIdentity("platform-release", "release-a", "1.0.0", Sha256Digest.Compute(firstBytes)), firstBytes);
    var view = ReleaseCapabilityIndexProjection.Project("catalog-sha256-" + new string('0', 64), first);
    Check(view.Capabilities.Select(item => item.CapabilityId).SequenceEqual(["cap.a", "cap.z"]),
        "Release Capability index is not Ordinal sorted.");

    var changedBytes = CanonicalJson.Serialize(new
    {
        platform_release_id = "release-a",
        capabilities = new[]
        {
            new { capability_id = "cap.z", version = "1.0.0", artifacts = Array.Empty<object>(), requires = new[] { "cap.a" }, excludes = Array.Empty<string>(), contributions = Array.Empty<string>() },
            new { capability_id = "cap.a", version = "1.0.0", artifacts = Array.Empty<object>(), requires = Array.Empty<string>(), excludes = Array.Empty<string>(), contributions = Array.Empty<string>() }
        }
    });
    var changed = new AssetSnapshot(
        new AssetIdentity("platform-release", "release-a", "1.0.0", Sha256Digest.Compute(changedBytes)), changedBytes);
    var changedView = ReleaseCapabilityIndexProjection.Project("catalog-sha256-" + new string('1', 64), changed);
    Check(changedView.ProjectionDigest != view.ProjectionDigest,
        "Capability membership drift did not change the Release index projection digest.");
    return Task.CompletedTask;
}

var failures = 0;
foreach (var scenario in scenarios)
{
    try
    {
        await scenario.Run();
        Console.WriteLine($"PASS {scenario.Name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {scenario.Name}: {exception}");
    }
}

Console.WriteLine($"Catalog conformance: {scenarios.Length - failures}/{scenarios.Length} PASS");
return failures == 0 ? 0 : 1;

static Task SharedVersionRangeContractAsync()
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
            Check(
                range.Includes(version) == item.GetProperty("matches").GetBoolean(),
                $"Range '{rangeText}' produced the wrong result for '{version}'.");
        }
    }

    foreach (var rejected in vectors.RootElement.GetProperty("rejected").EnumerateArray())
    {
        var rangeText = rejected.GetString() ?? "";
        try
        {
            _ = SemanticVersionRange.Parse(rangeText);
        }
        catch (CatalogException exception) when (exception.Code == CatalogErrorCodes.InvalidVersionRange)
        {
            continue;
        }

        throw new InvalidOperationException($"Catalog accepted forbidden version range '{rangeText}'.");
    }

    return Task.CompletedTask;
}

static async Task DefinitionLifecycleAsync()
{
    using var root = TestRoot.Create();
    var repository = new FileDefinitionRepository(Path.Combine(root.Path, "definitions"));
    var original = DefinitionBytes("mock.viewer", "Mock Viewer");
    var snapshot = DefinitionCatalog.CreateSnapshot(original);
    Check(await repository.CreateIfAbsentAsync(snapshot, default), "Initial create must succeed.");
    Check(!await repository.CreateIfAbsentAsync(snapshot, default), "Duplicate create must not overwrite.");

    var opened = await repository.OpenAsync("mock.viewer", "1.0.0", default)
        ?? throw new InvalidOperationException("Created Definition must open.");
    Check(opened.SourceBytes.Span.SequenceEqual(original.Span), "Open must return exact source bytes.");

    var second = DefinitionCatalog.CreateSnapshot(DefinitionBytes("aaa.viewer", "AAA Viewer"));
    Check(await repository.CreateIfAbsentAsync(second, default), "Second Definition create must succeed.");
    var listed = await repository.ListAsync(null, null, default);
    Check(listed.Items.Select(item => item.ProductId).SequenceEqual(["aaa.viewer", "mock.viewer"]), "Definitions must use stable ordinal ordering.");

    var reformatted = Pretty(original);
    var saveResult = await repository.ConditionalSaveAsync(
        "mock.viewer",
        "1.0.0",
        opened.Summary.SourceRevision,
        reformatted,
        default);
    Check(saveResult.Outcome == DefinitionSaveOutcome.Saved && saveResult.Saved is not null,
        "Conditional save with the current source revision must succeed.");
    var saved = saveResult.Saved
        ?? throw new InvalidOperationException("Saved outcome did not carry its approved payload.");
    Check(saved.SemanticDigest == opened.Summary.SemanticDigest, "Whitespace-only save must preserve semantic digest.");
    Check(saved.SourceRevision != opened.Summary.SourceRevision, "Whitespace-only save must change source revision.");

    var stale = await repository.ConditionalSaveAsync(
        "mock.viewer",
        "1.0.0",
        opened.Summary.SourceRevision,
        original,
        default);
    Check(stale.Outcome == DefinitionSaveOutcome.RevisionConflict && stale.Saved is null,
        "Stale source revision must be distinguishable from a missing Definition.");
    var afterStale = await repository.OpenAsync("mock.viewer", "1.0.0", default);
    Check(afterStale is not null && afterStale.SourceBytes.Span.SequenceEqual(reformatted.Span), "Stale save must leave current bytes unchanged.");

    var missing = await repository.ConditionalSaveAsync(
        "missing.viewer",
        "1.0.0",
        opened.Summary.SourceRevision,
        DefinitionBytes("missing.viewer", "Missing Viewer"),
        default);
    Check(missing.Outcome == DefinitionSaveOutcome.NotFound && missing.Saved is null,
        "Missing Definition must have its own observable outcome.");
    Check(await repository.OpenAsync("missing.viewer", "1.0.0", default) is null,
        "Rejected missing save must not create bytes.");
}

static async Task DefinitionConcurrencyAsync()
{
    using var root = TestRoot.Create();
    var repository = new FileDefinitionRepository(Path.Combine(root.Path, "definitions"));
    var original = DefinitionCatalog.CreateSnapshot(DefinitionBytes("mock.concurrent", "Original"));
    Check(await repository.CreateIfAbsentAsync(original, default), "Initial create must succeed.");
    var leftBytes = DefinitionBytes("mock.concurrent", "Left");
    var rightBytes = DefinitionBytes("mock.concurrent", "Right");

    var left = Task.Run(async () => await repository.ConditionalSaveAsync(
        "mock.concurrent", "1.0.0", original.Summary.SourceRevision, leftBytes, default));
    var right = Task.Run(async () => await repository.ConditionalSaveAsync(
        "mock.concurrent", "1.0.0", original.Summary.SourceRevision, rightBytes, default));
    var results = await Task.WhenAll(left, right);
    Check(results.Count(result => result.Outcome == DefinitionSaveOutcome.Saved) == 1,
        "Concurrent CAS saves must have exactly one winner.");
    Check(results.Count(result => result.Outcome == DefinitionSaveOutcome.RevisionConflict) == 1,
        "Concurrent CAS loser must report a revision conflict.");

    var opened = await repository.OpenAsync("mock.concurrent", "1.0.0", default)
        ?? throw new InvalidOperationException("Winning Definition must remain readable.");
    Check(opened.SourceBytes.Span.SequenceEqual(leftBytes.Span) || opened.SourceBytes.Span.SequenceEqual(rightBytes.Span),
        "Stored bytes must be one complete winner, never a partial mix.");
}

static async Task DefinitionReplaceRetriesTransientWindowsSharingConflictsAsync()
{
    using var root = TestRoot.Create();
    var definitionsRoot = Path.Combine(root.Path, "definitions");
    var repository = new FileDefinitionRepository(definitionsRoot);
    var original = DefinitionBytes("mock.sharing", "Original");
    var created = DefinitionCatalog.CreateSnapshot(original);
    Check(await repository.CreateIfAbsentAsync(created, default), "Initial create must succeed.");
    var path = Path.Combine(definitionsRoot, "mock.sharing", "1.0.0", FileDefinitionRepository.DefinitionFileName);

    Task<DefinitionConditionalSaveResult> save;
    using (var blocker = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        save = repository.ConditionalSaveAsync(
            "mock.sharing",
            "1.0.0",
            created.Summary.SourceRevision,
            DefinitionBytes("mock.sharing", "Updated"),
            default).AsTask();
        await Task.Delay(50);
        if (OperatingSystem.IsWindows())
        {
            Check(!save.IsCompleted, "Windows Catalog replace did not encounter the controlled sharing conflict.");
        }
    }

    var result = await save;
    Check(result.Outcome == DefinitionSaveOutcome.Saved && result.Saved is not null,
        "Catalog replace did not recover after the transient sharing conflict cleared.");
}

static async Task DefinitionIntegrityAsync()
{
    using var root = TestRoot.Create();
    var repository = new FileDefinitionRepository(Path.Combine(root.Path, "definitions"));
    var valid = DefinitionCatalog.CreateSnapshot(DefinitionBytes("mock.integrity", "Valid"));
    var forged = valid with { Summary = valid.Summary with { DisplayName = "Forged" } };
    await ExpectCatalogAsync(
        CatalogErrorCodes.DefinitionIntegrity,
        async () => _ = await repository.CreateIfAbsentAsync(forged, default));

    Check(await repository.CreateIfAbsentAsync(valid, default), "Valid snapshot must create.");
    var changedIdentity = DefinitionBytes("mock.other", "Other");
    await ExpectCatalogAsync(
        CatalogErrorCodes.DefinitionIdentityMismatch,
        async () => _ = await repository.ConditionalSaveAsync(
            "mock.integrity", "1.0.0", valid.Summary.SourceRevision, changedIdentity, default));
    var opened = await repository.OpenAsync("mock.integrity", "1.0.0", default);
    Check(opened is not null && opened.SourceBytes.Span.SequenceEqual(valid.SourceBytes.Span), "Identity-changing save must not mutate the original.");
    var storedPath = Path.Combine(root.Path, "definitions", "mock.integrity", "1.0.0", FileDefinitionRepository.DefinitionFileName);
    await File.WriteAllBytesAsync(storedPath, changedIdentity);
    await ExpectCatalogAsync(
        CatalogErrorCodes.DefinitionIdentityMismatch,
        async () => _ = await repository.OpenAsync("mock.integrity", "1.0.0", default));
}

static async Task AssetLifecycleAsync()
{
    using var root = TestRoot.Create();
    var repository = new FileAssetRepository(Path.Combine(root.Path, "assets"));
    var bytes = Bytes("template-one");
    var identity = new AssetIdentity("template", "tpl.mock.one", "1.0.0", Sha256Digest.Compute(bytes.Span));
    var snapshot = new AssetSnapshot(identity, bytes);
    Check(await repository.PutImmutableAsync(snapshot, default), "First immutable put must succeed.");
    Check(!await repository.PutImmutableAsync(snapshot, default), "Exact repeated put must be idempotent and report existing.");
    Check(await repository.VerifyAsync(identity, default), "Stored asset must verify.");
    var read = await repository.GetAsync(identity, default);
    Check(read is not null && read.Bytes.Span.SequenceEqual(bytes.Span), "Get must return exact verified bytes.");

    var otherBytes = Bytes("template-two");
    var conflict = new AssetSnapshot(
        identity with { Digest = Sha256Digest.Compute(otherBytes.Span) },
        otherBytes);
    await ExpectCatalogAsync(
        CatalogErrorCodes.AssetImmutableConflict,
        async () => _ = await repository.PutImmutableAsync(conflict, default));
    var afterConflict = await repository.GetAsync(identity, default);
    Check(afterConflict is not null && afterConflict.Bytes.Span.SequenceEqual(bytes.Span), "Immutable conflict must preserve original bytes.");

    var badDigest = new AssetSnapshot(identity with { Id = "tpl.mock.bad" }, Bytes("wrong-content"));
    await ExpectCatalogAsync(
        CatalogErrorCodes.AssetDigestMismatch,
        async () => _ = await repository.PutImmutableAsync(badDigest, default));
}

static async Task AssetEnumerationAsync()
{
    using var root = TestRoot.Create();
    var repository = new FileAssetRepository(Path.Combine(root.Path, "assets"));
    for (var index = 69; index >= 0; index--)
    {
        await PutAssetAsync(repository, "template", $"tpl.mock.{index:D3}", "1.1.0", $"payload-{index}");
    }

    await PutAssetAsync(repository, "template", "tpl.range.low", "0.9.0", "low");
    await PutAssetAsync(repository, "template", "tpl.range.high", "2.0.0", "high");

    var all = new List<AssetIdentity>();
    string? cursor = null;
    do
    {
        var page = await repository.EnumerateAsync("template", null, cursor, default);
        all.AddRange(page.Items);
        cursor = page.NextCursor;
    }
    while (cursor is not null);

    Check(all.Count == 72, "Paging must return every asset exactly once.");
    var keys = all.Select(item => $"{item.Id}\u001f{item.Version}\u001f{item.Digest.Hex}").ToArray();
    Check(keys.SequenceEqual(keys.Order(StringComparer.Ordinal)), "Asset enumeration must be stable ordinal order across pages.");
    Check(keys.Distinct(StringComparer.Ordinal).Count() == keys.Length, "Paging must not duplicate an asset.");

    var compatible = await repository.EnumerateAsync("template", ">=1.0.0 <2.0.0", null, default);
    Check(compatible.Items.Count == 64 && compatible.NextCursor is not null, "Range filtering must happen before deterministic paging.");
    var compatibleCount = compatible.Items.Count;
    cursor = compatible.NextCursor;
    while (cursor is not null)
    {
        var page = await repository.EnumerateAsync("template", ">=1.0.0 <2.0.0", cursor, default);
        compatibleCount += page.Items.Count;
        cursor = page.NextCursor;
    }

    Check(compatibleCount == 70, "Semantic range must include only compatible versions.");
    await ExpectCatalogAsync(
        CatalogErrorCodes.InvalidCursor,
        async () => _ = await repository.EnumerateAsync("template", null, "***", default));
    await ExpectCatalogAsync(
        CatalogErrorCodes.InvalidVersionRange,
        async () => _ = await repository.EnumerateAsync("template", "^1.0.0", null, default));
}

static async Task AssetConcurrencyAsync()
{
    using var root = TestRoot.Create();
    var repository = new FileAssetRepository(Path.Combine(root.Path, "assets"));
    var leftBytes = Bytes("left");
    var rightBytes = Bytes("right");
    var leftIdentity = new AssetIdentity("extension", "ext.mock.concurrent", "1.0.0", Sha256Digest.Compute(leftBytes.Span));
    var rightIdentity = leftIdentity with { Digest = Sha256Digest.Compute(rightBytes.Span) };
    var left = Task.Run(() => CapturePutAsync(repository, new AssetSnapshot(leftIdentity, leftBytes)));
    var right = Task.Run(() => CapturePutAsync(repository, new AssetSnapshot(rightIdentity, rightBytes)));
    var results = await Task.WhenAll(left, right);

    Check(results.Count(result => result == "stored") == 1, "Concurrent immutable puts must have exactly one winner.");
    Check(results.Count(result => result == CatalogErrorCodes.AssetImmutableConflict) == 1,
        "Concurrent immutable loser must receive the immutable conflict code.");
    var leftStored = await repository.GetAsync(leftIdentity, default);
    var rightStored = await repository.GetAsync(rightIdentity, default);
    Check((leftStored is null) != (rightStored is null), "Exactly one complete digest binding must be visible.");
}

static async Task AssetTamperingAsync()
{
    using var root = TestRoot.Create();
    var assetRoot = Path.Combine(root.Path, "assets");
    var repository = new FileAssetRepository(assetRoot);
    var identity = await PutAssetAsync(repository, "extension", "ext.mock.panel", "0.1.0", "trusted");
    var payloadPath = Directory.EnumerateFiles(assetRoot, "*.asset", SearchOption.AllDirectories).Single();
    await File.WriteAllBytesAsync(payloadPath, Encoding.UTF8.GetBytes("tampered"));

    Check(!await repository.VerifyAsync(identity, default), "Verify must fail after tampering.");
    await ExpectCatalogAsync(
        CatalogErrorCodes.AssetDigestMismatch,
        async () => _ = await repository.GetAsync(identity, default));
    await ExpectCatalogAsync(
        CatalogErrorCodes.AssetDigestMismatch,
        async () => _ = await repository.EnumerateAsync("extension", null, null, default));
}

static async Task PathContainmentAsync()
{
    using var root = TestRoot.Create();
    var definitionRoot = Path.Combine(root.Path, "definitions");
    var assetRoot = Path.Combine(root.Path, "assets");
    var definitions = new FileDefinitionRepository(definitionRoot);
    var assets = new FileAssetRepository(assetRoot);
    await ExpectCatalogAsync(
        CatalogErrorCodes.InvalidPath,
        async () => _ = await definitions.OpenAsync("../evil", "1.0.0", default));

    var bytes = Bytes("evil");
    var digest = Sha256Digest.Compute(bytes.Span);
    await ExpectCatalogAsync(
        CatalogErrorCodes.InvalidPath,
        async () => _ = await assets.PutImmutableAsync(
            new AssetSnapshot(new AssetIdentity("template", "..\\evil", "1.0.0", digest), bytes),
            default));
    await ExpectCatalogAsync(
        CatalogErrorCodes.InvalidPath,
        async () => _ = await assets.EnumerateAsync("../template", null, null, default));

    Check(!Directory.Exists(Path.Combine(root.Path, "evil")), "Rejected paths must not create an escaped target.");
}

static async Task RecoveryTemporaryFilesAsync()
{
    using var root = TestRoot.Create();
    var definitionRoot = Path.Combine(root.Path, "definitions");
    var assetRoot = Path.Combine(root.Path, "assets");
    var definitions = new FileDefinitionRepository(definitionRoot);
    var assets = new FileAssetRepository(assetRoot);
    var snapshot = DefinitionCatalog.CreateSnapshot(DefinitionBytes("mock.recovery", "Recovery"));
    Check(await definitions.CreateIfAbsentAsync(snapshot, default), "Definition create must succeed.");
    var definitionDirectory = Path.Combine(definitionRoot, "mock.recovery", "1.0.0");
    await File.WriteAllTextAsync(Path.Combine(definitionDirectory, ".product-definition.json.pending-crash"), "partial");
    var identity = await PutAssetAsync(assets, "template", "tpl.mock.recovery", "1.0.0", "complete");
    var assetDirectory = Path.Combine(assetRoot, identity.Kind, identity.Id, identity.Version);
    await File.WriteAllTextAsync(Path.Combine(assetDirectory, $".{identity.Digest.Hex}.asset.pending-crash"), "partial");

    var definitionsPage = await definitions.ListAsync(null, null, default);
    var assetsPage = await assets.EnumerateAsync("template", null, null, default);
    Check(definitionsPage.Items.Count == 1, "Pending Definition file must not become visible.");
    Check(assetsPage.Items.Count == 1 && assetsPage.Items[0] == identity, "Pending asset file must not become visible.");
}

static ReadOnlyMemory<byte> DefinitionBytes(string productId, string displayName)
{
    return JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object?>
    {
        ["schema"] = "pep.product-definition/v0.1",
        ["identity"] = new Dictionary<string, object?>
        {
            ["product_id"] = productId,
            ["product_version"] = "1.0.0",
            ["display_name"] = displayName,
            ["family"] = "mock",
            ["owner_team"] = "mock-team"
        },
        ["platform_release"] = new Dictionary<string, object?> { ["compat_range"] = ">=1.0.0 <2.0.0" },
        ["capabilities"] = new[] { "cap.studio.shell" },
        ["extensions"] = Array.Empty<object>(),
        ["template"] = "tpl.mock.default",
        ["brand"] = "brand.mock.default",
        ["licensing"] = new Dictionary<string, object?>
        {
            ["feature_map"] = new Dictionary<string, string>()
        }
    });
}

static ReadOnlyMemory<byte> Pretty(ReadOnlyMemory<byte> source)
{
    using var document = JsonDocument.Parse(source);
    return JsonSerializer.SerializeToUtf8Bytes(document.RootElement, new JsonSerializerOptions { WriteIndented = true });
}

static ReadOnlyMemory<byte> Bytes(string value) => Encoding.UTF8.GetBytes(value);

static async Task<AssetIdentity> PutAssetAsync(
    FileAssetRepository repository,
    string kind,
    string id,
    string version,
    string content)
{
    var bytes = Bytes(content);
    var identity = new AssetIdentity(kind, id, version, Sha256Digest.Compute(bytes.Span));
    Check(await repository.PutImmutableAsync(new AssetSnapshot(identity, bytes), default), "New asset must be stored.");
    return identity;
}

static async Task<string> CapturePutAsync(FileAssetRepository repository, AssetSnapshot asset)
{
    try
    {
        return await repository.PutImmutableAsync(asset, default) ? "stored" : "existing";
    }
    catch (CatalogException exception)
    {
        return exception.Code;
    }
}

static async Task ExpectCatalogAsync(string code, Func<Task> action)
{
    try
    {
        await action();
    }
    catch (CatalogException exception) when (string.Equals(exception.Code, code, StringComparison.Ordinal))
    {
        return;
    }

    throw new InvalidOperationException($"Expected CatalogException {code}.");
}

static void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

file sealed class TestRoot : IDisposable
{
    private static readonly string BasePath = System.IO.Path.GetFullPath(
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qivision-pep-catalog-conformance"));

    private TestRoot(string path)
    {
        Path = path;
    }

    public string Path { get; }

    public static TestRoot Create()
    {
        var path = System.IO.Path.Combine(BasePath, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return new TestRoot(path);
    }

    public void Dispose()
    {
        var resolved = System.IO.Path.GetFullPath(Path);
        var prefix = BasePath + System.IO.Path.DirectorySeparatorChar;
        if (!resolved.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Refusing to remove a test directory outside the conformance root.");
        }

        if (Directory.Exists(resolved))
        {
            Directory.Delete(resolved, recursive: true);
        }
    }
}
