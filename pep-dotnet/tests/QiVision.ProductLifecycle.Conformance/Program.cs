using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Package;
using QiVision.Pep.Testing;
using QiVision.ProductLifecycle;

var tests = new (string Name, Func<Task> Run)[]
{
    ("authoritative_package_is_independently_verified", AuthoritativePackageIsIndependentlyVerified),
    ("payload_manifest_and_sidecar_tamper_fail_closed", PayloadManifestAndSidecarTamperFailClosed),
    ("extra_file_and_path_collision_fail_closed", ExtraFileAndPathCollisionFailClosed),
    ("two_versions_install_and_exact_replay", TwoVersionsInstallAndExactReplay),
    ("crash_before_version_visibility_resumes_without_partial_version", CrashBeforeVersionVisibilityResumesWithoutPartialVersion),
    ("crash_after_version_visibility_finalizes_same_operation", CrashAfterVersionVisibilityFinalizesSameOperation),
    ("installed_version_and_operation_tamper_fail_closed", InstalledVersionAndOperationTamperFailClosed),
    ("root_and_source_paths_are_authorized", RootAndSourcePathsAreAuthorized),
    ("reparse_source_is_rejected", ReparseSourceIsRejected),
    ("product_tools_have_zero_pep_references", ProductToolsHaveZeroPepReferences),
    ("productctl_and_launcher_execute_from_managed_root", ProductCtlAndLauncherExecuteFromManagedRoot),
    ("activation_and_rollback_generations_are_monotonic_and_replayable", ActivationAndRollbackGenerationsAreMonotonicAndReplayable),
    ("activation_crash_windows_choose_exactly_old_or_new_pointer", ActivationCrashWindowsChooseExactlyOldOrNewPointer),
    ("active_pointer_operation_and_version_tamper_fail_closed", ActivePointerOperationAndVersionTamperFailClosed),
    ("productctl_switches_versions_with_pep_offline", ProductCtlSwitchesVersionsWithPepOffline),
    ("external_lifecycle_kit_uses_explicit_root_for_all_operations", ExternalLifecycleKitUsesExplicitRootForAllOperations)
};

var failures = new List<string>();
foreach (var test in tests)
{
    try
    {
        await test.Run();
        Console.WriteLine("PASS " + test.Name);
    }
    catch (Exception exception)
    {
        var failure = $"FAIL {test.Name}: {exception.GetType().Name}: {exception.Message}";
        failures.Add(failure);
        Console.Error.WriteLine(failure);
    }
}
Console.WriteLine($"TOTAL={tests.Length} PASSED={tests.Length - failures.Count} FAILED={failures.Count}");
return failures.Count == 0 ? 0 : 1;

static async Task AuthoritativePackageIsIndependentlyVerified() => await InTemp(async root =>
{
    var fixture = await CreateExportAsync(root, "v1", "payload-one");
    var verified = await new ExportVerifier().VerifyAsync(fixture.Path);
    Equal(fixture.ProductId, verified.ProductId, "product identity");
    Equal(fixture.CandidateId, verified.CandidateId, "candidate identity");
    Equal(fixture.DistributionId, verified.DistributionId, "distribution identity");
    Equal(fixture.PublicationId, verified.PublicationId, "publication identity");
});

static async Task PayloadManifestAndSidecarTamperFailClosed() => await InTemp(async root =>
{
    var payloadFixture = await CreateExportAsync(root, "payload", "payload-one");
    await File.AppendAllTextAsync(Path.Combine(payloadFixture.Path, "bin", "mock-camera-viewer.dll"), "tamper");
    await ThrowsCode(() => new ExportVerifier().VerifyAsync(payloadFixture.Path).AsTask(), LifecycleErrorCodes.IntegrityFailure);

    var manifestFixture = await CreateExportAsync(root, "manifest", "payload-two");
    await MutateJsonAsync(Path.Combine(manifestFixture.Path, "distribution-manifest.json"), node => node["product_version"] = "9.9.9");
    await ThrowsCode(() => new ExportVerifier().VerifyAsync(manifestFixture.Path).AsTask(), LifecycleErrorCodes.IntegrityFailure);

    var sidecarFixture = await CreateExportAsync(root, "sidecar", "payload-three");
    await MutateJsonAsync(
        Path.Combine(sidecarFixture.Path, "publication-binding.json"),
        node => node["distribution_manifest_digest"] = "sha256:" + new string('0', 64));
    await ThrowsCode(() => new ExportVerifier().VerifyAsync(sidecarFixture.Path).AsTask(), LifecycleErrorCodes.IntegrityFailure);
});

static async Task ExtraFileAndPathCollisionFailClosed() => await InTemp(async root =>
{
    var extra = await CreateExportAsync(root, "extra", "payload-one");
    await File.WriteAllTextAsync(Path.Combine(extra.Path, "unbound.txt"), "not in manifest");
    await ThrowsCode(() => new ExportVerifier().VerifyAsync(extra.Path).AsTask(), LifecycleErrorCodes.IntegrityFailure);

    var collision = await CreateExportAsync(root, "collision", "payload-two");
    await MutateJsonAsync(Path.Combine(collision.Path, "distribution-manifest.json"), node =>
    {
        var payloads = node["payloads"]!.AsArray();
        payloads.Add(payloads[0]!.DeepClone());
        payloads[1]!["path"] = "BIN/MOCK-CAMERA-VIEWER.DLL";
    });
    await ThrowsCode(() => new ExportVerifier().VerifyAsync(collision.Path).AsTask(), LifecycleErrorCodes.IntegrityFailure);
});

static async Task TwoVersionsInstallAndExactReplay() => await InTemp(async root =>
{
    var export1 = await CreateExportAsync(root, "v1", "payload-one");
    var export2 = await CreateExportAsync(root, "v2", "payload-two");
    var installRoot = Path.Combine(root, "pilot-root");
    var manager = await ImmutableProductInstaller.CreateAsync(installRoot, utcNow: UtcClock());
    var first = await manager.InstallAsync(export1.Path);
    var second = await manager.InstallAsync(export2.Path);
    var replay = await manager.InstallAsync(export1.Path);
    False(first.Replayed, "first install was incorrectly reported as replay");
    False(second.Replayed, "second install was incorrectly reported as replay");
    True(replay.Replayed, "exact replay was not recognized");
    Equal(first.OperationId, replay.OperationId, "operation replay identity");
    var listed = await (await ImmutableProductInstaller.OpenAsync(installRoot)).ListAsync();
    Equal(2, listed.Count, "installed version count");
    True(listed.Select(item => item.DistributionId).SequenceEqual(listed.Select(item => item.DistributionId).Order(StringComparer.Ordinal)), "version listing order");
});

static async Task CrashBeforeVersionVisibilityResumesWithoutPartialVersion() => await InTemp(async root =>
{
    var fixture = await CreateExportAsync(root, "v1", "payload-one");
    var manager = await ImmutableProductInstaller.CreateAsync(Path.Combine(root, "pilot-root"), utcNow: UtcClock());
    await Throws<InjectedLifecycleCrashException>(() => manager.InstallAsync(fixture.Path, crashPoint: InstallCrashPoint.BeforeVersionVisible).AsTask());
    False(Directory.Exists(manager.VersionPath(fixture.ProductId, fixture.DistributionId)), "partial version became visible");
    True(Directory.EnumerateDirectories(Path.Combine(manager.Root, "products", fixture.ProductId), "*.pending", SearchOption.TopDirectoryOnly).Any(), "pending evidence was not retained");
    var recovered = await (await ImmutableProductInstaller.OpenAsync(manager.Root, utcNow: UtcClock())).InstallAsync(fixture.Path);
    True(recovered.Replayed, "recovered install did not retain operation identity");
    True(Directory.Exists(recovered.Version.VersionDirectory), "recovery did not publish a complete version");
});

static async Task CrashAfterVersionVisibilityFinalizesSameOperation() => await InTemp(async root =>
{
    var fixture = await CreateExportAsync(root, "v1", "payload-one");
    var manager = await ImmutableProductInstaller.CreateAsync(Path.Combine(root, "pilot-root"), utcNow: UtcClock());
    await Throws<InjectedLifecycleCrashException>(() => manager.InstallAsync(fixture.Path, crashPoint: InstallCrashPoint.AfterVersionVisible).AsTask());
    True(Directory.Exists(manager.VersionPath(fixture.ProductId, fixture.DistributionId)), "complete version was not visible");
    var recovered = await (await ImmutableProductInstaller.OpenAsync(manager.Root, utcNow: UtcClock())).InstallAsync(fixture.Path);
    True(recovered.Replayed, "response-loss replay was not recognized");
    var operation = await File.ReadAllTextAsync(Path.Combine(manager.Root, "operations", recovered.OperationId + ".json"));
    True(operation.Contains("\"state\":\"completed\"", StringComparison.Ordinal), "operation did not finalize");
});

static async Task InstalledVersionAndOperationTamperFailClosed() => await InTemp(async root =>
{
    var fixture = await CreateExportAsync(root, "v1", "payload-one");
    var manager = await ImmutableProductInstaller.CreateAsync(Path.Combine(root, "pilot-root"), utcNow: UtcClock());
    var installed = await manager.InstallAsync(fixture.Path);
    await File.AppendAllTextAsync(Path.Combine(installed.Version.VersionDirectory, "bin", "mock-camera-viewer.dll"), "tamper");
    await ThrowsCode(() => manager.VerifyInstalledAsync(fixture.ProductId, fixture.DistributionId).AsTask(), LifecycleErrorCodes.IntegrityFailure);

    var fixture2 = await CreateExportAsync(root, "v2", "payload-two");
    var installed2 = await manager.InstallAsync(fixture2.Path);
    var operationPath = Path.Combine(manager.Root, "operations", installed2.OperationId + ".json");
    await MutateJsonAsync(operationPath, node => node["source_tree_digest"] = "sha256:" + new string('0', 64));
    await ThrowsCode(() => manager.InstallAsync(fixture2.Path).AsTask(), LifecycleErrorCodes.IntegrityFailure);
});

static async Task RootAndSourcePathsAreAuthorized() => await InTemp(async root =>
{
    await ThrowsCode(() => ImmutableProductInstaller.CreateAsync(root).AsTask(), LifecycleErrorCodes.InvalidRequest);
    await ThrowsCode(() => ImmutableProductInstaller.CreateAsync(Path.GetPathRoot(root)!).AsTask(), LifecycleErrorCodes.InvalidRequest);
    await ThrowsCode(() => ImmutableProductInstaller.CreateAsync(@"\\invalid-host\share\pilot-root").AsTask(), LifecycleErrorCodes.InvalidRequest);
    var manager = await ImmutableProductInstaller.CreateAsync(Path.Combine(root, "pilot-root"));
    var inside = Path.Combine(manager.Root, "source");
    Directory.CreateDirectory(inside);
    await ThrowsCode(() => manager.InstallAsync(inside).AsTask(), LifecycleErrorCodes.InvalidRequest);
});

static async Task ReparseSourceIsRejected() => await InTemp(async root =>
{
    var fixture = await CreateExportAsync(root, "real", "payload-one");
    var link = Path.Combine(root, "linked-export");
    try
    {
        Directory.CreateSymbolicLink(link, fixture.Path);
    }
    catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
    {
        var start = new System.Diagnostics.ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("mklink");
        start.ArgumentList.Add("/J");
        start.ArgumentList.Add(link);
        start.ArgumentList.Add(fixture.Path);
        using var process = System.Diagnostics.Process.Start(start)
            ?? throw new InvalidOperationException("The reparse-negative probe could not start junction creation.", exception);
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                "The required reparse-negative probe could create neither a symbolic link nor a directory junction: " +
                await process.StandardError.ReadToEndAsync(), exception);
        }
    }
    await ThrowsCode(() => new ExportVerifier().VerifyAsync(link).AsTask(), LifecycleErrorCodes.InvalidRequest);
});

static Task ProductToolsHaveZeroPepReferences()
{
    foreach (var name in new[] { "QiVision.ProductLifecycle.Core.dll", "qivision-productctl.dll", "qivision-product-launcher.dll" })
    {
        var path = Path.Combine(AppContext.BaseDirectory, name);
        True(File.Exists(path), "product assembly was not built: " + name);
        var assembly = Assembly.LoadFrom(path);
        var references = assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty).ToArray();
        False(references.Any(reference => reference.StartsWith("QiVision.Pep", StringComparison.Ordinal)), name + " references PEP");
        False(references.Any(reference => reference.Contains("Http", StringComparison.OrdinalIgnoreCase)), name + " references a network client assembly");
        var bytes = File.ReadAllBytes(path);
        False(Encoding.UTF8.GetString(bytes).Contains("QiVision.Pep.", StringComparison.Ordinal), name + " contains a hidden PEP type reference");
    }
    return Task.CompletedTask;
}

static async Task ProductCtlAndLauncherExecuteFromManagedRoot() => await InTemp(async root =>
{
    var fixture = await CreateExportAsync(root, "v1", "payload-one");
    var managedRoot = Path.Combine(root, "pilot-root");
    var initial = await RunProcessAsync(
        Path.Combine(AppContext.BaseDirectory, "qivision-productctl.exe"),
        ["install", "--source", fixture.Path, "--root", managedRoot]);
    Equal(0, initial.ExitCode, "initial productctl install exit code");

    var tools = Path.Combine(managedRoot, "tools");
    Directory.CreateDirectory(tools);
    foreach (var name in new[]
    {
        "qivision-productctl.exe", "qivision-productctl.dll", "qivision-productctl.deps.json", "qivision-productctl.runtimeconfig.json",
        "qivision-product-launcher.exe", "qivision-product-launcher.dll", "qivision-product-launcher.deps.json", "qivision-product-launcher.runtimeconfig.json",
        "QiVision.ProductLifecycle.Core.dll"
    })
    {
        File.Copy(Path.Combine(AppContext.BaseDirectory, name), Path.Combine(tools, name));
    }

    Directory.Move(fixture.Path, fixture.Path + ".pep-offline");
    var list = await RunProcessAsync(Path.Combine(tools, "qivision-productctl.exe"), ["list"]);
    Equal(0, list.ExitCode, "managed productctl list exit code");
    True(list.Output.Contains(fixture.DistributionId, StringComparison.Ordinal), "managed productctl did not find the installed version");
    var launch = await RunProcessAsync(
        Path.Combine(tools, "qivision-product-launcher.exe"),
        ["--self-test", "--product", fixture.ProductId, "--distribution", fixture.DistributionId]);
    Equal(0, launch.ExitCode, "managed launcher self-test exit code");
    True(launch.Output.Contains("\"status\":\"verified\"", StringComparison.Ordinal), "launcher did not verify the installed version");
    False(Directory.EnumerateFiles(managedRoot, "QiVision.Pep*.dll", SearchOption.AllDirectories).Any(), "managed root contains a PEP assembly");
});

static async Task ActivationAndRollbackGenerationsAreMonotonicAndReplayable() => await InTemp(async root =>
{
    var v1 = await CreateExportAsync(root, "v1", "payload-one");
    var v2 = await CreateExportAsync(root, "v2", "payload-two");
    var installer = await ImmutableProductInstaller.CreateAsync(Path.Combine(root, "pilot-root"), utcNow: UtcClock());
    await installer.InstallAsync(v1.Path);
    await installer.InstallAsync(v2.Path);
    var manager = await ProductActivationManager.OpenAsync(installer.Root, utcNow: UtcClock());
    var first = await manager.ActivateAsync(v1.ProductId, v1.DistributionId);
    var second = await manager.ActivateAsync(v2.ProductId, v2.DistributionId);
    var rollback = await manager.RollbackAsync(v1.ProductId, v1.DistributionId);
    var replay = await manager.RollbackAsync(v1.ProductId, v1.DistributionId);
    Equal(1L, first.Active.Generation, "first activation generation");
    Equal(2L, second.Active.Generation, "second activation generation");
    Equal(3L, rollback.Active.Generation, "rollback generation");
    Equal(rollback.OperationId, replay.OperationId, "rollback replay operation identity");
    True(replay.Replayed && replay.Active.Generation == 3, "same active target replay consumed a generation");

    var reopened = await ProductActivationManager.OpenAsync(installer.Root);
    var status = await reopened.GetStatusAsync(v1.ProductId);
    True(status is { State: ActivationState.Active, Active.Generation: 3 }, "active generation did not survive restart");
    Equal(3, Directory.EnumerateFiles(Path.Combine(installer.Root, "operations"), "activation-*.json").Count(),
        "activation journal count");
});

static async Task ActivationCrashWindowsChooseExactlyOldOrNewPointer() => await InTemp(async root =>
{
    var v1 = await CreateExportAsync(root, "v1", "payload-one");
    var v2 = await CreateExportAsync(root, "v2", "payload-two");
    var installer = await ImmutableProductInstaller.CreateAsync(Path.Combine(root, "pilot-root"), utcNow: UtcClock());
    await installer.InstallAsync(v1.Path);
    await installer.InstallAsync(v2.Path);
    var manager = await ProductActivationManager.OpenAsync(installer.Root, utcNow: UtcClock());
    _ = await manager.ActivateAsync(v1.ProductId, v1.DistributionId);

    await Throws<InjectedLifecycleCrashException>(() => manager.ActivateAsync(
        v2.ProductId, v2.DistributionId, crashPoint: ActivationCrashPoint.BeforePointerVisible).AsTask());
    var oldVisible = await manager.GetRequiredActiveAsync(v1.ProductId);
    Equal(v1.DistributionId, oldVisible.DistributionId, "pre-pointer crash visible version");
    var recoveredV2 = await manager.ActivateAsync(v2.ProductId, v2.DistributionId);
    Equal(2L, recoveredV2.Active.Generation, "pre-pointer recovery generation");

    await Throws<InjectedLifecycleCrashException>(() => manager.RollbackAsync(
        v1.ProductId, v1.DistributionId, crashPoint: ActivationCrashPoint.AfterPointerVisible).AsTask());
    var newVisible = await manager.GetRequiredActiveAsync(v1.ProductId);
    Equal(v1.DistributionId, newVisible.DistributionId, "post-pointer crash visible version");
    Equal(3L, newVisible.Generation, "post-pointer crash generation");
    var recoveredRollback = await manager.RollbackAsync(v1.ProductId, v1.DistributionId);
    True(recoveredRollback.Replayed && recoveredRollback.Active.Generation == 3,
        "post-pointer response recovery changed the active identity");
});

static async Task ActivePointerOperationAndVersionTamperFailClosed() => await InTemp(async root =>
{
    var v1 = await CreateExportAsync(root, "v1", "payload-one");
    var installer = await ImmutableProductInstaller.CreateAsync(Path.Combine(root, "pilot-root"), utcNow: UtcClock());
    var installed = await installer.InstallAsync(v1.Path);
    var manager = await ProductActivationManager.OpenAsync(installer.Root, utcNow: UtcClock());
    var activated = await manager.ActivateAsync(v1.ProductId, v1.DistributionId);
    var pointerPath = Path.Combine(installer.Root, "products", v1.ProductId, "activation.json");
    var pointerBytes = await File.ReadAllBytesAsync(pointerPath);
    await MutateJsonAsync(pointerPath, node => node["generation"] = 0);
    True((await manager.GetStatusAsync(v1.ProductId)).State == ActivationState.Degraded,
        "tampered pointer did not report degraded");
    await ThrowsCode(() => manager.GetRequiredActiveAsync(v1.ProductId).AsTask(), LifecycleErrorCodes.IntegrityFailure);
    await ThrowsCode(() => manager.ActivateAsync(v1.ProductId, v1.DistributionId).AsTask(), LifecycleErrorCodes.IntegrityFailure);
    await File.WriteAllBytesAsync(pointerPath, pointerBytes);

    var operationPath = Path.Combine(installer.Root, "operations", activated.OperationId + ".json");
    var operationBytes = await File.ReadAllBytesAsync(operationPath);
    await MutateJsonAsync(operationPath, node => node["target_tree_digest"] = "sha256:" + new string('0', 64));
    await ThrowsCode(() => manager.ActivateAsync(v1.ProductId, v1.DistributionId).AsTask(), LifecycleErrorCodes.IntegrityFailure);
    await File.WriteAllBytesAsync(operationPath, operationBytes);

    await File.AppendAllTextAsync(Path.Combine(installed.Version.VersionDirectory, "bin", "mock-camera-viewer.dll"), "tamper");
    True((await manager.GetStatusAsync(v1.ProductId)).State == ActivationState.Degraded,
        "tampered active version did not report degraded");
});

static async Task ProductCtlSwitchesVersionsWithPepOffline() => await InTemp(async root =>
{
    var v1 = await CreateExportAsync(root, "v1", "payload-one");
    var v2 = await CreateExportAsync(root, "v2", "payload-two");
    var managedRoot = Path.Combine(root, "pilot-root");
    var initial = await RunProcessAsync(
        Path.Combine(AppContext.BaseDirectory, "qivision-productctl.exe"),
        ["install", "--source", v1.Path, "--root", managedRoot]);
    Equal(0, initial.ExitCode, "offline initial install");
    var tools = Path.Combine(managedRoot, "tools");
    Directory.CreateDirectory(tools);
    foreach (var name in new[]
    {
        "qivision-productctl.exe", "qivision-productctl.dll", "qivision-productctl.deps.json", "qivision-productctl.runtimeconfig.json",
        "qivision-product-launcher.exe", "qivision-product-launcher.dll", "qivision-product-launcher.deps.json", "qivision-product-launcher.runtimeconfig.json",
        "QiVision.ProductLifecycle.Core.dll"
    }) File.Copy(Path.Combine(AppContext.BaseDirectory, name), Path.Combine(tools, name));

    var ctl = Path.Combine(tools, "qivision-productctl.exe");
    Equal(0, (await RunProcessAsync(ctl, ["install", "--source", v2.Path])).ExitCode, "offline v2 install");
    Directory.Move(v1.Path, v1.Path + ".offline");
    Directory.Move(v2.Path, v2.Path + ".offline");
    Equal(0, (await RunProcessAsync(ctl, ["activate", "--product", v1.ProductId, "--distribution", v1.DistributionId])).ExitCode, "offline v1 activation");
    Equal(0, (await RunProcessAsync(ctl, ["activate", "--product", v2.ProductId, "--distribution", v2.DistributionId])).ExitCode, "offline v2 activation");
    Equal(0, (await RunProcessAsync(ctl, ["rollback", "--product", v1.ProductId, "--distribution", v1.DistributionId])).ExitCode, "offline v1 rollback");
    var status = await RunProcessAsync(ctl, ["status", "--product", v1.ProductId]);
    Equal(0, status.ExitCode, "offline status");
    True(status.Output.Contains(v1.DistributionId, StringComparison.Ordinal) && status.Output.Contains("\"Generation\": 3", StringComparison.Ordinal),
        "offline status did not expose the rolled-back generation");
});

static async Task ExternalLifecycleKitUsesExplicitRootForAllOperations() => await InTemp(async root =>
{
    var v1 = await CreateExportAsync(root, "v1", "payload-one");
    var v2 = await CreateExportAsync(root, "v2", "payload-two");
    var managedRoot = Path.Combine(root, "pilot-root");
    var ctl = Path.Combine(AppContext.BaseDirectory, "qivision-productctl.exe");
    var launcher = Path.Combine(AppContext.BaseDirectory, "qivision-product-launcher.exe");

    Equal(0, (await RunProcessAsync(ctl,
        ["install", "--source", v1.Path, "--root", managedRoot])).ExitCode, "external kit v1 install");
    Equal(0, (await RunProcessAsync(ctl,
        ["activate", "--product", v1.ProductId, "--distribution", v1.DistributionId, "--root", managedRoot])).ExitCode,
        "external kit v1 activation");
    Equal(0, (await RunProcessAsync(launcher,
        ["--self-test", "--product", v1.ProductId, "--distribution", v1.DistributionId, "--root", managedRoot])).ExitCode,
        "external kit v1 verification");
    Equal(0, (await RunProcessAsync(ctl,
        ["install", "--source", v2.Path, "--root", managedRoot])).ExitCode, "external kit v2 install");
    Equal(0, (await RunProcessAsync(ctl,
        ["activate", "--product", v2.ProductId, "--distribution", v2.DistributionId, "--root", managedRoot])).ExitCode,
        "external kit v2 activation");
    Equal(0, (await RunProcessAsync(ctl,
        ["rollback", "--product", v1.ProductId, "--distribution", v1.DistributionId, "--root", managedRoot])).ExitCode,
        "external kit v1 rollback");
    var status = await RunProcessAsync(ctl, ["status", "--product", v1.ProductId, "--root", managedRoot]);
    Equal(0, status.ExitCode, "external kit status");
    True(status.Output.Contains(v1.DistributionId, StringComparison.Ordinal) &&
         status.Output.Contains("\"Generation\": 3", StringComparison.Ordinal),
        "external kit status did not expose rollback generation 3 and v1 identity");
    Equal(0, (await RunProcessAsync(launcher,
        ["--self-test", "--product", v1.ProductId, "--distribution", v1.DistributionId, "--root", managedRoot])).ExitCode,
        "external kit rollback verification");
});

static async Task<Fixture> CreateExportAsync(string root, string name, string payloadText)
{
    var path = Path.Combine(root, "export-" + name);
    Directory.CreateDirectory(Path.Combine(path, "bin"));
    var operationId = OperationId.New();
    var bytes = Encoding.UTF8.GetBytes(payloadText);
    var digest = Sha256Digest.Compute(bytes);
    var staging = new InMemoryStagingArtifactStore();
    var relative = new CanonicalRelativePath("bin/mock-camera-viewer.dll");
    await staging.PutImmutableAsync(operationId, new BuildOutputRef(relative, new ArtifactRef("artifact-" + digest.Hex, "application/octet-stream", digest)), bytes, default);
    var result = await new DistributionPackager(staging, new MockSha256Signer()).PackageAsync(new PackageRequest(
        operationId,
        new BuildRecordId("br-pep6-" + name),
        "mock.camera-viewer",
        name == "v2" ? "0.2.0" : "0.1.0",
        "mock",
        "variant-sha256-" + new string('1', 64),
        "pep-mock-release-1.0.0+mock.1",
        "windows-x64",
        "mock-directory",
        "1",
        ["cap.studio.shell@1.0.0"],
        [],
        [new PackagePayloadSelection(relative, "executable")],
        new DateTimeOffset(2026, 8, 23, 12, 0, 0, TimeSpan.Zero)), default);
    await File.WriteAllBytesAsync(Path.Combine(path, "distribution-manifest.json"), result.DistributionManifest.CanonicalBytes.ToArray());
    await File.WriteAllBytesAsync(Path.Combine(path, "bin", "mock-camera-viewer.dll"), bytes);
    var publicationHex = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(result.Candidate.CandidateId.ToString())));
    var publicationId = "publication-sha256-" + publicationHex;
    var sidecar = new PublicationBindingSidecar(
        PublicationBindingSidecarCodec.Schema,
        "mock-camera/stable",
        result.Candidate.CandidateId.ToString(),
        result.Candidate.DistributionId.ToString(),
        publicationId,
        new DateTimeOffset(2026, 8, 23, 12, 1, 0, TimeSpan.Zero),
        1,
        result.DistributionManifest.Digest.Tagged);
    await File.WriteAllBytesAsync(Path.Combine(path, "publication-binding.json"), PublicationBindingSidecarCodec.WriteCanonical(sidecar));
    return new Fixture(path, "mock.camera-viewer", result.Candidate.CandidateId.ToString(), result.Candidate.DistributionId.ToString(), publicationId);
}

static async Task MutateJsonAsync(string path, Action<JsonObject> mutation)
{
    var node = JsonNode.Parse(await File.ReadAllBytesAsync(path))!.AsObject();
    mutation(node);
    await File.WriteAllBytesAsync(path, CanonicalJsonForTest(node));
}

static byte[] CanonicalJsonForTest(JsonNode node) => QiVision.Pep.Domain.Canonicalization.CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString()));

static Func<DateTimeOffset> UtcClock()
{
    var ticks = 0;
    return () => new DateTimeOffset(2026, 8, 23, 13, 0, Interlocked.Increment(ref ticks), TimeSpan.Zero);
}

static async Task InTemp(Func<string, Task> action)
{
    var root = Path.Combine(Path.GetTempPath(), "qivision-product-lifecycle-conformance", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    try { await action(root); }
    finally { try { Directory.Delete(root, recursive: true); } catch { } }
}

static async Task<ProcessResult> RunProcessAsync(string executable, IReadOnlyList<string> arguments)
{
    var start = new System.Diagnostics.ProcessStartInfo(executable)
    {
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true
    };
    foreach (var argument in arguments) start.ArgumentList.Add(argument);
    using var process = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException("Could not start " + executable);
    var outputTask = process.StandardOutput.ReadToEndAsync();
    var errorTask = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    return new ProcessResult(process.ExitCode, await outputTask, await errorTask);
}

static async Task ThrowsCode(Func<Task> action, string code)
{
    try { await action(); }
    catch (LifecycleException exception) when (exception.Code == code) { return; }
    throw new InvalidOperationException("Expected lifecycle error " + code + ".");
}

static async Task Throws<T>(Func<Task> action) where T : Exception
{
    try { await action(); }
    catch (T) { return; }
    throw new InvalidOperationException("Expected " + typeof(T).Name + ".");
}

static void True(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
static void False(bool value, string message) => True(!value, message);
static void Equal<T>(T expected, T actual, string label) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"{label}: expected '{expected}', got '{actual}'."); }

internal sealed record Fixture(string Path, string ProductId, string CandidateId, string DistributionId, string PublicationId);
internal sealed record ProcessResult(int ExitCode, string Output, string Error);
