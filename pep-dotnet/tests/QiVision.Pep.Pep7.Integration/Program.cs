using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.Application;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Contracts.Serialization;
using QiVision.Pep.ControlledBuild;
using QiVision.Pep.Deployment;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Storage;
using QiVision.ProductLifecycle;
using static Helpers;

var scenarios = new (string Name, Func<Task> Run)[]
{
    ("production_candidate_is_built_signed_published_installed_and_offline", ProductionCandidateAsync),
    ("build_identity_is_stable_and_change_sensitive", BuildIdentityAsync),
    ("formal_candidate_tamper_and_policy_fail_closed", TrustFailuresAsync)
};
var passed = 0;
foreach (var (name, run) in scenarios)
{
    try { await run(); Console.WriteLine("PASS " + name); passed++; }
    catch (Exception exception) { Console.Error.WriteLine("FAIL " + name + ": " + exception); }
}
Console.WriteLine($"TOTAL={scenarios.Length} PASSED={passed} FAILED={scenarios.Length - passed}");
return passed == scenarios.Length ? 0 : 1;

static async Task ProductionCandidateAsync()
{
    await using var fixture = await Pep7Fixture.CreateAsync();
    var result = await fixture.BuildExportAndInstallAsync();

    Assert(result.Record.Outputs.Any(item => item.Path == "bin/QiVision.ReferenceProduct.exe"),
        "The public Build Record omitted the real Reference Product executable.");
    Assert(result.ProvenanceBytes.Length > 0,
        "The controlled staging boundary omitted the build provenance subject.");
    using (var provenance = JsonDocument.Parse(result.ProvenanceBytes))
    {
        var root = provenance.RootElement;
        Assert(root.GetProperty("schema").GetString() == "qivision.build-provenance/v1", "Provenance schema is wrong.");
        var invocation = root.GetProperty("invocation");
        Assert(invocation.GetProperty("build_input_digest").GetString() == fixture.Input.Digest.Tagged, "Provenance input identity drifted.");
        Assert(invocation.GetProperty("build_profile_digest").GetString() == fixture.Profile.Digest.Tagged, "Provenance profile identity drifted.");
        Assert(root.GetProperty("result").GetString() == "succeeded", "Provenance did not record success.");
    }

    Assert(File.Exists(Path.Combine(result.ExportRoot, "signature-envelope.json")), "Formal signature envelope is missing.");
    Assert(result.LocalTrust.RootGeneration == 1, "Installed target did not retain the exact local Trust Root generation.");

    await fixture.MakePepSourceAndSigningUnavailableAsync(result.ExportRoot);
    var launcher = ResolveLifecycleLauncher();
    var probe = await RunAsync(launcher, ["--root", result.LifecycleRoot, "--product", result.ProductId, "--self-test"]);
    Assert(probe.ExitCode == 0 && probe.Output.Contains("\"status\":\"ready\"", StringComparison.Ordinal) &&
           probe.Output.Contains("\"status\":\"started_and_verified\"", StringComparison.Ordinal),
        $"The installed Reference Product did not complete the Lifecycle launch/readiness protocol after PEP, source, signers and export became unavailable. exit={probe.ExitCode} stdout={probe.Output} stderr={probe.Error}");
    var reopened = await ImmutableProductInstaller.OpenAsync(result.LifecycleRoot, utcNow: () => fixture.Now);
    var installed = await reopened.VerifyInstalledAsync(result.ProductId, result.DistributionId);
    Assert(installed.TreeDigest == result.InstalledTreeDigest, "Offline installed tree identity drifted.");

    await fixture.WriteEvidenceAsync(result, probe);
}

static async Task BuildIdentityAsync()
{
    await using var fixture = await Pep7Fixture.CreateAsync();
    var firstInput = await fixture.Store.CaptureInputAsync(
        "qivision.reference-product", fixture.SourceRevision, fixture.SourcePath, Pep7Fixture.SourceFiles);
    var firstProfile = await fixture.Store.PutProfileAsync(await fixture.Adapter.CreateReferenceProfileAsync());
    Assert(firstInput.Digest == fixture.Input.Digest && firstProfile.Digest == fixture.Profile.Digest,
        "Byte-identical Build Input/Profile did not retain stable identities.");

    var changed = Path.Combine(fixture.Root, "changed-source");
    CopyDirectory(fixture.SourcePath, changed);
    await File.AppendAllTextAsync(Path.Combine(changed, "Program.cs"), Environment.NewLine + "// identity-change-probe");
    var changedInput = await fixture.Store.CaptureInputAsync(
        "qivision.reference-product", fixture.SourceRevision + ".changed", changed, Pep7Fixture.SourceFiles);
    Assert(changedInput.Digest != fixture.Input.Digest, "A source byte change did not change Build Input identity.");

    var profileNode = JsonNode.Parse(fixture.Profile.CanonicalDocument.Span)!.AsObject();
    profileNode["profile_version"] = "1.0.1";
    var changedProfile = await fixture.Store.PutProfileAsync(CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(profileNode.ToJsonString())));
    Assert(changedProfile.Digest != fixture.Profile.Digest, "A Build Profile change did not change profile identity.");
    await ExpectControlledAsync(ControlledBuildErrorCodes.UnsupportedProfile,
        () => fixture.Adapter.ValidateAndDescribeAsync(changedProfile, default).AsTask());
}

static async Task TrustFailuresAsync()
{
    await using var fixture = await Pep7Fixture.CreateAsync();
    var result = await fixture.BuildExportAndInstallAsync();

    await ExpectRejectedCopyAsync("payload-tamper", copy =>
    {
        var payload = Directory.EnumerateFiles(copy, "*.exe", SearchOption.AllDirectories).Single();
        var bytes = File.ReadAllBytes(payload); bytes[^1] ^= 0x01; File.WriteAllBytes(payload, bytes);
        return fixture.ValidTrustRoot;
    });
    await ExpectRejectedCopyAsync("envelope-tamper", copy =>
    {
        var path = Path.Combine(copy, "signature-envelope.json");
        var node = JsonNode.Parse(File.ReadAllBytes(path))!.AsObject();
        node["signatures"]![0]!["signature_base64"] = Convert.ToBase64String(new byte[64]);
        File.WriteAllBytes(path, CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString())));
        return fixture.ValidTrustRoot;
    });
    await ExpectRejectedCopyAsync("threshold", copy =>
    {
        var path = Path.Combine(copy, "signature-envelope.json");
        var node = JsonNode.Parse(File.ReadAllBytes(path))!.AsObject();
        node["signatures"]!.AsArray().RemoveAt(1);
        File.WriteAllBytes(path, CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString())));
        return fixture.ValidTrustRoot;
    });
    await ExpectRejectedCopyAsync("wrong-role", copy =>
    {
        var path = Path.Combine(copy, "signature-envelope.json");
        var node = JsonNode.Parse(File.ReadAllBytes(path))!.AsObject();
        foreach (var signature in node["signatures"]!.AsArray()) signature!["role"] = "root";
        File.WriteAllBytes(path, CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString())));
        return fixture.ValidTrustRoot;
    });
    await ExpectRejectedCopyAsync("expired", _ => fixture.CreateTrustRoot(
        fixture.Now.AddDays(-30), fixture.Now.AddDays(-1), targetAStatus: "active"));
    await ExpectRejectedCopyAsync("revoked", _ => fixture.CreateTrustRoot(
        fixture.Now.AddDays(-1), fixture.Now.AddDays(30), targetAStatus: "revoked"));
    await ExpectRejectedCopyAsync("root-generation", copy =>
    {
        var path = Path.Combine(copy, "signature-envelope.json");
        var node = JsonNode.Parse(File.ReadAllBytes(path))!.AsObject();
        node["root_generation"] = 2;
        File.WriteAllBytes(path, CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString())));
        return fixture.ValidTrustRoot;
    });

    async Task ExpectRejectedCopyAsync(string name, Func<string, byte[]> mutate)
    {
        var copy = Path.Combine(fixture.Root, "negative-" + name);
        CopyDirectory(result.ExportRoot, copy, recursive: true);
        var trustRoot = mutate(copy);
        var target = Path.Combine(fixture.Root, "negative-root-" + name);
        try
        {
            var installer = await ImmutableProductInstaller.CreateAsync(target, utcNow: () => fixture.Now, initialTrustRoot: trustRoot);
            await installer.InstallAsync(copy);
        }
        catch (LifecycleException exception) when (exception.Code is LifecycleErrorCodes.TrustFailure or LifecycleErrorCodes.IntegrityFailure)
        {
            Assert(!Directory.Exists(Path.Combine(target, "products", result.ProductId, "versions", result.DistributionId)),
                name + " exposed a rejected version.");
            return;
        }
        throw new InvalidOperationException(name + " was accepted.");
    }
}

file sealed class Pep7Fixture : IAsyncDisposable
{
    public static readonly IReadOnlyDictionary<string, string> SourceFiles = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Program.cs"] = "text/x-csharp",
        ["QiVision.ReferenceProduct.csproj"] = "application/xml"
    };
    private readonly AcceptanceSigner _rootA = new("acceptance.root.pep7d.a");
    private readonly AcceptanceSigner _rootB = new("acceptance.root.pep7d.b");
    private readonly AcceptanceSigner _targetA = new("acceptance.targets.pep7d.a");
    private readonly AcceptanceSigner _targetB = new("acceptance.targets.pep7d.b");
    private ForgeHost? _host;
    private bool _signersDisposed;

    private Pep7Fixture(string root, string sourcePath, string sourceRevision, FileBuildContractStore store,
        FixedDotnetBuildToolAdapter adapter, StoredBuildInput input, StoredBuildProfile profile)
    {
        Root = root; SourcePath = sourcePath; SourceRevision = sourceRevision; Store = store;
        Adapter = adapter; Input = input; Profile = profile;
        ValidTrustRoot = CreateTrustRoot(Now.AddDays(-1), Now.AddDays(30), "active");
    }

    public string Root { get; }
    public string SourcePath { get; private set; }
    public string SourceRevision { get; }
    public FileBuildContractStore Store { get; }
    public FixedDotnetBuildToolAdapter Adapter { get; }
    public StoredBuildInput Input { get; }
    public StoredBuildProfile Profile { get; }
    public DateTimeOffset Now { get; } = new(2026, 8, 24, 20, 0, 0, TimeSpan.Zero);
    public byte[] ValidTrustRoot { get; }

    public static async Task<Pep7Fixture> CreateAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "qivision-pep7-d-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var sourceRoot = Environment.GetEnvironmentVariable("QIVISION_PEP7_SOURCE_ROOT");
        var candidate = string.IsNullOrWhiteSpace(sourceRoot)
            ? Path.Combine(AppContext.BaseDirectory, "reference-product")
            : Path.Combine(Path.GetFullPath(sourceRoot), "pep-dotnet", "reference-products", "QiVision.ReferenceProduct");
        var source = Path.Combine(root, "captured-source");
        CopyDirectory(candidate, source);
        var revision = Environment.GetEnvironmentVariable("QIVISION_PEP7_SOURCE_COMMIT") ?? "local-self-verification";
        var store = new FileBuildContractStore(Path.Combine(root, "build-contracts"));
        var dotnet = Environment.ProcessPath is { } process && Path.GetFileName(process).StartsWith("dotnet", StringComparison.OrdinalIgnoreCase)
            ? process
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
        var adapter = new FixedDotnetBuildToolAdapter(dotnet);
        var input = await store.CaptureInputAsync("qivision.reference-product", revision, source, SourceFiles);
        var profile = await store.PutProfileAsync(await adapter.CreateReferenceProfileAsync());
        return new Pep7Fixture(root, source, revision, store, adapter, input, profile);
    }

    public async Task<CandidateResult> BuildExportAndInstallAsync()
    {
        var pepRoot = Path.Combine(Root, "pep-root");
        var envelope = new AcceptanceSignatureEnvelopeProvider(
            "qivision.acceptance", 1, "targets", new ISigner[] { _targetA, _targetB });
        _host = new ForgeHost(new ForgeHostOptions(
            pepRoot, "pep7-d-host", 1, 8, TimeSpan.FromMilliseconds(10), 16,
            TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5))
        {
            ControlledBuild = new ControlledBuildHostConfiguration(
                Store, Adapter, Input.Digest, Profile.Digest, Path.Combine(Root, "workspaces")),
            DistributionSignatureEnvelopeProvider = envelope
        });
        _ = await _host.InstallBundledSampleCatalogAsync();
        var source = File.ReadAllBytes(Path.Combine(
            Environment.GetEnvironmentVariable("QIVISION_PEP7_SOURCE_ROOT") ?? AppContext.BaseDirectory,
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("QIVISION_PEP7_SOURCE_ROOT"))
                ? Path.Combine("fixtures", "product-definition.json")
                : Path.Combine("pep-dotnet", "contracts", "product-definition", "v0.1", "vectors", "valid", "minimal.json")));
        var definitionNode = JsonNode.Parse(source)!.AsObject();
        var identityNode = definitionNode["identity"]!.AsObject();
        identityNode["product_id"] = "qivision.reference-product";
        identityNode["display_name"] = "QiVision Reference Product";
        definitionNode["extensions"] = new JsonArray();
        source = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(definitionNode.ToJsonString()));
        _ = Require<DefinitionSaveResult>(await _host.Application.CreateDefinitionAsync(new CommandEnvelope<CreateDefinitionCommand>(
            "pep7-d-create", "pep7-d", Now, new(source), IdempotencyKey: "pep7-d-create"), default));
        var opened = Require<OpenedDefinition>(await _host.Application.OpenDefinitionAsync(
            new(new DefinitionIdentity("qivision.reference-product", "0.1.0")), default));
        await _host.StartAsync();
        var accepted = Require<DerivationAccepted>(await _host.Application.StartDerivationAsync(new CommandEnvelope<StartDerivationCommand>(
            "pep7-d-derive", "pep7-d", Now,
            new(new DefinitionIdentity(opened.Summary.ProductId, opened.Summary.ProductVersion), opened.Summary.SourceRevision, "windows-x64"),
            IdempotencyKey: "pep7-d-derive"), default));
        var terminal = await WaitDerivationAsync(_host.Application, accepted.OperationId);
        Assert(terminal.State == DerivationState.Succeeded, $"Production candidate derivation failed at {terminal.Stage} with state {terminal.State}.");
        var record = Require<BuildRecordView>(await _host.Application.GetBuildRecordAsync(new(accepted.BuildRecordId), default));
        var candidate = record.Candidate?.CandidateId ?? throw new InvalidOperationException("Succeeded Record has no Candidate.");
        var publish = Require<PublishAccepted>(await _host.Application.PublishCandidateAsync(new CommandEnvelope<PublishCandidateCommand>(
            "pep7-d-publish", "pep7-d", Now, new(candidate, "reference-product.stable"), IdempotencyKey: "pep7-d-publish"), default));
        var published = await WaitPublishAsync(_host.Application, publish.OperationId);
        Assert(published.State == PublishState.Succeeded, "Production candidate publish failed.");
        var exportRoot = Path.Combine(Root, "formal-export");
        var exported = Require<DistributionExportResult>(await _host.Application.ExportDistributionAsync(new CommandEnvelope<ExportDistributionCommand>(
            "pep7-d-export", "pep7-d", Now,
            new("reference-product.stable", candidate, exportRoot), IdempotencyKey: "pep7-d-export"), default));

        var provenance = await new FileStagingArtifactStore(Path.Combine(pepRoot, "staging")).ReadVerifiedAsync(
            accepted.OperationId, new CanonicalRelativePath("evidence/build-provenance.json"), default)
            ?? throw new InvalidOperationException("Build provenance bytes are missing from staging.");
        var lifecycleRoot = Path.Combine(Root, "lifecycle-root");
        var installer = await ImmutableProductInstaller.CreateAsync(
            lifecycleRoot, utcNow: () => Now, initialTrustRoot: ValidTrustRoot);
        var installed = await installer.InstallAsync(exportRoot);
        var activation = await ProductActivationManager.OpenAsync(lifecycleRoot, utcNow: () => Now);
        _ = await activation.ActivateAsync(opened.Summary.ProductId, exported.DistributionId.Value);
        return new CandidateResult(
            pepRoot, lifecycleRoot, exportRoot, opened.Summary.ProductId, exported.DistributionId.Value,
            installer.VersionPath(opened.Summary.ProductId, exported.DistributionId.Value), installed.Version.TreeDigest,
            installer.DescribeLocalTrust()!, record, provenance.Bytes.ToArray(), exported, accepted.OperationId);
    }

    public byte[] CreateTrustRoot(DateTimeOffset validFrom, DateTimeOffset expires, string targetAStatus)
    {
        var keys = new[]
        {
            (_rootA, "active"), (_rootB, "active"), (_targetA, targetAStatus), (_targetB, "active")
        };
        var node = new JsonObject
        {
            ["schema"] = "qivision.trust-root/v1",
            ["trust_domain"] = "qivision.acceptance",
            ["root_generation"] = 1,
            ["previous_root_digest"] = null,
            ["valid_from_utc"] = validFrom.UtcDateTime.ToString("O"),
            ["expires_utc"] = expires.UtcDateTime.ToString("O"),
            ["keys"] = new JsonArray(keys.OrderBy(item => item.Item1.KeyId, StringComparer.Ordinal).Select(item => (JsonNode?)new JsonObject
            {
                ["key_id"] = item.Item1.KeyId,
                ["algorithm"] = AcceptanceSigner.Algorithm,
                ["public_key_format"] = "spki-der",
                ["public_key_base64"] = Convert.ToBase64String(item.Item1.PublicKey),
                ["status"] = item.Item2
            }).ToArray()),
            ["roles"] = new JsonArray(
                new JsonObject { ["role"] = "root", ["threshold"] = 2, ["key_ids"] = new JsonArray(_rootA.KeyId, _rootB.KeyId) },
                new JsonObject { ["role"] = "targets", ["threshold"] = 2, ["key_ids"] = new JsonArray(_targetA.KeyId, _targetB.KeyId) })
        };
        return CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString()));
    }

    public async Task MakePepSourceAndSigningUnavailableAsync(string exportRoot)
    {
        if (_host is not null) { await _host.DisposeAsync(); _host = null; }
        DisposeSigners();
        MoveAway(SourcePath); SourcePath += ".offline";
        MoveAway(Path.Combine(Root, "pep-root"));
        MoveAway(exportRoot);
    }

    public async Task WriteEvidenceAsync(CandidateResult result, ProcessResult probe)
    {
        var evidenceRoot = Environment.GetEnvironmentVariable("QIVISION_PEP7_EVIDENCE_ROOT");
        if (string.IsNullOrWhiteSpace(evidenceRoot)) return;
        Directory.CreateDirectory(evidenceRoot);
        await File.WriteAllBytesAsync(Path.Combine(evidenceRoot, "build-provenance.json"), result.ProvenanceBytes);
        await File.WriteAllBytesAsync(Path.Combine(evidenceRoot, "trust-root.json"), ValidTrustRoot);
        var inputRoot = Path.Combine(evidenceRoot, "build-input");
        Directory.CreateDirectory(Path.Combine(inputRoot, "blobs"));
        await File.WriteAllBytesAsync(Path.Combine(inputRoot, "manifest.json"), Input.CanonicalManifest.ToArray());
        foreach (var file in Input.Files)
            await File.WriteAllBytesAsync(Path.Combine(inputRoot, "blobs", file.Digest.Hex + ".bin"), Store.ReadInputFile(Input, file));
        await File.WriteAllBytesAsync(Path.Combine(evidenceRoot, "build-profile.json"), Profile.CanonicalDocument.ToArray());
        var closure = await Adapter.DescribeToolchainClosureAsync();
        await File.WriteAllBytesAsync(Path.Combine(evidenceRoot, "toolchain-closure.json"), closure.CanonicalDocument.ToArray());
        var unavailableExport = Directory.Exists(result.ExportRoot) ? result.ExportRoot : result.ExportRoot + ".offline";
        CopyDirectory(unavailableExport, Path.Combine(evidenceRoot, "formal-export"));
        var installedEvidence = Path.Combine(evidenceRoot, "installed-tree");
        CopyDirectory(result.InstalledVersionPath, installedEvidence);
        await File.WriteAllTextAsync(Path.Combine(evidenceRoot, "launcher-stdout.txt"), probe.Output, new UTF8Encoding(false));
        await File.WriteAllTextAsync(Path.Combine(evidenceRoot, "launcher-stderr.txt"), probe.Error, new UTF8Encoding(false));
        await File.WriteAllBytesAsync(Path.Combine(evidenceRoot, "build-record-view.json"), JsonSerializer.SerializeToUtf8Bytes(result.Record, PepContractJson.Options));
        await File.WriteAllBytesAsync(Path.Combine(evidenceRoot, "publication-binding.json"), CanonicalJson.Serialize(new
        {
            result.Export.ReleaseKey,
            candidate_id = result.Export.CandidateId.ToString(),
            distribution_id = result.Export.DistributionId.Value,
            publication_id = result.Export.PublicationId.ToString(),
            distribution_manifest_digest = result.Export.DistributionManifestDigest.Tagged
        }));
        var summary = CanonicalJson.Serialize(new
        {
            schema = "qivision.pep7-production-candidate-evidence/v1",
            source_commit = SourceRevision,
            build_input_digest = Input.Digest.Tagged,
            build_profile_digest = Profile.Digest.Tagged,
            operation_id = result.OperationId.ToString(),
            build_record_id = result.Record.BuildRecordId.ToString(),
            candidate_id = result.Export.CandidateId.ToString(),
            distribution_id = result.DistributionId,
            publication_id = result.Export.PublicationId.ToString(),
            distribution_manifest_digest = result.Export.DistributionManifestDigest.Tagged,
            installed_tree_digest = result.InstalledTreeDigest,
            local_trust_generation = result.LocalTrust.RootGeneration,
            offline_probe_exit_code = probe.ExitCode,
            offline_probe_output_digest = Sha256Digest.ComputeUtf8(probe.Output).Tagged
        });
        await File.WriteAllBytesAsync(Path.Combine(evidenceRoot, "production-candidate-summary.json"), summary);
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null) await _host.DisposeAsync();
        DisposeSigners();
        try { Directory.Delete(Root, true); } catch (IOException) { }
    }

    private void DisposeSigners()
    {
        if (_signersDisposed) return;
        _rootA.Dispose(); _rootB.Dispose(); _targetA.Dispose(); _targetB.Dispose();
        _signersDisposed = true;
    }

    private static void MoveAway(string path)
    {
        if (Directory.Exists(path)) Directory.Move(path, path + ".offline");
    }
}

file sealed class AcceptanceSigner : ISigner, IDisposable
{
    public const string Algorithm = "ecdsa-p256-sha256";
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    public AcceptanceSigner(string keyId) => KeyId = keyId;
    public string KeyId { get; }
    public byte[] PublicKey => _key.ExportSubjectPublicKeyInfo();
    public ValueTask<string> DescribeIdentityAsync(CancellationToken cancellationToken) => ValueTask.FromResult(KeyId);
    public ValueTask<SignatureResult> SignAsync(ReadOnlyMemory<byte> exactProjectionBytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var signature = _key.SignData(exactProjectionBytes.Span, HashAlgorithmName.SHA256);
        return ValueTask.FromResult(new SignatureResult(Algorithm, KeyId, signature, Sha256Digest.Compute(exactProjectionBytes.Span)));
    }
    public void Dispose() => _key.Dispose();
}

file sealed record CandidateResult(
    string PepRoot,
    string LifecycleRoot,
    string ExportRoot,
    string ProductId,
    string DistributionId,
    string InstalledVersionPath,
    string InstalledTreeDigest,
    LocalArtifactTrustState LocalTrust,
    BuildRecordView Record,
    byte[] ProvenanceBytes,
    DistributionExportResult Export,
    OperationId OperationId);

file sealed record ProcessResult(int ExitCode, string Output, string Error);

file static class Helpers
{
    public static string ResolveLifecycleLauncher()
    {
        var name = OperatingSystem.IsWindows() ? "qivision-product-launcher.exe" : "qivision-product-launcher";
        var sourceRoot = Environment.GetEnvironmentVariable("QIVISION_PEP7_SOURCE_ROOT");
        var root = string.IsNullOrWhiteSpace(sourceRoot) ? FindRepositoryRoot(AppContext.BaseDirectory) : Path.GetFullPath(sourceRoot);
        var direct = Path.Combine(root, "product-dotnet", "lifecycle", "src", "qivision-product-launcher", "bin", "Release", "net10.0", name);
        if (!File.Exists(direct)) throw new InvalidOperationException("The Lifecycle launcher project was not built for the installed-entry launch test: " + direct);
        return direct;
    }
    private static string FindRepositoryRoot(string start)
    {
        for (var current = new DirectoryInfo(start); current is not null; current = current.Parent)
            if (File.Exists(Path.Combine(current.FullName, "QiVisionPlatform.sln"))) return current.FullName;
        throw new InvalidOperationException("Repository root is unavailable for the Lifecycle launch test.");
    }
    public static async Task<DerivationOperationSnapshot> WaitDerivationAsync(IForgeApplication app, OperationId id)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (true)
        {
            var value = Require(await app.GetOperationAsync(new(id), timeout.Token));
            if (value.State.IsTerminal()) return value;
            await Task.Delay(20, timeout.Token);
        }
    }

    public static async Task<PublishOperationSnapshot> WaitPublishAsync(IForgeApplication app, PublishOperationId id)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var value = Require(await app.GetPublishOperationAsync(new(id), timeout.Token));
            if (value.State is PublishState.Succeeded or PublishState.Failed) return value;
            await Task.Delay(20, timeout.Token);
        }
    }

    public static T Require<T>(ResponseEnvelope<T> response) => response.Value
        ?? throw new InvalidOperationException($"Forge API returned {response.Disposition}: {response.Error?.Code}/{response.Error?.RuleId} {response.Error?.Message}");

    public static async Task<ProcessResult> RunAsync(string executable, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start " + executable);
        var output = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return new ProcessResult(process.ExitCode, await output, await error);
    }

    public static async Task ExpectControlledAsync(string code, Func<Task> action)
    {
        try { await action(); }
        catch (ControlledBuildException exception) when (exception.Code == code) { return; }
        throw new InvalidOperationException("Expected controlled build error " + code);
    }

    public static void CopyDirectory(string source, string destination, bool recursive = false)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source)) File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        if (!recursive) return;
        foreach (var directory in Directory.EnumerateDirectories(source))
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)), true);
    }

    public static void Assert(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
