using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.Application;
using QiVision.Pep.Catalog;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Contracts.Serialization;
using QiVision.Pep.ControlledBuild;
using QiVision.Pep.Deployment;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Materializer;
using QiVision.Pep.Package;
using QiVision.Pep.Resolver;
using QiVision.Pep.Validator;

var tests = new (string Name, Func<Task> Run)[]
{
    ("host_lifecycle_is_repeatable_and_reopens_from_same_root", HostLifecycleIsRepeatableAndReopensFromSameRoot),
    ("restarted_host_processes_new_work_without_manual_recovery", RestartedHostProcessesNewWorkWithoutManualRecovery),
    ("two_hosts_over_one_root_share_one_model", TwoHostsOverOneRootShareOneModel),
    ("analysis_results_are_digest_bound_and_stale_detectable", AnalysisResultsAreDigestBoundAndStaleDetectable),
    ("validation_findings_carry_closed_error_severity", ValidationFindingsCarryClosedErrorSeverity),
    ("provenance_lookup_rejects_unknown_malformed_and_tampered", ProvenanceLookupRejectsUnknownMalformedAndTampered),
    ("application_contract_vectors_are_executable", ApplicationContractVectorsAreExecutable),
    ("forge_health_is_lifecycle_aware_read_only_and_failure_closed", ForgeHealthIsLifecycleAwareReadOnlyAndFailureClosed),
    ("storage_io_error_mapping_is_stable_and_sanitized", StorageIoErrorMappingIsStableAndSanitized),
    ("signed_production_host_profile_is_pinned_and_tamper_evident", SignedProductionHostProfileIsPinnedAndTamperEvidentAsync),
    ("host_public_surface_exposes_no_stores_or_modules", HostPublicSurfaceExposesNoStoresOrModules)
};

var failures = new List<string>();
foreach (var (name, run) in tests)
{
    try
    {
        await run();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception exception)
    {
        failures.Add($"FAIL {name}: {exception.GetType().Name}: {exception.Message}");
        Console.Error.WriteLine(failures[^1]);
        Console.Error.WriteLine(exception);
    }
}

Console.WriteLine($"RESULT {tests.Length - failures.Count}/{tests.Length} PASS");
return failures.Count == 0 ? 0 : 1;

static async Task HostLifecycleIsRepeatableAndReopensFromSameRoot()
{
    await using var harness = await HostHarness.CreateAsync();
    await harness.Host.StartAsync();
    await harness.Host.StartAsync();
    var first = RequireCompleted(await harness.Application.GetCatalogSnapshotAsync(new(), default));
    await harness.Host.StopAsync();
    await harness.Host.StopAsync();
    await harness.Host.StartAsync();
    await harness.Host.RecoverNowAsync();
    await harness.Host.StopAsync();
    await harness.Host.DisposeAsync();
    await harness.Host.DisposeAsync();

    await using var reopened = harness.Reopen();
    await reopened.Host.StartAsync();
    var after = RequireCompleted(await reopened.Application.GetCatalogSnapshotAsync(new(), default));
    Assert(after.SnapshotId == first.SnapshotId &&
           after.Projection.CanonicalBytes.Span.SequenceEqual(first.Projection.CanonicalBytes.Span),
        "Reopened host over the same root did not observe the same Catalog Snapshot.");
    var opened = RequireCompleted(await reopened.Application.OpenDefinitionAsync(
        new(new DefinitionIdentity("mock.camera-viewer", "0.1.0")), default));
    Assert(opened.Summary.ProductId == "mock.camera-viewer",
        "Reopened host over the same root did not observe the seeded Definition.");
}

// RV-PEP4A-P1-01 regression: after Start -> Stop -> Start on ONE host instance, newly accepted
// work must reach a terminal state through the background processor alone. RecoverNowAsync must
// NOT be called here — the defect was an accepted-but-never-signaled derivation parked in Queued.
static async Task RestartedHostProcessesNewWorkWithoutManualRecovery()
{
    await using var harness = await HostHarness.CreateAsync();
    await harness.Host.StartAsync();
    await harness.Host.StopAsync();
    await harness.Host.StartAsync();
    var accepted = RequireValue(await harness.Application.StartDerivationAsync(
        HostHarness.StartCommand("post-restart"), default));
    var operation = await HostHarness.WaitForTerminalAsync(harness.Application, accepted.OperationId, harness.BackgroundFailures);
    Assert(operation.State == DerivationState.Succeeded,
        $"Derivation accepted after a host restart ended as {operation.State} instead of succeeded.");
    await harness.Host.StopAsync();
}

static async Task TwoHostsOverOneRootShareOneModel()
{
    await using var harness = await HostHarness.CreateAsync();
    await harness.Host.StartAsync();
    var accepted = RequireValue(await harness.Application.StartDerivationAsync(
        HostHarness.StartCommand("two-hosts"), default));
    _ = await HostHarness.WaitForTerminalAsync(harness.Application, accepted.OperationId, harness.BackgroundFailures);
    var record = RequireCompleted(await harness.Application.GetBuildRecordAsync(new(accepted.BuildRecordId), default));
    Assert(record.Outcome == "succeeded", "Derivation via the sole host did not succeed: " + record.Failure?.Message);
    var candidateId = record.Candidate!.CandidateId;
    var published = RequireCompleted(await harness.Application.PublishCandidateAsync(
        HostHarness.PublishCommand(candidateId, "two-hosts-release", "two-hosts-publish"), default));
    var binding = RequireCompleted(await harness.Application.GetPublishOperationAsync(
        new(published.OperationId), default)).CommittedBinding!;
    var secondPublished = RequireCompleted(await harness.Application.PublishCandidateAsync(
        HostHarness.PublishCommand(candidateId, "two-hosts-release-b", "two-hosts-publish-b"), default));
    var secondBinding = RequireCompleted(await harness.Application.GetPublishOperationAsync(
        new(secondPublished.OperationId), default)).CommittedBinding!;

    // A second frontend process with the same host configuration: same root, own host instance.
    await using var second = harness.ReopenAsGuest("guest-host");
    var guest = second.Application;
    var hostSnapshot = RequireCompleted(await harness.Application.GetCatalogSnapshotAsync(new(), default));
    var guestSnapshot = RequireCompleted(await guest.GetCatalogSnapshotAsync(new(), default));
    Assert(guestSnapshot.SnapshotId == hostSnapshot.SnapshotId, "Two hosts over one root disagree on Catalog Snapshot.");
    var guestOperation = RequireCompleted(await guest.GetOperationAsync(new(accepted.OperationId), default));
    Assert(guestOperation.State == DerivationState.Succeeded && guestOperation.BuildRecordId == accepted.BuildRecordId,
        "Two hosts over one root disagree on the Derivation Operation.");
    var guestRecord = RequireCompleted(await guest.GetBuildRecordAsync(new(accepted.BuildRecordId), default));
    Assert(guestRecord.RecordHash == record.RecordHash, "Two hosts over one root disagree on the Build Record hash.");
    var guestDistributions = RequireCompleted(await guest.ListDistributionsAsync(new(null, null), default));
    Assert(guestDistributions.Items.Count == 2 && guestDistributions.Items.Contains(binding) && guestDistributions.Items.Contains(secondBinding),
        "Two hosts over one root disagree on the Publication binding.");
    var guestLookup = RequireCompleted(await guest.LookupProvenanceAsync(new(binding.PublicationId.Value), default));
    Assert(guestLookup.BuildRecordId == accepted.BuildRecordId,
        "Second host could not reverse-lookup the shared publication.");

    var derivations = RequireCompleted(await guest.ListDerivationOperationsAsync(
        new(DerivationState.Succeeded, null, 1), default));
    Assert(derivations.Items.Count == 1 && derivations.Items[0].OperationId == accepted.OperationId &&
           derivations.Items[0].BuildRecordId == accepted.BuildRecordId &&
           derivations.Items[0].Definition.ProductId == "mock.camera-viewer",
        "Restarted host did not project the exact historical Derivation identity.");
    var publishes = RequireCompleted(await guest.ListPublishOperationsAsync(
        new(binding.PublicationId, null, null, null, null, 8), default));
    Assert(publishes.Items.Count == 1 && publishes.Items[0].OperationId == published.OperationId,
        "Publication ID filtering did not return exactly its Publish Operation.");
    var candidatePublishes = RequireCompleted(await guest.ListPublishOperationsAsync(
        new(null, candidateId, null, PublishState.Succeeded, null, 8), default));
    Assert(candidatePublishes.Items.Count == 2 &&
           candidatePublishes.Items.Select(item => item.OperationId.ToString()).SequenceEqual(
               candidatePublishes.Items.Select(item => item.OperationId.ToString()).Order(StringComparer.Ordinal)) &&
           candidatePublishes.Items.Any(item => item.CommittedBinding == binding) &&
           candidatePublishes.Items.Any(item => item.CommittedBinding == secondBinding),
        "Candidate filter did not return every real Publish Operation in stable order.");

    var plan = RequireCompleted(await guest.GetResolvedPlanViewAsync(new(accepted.BuildRecordId), default));
    Assert(plan.PlanDigest == record.Plan!.PlanDigest && plan.DefinitionSemanticDigest == record.Derivation!.DefinitionSemanticDigest &&
           plan.Capabilities.Count == 3 && plan.Capabilities.All(item => item.SelectionKind == CapabilitySelectionKind.Explicit),
        "Typed Plan view disagrees with the persisted Plan/Definition identity or explicit selections.");

    var releases = RequireCompleted(await guest.ListAssetsAsync(
        new(ValidatorAssetKinds.PlatformRelease, null, null), default));
    var releaseIndex = RequireCompleted(await guest.GetReleaseCapabilityIndexAsync(
        new(guestSnapshot.SnapshotId, releases.Items.Single()), default));
    Assert(releaseIndex.Capabilities.Count == 3 &&
           releaseIndex.Capabilities.Select(item => item.CapabilityId).SequenceEqual(
               releaseIndex.Capabilities.Select(item => item.CapabilityId).Order(StringComparer.Ordinal)),
        "Release Capability index is incomplete or not Ordinal sorted.");
    var staleIndex = await guest.GetReleaseCapabilityIndexAsync(
        new("catalog-sha256-" + new string('0', 64), releases.Items.Single()), default);
    Assert(staleIndex is { Disposition: ResponseDisposition.Rejected, Error.Code: "PEP.RESOLVER.INPUT_INTEGRITY", Error.RuleId: "catalog_snapshot_mismatch" },
        "Stale Catalog Snapshot was not rejected without automatic upgrade.");
}

static async Task AnalysisResultsAreDigestBoundAndStaleDetectable()
{
    await using var harness = await HostHarness.CreateAsync();
    var application = harness.Application;
    var opened = RequireCompleted(await application.OpenDefinitionAsync(
        new(new DefinitionIdentity("mock.camera-viewer", "0.1.0")), default));
    var snapshot = RequireCompleted(await application.GetCatalogSnapshotAsync(new(), default));
    var validation = RequireCompleted(await application.ValidateDefinitionAsync(new(opened), default));
    var resolution = RequireCompleted(await application.ResolveDefinitionAsync(new(opened, snapshot.SnapshotId), default));
    Assert(validation.InputSemanticDigest == opened.Summary.SemanticDigest &&
           resolution.InputSemanticDigest == opened.Summary.SemanticDigest,
        "Analysis results did not carry the exact analyzed semantic digest.");

    var source = JsonNode.Parse(opened.SourceBytes.Span)!.AsObject();
    source["identity"]!.AsObject()["display_name"] = "Renamed after analysis";
    var saved = await application.SaveDefinitionAsync(new CommandEnvelope<SaveDefinitionCommand>(
        "request-stale-save",
        "pep4-a-conformance",
        DateTimeOffset.UtcNow,
        new SaveDefinitionCommand(
            new DefinitionIdentity("mock.camera-viewer", "0.1.0"),
            Encoding.UTF8.GetBytes(source.ToJsonString()),
            opened.Summary.SourceRevision),
        IdempotencyKey: "stale-save"), default);
    Assert(saved.Disposition == ResponseDisposition.Completed, "Definition save via the public API failed.");

    var reopenedDefinition = RequireCompleted(await application.OpenDefinitionAsync(
        new(new DefinitionIdentity("mock.camera-viewer", "0.1.0")), default));
    Assert(reopenedDefinition.Summary.SemanticDigest != validation.InputSemanticDigest,
        "Saving a new revision did not change the semantic digest that stale analysis is detected by.");
    var freshValidation = RequireCompleted(await application.ValidateDefinitionAsync(new(reopenedDefinition), default));
    Assert(freshValidation.InputSemanticDigest == reopenedDefinition.Summary.SemanticDigest,
        "Fresh analysis did not carry the new semantic digest.");
}

static async Task ValidationFindingsCarryClosedErrorSeverity()
{
    await using var harness = await HostHarness.CreateAsync();
    var application = harness.Application;
    var source = JsonNode.Parse(File.ReadAllBytes(HostHarness.DefinitionFixturePath))!.AsObject();
    source["identity"]!.AsObject()["product_version"] = "0.2.0";
    source["capabilities"]!.AsArray().Add("cap.missing");
    var created = await application.CreateDefinitionAsync(new CommandEnvelope<CreateDefinitionCommand>(
        "request-broken-definition",
        "pep4-a-conformance",
        DateTimeOffset.UtcNow,
        new CreateDefinitionCommand(Encoding.UTF8.GetBytes(source.ToJsonString())),
        IdempotencyKey: "broken-definition"), default);
    Assert(created.Disposition == ResponseDisposition.Completed, "Broken-reference definition could not be created.");
    var opened = RequireCompleted(await application.OpenDefinitionAsync(
        new(new DefinitionIdentity("mock.camera-viewer", "0.2.0")), default));
    var validation = RequireCompleted(await application.ValidateDefinitionAsync(new(opened), default));
    Assert(validation.Findings.Count > 0, "Broken capability reference produced no findings.");
    Assert(validation.Findings.All(finding => finding.Severity == ValidationSeverity.Error),
        "First-phase Validator findings must all carry severity=error.");
    Assert(validation.Findings.All(finding => Enum.IsDefined(finding.Severity)),
        "Findings carried an undefined severity value.");
}

static async Task SignedProductionHostProfileIsPinnedAndTamperEvidentAsync()
{
    if (!OperatingSystem.IsWindows()) return;
    var root = Path.Combine(Path.GetTempPath(), "qivision-host-profile-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    try
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=QiVision PEP Host Profile Conformance", ecdsa, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
        var thumbprint = WindowsCertificateStoreSigner.NormalizeThumbprint(certificate.Thumbprint);

        var contractRoot = Path.Combine(root, "contracts");
        var source = Path.Combine(root, "source");
        Directory.CreateDirectory(source);
        await File.WriteAllTextAsync(Path.Combine(source, "Program.cs"), "internal static class Program { public static void Main() { } }");
        var contractStore = new FileBuildContractStore(contractRoot);
        var input = await contractStore.CaptureInputAsync(
            "qivision.host-profile-probe",
            "v1",
            source,
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Program.cs"] = "text/x-csharp" });
        var dotnet = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
        var sdkVersion = "10.0.302";
        var buildAdapter = new FixedDotnetBuildToolAdapter(dotnet, sdkVersion);
        var toolchainClosure = await buildAdapter.DescribeToolchainClosureAsync();
        var adapterAssemblyPath = Path.Combine(root, "authorized-adapter.dll");
        File.Copy(typeof(FixedDotnetBuildToolAdapter).Assembly.Location, adapterAssemblyPath);
        var adapterDigest = Sha256Digest.Compute(await File.ReadAllBytesAsync(adapterAssemblyPath));
        var profile = await contractStore.PutProfileAsync(CanonicalJson.Serialize(new
        {
            schema = "qivision.build-profile/v1",
            profile_id = "qivision.host-profile-probe",
            profile_version = "1.0.0",
            target = "windows-x64",
            adapter = new { adapter_id = "qivision.controlled-dotnet-publish", adapter_version = "1.0.0", assembly_digest = adapterDigest.Tagged },
            toolchain = new { family = "dotnet-sdk", version = sdkVersion, executable_digest = toolchainClosure.ExecutableDigest.Tagged, closure_digest = toolchainClosure.Digest.Tagged },
            project_path = "Probe.csproj",
            network_policy = "disabled",
            environment_allowlist = FixedDotnetBuildToolAdapter.RequiredEnvironment,
            outputs = new[] { new { path = "bin/probe.dll", media_type = "application/vnd.microsoft.portable-executable" } }
        }));
        var buildProfilePath = Path.Combine(root, "build-profile.json");
        var toolchainClosurePath = Path.Combine(root, "toolchain-closure.json");
        await File.WriteAllBytesAsync(buildProfilePath, profile.CanonicalDocument);
        await File.WriteAllBytesAsync(toolchainClosurePath, toolchainClosure.CanonicalDocument);
        var workspace = Path.Combine(root, "workspace");
        var payload = new
        {
            build_contract_root = contractRoot,
            build_input_digest = input.Digest.Tagged,
            build_profile_digest = profile.Digest.Tagged,
            build_profile_path = buildProfilePath,
            toolchain_closure_path = toolchainClosurePath,
            adapter_assembly_path = adapterAssemblyPath,
            sdk_version = sdkVersion,
            workspace_root = workspace,
            dotnet_path = dotnet,
            trust_domain = "qivision.acceptance.conformance",
            root_generation = 1,
            role = "release-signer",
            signers = new[] { new { key_id = "acceptance-signer", certificate_thumbprint = thumbprint } }
        };
        var payloadBytes = CanonicalJson.Serialize(payload);
        var signature = ecdsa.SignData(payloadBytes, HashAlgorithmName.SHA256);
        var profilePath = Path.Combine(root, "host-profile.json");
        await File.WriteAllBytesAsync(profilePath, CanonicalJson.Serialize(new
        {
            schema = "qivision.production-candidate-host-profile/v1",
            payload,
            profile_signature = new
            {
                certificate_thumbprint = thumbprint,
                algorithm = "ecdsa-p256-sha256",
                signature_base64 = Convert.ToBase64String(signature)
            }
        }));
        var baseOptions = new ForgeHostOptions(
            Path.Combine(root, "pep"), "host-profile-conformance", 1, 8,
            TimeSpan.FromMilliseconds(20), 8, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
        X509Certificate2 Resolve(string requested) =>
            string.Equals(requested, thumbprint, StringComparison.Ordinal)
                ? X509CertificateLoader.LoadCertificate(certificate.Export(X509ContentType.Cert))
                : throw new CryptographicException("Unexpected certificate identity.");
        var applied = ProductionCandidateHostProfile.ApplyForConformance(
            baseOptions, profilePath, thumbprint, Resolve, (_, _) => new MockSha256Signer());
        Assert(applied.ControlledBuild?.BuildInputDigest == input.Digest &&
               applied.ControlledBuild.BuildProfileDigest == profile.Digest &&
               applied.DistributionSignatureEnvelopeProvider is not null,
            "Signed Host profile did not bind both the controlled build and Distribution signer envelope.");

        var authorizedAdapterBytes = await File.ReadAllBytesAsync(adapterAssemblyPath);
        await File.WriteAllBytesAsync(adapterAssemblyPath, authorizedAdapterBytes.Concat(new byte[] { 0 }).ToArray());
        await ExpectAsync<InvalidDataException>(() => Task.Run(() =>
            ProductionCandidateHostProfile.ApplyForConformance(
                baseOptions, profilePath, thumbprint, Resolve, (_, _) => new MockSha256Signer())));
        await File.WriteAllBytesAsync(adapterAssemblyPath, authorizedAdapterBytes);

        var authorizedClosureBytes = await File.ReadAllBytesAsync(toolchainClosurePath);
        await File.WriteAllBytesAsync(toolchainClosurePath, authorizedClosureBytes.Concat(new byte[] { 0 }).ToArray());
        await ExpectAsync<InvalidDataException>(() => Task.Run(() =>
            ProductionCandidateHostProfile.ApplyForConformance(
                baseOptions, profilePath, thumbprint, Resolve, (_, _) => new MockSha256Signer())));
        await File.WriteAllBytesAsync(toolchainClosurePath, authorizedClosureBytes);

        var sentinel = Path.Combine(root, "unverified-tool-ran.txt");
        var unverifiedTool = Path.Combine(root, "dotnet-unverified.cmd");
        await File.WriteAllTextAsync(unverifiedTool, "@echo off\r\necho unsafe>\"" + sentinel + "\"\r\necho " + sdkVersion + "\r\n");
        var unverifiedPayload = new
        {
            payload.build_contract_root,
            payload.build_input_digest,
            payload.build_profile_digest,
            payload.build_profile_path,
            payload.toolchain_closure_path,
            payload.adapter_assembly_path,
            payload.sdk_version,
            payload.workspace_root,
            dotnet_path = unverifiedTool,
            payload.trust_domain,
            payload.root_generation,
            payload.role,
            payload.signers
        };
        var unverifiedPayloadBytes = CanonicalJson.Serialize(unverifiedPayload);
        var unverifiedProfile = Path.Combine(root, "host-profile-unverified-tool.json");
        await File.WriteAllBytesAsync(unverifiedProfile, CanonicalJson.Serialize(new
        {
            schema = "qivision.production-candidate-host-profile/v1",
            payload = unverifiedPayload,
            profile_signature = new
            {
                certificate_thumbprint = thumbprint,
                algorithm = "ecdsa-p256-sha256",
                signature_base64 = Convert.ToBase64String(ecdsa.SignData(unverifiedPayloadBytes, HashAlgorithmName.SHA256))
            }
        }));
        await ExpectAsync<InvalidDataException>(() => Task.Run(() =>
            ProductionCandidateHostProfile.ApplyForConformance(
                baseOptions, unverifiedProfile, thumbprint, Resolve, (_, _) => new MockSha256Signer())));
        Assert(!File.Exists(sentinel), "An unverified dotnet replacement executed before authorization failure.");

        await ExpectAsync<CryptographicException>(() => Task.Run(() =>
            ProductionCandidateHostProfile.ApplyForConformance(
                baseOptions, profilePath, new string('0', 40), Resolve, (_, _) => new MockSha256Signer())));
        var tamperedPayload = new
        {
            payload.build_contract_root,
            payload.build_input_digest,
            payload.build_profile_digest,
            payload.build_profile_path,
            payload.toolchain_closure_path,
            payload.adapter_assembly_path,
            payload.sdk_version,
            workspace_root = workspace + "-tampered",
            payload.dotnet_path,
            payload.trust_domain,
            payload.root_generation,
            payload.role,
            payload.signers
        };
        var tamperedPath = Path.Combine(root, "host-profile-tampered.json");
        await File.WriteAllBytesAsync(tamperedPath, CanonicalJson.Serialize(new
        {
            schema = "qivision.production-candidate-host-profile/v1",
            payload = tamperedPayload,
            profile_signature = new
            {
                certificate_thumbprint = thumbprint,
                algorithm = "ecdsa-p256-sha256",
                signature_base64 = Convert.ToBase64String(signature)
            }
        }));
        await ExpectAsync<CryptographicException>(() => Task.Run(() =>
            ProductionCandidateHostProfile.ApplyForConformance(
                baseOptions, tamperedPath, thumbprint, Resolve, (_, _) => new MockSha256Signer())));
    }
    finally
    {
        try { Directory.Delete(root, true); } catch (IOException) { }
    }
}

static async Task ExpectAsync<TException>(Func<Task> action) where TException : Exception
{
    try { await action(); }
    catch (TException) { return; }
    throw new InvalidOperationException("Expected " + typeof(TException).Name + ".");
}

static async Task ProvenanceLookupRejectsUnknownMalformedAndTampered()
{
    await using var harness = await HostHarness.CreateAsync();
    await harness.Host.StartAsync();
    var application = harness.Application;
    var accepted = RequireValue(await application.StartDerivationAsync(
        HostHarness.StartCommand("lookup-negatives"), default));
    _ = await HostHarness.WaitForTerminalAsync(application, accepted.OperationId, harness.BackgroundFailures);
    var record = RequireCompleted(await application.GetBuildRecordAsync(new(accepted.BuildRecordId), default));
    Assert(record.Outcome == "succeeded", "Derivation did not succeed: " + record.Failure?.Message);

    var planMetadataFile = Directory.GetFiles(Path.Combine(harness.Root, "plan-views"), "*.json", SearchOption.TopDirectoryOnly).Single();
    var planMetadataText = File.ReadAllText(planMetadataFile);
    File.WriteAllText(planMetadataFile, planMetadataText.Replace("cap.studio.shell", "cap.studio.shelx", StringComparison.Ordinal));
    var tamperedPlan = await application.GetResolvedPlanViewAsync(new(accepted.BuildRecordId), default);
    Assert(tamperedPlan is { Disposition: ResponseDisposition.Rejected, Error.Category: PepErrorCategory.Integrity },
        "Tampered Plan view metadata did not fail closed.");
    File.WriteAllText(planMetadataFile, planMetadataText);
    Assert((await application.GetResolvedPlanViewAsync(new(accepted.BuildRecordId), default)).Disposition == ResponseDisposition.Completed,
        "Restoring Plan view metadata did not restore the typed Plan view.");

    var unknownRecord = await application.LookupProvenanceAsync(
        new("br-sha256-" + new string('0', 64)), default);
    Assert(unknownRecord is { Disposition: ResponseDisposition.Rejected, Error.Code: "PEP.RESOURCE.NOT_FOUND" },
        "Unknown Build Record locator did not fail decidably as not-found.");
    var unknownCandidate = await application.LookupProvenanceAsync(
        new("candidate-sha256-" + new string('0', 64)), default);
    Assert(unknownCandidate is { Disposition: ResponseDisposition.Rejected, Error.Code: "PEP.RESOURCE.NOT_FOUND" },
        "Unknown Candidate locator did not fail decidably as not-found.");
    var unknownDistribution = await application.LookupProvenanceAsync(
        new("distribution-sha256-" + new string('0', 64)), default);
    Assert(unknownDistribution is { Disposition: ResponseDisposition.Rejected, Error.Code: "PEP.RESOURCE.NOT_FOUND" },
        "Unpublished distribution locator did not fail decidably as not-found.");
    var malformed = await application.LookupProvenanceAsync(new("just-some-text"), default);
    Assert(malformed is { Disposition: ResponseDisposition.Rejected, Error.Code: "PEP.SCHEMA.INVALID" },
        "Unrecognized locator grammar was not rejected as a schema violation.");
    var fuzzy = await application.LookupProvenanceAsync(new("pep://build-records/a/b"), default);
    Assert(fuzzy is { Disposition: ResponseDisposition.Rejected, Error.Code: "PEP.SCHEMA.INVALID" },
        "Multi-segment record locator was not rejected as malformed.");

    // Tamper with the durable Record bytes: the typed view and every locator that chains to the
    // Record must fail closed instead of returning partial facts.
    var recordFile = Directory.GetFiles(Path.Combine(harness.Root, "records"), "*.json", SearchOption.AllDirectories)
        .Single(file => !file.Contains("locks", StringComparison.OrdinalIgnoreCase));
    var recordText = File.ReadAllText(recordFile);
    File.WriteAllText(recordFile, recordText.Replace("succeeded", "succeedez", StringComparison.Ordinal));
    var tamperedView = await application.GetBuildRecordAsync(new(accepted.BuildRecordId), default);
    Assert(tamperedView is { Disposition: ResponseDisposition.Rejected, Error.Category: PepErrorCategory.Integrity },
        "Tampered finalized Record did not fail closed for the typed view.");
    var tamperedLookup = await application.LookupProvenanceAsync(new(accepted.BuildRecordId.Value), default);
    Assert(tamperedLookup is { Disposition: ResponseDisposition.Rejected, Error.Category: PepErrorCategory.Integrity },
        "Tampered finalized Record did not fail closed for the locator lookup.");
    var tamperedHistory = await application.ListDerivationOperationsAsync(new(null, null, 64), default);
    Assert(tamperedHistory is { Disposition: ResponseDisposition.Rejected, Error.Category: PepErrorCategory.Integrity },
        "Tampered Build Record did not fail the historical Derivation projection as a whole.");
    File.WriteAllText(recordFile, recordText);
    var restored = await application.GetBuildRecordAsync(new(accepted.BuildRecordId), default);
    Assert(restored.Disposition == ResponseDisposition.Completed,
        "Restoring the Record bytes did not restore the typed view.");
}

static async Task ApplicationContractVectorsAreExecutable()
{
    var vectorRoot = Path.Combine(HostHarness.RepositoryRoot, "pep-dotnet", "contracts", "application", "v0.1", "vectors");
    foreach (var file in Directory.GetFiles(Path.Combine(vectorRoot, "valid"), "*.json"))
    {
        Assert(ValidateApplicationVector(File.ReadAllBytes(file)), $"Valid application vector rejected: {Path.GetFileName(file)}");
    }
    foreach (var file in Directory.GetFiles(Path.Combine(vectorRoot, "invalid"), "*.json"))
    {
        Assert(!ValidateApplicationVector(File.ReadAllBytes(file)), $"Invalid application vector accepted: {Path.GetFileName(file)}");
    }
}

static async Task ForgeHealthIsLifecycleAwareReadOnlyAndFailureClosed()
{
    await using var harness = await HostHarness.CreateAsync();
    var before = SnapshotTree(harness.Root);
    var stopped = await harness.Host.GetForgeHealthAsync();
    var after = SnapshotTree(harness.Root);
    Assert(stopped is { Schema: "pep.forge-health/v1", Lifecycle: ForgeHostLifecycle.Stopped },
        "Stopped Host health did not report its exact lifecycle and schema.");
    Assert(stopped.StorageChecks.Count >= 10 && stopped.StorageChecks.All(item => item.Status == StorageHealthStatus.Healthy),
        "Healthy file roots did not report stable healthy checks.");
    Assert(stopped.NonterminalCounts == new ForgeOperationCounts(0, 0) && stopped.PendingOutboxCount == 0,
        "Empty durable stores did not report zero work.");
    Assert(before.Keys.SequenceEqual(after.Keys, StringComparer.Ordinal) &&
           before.All(item => after[item.Key].AsSpan().SequenceEqual(item.Value)),
        "Health observation changed durable storage bytes.");

    await harness.Host.StartAsync();
    Assert((await harness.Host.GetForgeHealthAsync()).Lifecycle == ForgeHostLifecycle.Running,
        "Started Host health did not report running.");
    await harness.Host.StopAsync();
    Assert((await harness.Host.GetForgeHealthAsync()).Lifecycle == ForgeHostLifecycle.Stopped,
        "Stopped Host health did not return to stopped.");

    var corruptDirectory = Path.Combine(harness.Root, "operations", "operations");
    Directory.CreateDirectory(corruptDirectory);
    File.WriteAllText(Path.Combine(corruptDirectory, Guid.NewGuid().ToString("D") + ".json"), "{broken");
    var corrupt = await harness.Host.GetForgeHealthAsync();
    Assert(corrupt.StorageChecks.Single(item => item.CheckId == "operations").Status == StorageHealthStatus.Corrupt &&
           corrupt.NonterminalCounts.Derivation is null &&
           corrupt.Warnings.Contains("storage_corrupt:operations", StringComparer.Ordinal),
        "Corrupt Operation storage was not failed closed with a stable warning identity.");
    var serialized = JsonSerializer.Serialize(corrupt, PepContractJson.Options);
    Assert(!serialized.Contains(harness.Root, StringComparison.OrdinalIgnoreCase) &&
           !serialized.Contains("broken", StringComparison.Ordinal),
        "Health snapshot leaked a storage path or corrupt payload.");

    await harness.Host.DisposeAsync();
    Assert((await harness.Host.GetForgeHealthAsync()).Lifecycle == ForgeHostLifecycle.Disposed,
        "Disposed Host health did not report disposed.");

    static SortedDictionary<string, byte[]> SnapshotTree(string root) => new(
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(
                path => Path.GetRelativePath(root, path),
                File.ReadAllBytes,
                StringComparer.Ordinal),
        StringComparer.Ordinal);
}

static Task StorageIoErrorMappingIsStableAndSanitized()
{
    var method = typeof(ForgeApplication).GetMethod("MapException", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Application error mapper disappeared.");
    const string sensitivePath = @"C:\sensitive\customer\definition.json";
    var error = (PepError)(method.Invoke(null, [new IOException("Access denied: " + sensitivePath)])
        ?? throw new InvalidOperationException("Application error mapper returned null."));
    Assert(error is
    {
        Code: ApplicationErrorCodes.StorageIoFailure,
        Category: PepErrorCategory.Execution,
        OwnerModule: "PEP6-HOST",
        RuleId: "storage_io_failure",
        Retryability: PepRetryability.AfterExternalChange
    }, "Permanent storage I/O failure did not map to its stable Registry metadata.");
    Assert(!error.Message.Contains(sensitivePath, StringComparison.OrdinalIgnoreCase),
        "Storage error message leaked an absolute path.");
    return Task.CompletedTask;
}

static Task HostPublicSurfaceExposesNoStoresOrModules()
{
    string[] forbiddenNamespaces =
    [
        "QiVision.Pep.Storage",
        "QiVision.Pep.Catalog",
        "QiVision.Pep.Pipeline",
        "QiVision.Pep.Publish",
        "QiVision.Pep.Package",
        "QiVision.Pep.Provenance",
        "QiVision.Pep.Materializer",
        "QiVision.Pep.Validator",
        "QiVision.Pep.Resolver",
        "QiVision.Pep.MockBuildExecutor",
        "QiVision.Pep.Conformance"
    ];
    foreach (var type in new[] { typeof(ForgeHost), typeof(ForgeHostOptions) })
    {
        var exposed = new List<Type>();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            exposed.Add(property.PropertyType);
        }
        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            exposed.Add(method.ReturnType);
            exposed.AddRange(method.GetParameters().Select(parameter => parameter.ParameterType));
        }
        foreach (var constructor in type.GetConstructors())
        {
            exposed.AddRange(constructor.GetParameters().Select(parameter => parameter.ParameterType));
        }
        foreach (var exposedType in exposed.SelectMany(Expand))
        {
            var ns = exposedType.Namespace ?? string.Empty;
            Assert(!forbiddenNamespaces.Any(forbidden => ns.StartsWith(forbidden, StringComparison.Ordinal)),
                $"{type.Name} exposes {exposedType.FullName} from a Store/F-* module namespace.");
        }
    }
    return Task.CompletedTask;

    static IEnumerable<Type> Expand(Type type) =>
        type.IsGenericType ? [type, .. type.GetGenericArguments().SelectMany(Expand)] : [type];
}

static bool ValidateApplicationVector(ReadOnlySpan<byte> json)
{
    try
    {
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        if (root.GetProperty("schema").GetString() != "pep.application/v0.1")
        {
            return false;
        }
        var payload = root.GetProperty("payload");
        return root.GetProperty("message_type").GetString() switch
        {
            "validation_result" => ValidateValidationResult(payload),
            "resolution_result" => ValidateResolutionResult(payload),
            "build_record_view" => ValidateBuildRecordView(payload),
            "provenance_lookup_result" => ValidateProvenanceLookup(payload),
            "lookup_provenance_query" => payload.TryGetProperty("locator", out var locator) &&
                                          locator.ValueKind == JsonValueKind.String &&
                                          locator.GetString()!.Length > 0,
            "export_distribution_command" => HasExactProperties(payload,
                "release_key", "expected_candidate_id", "destination_directory"),
            "distribution_export_result" => HasExactProperties(payload,
                "release_key", "candidate_id", "distribution_id", "publication_id",
                "destination_directory", "distribution_manifest_digest", "payload_count") &&
                IsTaggedSha256(payload, "distribution_manifest_digest"),
            "list_derivation_operations_query" => ValidateListDerivations(payload),
            "derivation_operations_page" => ValidatePage(payload, ValidateDerivationView),
            "list_publish_operations_query" => ValidateListPublishes(payload),
            "publish_operations_page" => ValidatePage(payload, ValidatePublishView),
            "get_resolved_plan_view_query" => HasExactProperties(payload, "build_record_id"),
            "resolved_plan_view" => ValidatePlanView(payload),
            "get_release_capability_index_query" => HasExactProperties(payload, "catalog_snapshot_id", "platform_release"),
            "release_capability_index_view" => ValidateReleaseIndex(payload),
            "get_forge_health_query" => HasExactProperties(payload),
            "forge_health_snapshot" => ValidateForgeHealth(payload),
            _ => false
        };
    }
    catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
    {
        return false;
    }

    static bool ValidateValidationResult(JsonElement payload) =>
        IsTaggedSha256(payload, "input_semantic_digest") &&
        payload.TryGetProperty("findings", out var findings) &&
        findings.ValueKind == JsonValueKind.Array &&
        findings.EnumerateArray().All(static finding =>
            finding.TryGetProperty("rule_id", out _) &&
            finding.TryGetProperty("location", out _) &&
            finding.TryGetProperty("message", out _) &&
            finding.TryGetProperty("severity", out var severity) &&
            severity.ValueKind == JsonValueKind.String &&
            severity.GetString() is "error" or "warning");

    static bool ValidateResolutionResult(JsonElement payload)
    {
        if (!IsTaggedSha256(payload, "input_semantic_digest") ||
            !payload.TryGetProperty("plan", out var plan) ||
            !payload.TryGetProperty("minimal_conflict_set", out var conflicts) ||
            conflicts.ValueKind != JsonValueKind.Array)
        {
            return false;
        }
        return plan.ValueKind == JsonValueKind.Null
            ? conflicts.GetArrayLength() > 0
            : plan.ValueKind == JsonValueKind.Object && conflicts.GetArrayLength() == 0;
    }

    static bool ValidateBuildRecordView(JsonElement payload)
    {
        if (!payload.TryGetProperty("record_state", out var state) || state.ValueKind != JsonValueKind.String ||
            !payload.TryGetProperty("build_record_id", out _) ||
            !payload.TryGetProperty("stages", out var stages) || stages.ValueKind != JsonValueKind.Array ||
            !payload.TryGetProperty("outputs", out var outputs) || outputs.ValueKind != JsonValueKind.Array)
        {
            return false;
        }
        var outcomeKind = payload.TryGetProperty("outcome", out var outcome) ? outcome.ValueKind : JsonValueKind.Null;
        return state.GetString() switch
        {
            "draft" => outcomeKind == JsonValueKind.Null,
            "finalized" => outcomeKind == JsonValueKind.String &&
                           outcome.GetString() is "succeeded" or "failed" or "canceled" &&
                           IsTaggedSha256(payload, "record_hash"),
            _ => false
        };
    }

    static bool ValidateProvenanceLookup(JsonElement payload) =>
        payload.TryGetProperty("locator_kind", out var kind) &&
        kind.ValueKind == JsonValueKind.String &&
        kind.GetString() is "build_record_id" or "build_record_locator" or "candidate_id" or "distribution_id" or "publication_id" &&
        payload.TryGetProperty("build_record_id", out _) &&
        payload.TryGetProperty("record", out var record) &&
        ValidateBuildRecordView(record);

    static bool ValidateListDerivations(JsonElement payload) =>
        payload.TryGetProperty("page_size", out var size) && size.TryGetInt32(out var pageSize) && pageSize > 0;

    static bool ValidateListPublishes(JsonElement payload) =>
        payload.TryGetProperty("page_size", out var size) && size.TryGetInt32(out var pageSize) && pageSize > 0;

    static bool ValidatePage(JsonElement payload, Func<JsonElement, bool> itemValidator) =>
        payload.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array &&
        items.EnumerateArray().All(itemValidator);

    static bool ValidateDerivationView(JsonElement item) =>
        item.TryGetProperty("operation_id", out _) && item.TryGetProperty("build_record_id", out _) &&
        item.TryGetProperty("definition", out _) && IsTaggedSha256(item, "definition_semantic_digest") &&
        item.TryGetProperty("state", out _) && item.TryGetProperty("stage", out _) &&
        item.TryGetProperty("target", out _) && item.TryGetProperty("updated_utc", out _);

    static bool ValidatePublishView(JsonElement item) =>
        item.TryGetProperty("operation_id", out _) && item.TryGetProperty("publication_id", out _) &&
        item.TryGetProperty("candidate_id", out _) && item.TryGetProperty("release_key", out _) &&
        item.TryGetProperty("state", out _);

    static bool ValidatePlanView(JsonElement payload) =>
        payload.TryGetProperty("plan_projection", out var projection) && projection.GetString() == "pep.plan-core/v1" &&
        IsTaggedSha256(payload, "plan_digest") && payload.TryGetProperty("variant_id", out _) &&
        payload.TryGetProperty("capabilities", out var capabilities) && capabilities.ValueKind == JsonValueKind.Array &&
        capabilities.EnumerateArray().All(item => item.TryGetProperty("selection_kind", out var kind) &&
            kind.GetString() is "explicit" or "dependency_closure");

    static bool ValidateReleaseIndex(JsonElement payload) =>
        payload.TryGetProperty("catalog_snapshot_id", out _) && IsTaggedSha256(payload, "projection_digest") &&
        payload.TryGetProperty("platform_release", out _) && payload.TryGetProperty("capabilities", out var capabilities) &&
        capabilities.ValueKind == JsonValueKind.Array && capabilities.EnumerateArray().All(item =>
            item.TryGetProperty("capability_id", out _) && IsTaggedSha256(item, "projection_digest"));

    static bool ValidateForgeHealth(JsonElement payload) =>
        HasExactProperties(payload, "schema", "lifecycle", "storage_checks", "nonterminal_counts",
            "pending_outbox_count", "warnings", "observed_utc") &&
        payload.GetProperty("schema").GetString() == "pep.forge-health/v1" &&
        payload.GetProperty("lifecycle").GetString() is "stopped" or "running" or "disposed" &&
        payload.GetProperty("storage_checks").ValueKind == JsonValueKind.Array &&
        payload.GetProperty("storage_checks").EnumerateArray().All(item =>
            HasExactProperties(item, "check_id", "status") &&
            item.GetProperty("status").GetString() is "healthy" or "unavailable" or "corrupt") &&
        payload.GetProperty("warnings").ValueKind == JsonValueKind.Array &&
        payload.GetProperty("observed_utc").ValueKind == JsonValueKind.String;

    static bool IsTaggedSha256(JsonElement payload, string property) =>
        payload.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String &&
        value.GetString() is { } text &&
        text.StartsWith("sha256:", StringComparison.Ordinal) &&
        text.Length == "sha256:".Length + 64 &&
        text.Skip("sha256:".Length).All(static character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    static bool HasExactProperties(JsonElement payload, params string[] expected)
    {
        if (payload.ValueKind != JsonValueKind.Object) return false;
        var names = payload.EnumerateObject().Select(property => property.Name).ToArray();
        return names.Length == expected.Length && names.Distinct(StringComparer.Ordinal).Count() == names.Length &&
               names.All(name => expected.Contains(name, StringComparer.Ordinal));
    }
}

static T RequireValue<T>(ResponseEnvelope<T> response) =>
    response.Value ?? throw new InvalidOperationException(
        $"Expected a value, got {response.Disposition}: {response.Error?.Code} {response.Error?.Message}");

static T RequireCompleted<T>(ResponseEnvelope<T> response)
{
    if (response.Disposition != ResponseDisposition.Completed || response.Value is null)
    {
        throw new InvalidOperationException($"Expected completed response, got {response.Disposition}: {response.Error?.Code} {response.Error?.Message}");
    }
    return response.Value;
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

file sealed class HostHarness : IAsyncDisposable
{
    private readonly bool _ownsRoot;

    private HostHarness(string root, ForgeHost host, List<string> backgroundFailures, bool ownsRoot)
    {
        Root = root;
        Host = host;
        BackgroundFailures = backgroundFailures;
        _ownsRoot = ownsRoot;
    }

    public string Root { get; }
    public ForgeHost Host { get; }
    public IForgeApplication Application => Host.Application;
    public List<string> BackgroundFailures { get; }

    public static string DefinitionFixturePath => Path.Combine(AppContext.BaseDirectory, "fixtures", "product-definition.json");

    public static string RepositoryRoot { get; } = LocateRepositoryRoot();

    public static async Task<HostHarness> CreateAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "qivision-pep4-host", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var assets = new FileAssetRepository(Path.Combine(root, "assets"));
        await SeedAssetsAsync(assets);
        var harness = Open(root, "pep4-a-host", ownsRoot: true);
        var created = await harness.Application.CreateDefinitionAsync(new CommandEnvelope<CreateDefinitionCommand>(
            "request-seed-definition",
            "pep4-a-conformance",
            DateTimeOffset.UtcNow,
            new CreateDefinitionCommand(File.ReadAllBytes(DefinitionFixturePath)),
            IdempotencyKey: "seed-definition"), default);
        if (created.Disposition != ResponseDisposition.Completed)
        {
            throw new InvalidOperationException("Definition seed via the public API failed: " + created.Error?.Message);
        }
        return harness;
    }

    public HostHarness Reopen() => Open(Root, "pep4-a-host", ownsRoot: false);

    public HostHarness ReopenAsGuest(string ownerIdentity) => Open(Root, ownerIdentity, ownsRoot: false);

    public static CommandEnvelope<StartDerivationCommand> StartCommand(string key) => new(
        "request-" + key,
        "pep4-a-conformance",
        DateTimeOffset.UtcNow,
        new StartDerivationCommand(
            new DefinitionIdentity("mock.camera-viewer", "0.1.0"),
            DefinitionCatalog.CreateSnapshot(File.ReadAllBytes(DefinitionFixturePath)).Summary.SourceRevision,
            "windows-x64"),
        IdempotencyKey: key);

    public static CommandEnvelope<PublishCandidateCommand> PublishCommand(CandidateId candidateId, string releaseKey, string key) => new(
        "request-" + key,
        "pep4-a-conformance",
        DateTimeOffset.UtcNow,
        new PublishCandidateCommand(candidateId, releaseKey),
        IdempotencyKey: key);

    public static async Task<DerivationOperationSnapshot> WaitForTerminalAsync(
        IForgeApplication application,
        OperationId operationId,
        IReadOnlyList<string> backgroundFailures)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            while (true)
            {
                var response = await application.GetOperationAsync(new(operationId), timeout.Token);
                var operation = response.Value ?? throw new InvalidOperationException("Operation disappeared.");
                if (operation.State.IsTerminal()) return operation;
                await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            throw new InvalidOperationException(
                "Derivation timed out; background failures: " + string.Join(" | ", backgroundFailures));
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Host.DisposeAsync();
        if (_ownsRoot && Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    private static HostHarness Open(string root, string ownerIdentity, bool ownsRoot)
    {
        var backgroundFailures = new List<string>();
        var host = new ForgeHost(new ForgeHostOptions(
            rootPath: root,
            ownerIdentity: ownerIdentity,
            maxConcurrency: 2,
            signalQueueCapacity: 16,
            executionPollInterval: TimeSpan.FromMilliseconds(10),
            recoveryPageSize: 32,
            ownerLeaseDuration: TimeSpan.FromSeconds(10),
            releaseWriterLeaseDuration: TimeSpan.FromSeconds(10),
            cooperativeCancelWindow: TimeSpan.FromSeconds(2),
            shutdownGracePeriod: TimeSpan.FromSeconds(5))
        {
            DerivationFailureObserver = (operationId, exception) => backgroundFailures.Add(operationId + ":" + exception.Message),
            RecoveryFailureObserver = exception => backgroundFailures.Add("recovery-scan:" + exception.Message)
        });
        return new HostHarness(root, host, backgroundFailures, ownsRoot);
    }

    private static string LocateRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "QiVisionPlatform.sln")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }
        throw new InvalidOperationException("Repository root with QiVisionPlatform.sln was not found.");
    }

    private static async Task SeedAssetsAsync(FileAssetRepository repository)
    {
        var capabilities = new[]
        {
            Capability("cap.device.acquisition.core"),
            Capability("cap.studio.shell"),
            Capability("cap.viewer.2d.basic")
        };
        await Put(repository, ValidatorAssetKinds.PlatformRelease, "pep-mock-release-1.0.0+mock.1", "1.0.0+mock.1",
            new PlatformReleaseAsset { PlatformReleaseId = "pep-mock-release-1.0.0+mock.1", ConstraintModelVersion = 1, Capabilities = capabilities });
        foreach (var capability in capabilities)
        {
            await Put(repository, ValidatorAssetKinds.Capability, capability.CapabilityId, capability.Version, capability);
        }
        await Put(repository, ValidatorAssetKinds.Extension, "ext.mock.devices-panel", "0.1.0", new ExtensionAsset
        {
            ExtensionId = "ext.mock.devices-panel",
            Version = "0.1.0",
            CompatibleProducts = ["mock.camera-viewer"],
            PlatformReleaseRange = ">=1.0.0 <2.0.0",
            RequiresCapabilities = ["cap.studio.shell"],
            Artifacts = []
        });
        await Put(repository, ValidatorAssetKinds.Template, "tpl.mock.viewer-workspace", "1.0.0", new
        {
            template_id = "tpl.mock.viewer-workspace",
            template_kind = "workspace",
            version = "1.0.0",
            hash = "mock-sha256-tpl-viewerws-1000",
            content = new
            {
                schema = "pep.materializer-template/v1",
                template_id = "tpl.mock.viewer-workspace",
                version = "1.0.0",
                template_kind = "workspace",
                artifact_type = MaterializedArtifactTypes.DefaultWorkspace,
                workspace = new { layout_id = "workspace.mock.default", panels = Array.Empty<object>() },
                brand = (object?)null
            }
        });
        await Put(repository, ValidatorAssetKinds.Template, "brand.mock.default", "1.0.0", new
        {
            template_id = "brand.mock.default",
            template_kind = "brand",
            version = "1.0.0",
            hash = "mock-sha256-brand-default-0001",
            content = new
            {
                schema = "pep.materializer-template/v1",
                template_id = "brand.mock.default",
                version = "1.0.0",
                template_kind = "brand",
                artifact_type = MaterializedArtifactTypes.BrandIndex,
                workspace = (object?)null,
                brand = new { display_name = "Mock Camera Viewer", resources = Array.Empty<object>() }
            }
        });
        await Put(repository, ValidatorAssetKinds.Feature, "feature.mock.camera-basic", "1.0.0", new { feature_id = "feature.mock.camera-basic" });
    }

    private static CapabilityAsset Capability(string id) => new()
    {
        CapabilityId = id,
        Version = "1.0.0",
        Artifacts = [],
        Requires = [],
        Excludes = [],
        Contributions = []
    };

    private static async Task Put<T>(FileAssetRepository repository, string kind, string id, string version, T value)
    {
        var bytes = CanonicalJson.Serialize(value);
        var identity = new AssetIdentity(kind, id, version, Sha256Digest.Compute(bytes));
        if (!await repository.PutImmutableAsync(new AssetSnapshot(identity, bytes), default))
        {
            throw new InvalidOperationException($"Asset seed failed for {kind}:{id}.");
        }
    }
}
