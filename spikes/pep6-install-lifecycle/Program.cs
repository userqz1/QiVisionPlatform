using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

var tests = new (string Name, Func<Task> Run)[]
{
    ("two_versions_install_and_exact_replay", TwoVersionsInstallAndExactReplay),
    ("activation_and_rollback_have_monotonic_generations", ActivationAndRollbackHaveMonotonicGenerations),
    ("crash_before_version_visibility_leaves_only_pending_evidence", CrashBeforeVersionVisibilityLeavesOnlyPendingEvidence),
    ("crash_after_version_visibility_does_not_activate", CrashAfterVersionVisibilityDoesNotActivate),
    ("crash_before_activation_replace_preserves_old_pointer", CrashBeforeActivationReplacePreservesOldPointer),
    ("response_loss_after_activation_replays_without_new_generation", ResponseLossAfterActivationReplaysWithoutNewGeneration),
    ("tampered_version_cannot_replace_active_pointer", TamperedVersionCannotReplaceActivePointer),
    ("restart_can_verify_and_rollback", RestartCanVerifyAndRollback)
};

var failures = new List<string>();
foreach (var (name, run) in tests)
{
    try
    {
        await run();
        Console.WriteLine("PASS " + name);
    }
    catch (Exception exception)
    {
        failures.Add($"FAIL {name}: {exception.GetType().Name}: {exception.Message}");
        Console.Error.WriteLine(failures[^1]);
    }
}

Console.WriteLine($"TOTAL={tests.Length} PASSED={tests.Length - failures.Count} FAILED={failures.Count}");
return failures.Count == 0 ? 0 : 1;

static async Task TwoVersionsInstallAndExactReplay() => await InRoot(async root =>
{
    var manager = new PilotInstallationManager(root);
    var v1 = await CreateExportAsync(root, "export-v1", "pilot.camera", "dist-v1", "one");
    var v2 = await CreateExportAsync(root, "export-v2", "pilot.camera", "dist-v2", "two");
    await manager.InstallAsync(v1, "pilot.camera", "dist-v1");
    await manager.InstallAsync(v2, "pilot.camera", "dist-v2");
    await manager.InstallAsync(v1, "pilot.camera", "dist-v1");
    await File.WriteAllTextAsync(Path.Combine(v1, "payload.txt"), "changed");
    await ExpectAsync<InvalidDataException>(() => manager.InstallAsync(v1, "pilot.camera", "dist-v1"));
    Assert(Directory.Exists(manager.VersionPath("pilot.camera", "dist-v1")), "v1 was lost.");
    Assert(Directory.Exists(manager.VersionPath("pilot.camera", "dist-v2")), "v2 was lost.");
});

static async Task ActivationAndRollbackHaveMonotonicGenerations() => await InRoot(async root =>
{
    var manager = await InstalledPairAsync(root);
    var one = await manager.ActivateAsync("pilot.camera", "dist-v1");
    var two = await manager.ActivateAsync("pilot.camera", "dist-v2");
    var three = await manager.ActivateAsync("pilot.camera", "dist-v1");
    Assert(one.Generation == 1 && two.Generation == 2 && three.Generation == 3, "Activation generations were not monotonic.");
    Assert((await manager.ReadActiveAsync("pilot.camera")) == three, "Rollback did not select v1.");
});

static async Task CrashBeforeVersionVisibilityLeavesOnlyPendingEvidence() => await InRoot(async root =>
{
    var manager = new PilotInstallationManager(root);
    var export = await CreateExportAsync(root, "export", "pilot.camera", "dist-v1", "one");
    await ExpectAsync<InjectedCrashException>(() => manager.InstallAsync(export, "pilot.camera", "dist-v1", CrashPoint.BeforeVersionVisible));
    Assert(!Directory.Exists(manager.VersionPath("pilot.camera", "dist-v1")), "A partial version became visible.");
    Assert(Directory.EnumerateDirectories(manager.ProductRoot("pilot.camera"), "*.pending-*", SearchOption.TopDirectoryOnly).Any(), "Pending evidence was deleted.");
});

static async Task CrashAfterVersionVisibilityDoesNotActivate() => await InRoot(async root =>
{
    var manager = await InstalledPairAsync(root, installV2: false);
    var old = await manager.ActivateAsync("pilot.camera", "dist-v1");
    var v2 = await CreateExportAsync(root, "export-v2", "pilot.camera", "dist-v2", "two");
    await ExpectAsync<InjectedCrashException>(() => manager.InstallAsync(v2, "pilot.camera", "dist-v2", CrashPoint.AfterVersionVisible));
    Assert(Directory.Exists(manager.VersionPath("pilot.camera", "dist-v2")), "Completed v2 was not visible.");
    Assert((await manager.ReadActiveAsync("pilot.camera")) == old, "Install crash changed activation.");
});

static async Task CrashBeforeActivationReplacePreservesOldPointer() => await InRoot(async root =>
{
    var manager = await InstalledPairAsync(root);
    var old = await manager.ActivateAsync("pilot.camera", "dist-v1");
    await ExpectAsync<InjectedCrashException>(() => manager.ActivateAsync("pilot.camera", "dist-v2", CrashPoint.BeforeActivationReplace));
    Assert((await manager.ReadActiveAsync("pilot.camera")) == old, "A temporary activation became visible.");
});

static async Task ResponseLossAfterActivationReplaysWithoutNewGeneration() => await InRoot(async root =>
{
    var manager = await InstalledPairAsync(root);
    await manager.ActivateAsync("pilot.camera", "dist-v1");
    await ExpectAsync<InjectedCrashException>(() => manager.ActivateAsync("pilot.camera", "dist-v2", CrashPoint.AfterActivationVisible));
    var visible = await manager.ReadActiveAsync("pilot.camera") ?? throw new InvalidDataException("Activation was not committed.");
    var replay = await new PilotInstallationManager(root).ActivateAsync("pilot.camera", "dist-v2");
    Assert(visible == replay && replay.Generation == 2, "Response-loss replay changed activation identity.");
});

static async Task TamperedVersionCannotReplaceActivePointer() => await InRoot(async root =>
{
    var manager = await InstalledPairAsync(root);
    var old = await manager.ActivateAsync("pilot.camera", "dist-v1");
    await File.WriteAllTextAsync(Path.Combine(manager.VersionPath("pilot.camera", "dist-v2"), "payload.txt"), "tampered");
    var before = await File.ReadAllBytesAsync(manager.ActivationPath("pilot.camera"));
    await ExpectAsync<InvalidDataException>(() => manager.ActivateAsync("pilot.camera", "dist-v2"));
    var after = await File.ReadAllBytesAsync(manager.ActivationPath("pilot.camera"));
    Assert(before.AsSpan().SequenceEqual(after), "Failed activation changed the pointer bytes.");
    Assert((await manager.ReadActiveAsync("pilot.camera")) == old, "Failed activation changed the active version.");
});

static async Task RestartCanVerifyAndRollback() => await InRoot(async root =>
{
    var first = await InstalledPairAsync(root);
    await first.ActivateAsync("pilot.camera", "dist-v1");
    await first.ActivateAsync("pilot.camera", "dist-v2");
    var reopened = new PilotInstallationManager(root);
    await reopened.VerifyInstalledAsync("pilot.camera", "dist-v1");
    await reopened.VerifyInstalledAsync("pilot.camera", "dist-v2");
    var rolledBack = await reopened.ActivateAsync("pilot.camera", "dist-v1");
    Assert(rolledBack.Generation == 3 && rolledBack.DistributionId == "dist-v1", "Restarted manager could not roll back.");
});

static async Task<PilotInstallationManager> InstalledPairAsync(string root, bool installV2 = true)
{
    var manager = new PilotInstallationManager(root);
    var v1 = await CreateExportAsync(root, "export-v1", "pilot.camera", "dist-v1", "one");
    await manager.InstallAsync(v1, "pilot.camera", "dist-v1");
    if (installV2)
    {
        var v2 = await CreateExportAsync(root, "export-v2", "pilot.camera", "dist-v2", "two");
        await manager.InstallAsync(v2, "pilot.camera", "dist-v2");
    }
    return manager;
}

static async Task<string> CreateExportAsync(string root, string name, string productId, string distributionId, string payload)
{
    var directory = Path.Combine(root, name);
    Directory.CreateDirectory(directory);
    var bytes = System.Text.Encoding.UTF8.GetBytes(payload);
    await File.WriteAllBytesAsync(Path.Combine(directory, "payload.txt"), bytes);
    var manifest = new DistributionManifest(productId, distributionId,
        [new ManifestFile("payload.txt", bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)))]);
    await File.WriteAllBytesAsync(Path.Combine(directory, "distribution-manifest.json"), JsonSerializer.SerializeToUtf8Bytes(manifest, SpikeJson.Options));
    return directory;
}

static async Task InRoot(Func<string, Task> action)
{
    var root = Path.Combine(Path.GetTempPath(), "qivision-pep6-install-spike", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    try { await action(root); }
    finally { try { Directory.Delete(root, true); } catch { } }
}

static async Task ExpectAsync<T>(Func<Task> action) where T : Exception
{
    try { await action(); }
    catch (T) { return; }
    throw new InvalidOperationException("Expected " + typeof(T).Name + ".");
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

internal enum CrashPoint { None, BeforeVersionVisible, AfterVersionVisible, BeforeActivationReplace, AfterActivationVisible }
internal sealed class InjectedCrashException(string point) : Exception(point);
internal sealed record ManifestFile(string Path, long Length, string Sha256);
internal sealed record DistributionManifest(string ProductId, string DistributionId, IReadOnlyList<ManifestFile> Files);
internal sealed record ActivationPointer(string ProductId, string DistributionId, long Generation, DateTimeOffset UpdatedUtc);
internal static class SpikeJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = false };
}

internal sealed class PilotInstallationManager
{
    private static readonly Regex SafeId = new("^[a-z0-9][a-z0-9._-]{0,127}$", RegexOptions.CultureInvariant);
    private readonly string root;

    public PilotInstallationManager(string root)
    {
        this.root = Path.GetFullPath(root);
        Directory.CreateDirectory(this.root);
        RejectReparse(new DirectoryInfo(this.root));
    }

    public string ProductRoot(string productId) => Contained("products", Id(productId));
    public string VersionPath(string productId, string distributionId) => Contained("products", Id(productId), "versions", Id(distributionId));
    public string ActivationPath(string productId) => Contained("products", Id(productId), "activation.json");

    public async Task InstallAsync(string exportRoot, string productId, string distributionId, CrashPoint crash = CrashPoint.None)
    {
        var expected = await ReadAndVerifyAsync(exportRoot, productId, distributionId);
        var versions = Contained("products", Id(productId), "versions");
        Directory.CreateDirectory(versions);
        var destination = VersionPath(productId, distributionId);
        if (Directory.Exists(destination))
        {
            await VerifyTreeAsync(destination, expected);
            return;
        }

        var pending = Path.Combine(ProductRoot(productId), Id(distributionId) + ".pending-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pending);
        foreach (var file in expected.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            var target = Path.Combine(pending, file.Key);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await WriteThroughAsync(target, file.Value);
        }
        await VerifyTreeAsync(pending, expected);
        if (crash == CrashPoint.BeforeVersionVisible) throw new InjectedCrashException(nameof(CrashPoint.BeforeVersionVisible));
        Directory.Move(pending, destination);
        if (crash == CrashPoint.AfterVersionVisible) throw new InjectedCrashException(nameof(CrashPoint.AfterVersionVisible));
    }

    public async Task<ActivationPointer> ActivateAsync(string productId, string distributionId, CrashPoint crash = CrashPoint.None)
    {
        await VerifyInstalledAsync(productId, distributionId);
        var current = await ReadActiveAsync(productId);
        if (current?.DistributionId == distributionId) return current;
        var next = new ActivationPointer(productId, distributionId, (current?.Generation ?? 0) + 1, DateTimeOffset.UtcNow);
        var path = ActivationPath(productId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".pending-" + Guid.NewGuid().ToString("N");
        await WriteThroughAsync(temporary, JsonSerializer.SerializeToUtf8Bytes(next, SpikeJson.Options));
        if (crash == CrashPoint.BeforeActivationReplace) throw new InjectedCrashException(nameof(CrashPoint.BeforeActivationReplace));
        File.Move(temporary, path, true);
        if (crash == CrashPoint.AfterActivationVisible) throw new InjectedCrashException(nameof(CrashPoint.AfterActivationVisible));
        return next;
    }

    public async Task VerifyInstalledAsync(string productId, string distributionId)
    {
        var path = VersionPath(productId, distributionId);
        var expected = await ReadAndVerifyAsync(path, productId, distributionId);
        await VerifyTreeAsync(path, expected);
    }

    public async Task<ActivationPointer?> ReadActiveAsync(string productId)
    {
        var path = ActivationPath(productId);
        if (!File.Exists(path)) return null;
        RejectReparse(new FileInfo(path));
        var pointer = JsonSerializer.Deserialize<ActivationPointer>(await File.ReadAllBytesAsync(path), SpikeJson.Options)
            ?? throw new InvalidDataException("Activation pointer is empty.");
        if (pointer.ProductId != productId || pointer.Generation <= 0) throw new InvalidDataException("Activation pointer is invalid.");
        await VerifyInstalledAsync(productId, pointer.DistributionId);
        return pointer;
    }

    private async Task<Dictionary<string, byte[]>> ReadAndVerifyAsync(string directory, string productId, string distributionId)
    {
        var manifestPath = Path.Combine(directory, "distribution-manifest.json");
        RejectReparse(new DirectoryInfo(directory));
        RejectReparse(new FileInfo(manifestPath));
        var manifestBytes = await File.ReadAllBytesAsync(manifestPath);
        var manifest = JsonSerializer.Deserialize<DistributionManifest>(manifestBytes, SpikeJson.Options)
            ?? throw new InvalidDataException("Manifest is empty.");
        if (manifest.ProductId != productId || manifest.DistributionId != distributionId) throw new InvalidDataException("Manifest identity mismatch.");
        var result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase) { ["distribution-manifest.json"] = manifestBytes };
        foreach (var file in manifest.Files)
        {
            if (!SafeRelative(file.Path) || !result.TryAdd(file.Path, await File.ReadAllBytesAsync(Path.Combine(directory, file.Path))))
                throw new InvalidDataException("Manifest path is invalid or duplicated.");
            var bytes = result[file.Path];
            if (bytes.LongLength != file.Length || Convert.ToHexStringLower(SHA256.HashData(bytes)) != file.Sha256)
                throw new InvalidDataException("Payload integrity mismatch.");
        }
        return result;
    }

    private static async Task VerifyTreeAsync(string directory, IReadOnlyDictionary<string, byte[]> expected)
    {
        var files = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(directory, path).Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
        if (files.Count != expected.Count) throw new InvalidDataException("Installed tree has extra or missing files.");
        foreach (var item in expected)
        {
            if (!files.TryGetValue(item.Key, out var path) || !(await File.ReadAllBytesAsync(path)).AsSpan().SequenceEqual(item.Value))
                throw new InvalidDataException("Installed tree differs from the verified export.");
        }
    }

    private static async Task WriteThroughAsync(string path, ReadOnlyMemory<byte> bytes)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await stream.WriteAsync(bytes);
        await stream.FlushAsync();
        stream.Flush(true);
    }

    private string Contained(params string[] parts)
    {
        var path = Path.GetFullPath(Path.Combine([root, .. parts]));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Path escaped the spike root.");
        return path;
    }

    private static string Id(string value) => SafeId.IsMatch(value) ? value : throw new ArgumentException("Identity is not path-safe.");
    private static bool SafeRelative(string value) => !string.IsNullOrWhiteSpace(value) && !Path.IsPathFullyQualified(value) &&
        !value.Contains('\\') && value.Split('/').All(part => part.Length > 0 && part is not "." and not "..");
    private static void RejectReparse(FileSystemInfo info)
    {
        info.Refresh();
        if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Missing or reparse path: " + info.FullName);
    }
}
