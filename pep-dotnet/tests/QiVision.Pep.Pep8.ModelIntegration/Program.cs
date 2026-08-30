using QiVision.Pep.Application;
using QiVision.Pep.Catalog;
using QiVision.Pep.ComponentCatalog;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Serialization;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Storage;

var root = Path.Combine(Path.GetTempPath(), "qivision-pep8-model-api-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var assets = new FileAssetRepository(Path.Combine(root, "assets"));
    var fixture = await Fixture.CreateAsync(assets);

    byte[] firstResolution;
    string firstSnapshot;
    ProductAssemblySaveResult firstSave;
    await using (var host = Host(root, "pep8-model-host-a"))
    {
        var api = host.Application;
        var snapshot = Require(await api.GetProductCatalogSnapshotAsync(new GetProductCatalogSnapshotQuery(), default));
        firstSnapshot = snapshot.SnapshotId;
        var components = Require(await api.ListProductComponentsAsync(new ListProductComponentsQuery(firstSnapshot, null, null), default));
        Equal(1, components.Items.Count, "Public component list must expose the exact bundle.");
        var createCommands = new[] { "assembly-create-a", "assembly-create-b" }
            .Select(key => new CommandEnvelope<SaveProductAssemblyCommand>(
                "request-" + key,
                fixture.Bundle.Actor,
                DateTimeOffset.UnixEpoch,
                new SaveProductAssemblyCommand(
                    new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0"),
                    fixture.Bundle,
                    new QiVision.Pep.Domain.Canonicalization.Sha256Digest(new string('0', 64))),
                IdempotencyKey: key))
            .ToArray();
        var createResponses = await Task.WhenAll(createCommands
            .Select(command => api.SaveProductAssemblyAsync(command, default).AsTask()));
        var firstCreate = Require(createResponses[0]);
        var secondCreate = Require(createResponses[1]);
        Equal(firstCreate.AssemblyRevision, secondCreate.AssemblyRevision,
            "Concurrent public first-create requests must converge on one Assembly revision.");
        firstSave = firstCreate;
        var lateCreate = Require(await api.SaveProductAssemblyAsync(
            CreateCommand(fixture, "assembly-create-late", "request-assembly-create-late"), default));
        Equal(firstCreate.AssemblyRevision, lateCreate.AssemblyRevision,
            "A first-create request serialized after the winner committed must converge without a revision conflict.");
        var opened = Require(await api.OpenProductAssemblyAsync(
            new OpenProductAssemblyQuery(new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0")), default));
        var validation = Require(await api.ValidateProductAssemblyAsync(new ValidateProductAssemblyQuery(opened, firstSnapshot), default));
        Equal(0, validation.Findings.Count, "Public validation must accept the reference assembly.");
        var resolution = Require(await api.ResolveProductAssemblyAsync(new ResolveProductAssemblyQuery(opened, firstSnapshot), default));
        firstResolution = resolution.Resolution?.CanonicalBytes.ToArray() ?? throw new Exception("Public resolution failed.");
        var missingKey = await api.SaveProductAssemblyAsync(new CommandEnvelope<SaveProductAssemblyCommand>(
            "request-save-without-key", "pep8-test", DateTimeOffset.UnixEpoch,
            new SaveProductAssemblyCommand(
                new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0"), fixture.Bundle, opened.AssemblyRevision)), default);
        Equal(ResponseDisposition.Rejected, missingKey.Disposition,
            "Product Assembly save without an explicit idempotency key must be rejected.");
        Equal("PEP.SCHEMA.INVALID", missingKey.Error?.Code ?? string.Empty,
            "Missing Product Assembly idempotency key must use the stable Schema error.");
        var wrongActor = await api.SaveProductAssemblyAsync(new CommandEnvelope<SaveProductAssemblyCommand>(
            "request-save-wrong-actor", "impersonated-actor", DateTimeOffset.UnixEpoch,
            new SaveProductAssemblyCommand(
                new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0"), fixture.Bundle, opened.AssemblyRevision),
            IdempotencyKey: "save-wrong-actor"), default);
        Equal(ResponseDisposition.Rejected, wrongActor.Disposition,
            "Command actor must not impersonate the Revision Bundle audit actor.");
        Equal("PEP.SCHEMA.INVALID", wrongActor.Error?.Code ?? string.Empty,
            "Product Assembly actor mismatch must use the stable Schema error.");
        _ = Require(await api.SaveProductAssemblyAsync(new CommandEnvelope<SaveProductAssemblyCommand>(
            "request-save", fixture.Bundle.Actor, DateTimeOffset.UnixEpoch,
            new SaveProductAssemblyCommand(
                new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0"), fixture.Bundle, opened.AssemblyRevision),
            IdempotencyKey: "save-replay"), default));
        Equal(opened.AssemblyRevision, firstSave.AssemblyRevision, "Public first create must persist the derived revision.");
    }

    var pendingEnvelope = CreateCommand(fixture, "assembly-create-pending", "request-assembly-create-pending");
    var pendingDigest = Sha256Digest.Compute(
        CanonicalJson.Serialize(pendingEnvelope.Command, PepContractJson.Options)).Tagged;
    var pendingIdentity = "assembly-save-" + Sha256Digest.Compute(
        System.Text.Encoding.UTF8.GetBytes(pendingEnvelope.IdempotencyKey + "\n" + pendingDigest)).Hex;
    var pendingStore = new FileIdempotencyStore(Path.Combine(root, "idempotency"));
    var pendingBegin = await pendingStore.BeginAsync(new IdempotencyEntry(
        OperationKind.ProductAssemblySave,
        pendingEnvelope.IdempotencyKey!,
        pendingDigest,
        IdempotencyState.Pending,
        pendingIdentity,
        null), default);
    Equal(IdempotencyBeginStatus.Created, pendingBegin.Status,
        "Crash-window fixture must contain a pending idempotency entry.");

    await using (var host = Host(root, "pep8-model-host-b"))
    {
        var api = host.Application;
        var snapshot = Require(await api.GetProductCatalogSnapshotAsync(new GetProductCatalogSnapshotQuery(), default));
        Equal(firstSnapshot, snapshot.SnapshotId, "Product Catalog Snapshot v2 must survive Host restart.");
        var opened = Require(await api.OpenProductAssemblyAsync(
            new OpenProductAssemblyQuery(new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0")), default));
        var resolution = Require(await api.ResolveProductAssemblyAsync(new ResolveProductAssemblyQuery(opened, firstSnapshot), default));
        True(firstResolution.AsSpan().SequenceEqual(resolution.Resolution!.CanonicalBytes.Span), "Public resolution bytes must survive Host restart.");
        var replay = Require(await api.SaveProductAssemblyAsync(new CommandEnvelope<SaveProductAssemblyCommand>(
            "request-assembly-create-a-retry", fixture.Bundle.Actor, DateTimeOffset.UnixEpoch.AddSeconds(1),
            new SaveProductAssemblyCommand(
                new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0"), fixture.Bundle,
                new QiVision.Pep.Domain.Canonicalization.Sha256Digest(new string('0', 64))),
            IdempotencyKey: "assembly-create-a"), default));
        True(CanonicalJson.Serialize(firstSave, PepContractJson.Options).AsSpan().SequenceEqual(
                CanonicalJson.Serialize(replay, PepContractJson.Options)),
            "Same Product Assembly save idempotency request must replay the first canonical response across restart.");
        var recoveredPending = Require(await api.SaveProductAssemblyAsync(pendingEnvelope, default));
        Equal(opened.AssemblyRevision, recoveredPending.AssemblyRevision,
            "Pending first-create replay after durable Assembly commit must converge across restart.");
        var completedPending = await pendingStore.GetAsync(
            OperationKind.ProductAssemblySave, pendingEnvelope.IdempotencyKey!, default)
            ?? throw new Exception("Recovered pending idempotency entry is missing.");
        Equal(IdempotencyState.Completed, completedPending.State,
            "Recovered first-create replay must close its durable idempotency entry.");

        var conflicting = await api.SaveProductAssemblyAsync(new CommandEnvelope<SaveProductAssemblyCommand>(
            "request-save-conflict", fixture.Bundle.Actor, DateTimeOffset.UnixEpoch.AddSeconds(2),
            new SaveProductAssemblyCommand(
                new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0"), fixture.Bundle,
                Sha256Digest.Compute([0x42])),
            IdempotencyKey: "assembly-create-a"), default);
        Equal(ResponseDisposition.Rejected, conflicting.Disposition,
            "Same idempotency key with a different Product Assembly request must be rejected.");
        Equal("PEP.IDEMPOTENCY.CONFLICT", conflicting.Error?.Code ?? string.Empty,
            "Product Assembly idempotency conflict must use the stable Registry code.");
        var unchanged = Require(await api.OpenProductAssemblyAsync(
            new OpenProductAssemblyQuery(new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0")), default));
        Equal(opened.AssemblyRevision, unchanged.AssemblyRevision,
            "Conflicting Product Assembly idempotency request must have zero visible write.");
    }
    Console.WriteLine("PASS all_six_product_assembly_operations_share_one_host_model_across_restart");
    Console.WriteLine("TOTAL=1 PASSED=1 FAILED=0");
    return 0;
}
catch (Exception exception)
{
    Console.WriteLine("FAIL all_six_product_assembly_operations_share_one_host_model_across_restart: " + exception);
    Console.WriteLine("TOTAL=1 PASSED=0 FAILED=1");
    return 1;
}
finally
{
    if (Directory.Exists(root)) Directory.Delete(root, true);
}

static ForgeHost Host(string root, string owner) => new(new ForgeHostOptions(
    root, owner, 1, 8, TimeSpan.FromMilliseconds(10), 32,
    TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10),
    TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3)));
static CommandEnvelope<SaveProductAssemblyCommand> CreateCommand(
    Fixture fixture,
    string idempotencyKey,
    string requestId) =>
    new(
        requestId,
        fixture.Bundle.Actor,
        DateTimeOffset.UnixEpoch,
        new SaveProductAssemblyCommand(
            new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0"),
            fixture.Bundle,
            new Sha256Digest(new string('0', 64))),
        IdempotencyKey: idempotencyKey);
static T Require<T>(ResponseEnvelope<T> response) =>
    response.Disposition == ResponseDisposition.Completed && response.Value is not null
        ? response.Value
        : throw new Exception($"Expected Completed, got {response.Disposition}: {response.Error?.Code}/{response.Error?.RuleId} {response.Error?.Message}");
static void True(bool value, string message) { if (!value) throw new Exception(message); }
static void Equal<T>(T expected, T actual, string message) where T : notnull { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{message} expected={expected} actual={actual}"); }
