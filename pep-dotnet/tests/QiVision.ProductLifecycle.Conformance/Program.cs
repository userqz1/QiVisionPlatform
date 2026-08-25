using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Deployment;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Package;
using QiVision.Pep.Testing;
using QiVision.ProductLifecycle;

var tests = new (string Name, Func<Task> Run)[]
{
    ("formal_acceptance_threshold_enables_offline_lifecycle", FormalAcceptanceThresholdEnablesOfflineLifecycle),
    ("formal_trust_failures_leave_no_visible_version", FormalTrustFailuresLeaveNoVisibleVersion),
    ("root_rotation_requires_old_and_new_thresholds", RootRotationRequiresOldAndNewThresholds),
    ("acceptance_provider_is_deterministic_and_owns_no_trust", AcceptanceProviderIsDeterministicAndOwnsNoTrust),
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
    ("external_lifecycle_kit_uses_explicit_root_for_all_operations", ExternalLifecycleKitUsesExplicitRootForAllOperations),
    ("productctl_bootstraps_reports_and_updates_local_trust", ProductCtlBootstrapsReportsAndUpdatesLocalTrust)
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

static async Task ProductCtlBootstrapsReportsAndUpdatesLocalTrust() => await InTemp(async root =>
{
    var now = DateTimeOffset.UtcNow;
    using var oldRootA = new AcceptanceSigner("acceptance.root.productctl.old.a");
    using var oldRootB = new AcceptanceSigner("acceptance.root.productctl.old.b");
    using var oldTargetA = new AcceptanceSigner("acceptance.targets.productctl.old.a");
    using var oldTargetB = new AcceptanceSigner("acceptance.targets.productctl.old.b");
    using var newRootA = new AcceptanceSigner("acceptance.root.productctl.new.a");
    using var newRootB = new AcceptanceSigner("acceptance.root.productctl.new.b");
    using var newTargetA = new AcceptanceSigner("acceptance.targets.productctl.new.a");
    using var newTargetB = new AcceptanceSigner("acceptance.targets.productctl.new.b");
    var root1 = CreateTrustRoot(1, null, now.AddHours(-1), now.AddDays(30),
        [(oldRootA, "active"), (oldRootB, "active"), (oldTargetA, "active"), (oldTargetB, "active")],
        [("root", 2, new[] { oldRootA.KeyId, oldRootB.KeyId }), ("targets", 2, new[] { oldTargetA.KeyId, oldTargetB.KeyId })]);
    var root2 = CreateTrustRoot(2, TaggedDigest(root1), now.AddHours(-1), now.AddDays(60),
        [(newRootA, "active"), (newRootB, "active"), (newTargetA, "active"), (newTargetB, "active")],
        [("root", 2, new[] { newRootA.KeyId, newRootB.KeyId }), ("targets", 2, new[] { newTargetA.KeyId, newTargetB.KeyId })]);
    var update = await CreateTrustUpdateAsync(root1, root2, "rotation", [oldRootA, oldRootB], [newRootA, newRootB]);
    var rootFile = Path.Combine(root, "trust-root.json");
    var updateFile = Path.Combine(root, "trust-update.json");
    await File.WriteAllBytesAsync(rootFile, root1);
    await File.WriteAllBytesAsync(updateFile, update);
    var managedRoot = Path.Combine(root, "lifecycle-root");
    var ctl = Path.Combine(AppContext.BaseDirectory, "qivision-productctl.exe");

    var bootstrap = await RunProcessAsync(ctl, ["trust-bootstrap", "--root", managedRoot, "--trust-root", rootFile]);
    Equal(0, bootstrap.ExitCode, "productctl trust bootstrap exit code");
    True(bootstrap.Output.Contains("\"RootGeneration\": 1", StringComparison.Ordinal),
        "productctl trust bootstrap did not report generation 1");
    var status1 = await RunProcessAsync(ctl, ["trust-status", "--root", managedRoot]);
    Equal(0, status1.ExitCode, "productctl trust status generation 1 exit code");
    True(status1.Output.Contains("\"RootGeneration\": 1", StringComparison.Ordinal),
        "productctl trust status did not report generation 1");
    var applied = await RunProcessAsync(ctl, ["trust-apply-update", "--root", managedRoot, "--update", updateFile]);
    Equal(0, applied.ExitCode, "productctl trust update exit code");
    True(applied.Output.Contains("\"Accepted\": true", StringComparison.Ordinal) &&
         applied.Output.Contains("\"RootGeneration\": 2", StringComparison.Ordinal),
        "productctl trust update did not report an accepted generation 2");
    var status2 = await RunProcessAsync(ctl, ["trust-status", "--root", managedRoot]);
    Equal(0, status2.ExitCode, "productctl trust status generation 2 exit code");
    True(status2.Output.Contains("\"RootGeneration\": 2", StringComparison.Ordinal),
        "productctl trust status did not persist generation 2");
    False((await RunProcessAsync(ctl, ["trust-bootstrap", "--root", managedRoot, "--trust-root", rootFile])).ExitCode == 0,
        "productctl allowed trust bootstrap over an existing Lifecycle root");
});

static async Task FormalAcceptanceThresholdEnablesOfflineLifecycle() => await InTemp(async root =>
{
    var now = new DateTimeOffset(2026, 8, 24, 18, 0, 0, TimeSpan.Zero);
    using var rootA = new AcceptanceSigner("acceptance.root.1a");
    using var rootB = new AcceptanceSigner("acceptance.root.1b");
    using var targetA = new AcceptanceSigner("acceptance.targets.1a");
    using var targetB = new AcceptanceSigner("acceptance.targets.1b");
    var trustRoot = CreateTrustRoot(1, null, now.AddDays(-1), now.AddDays(30),
        [(rootA, "active"), (rootB, "active"), (targetA, "active"), (targetB, "active")],
        [("root", 2, new[] { rootA.KeyId, rootB.KeyId }), ("targets", 2, new[] { targetA.KeyId, targetB.KeyId })]);
    var export = await CreateExportAsync(root, "formal-v1", "formal-payload");
    await AddAcceptanceEnvelopeAsync(export.Path, 1, [targetA, targetB]);

    var lifecycleRoot = Path.Combine(root, "formal-root");
    var installer = await ImmutableProductInstaller.CreateAsync(
        lifecycleRoot,
        utcNow: () => now,
        initialTrustRoot: trustRoot);
    var localVerifier = await LocalArtifactTrustPolicyVerifier.OpenOrNullAsync(lifecycleRoot, () => now)
        ?? throw new InvalidOperationException("Formal trust verifier was not persisted.");
    var manifestBytes = await File.ReadAllBytesAsync(Path.Combine(export.Path, "distribution-manifest.json"));
    var envelopeBytes = await File.ReadAllBytesAsync(Path.Combine(export.Path, "signature-envelope.json"));
    var verification = localVerifier.Verify(manifestBytes, envelopeBytes);
    using (var report = JsonDocument.Parse(verification.VerificationReport))
    {
        Equal("accept", report.RootElement.GetProperty("decision").GetString(), "verification report decision");
        Equal("not_applicable", report.RootElement.GetProperty("authenticode_status").GetString(), "B1 Authenticode boundary");
        Equal(1L, report.RootElement.GetProperty("local_root").GetProperty("generation").GetInt64(), "reported local generation");
    }
    var installed = await installer.InstallAsync(export.Path);
    Equal(1L, installer.DescribeLocalTrust()!.RootGeneration, "formal root generation");
    var activation = await ProductActivationManager.OpenAsync(lifecycleRoot, utcNow: () => now);
    var active = await activation.ActivateAsync(export.ProductId, export.DistributionId);
    Equal(export.DistributionId, active.Active.DistributionId, "formal activation identity");

    Directory.Move(export.Path, export.Path + ".offline");
    var reopened = await ImmutableProductInstaller.OpenAsync(lifecycleRoot, utcNow: () => now);
    var verified = await reopened.VerifyInstalledAsync(export.ProductId, export.DistributionId);
    Equal(installed.Version.TreeDigest, verified.TreeDigest, "offline formal tree identity");
    var reopenedActivation = await ProductActivationManager.OpenAsync(lifecycleRoot, utcNow: () => now);
    Equal(export.DistributionId, (await reopenedActivation.GetRequiredActiveAsync(export.ProductId)).DistributionId,
        "offline active identity");
});

static async Task FormalTrustFailuresLeaveNoVisibleVersion() => await InTemp(async root =>
{
    var now = new DateTimeOffset(2026, 8, 24, 18, 0, 0, TimeSpan.Zero);
    using var rootA = new AcceptanceSigner("acceptance.root.fail.a");
    using var rootB = new AcceptanceSigner("acceptance.root.fail.b");
    using var targetA = new AcceptanceSigner("acceptance.targets.fail.a");
    using var targetB = new AcceptanceSigner("acceptance.targets.fail.b");
    var current = CreateTrustRoot(1, null, now.AddDays(-1), now.AddDays(1),
        [(rootA, "active"), (rootB, "active"), (targetA, "active"), (targetB, "active")],
        [("root", 2, new[] { rootA.KeyId, rootB.KeyId }), ("targets", 2, new[] { targetA.KeyId, targetB.KeyId })]);

    async Task ExpectNoVersion(string name, Action<string> prepare, Func<DateTimeOffset>? clock = null)
    {
        var export = await CreateExportAsync(root, name, "payload-" + name);
        prepare(export.Path);
        var lifecycleRoot = Path.Combine(root, "formal-" + name);
        var installer = await ImmutableProductInstaller.CreateAsync(
            lifecycleRoot,
            utcNow: clock ?? (() => now),
            initialTrustRoot: current);
        await ThrowsCode(() => installer.InstallAsync(export.Path).AsTask(), LifecycleErrorCodes.TrustFailure);
        False(Directory.Exists(installer.VersionPath(export.ProductId, export.DistributionId)), name + " exposed a version");
    }

    await ExpectNoVersion("missing-envelope", _ => { });
    await ExpectNoVersion("one-signature", path => AddAcceptanceEnvelopeAsync(path, 1, [targetA]).GetAwaiter().GetResult());
    await ExpectNoVersion("wrong-role", path => AddAcceptanceEnvelopeAsync(path, 1, [targetA, targetB], "root").GetAwaiter().GetResult());
    await ExpectNoVersion("wrong-generation", path => AddAcceptanceEnvelopeAsync(path, 2, [targetA, targetB]).GetAwaiter().GetResult());
    var expiredExport = await CreateExportAsync(root, "expired", "payload-expired");
    await AddAcceptanceEnvelopeAsync(expiredExport.Path, 1, [targetA, targetB]);
    var trustClock = now;
    var expiredInstaller = await ImmutableProductInstaller.CreateAsync(
        Path.Combine(root, "formal-expired"), utcNow: () => trustClock, initialTrustRoot: current);
    trustClock = now.AddDays(2);
    await ThrowsCode(() => expiredInstaller.InstallAsync(expiredExport.Path).AsTask(), LifecycleErrorCodes.TrustFailure);
    False(Directory.Exists(expiredInstaller.VersionPath(expiredExport.ProductId, expiredExport.DistributionId)), "expired root exposed a version");

    var revokedRoot = CreateTrustRoot(1, null, now.AddDays(-1), now.AddDays(30),
        [(rootA, "active"), (rootB, "active"), (targetA, "revoked"), (targetB, "active")],
        [("root", 2, new[] { rootA.KeyId, rootB.KeyId }), ("targets", 2, new[] { targetA.KeyId, targetB.KeyId })]);
    var revokedExport = await CreateExportAsync(root, "revoked", "payload-revoked");
    await AddAcceptanceEnvelopeAsync(revokedExport.Path, 1, [targetA, targetB]);
    var revokedInstaller = await ImmutableProductInstaller.CreateAsync(
        Path.Combine(root, "formal-revoked"), utcNow: () => now, initialTrustRoot: revokedRoot);
    await ThrowsCode(() => revokedInstaller.InstallAsync(revokedExport.Path).AsTask(), LifecycleErrorCodes.TrustFailure);
    False(Directory.Exists(revokedInstaller.VersionPath(revokedExport.ProductId, revokedExport.DistributionId)), "revoked key exposed a version");

    var tampered = await CreateExportAsync(root, "envelope-tamper", "payload-envelope-tamper");
    await AddAcceptanceEnvelopeAsync(tampered.Path, 1, [targetA, targetB]);
    await MutateJsonAsync(Path.Combine(tampered.Path, "signature-envelope.json"), node =>
        node["signatures"]![0]!["signature_base64"] = Convert.ToBase64String(new byte[256]));
    var tamperInstaller = await ImmutableProductInstaller.CreateAsync(
        Path.Combine(root, "formal-envelope-tamper"), utcNow: () => now, initialTrustRoot: current);
    await ThrowsCode(() => tamperInstaller.InstallAsync(tampered.Path).AsTask(), LifecycleErrorCodes.TrustFailure);
});

static async Task RootRotationRequiresOldAndNewThresholds() => await InTemp(async root =>
{
    var now = new DateTimeOffset(2026, 8, 24, 18, 0, 0, TimeSpan.Zero);
    using var oldRootA = new AcceptanceSigner("acceptance.root.old.a");
    using var oldRootB = new AcceptanceSigner("acceptance.root.old.b");
    using var oldTargetA = new AcceptanceSigner("acceptance.targets.old.a");
    using var oldTargetB = new AcceptanceSigner("acceptance.targets.old.b");
    using var newRootA = new AcceptanceSigner("acceptance.root.new.a");
    using var newRootB = new AcceptanceSigner("acceptance.root.new.b");
    using var newTargetA = new AcceptanceSigner("acceptance.targets.new.a");
    using var newTargetB = new AcceptanceSigner("acceptance.targets.new.b");

    var root1 = CreateTrustRoot(1, null, now.AddDays(-2), now.AddDays(30),
        [(oldRootA, "active"), (oldRootB, "active"), (oldTargetA, "active"), (oldTargetB, "active")],
        [("root", 2, new[] { oldRootA.KeyId, oldRootB.KeyId }), ("targets", 2, new[] { oldTargetA.KeyId, oldTargetB.KeyId })]);
    var root1Digest = TaggedDigest(root1);
    var root2 = CreateTrustRoot(2, root1Digest, now.AddDays(-1), now.AddDays(60),
        [(newRootA, "active"), (newRootB, "active"), (newTargetA, "active"), (newTargetB, "active")],
        [("root", 2, new[] { newRootA.KeyId, newRootB.KeyId }), ("targets", 2, new[] { newTargetA.KeyId, newTargetB.KeyId })]);

    var installer = await ImmutableProductInstaller.CreateAsync(
        Path.Combine(root, "formal-rotation"), utcNow: () => now, initialTrustRoot: root1);
    var missingNew = await CreateTrustUpdateAsync(
        root1, root2, "rotation", [oldRootA, oldRootB], [newRootA]);
    var rejected = await installer.ApplyTrustUpdateAsync(missingNew);
    False(rejected.Accepted, "single new-root signature was accepted");
    Equal(1L, installer.DescribeLocalTrust()!.RootGeneration, "root changed after rejected update");

    var valid = await CreateTrustUpdateAsync(
        root1, root2, "rotation", [oldRootA, oldRootB], [newRootA, newRootB]);
    var competingInstaller = await ImmutableProductInstaller.OpenAsync(installer.Root, utcNow: () => now);
    var updates = await Task.WhenAll(
        installer.ApplyTrustUpdateAsync(valid).AsTask(),
        competingInstaller.ApplyTrustUpdateAsync(valid).AsTask());
    Equal(1, updates.Count(value => value.Accepted), "concurrent root update winner count");
    Equal(2L, updates.Single(value => value.Accepted).CurrentState.RootGeneration, "updated root generation");
    installer = await ImmutableProductInstaller.OpenAsync(installer.Root, utcNow: () => now);

    var oldExport = await CreateExportAsync(root, "old-generation", "old-generation-payload");
    await AddAcceptanceEnvelopeAsync(oldExport.Path, 1, [oldTargetA, oldTargetB]);
    await ThrowsCode(() => installer.InstallAsync(oldExport.Path).AsTask(), LifecycleErrorCodes.TrustFailure);

    var newExport = await CreateExportAsync(root, "new-generation", "new-generation-payload");
    await AddAcceptanceEnvelopeAsync(newExport.Path, 2, [newTargetA, newTargetB]);
    _ = await installer.InstallAsync(newExport.Path);
    True(Directory.Exists(installer.VersionPath(newExport.ProductId, newExport.DistributionId)), "new generation did not install");

    var reopened = await ImmutableProductInstaller.OpenAsync(installer.Root, utcNow: () => now);
    Equal(2L, reopened.DescribeLocalTrust()!.RootGeneration, "root generation did not survive restart");
    var rollback = await reopened.ApplyTrustUpdateAsync(valid);
    False(rollback.Accepted, "replayed or rollback trust update was accepted");
    Equal(2L, rollback.CurrentState.RootGeneration, "root generation rolled back");
});

static async Task AcceptanceProviderIsDeterministicAndOwnsNoTrust() => await InTemp(async root =>
{
    using var targetA = new AcceptanceSigner("acceptance.targets.deterministic.a");
    using var targetB = new AcceptanceSigner("acceptance.targets.deterministic.b");
    var fixture = await CreateExportAsync(root, "deterministic", "deterministic-payload");
    var manifest = await File.ReadAllBytesAsync(Path.Combine(fixture.Path, "distribution-manifest.json"));
    var provider = new AcceptanceSignatureEnvelopeProvider("qivision.acceptance", 1, "targets", [targetA, targetB]);
    var first = await provider.CreateAsync(manifest, default);
    var second = await provider.CreateAsync(manifest, default);
    True(first.CanonicalBytes.Span.SequenceEqual(second.CanonicalBytes.Span), "acceptance envelope is not deterministic");
    var reversed = await new AcceptanceSignatureEnvelopeProvider(
        "qivision.acceptance", 1, "targets", new ISigner[] { targetB, targetA }).CreateAsync(manifest, default);
    True(first.CanonicalBytes.Span.SequenceEqual(reversed.CanonicalBytes.Span), "signer input order changed the acceptance envelope");
    var text = Encoding.UTF8.GetString(first.CanonicalBytes.Span);
    False(text.Contains("PRIVATE", StringComparison.OrdinalIgnoreCase), "private material entered the envelope");
    False(typeof(AcceptanceSignatureEnvelopeProvider).GetProperties().Any(property =>
        property.Name.Contains("Trust", StringComparison.OrdinalIgnoreCase) ||
        property.Name.Contains("Production", StringComparison.OrdinalIgnoreCase)),
        "acceptance provider exposes a trust assertion");
    var exported = await CreateExportAsync(root, "provider-export", "provider-export-payload", provider);
    var exportedEnvelope = await File.ReadAllBytesAsync(Path.Combine(exported.Path, "signature-envelope.json"));
    True(exportedEnvelope.Length > 0, "formal exporter omitted the signature envelope");
    True(Directory.EnumerateFiles(exported.Path, "*", SearchOption.AllDirectories)
        .Select(File.ReadAllText)
        .All(value => !value.Contains("PRIVATE KEY", StringComparison.OrdinalIgnoreCase)),
        "formal export contains private key material");
});

static async Task AddAcceptanceEnvelopeAsync(
    string exportPath,
    long generation,
    IReadOnlyList<AcceptanceSigner> signers,
    string role = "targets")
{
    var manifest = await File.ReadAllBytesAsync(Path.Combine(exportPath, "distribution-manifest.json"));
    var provider = new AcceptanceSignatureEnvelopeProvider(
        "qivision.acceptance",
        generation,
        role,
        signers.Cast<ISigner>().ToArray());
    var envelope = await provider.CreateAsync(manifest, default);
    await File.WriteAllBytesAsync(Path.Combine(exportPath, "signature-envelope.json"), envelope.CanonicalBytes.ToArray());
}

static byte[] CreateTrustRoot(
    long generation,
    string? previousDigest,
    DateTimeOffset validFrom,
    DateTimeOffset expires,
    IReadOnlyList<(AcceptanceSigner Signer, string Status)> keys,
    IReadOnlyList<(string Role, int Threshold, string[] KeyIds)> roles)
{
    var node = new JsonObject
    {
        ["schema"] = "qivision.trust-root/v1",
        ["trust_domain"] = "qivision.acceptance",
        ["root_generation"] = generation,
        ["previous_root_digest"] = previousDigest,
        ["valid_from_utc"] = validFrom.UtcDateTime.ToString("O"),
        ["expires_utc"] = expires.UtcDateTime.ToString("O"),
        ["keys"] = new JsonArray(keys.OrderBy(value => value.Signer.KeyId, StringComparer.Ordinal).Select(value => (JsonNode?)new JsonObject
        {
            ["key_id"] = value.Signer.KeyId,
            ["algorithm"] = AcceptanceSigner.Algorithm,
            ["public_key_format"] = "spki-der",
            ["public_key_base64"] = Convert.ToBase64String(value.Signer.PublicKey),
            ["status"] = value.Status
        }).ToArray()),
        ["roles"] = new JsonArray(roles.OrderBy(value => value.Role, StringComparer.Ordinal).Select(value => (JsonNode?)new JsonObject
        {
            ["role"] = value.Role,
            ["threshold"] = value.Threshold,
            ["key_ids"] = new JsonArray(value.KeyIds.Order(StringComparer.Ordinal).Select(id => (JsonNode?)JsonValue.Create(id)).ToArray())
        }).ToArray())
    };
    return CanonicalJsonForTest(node);
}

static async Task<byte[]> CreateTrustUpdateAsync(
    byte[] previousRoot,
    byte[] nextRoot,
    string reason,
    IReadOnlyList<AcceptanceSigner> oldSigners,
    IReadOnlyList<AcceptanceSigner> newSigners)
{
    var previous = JsonNode.Parse(previousRoot)!.AsObject();
    var next = JsonNode.Parse(nextRoot)!.AsObject();
    var previousGeneration = previous["root_generation"]!.GetValue<long>();
    var nextGeneration = next["root_generation"]!.GetValue<long>();
    var previousDigest = TaggedDigest(previousRoot);
    var nextDigest = TaggedDigest(nextRoot);
    var projection = CanonicalJsonForTest(new JsonObject
    {
        ["projection"] = "qivision.trust-update/v1",
        ["trust_domain"] = "qivision.acceptance",
        ["previous_root"] = new JsonObject { ["generation"] = previousGeneration, ["digest"] = previousDigest },
        ["next_root"] = new JsonObject { ["generation"] = nextGeneration, ["digest"] = nextDigest },
        ["reason"] = reason
    });

    async Task<JsonArray> SignAll(IReadOnlyList<AcceptanceSigner> signers)
    {
        var result = new JsonArray();
        foreach (var signer in signers)
        {
            var signature = await signer.SignAsync(projection, default);
            result.Add(new JsonObject
            {
                ["key_id"] = signature.SignerKeyId,
                ["algorithm"] = signature.Algorithm,
                ["signature_base64"] = Convert.ToBase64String(signature.Signature.Span)
            });
        }
        return result;
    }

    return CanonicalJsonForTest(new JsonObject
    {
        ["schema"] = "qivision.trust-update/v1",
        ["trust_domain"] = "qivision.acceptance",
        ["previous_root"] = new JsonObject { ["generation"] = previousGeneration, ["digest"] = previousDigest },
        ["next_root"] = new JsonObject
        {
            ["generation"] = nextGeneration,
            ["digest"] = nextDigest,
            ["canonical_bytes_base64"] = Convert.ToBase64String(nextRoot)
        },
        ["reason"] = reason,
        ["signed_projection"] = new JsonObject { ["projection"] = "qivision.trust-update/v1", ["digest"] = TaggedDigest(projection) },
        ["old_root_signatures"] = await SignAll(oldSigners),
        ["new_root_signatures"] = await SignAll(newSigners)
    });
}

static string TaggedDigest(ReadOnlySpan<byte> bytes) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes));

static async Task<Fixture> CreateExportAsync(
    string root,
    string name,
    string payloadText,
    IDistributionSignatureEnvelopeProvider? envelopeProvider = null)
{
    var path = Path.Combine(root, "export-" + name);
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
    var publicationHex = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(result.Candidate.CandidateId.ToString())));
    var publicationId = "publication-sha256-" + publicationHex;
    var binding = new PublicationBinding(
        "mock-camera/stable",
        result.Candidate.CandidateId,
        result.Candidate.DistributionId,
        new PublicationId(publicationId),
        new DateTimeOffset(2026, 8, 23, 12, 1, 0, TimeSpan.Zero),
        1);
    _ = await new FileDistributionExporter(envelopeProvider).ExportAsync(
        new DistributionExportRequest(binding, new SealedCandidateContent(result.Candidate, result.DistributionBytes), path),
        default);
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

internal sealed class AcceptanceSigner : ISigner, IDisposable
{
    public const string Algorithm = "rsa-pkcs1-sha256";
    private readonly RSA _key = RSA.Create(2048);

    public AcceptanceSigner(string keyId) => KeyId = keyId;

    public string KeyId { get; }
    public byte[] PublicKey => _key.ExportSubjectPublicKeyInfo();

    public ValueTask<SignatureResult> SignAsync(ReadOnlyMemory<byte> exactProjectionBytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var signature = _key.SignData(exactProjectionBytes.Span, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return ValueTask.FromResult(new SignatureResult(Algorithm, KeyId, signature, Sha256Digest.Compute(exactProjectionBytes.Span)));
    }

    public ValueTask<string> DescribeIdentityAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(KeyId);
    }

    public void Dispose() => _key.Dispose();
}

internal sealed record Fixture(string Path, string ProductId, string CandidateId, string DistributionId, string PublicationId);
internal sealed record ProcessResult(int ExitCode, string Output, string Error);
