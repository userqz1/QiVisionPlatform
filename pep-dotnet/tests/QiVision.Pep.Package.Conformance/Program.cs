using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Package;
using QiVision.Pep.Storage;
using QiVision.Pep.Testing;

var tests = new (string Name, Func<Task> Run)[]
{
    ("real_staging_bytes_close_the_signed_identity_chain", RealStagingBytesCloseTheSignedIdentityChain),
    ("changing_one_payload_changes_every_downstream_identity", ChangingOnePayloadChangesEveryDownstreamIdentity),
    ("windows_path_collisions_and_reserved_paths_are_rejected", WindowsPathCollisionsAndReservedPathsAreRejected),
    ("missing_or_unverified_payload_cannot_be_packaged", MissingOrUnverifiedPayloadCannotBePackaged),
    ("mock_signer_signs_exact_bytes_and_never_claims_trust", MockSignerSignsExactBytesAndNeverClaimsTrust),
    ("packager_rejects_bad_mock_signer_shape", PackagerRejectsBadMockSignerShape),
    ("packaged_distribution_roundtrip_rejects_byte_tampering", PackagedDistributionRoundtripRejectsByteTampering),
    ("reader_rejects_a_rebound_but_invalid_mock_signature", ReaderRejectsAReboundButInvalidMockSignature),
    ("payload_and_distribution_targets_must_match", PayloadAndDistributionTargetsMustMatch),
    ("manifest_unknown_or_sensitive_fields_are_rejected", ManifestUnknownOrSensitiveFieldsAreRejected),
    ("same_semantic_input_is_byte_deterministic", SameSemanticInputIsByteDeterministic)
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
    }
}

Console.WriteLine($"RESULT {tests.Length - failures.Count}/{tests.Length} PASS");
return failures.Count == 0 ? 0 : 1;

static async Task RealStagingBytesCloseTheSignedIdentityChain()
{
    await InTemporaryRoot(async root =>
    {
        var operation = OperationId.New();
        var staging = new FileStagingArtifactStore(root);
        await Stage(staging, operation, "bin/mock-product.exe", "application/vnd.microsoft.portable-executable", "mock-binary"u8.ToArray());
        var packager = new DistributionPackager(staging, new MockSha256Signer());
        var result = await packager.PackageAsync(RequestForPath(operation, "bin/mock-product.exe"), default);

        Assert(result.Candidate.PayloadManifestDigest == result.PayloadManifest.Digest, "Candidate did not bind the payload projection digest.");
        Assert(result.Candidate.UnsignedManifestDigest == result.UnsignedManifestDigest, "Candidate did not bind the unsigned Manifest digest.");
        Assert(
            typeof(SignatureResult).GetProperties().All(property =>
                !property.Name.Contains("Trust", StringComparison.OrdinalIgnoreCase) &&
                !property.Name.Contains("Production", StringComparison.OrdinalIgnoreCase)),
            "Signature result exposes a trust or production decision.");

        var verified = PackagedDistributionCodec.ReadVerified(result.DistributionBytes.Span);
        Assert(verified.CandidateId == result.Candidate.CandidateId, "Distribution envelope changed candidate identity.");
        Assert(verified.DistributionId == result.Candidate.DistributionId, "Distribution envelope changed distribution identity.");
        Assert(verified.Payloads.Count == 1 && Encoding.UTF8.GetString(verified.Payloads[0].Bytes.Span) == "mock-binary", "Real payload bytes did not round-trip.");

        using var payload = JsonDocument.Parse(result.PayloadManifest.CanonicalBytes);
        Assert(payload.RootElement.EnumerateObject().Select(property => property.Name).SequenceEqual(["payloads", "schema", "target"]), "Payload Manifest contains fields outside its closed Schema.");
        Assert(!Encoding.UTF8.GetString(result.DistributionManifest.CanonicalBytes.Span).Contains("C:\\", StringComparison.Ordinal), "Host path leaked into Manifest.");
    });
}

static async Task ChangingOnePayloadChangesEveryDownstreamIdentity()
{
    var first = await PackageSingle("payload-a");
    var second = await PackageSingle("payload-b");
    Assert(first.PayloadManifest.Digest != second.PayloadManifest.Digest, "Payload mutation did not change payload digest.");
    Assert(first.Candidate.DistributionId != second.Candidate.DistributionId, "Payload mutation did not change distribution_id.");
    Assert(first.UnsignedManifestDigest != second.UnsignedManifestDigest, "Payload mutation did not change unsigned Manifest digest.");
    Assert(first.Candidate.CandidateId != second.Candidate.CandidateId, "Payload mutation did not change candidate_id.");
}

static async Task WindowsPathCollisionsAndReservedPathsAreRejected()
{
    var staging = new InMemoryStagingArtifactStore();
    var operation = OperationId.New();
    await Stage(staging, operation, "Bin/App.dll", "application/octet-stream", "one"u8.ToArray());
    await Stage(staging, operation, "bin/APP.DLL", "application/octet-stream", "two"u8.ToArray());
    var request = RequestForSelections(
        operation,
        new PackagePayloadSelection(new CanonicalRelativePath("Bin/App.dll"), "library"),
        new PackagePayloadSelection(new CanonicalRelativePath("bin/APP.DLL"), "library"));
    await ExpectCode(PackageErrorCodes.PayloadConflict, () => new DistributionPackager(staging, new MockSha256Signer()).PackageAsync(request, default).AsTask());

    var logs = OperationId.New();
    await Stage(staging, logs, "logs/build.stdout.log", "application/octet-stream", "secret"u8.ToArray());
    await ExpectCode(
        PackageErrorCodes.SensitivePath,
        () => new DistributionPackager(staging, new MockSha256Signer()).PackageAsync(RequestForPath(logs, "logs/build.stdout.log"), default).AsTask());
}

static async Task MissingOrUnverifiedPayloadCannotBePackaged()
{
    var operation = OperationId.New();
    var staging = new InMemoryStagingArtifactStore();
    await ExpectCode(
        PackageErrorCodes.MissingPayload,
        () => new DistributionPackager(staging, new MockSha256Signer()).PackageAsync(RequestForPath(operation, "bin/missing.exe"), default).AsTask());

    var bytes = "actual"u8.ToArray();
    var bad = new BuildOutputRef(
        new CanonicalRelativePath("bin/bad.exe"),
        new ArtifactRef("bad", "application/octet-stream", Sha256Digest.ComputeUtf8("different")));
    await ExpectAsync<ArgumentException>(() => staging.PutImmutableAsync(operation, bad, bytes, default).AsTask());
}

static async Task MockSignerSignsExactBytesAndNeverClaimsTrust()
{
    var signer = new MockSha256Signer();
    var exact = "{\"exact\":true}"u8.ToArray();
    var signature = await signer.SignAsync(exact, default);
    Assert(signature.InputDigest == Sha256Digest.Compute(exact), "Signer did not bind exact input bytes.");
    Assert(
        typeof(SignatureResult).GetProperties().All(property =>
            !property.Name.Contains("Trust", StringComparison.OrdinalIgnoreCase) &&
            !property.Name.Contains("Production", StringComparison.OrdinalIgnoreCase)),
        "Signature result exposes a trust or production decision.");
    Assert(MockSha256Signer.VerifySignature(exact, signature), "Mock signature did not verify.");
    exact[0] ^= 1;
    Assert(!MockSha256Signer.VerifySignature(exact, signature), "Mock signature verified changed bytes.");
}

static async Task PackagedDistributionRoundtripRejectsByteTampering()
{
    var result = await PackageSingle("untampered");
    var envelope = JsonNode.Parse(result.DistributionBytes.Span)!.AsObject();
    var payloadBytes = envelope["payload_bytes"]!.AsArray()[0]!.AsObject();
    payloadBytes["bytes_base64"] = Convert.ToBase64String("tampered"u8);
    var tampered = CanonicalJson.Canonicalize(JsonSerializer.SerializeToUtf8Bytes(envelope));
    await ExpectCode(PackageErrorCodes.IntegrityFailure, () => Task.FromResult(PackagedDistributionCodec.ReadVerified(tampered)));
}

static async Task PackagerRejectsBadMockSignerShape()
{
    await InTemporaryRoot(async root =>
    {
        var operation = OperationId.New();
        var staging = new FileStagingArtifactStore(root);
        await Stage(staging, operation, "bin/mock-product.exe", "application/octet-stream", "safe"u8.ToArray());
        await ExpectCode(
            PackageErrorCodes.SignerRejected,
            () => new DistributionPackager(staging, new InvalidMockSigner(wrongShape: false)).PackageAsync(RequestForPath(operation, "bin/mock-product.exe"), default).AsTask());
        await ExpectCode(
            PackageErrorCodes.SignerRejected,
            () => new DistributionPackager(staging, new InvalidMockSigner(wrongShape: true)).PackageAsync(RequestForPath(operation, "bin/mock-product.exe"), default).AsTask());
    });
}

static async Task ManifestUnknownOrSensitiveFieldsAreRejected()
{
    var result = await PackageSingle("safe");
    var envelope = JsonNode.Parse(result.DistributionBytes.Span)!.AsObject();
    envelope["distribution_manifest"]!.AsObject()["factory_working_directory"] = "C:\\Forge\\secret";
    var changed = CanonicalJson.Canonicalize(JsonSerializer.SerializeToUtf8Bytes(envelope));
    await ExpectCode(PackageErrorCodes.IntegrityFailure, () => Task.FromResult(PackagedDistributionCodec.ReadVerified(changed)));
}

static async Task ReaderRejectsAReboundButInvalidMockSignature()
{
    var result = await PackageSingle("signed");
    var envelope = JsonNode.Parse(result.DistributionBytes.Span)!.AsObject();
    var manifest = envelope["distribution_manifest"]!.AsObject();
    const string forgedSignature = "mock-sha256-1111111111111111111111111111111111111111111111111111111111111111";
    manifest["signature"] = forgedSignature;
    var manifestBytes = CanonicalJson.Canonicalize(JsonSerializer.SerializeToUtf8Bytes(manifest));
    var unsigned = PepIdentityProjection.ComputeUnsignedManifestDigest(manifestBytes);
    var distributionId = manifest["distribution_id"]!.GetValue<string>();
    envelope["candidate_id"] = PepIdentityProjection.ComputeCandidateId(distributionId, unsigned, forgedSignature);
    var forged = CanonicalJson.Canonicalize(JsonSerializer.SerializeToUtf8Bytes(envelope));
    await ExpectCode(PackageErrorCodes.IntegrityFailure, () => Task.FromResult(PackagedDistributionCodec.ReadVerified(forged)));
}

static async Task PayloadAndDistributionTargetsMustMatch()
{
    var result = await PackageSingle("target-bound");
    var envelope = JsonNode.Parse(result.DistributionBytes.Span)!.AsObject();
    envelope["payload_manifest"]!.AsObject()["target"] = "linux-x64";
    var changed = CanonicalJson.Canonicalize(JsonSerializer.SerializeToUtf8Bytes(envelope));
    await ExpectCode(PackageErrorCodes.IntegrityFailure, () => Task.FromResult(PackagedDistributionCodec.ReadVerified(changed)));
}

static async Task SameSemanticInputIsByteDeterministic()
{
    await InTemporaryRoot(async root =>
    {
        var operation = OperationId.New();
        var staging = new FileStagingArtifactStore(root);
        await Stage(staging, operation, "bin/mock-product.exe", "application/octet-stream", "same"u8.ToArray());
        var packager = new DistributionPackager(staging, new MockSha256Signer());
        var first = await packager.PackageAsync(RequestForPath(operation, "bin/mock-product.exe"), default);
        var secondRequest = RequestForPath(operation, "bin/mock-product.exe") with
        {
            Capabilities = ["cap.z@1", "cap.a@1"]
        };
        var firstRequest = RequestForPath(operation, "bin/mock-product.exe") with
        {
            Capabilities = ["cap.a@1", "cap.z@1"]
        };
        first = await packager.PackageAsync(firstRequest, default);
        var second = await packager.PackageAsync(secondRequest, default);
        Assert(first.DistributionBytes.Span.SequenceEqual(second.DistributionBytes.Span), "Input collection order changed package bytes.");
        Assert(first.Candidate == second.Candidate, "Input collection order changed Candidate identity.");
    });
}

static async Task<PackageResult> PackageSingle(string contents)
{
    PackageResult? result = null;
    await InTemporaryRoot(async root =>
    {
        var operation = OperationId.New();
        var staging = new FileStagingArtifactStore(root);
        await Stage(staging, operation, "bin/mock-product.exe", "application/octet-stream", Encoding.UTF8.GetBytes(contents));
        result = await new DistributionPackager(staging, new MockSha256Signer()).PackageAsync(RequestForPath(operation, "bin/mock-product.exe"), default);
    });
    return result ?? throw new InvalidOperationException("Package result was not produced.");
}

static PackageRequest RequestForPath(OperationId operation, string path) =>
    RequestForSelections(operation, new PackagePayloadSelection(new CanonicalRelativePath(path), "executable"));

static PackageRequest RequestForSelections(OperationId operation, params PackagePayloadSelection[] payloads) => new(
    operation,
    new BuildRecordId("br-pep3-package-0001"),
    "mock.camera-viewer",
    "0.1.0",
    "mock",
    "variant-sha256-070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e",
    "pep-mock-release-1.0.0+mock.1",
    "windows-x64",
    "mock-directory",
    "1",
    ["cap.studio.shell@1.0.0"],
    [],
    payloads,
    new DateTimeOffset(2026, 8, 14, 12, 0, 0, TimeSpan.Zero));

static async Task Stage(
    QiVision.Pep.Contracts.Ports.IStagingArtifactStore staging,
    OperationId operation,
    string path,
    string mediaType,
    byte[] bytes)
{
    var digest = Sha256Digest.Compute(bytes);
    var reference = new BuildOutputRef(
        new CanonicalRelativePath(path),
        new ArtifactRef($"artifact-{digest.Hex}", mediaType, digest));
    Assert(await staging.PutImmutableAsync(operation, reference, bytes, default), "Staging put failed.");
}

static async Task InTemporaryRoot(Func<string, Task> action)
{
    var root = Path.Combine(Path.GetTempPath(), $"qivision-pep3-package-{Guid.NewGuid():N}");
    Directory.CreateDirectory(root);
    try
    {
        await action(root);
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static async Task ExpectCode(string code, Func<Task> action)
{
    try
    {
        await action();
    }
    catch (PackageException exception) when (exception.Code == code)
    {
        return;
    }
    throw new InvalidOperationException($"Expected Package error {code}.");
}

static async Task ExpectAsync<TException>(Func<Task> action) where TException : Exception
{
    try
    {
        await action();
    }
    catch (TException)
    {
        return;
    }
    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

file sealed class InvalidMockSigner(bool wrongShape) : ISigner
{
    public ValueTask<SignatureResult> SignAsync(ReadOnlyMemory<byte> exactProjectionBytes, CancellationToken cancellationToken) =>
        ValueTask.FromResult(new SignatureResult(
            MockSha256Signer.Algorithm,
            MockSha256Signer.KeyId,
            wrongShape ? new byte[1] : new byte[32],
            wrongShape ? Sha256Digest.Compute(exactProjectionBytes.Span) : Sha256Digest.ComputeUtf8("wrong-input")));

    public ValueTask<string> DescribeIdentityAsync(CancellationToken cancellationToken) =>
        ValueTask.FromResult(MockSha256Signer.KeyId);
}
