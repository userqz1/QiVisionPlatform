using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

var tests = new (string Name, Action Run)[]
{
    ("six_machine_contracts_execute_positive_and_negative_vectors", SixMachineContractsExecutePositiveAndNegativeVectors),
    ("immutable_projection_registry_is_exact_and_mutable_objects_are_excluded", ImmutableProjectionRegistryIsExactAndMutableObjectsAreExcluded),
    ("immutable_identity_is_deterministic_and_change_sensitive", ImmutableIdentityIsDeterministicAndChangeSensitive),
    ("document_wrappers_bind_projection_digest_and_configuration_scope", DocumentWrappersBindProjectionDigestAndConfigurationScope),
    ("run_session_dto_rejects_impossible_states", RunSessionDtoRejectsImpossibleStates),
    ("result_dtos_reject_illegal_outcome_payload_combinations", ResultDtosRejectIllegalOutcomePayloadCombinations),
    ("local_supervision_framing_is_bounded_canonical_and_exact", LocalSupervisionFramingIsBoundedCanonicalAndExact),
    ("transport_profile_matches_framing_and_crash_containment", TransportProfileMatchesFramingAndCrashContainment),
    ("ports_expose_planning_configuration_and_fenced_session_ownership_only", PortsExposePlanningConfigurationAndFencedSessionOwnershipOnly)
};

var failures = new List<string>();
foreach (var (name, run) in tests)
{
    try
    {
        run();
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

static void SixMachineContractsExecutePositiveAndNegativeVectors()
{
    var contracts = new[]
    {
        "product-launch", "engineering-kit", "development-run-config", "resolved-run-plan",
        "run-session-record", "local-supervision"
    };

    foreach (var contract in contracts)
    {
        using var schema = JsonDocument.Parse(ReadContract($"{contract}/v1/schema.json"));
        var root = schema.RootElement;
        Assert(root.GetProperty("additionalProperties").ValueKind == JsonValueKind.False,
            $"{contract} root permits unknown fields.");
        var vectorRoot = ContractPath($"{contract}/v1/vectors");
        var valid = Directory.GetFiles(Path.Combine(vectorRoot, "valid"), "*.json");
        var invalid = Directory.GetFiles(Path.Combine(vectorRoot, "invalid"), "*.json");
        Assert(valid.Length > 0 && invalid.Length > 0, $"{contract} lacks positive or negative vectors.");
        foreach (var path in valid)
        {
            using var value = JsonDocument.Parse(File.ReadAllBytes(path));
            Assert(MiniJsonSchema.IsValid(root, value.RootElement, root), $"Valid vector was rejected: {path}");
        }
        foreach (var path in invalid)
        {
            using var value = JsonDocument.Parse(File.ReadAllBytes(path));
            Assert(!MiniJsonSchema.IsValid(root, value.RootElement, root), $"Invalid vector was accepted: {path}");
        }
    }
}

static void ImmutableProjectionRegistryIsExactAndMutableObjectsAreExcluded()
{
    var immutable = new[]
    {
        ProjectionVersions.ProductLaunch,
        ProjectionVersions.EngineeringKit,
        ProjectionVersions.DevelopmentRunConfiguration,
        ProjectionVersions.ResolvedRunPlan
    };
    using var registry = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "contracts", "registries", "projection-registry.json")));
    var registered = registry.RootElement.GetProperty("projections").EnumerateArray().Select(item => item.GetString()!).ToHashSet(StringComparer.Ordinal);
    Assert(immutable.All(registered.Contains), "An immutable Product Run projection is absent from the registry.");
    Assert(immutable.All(ProjectionVersions.All.Contains), "ProjectionVersions.All is not synchronized with the registry.");
    Assert(!registered.Contains("pep.run-session-record/v1") && !registered.Contains("pep.local-supervision/v1"),
        "Mutable Session state or protocol messages were incorrectly assigned content identity.");
}

static void ImmutableIdentityIsDeterministicAndChangeSensitive()
{
    var launch = Canonical(ReadContract("product-launch/v1/vectors/valid/camera-viewer.json"));
    var kit = Canonical(ReadContract("engineering-kit/v1/vectors/valid/windows-msvc.json"));
    var config = Canonical(ReadContract("development-run-config/v1/vectors/valid/team-camera.json"));
    var plan = Canonical(ReadContract("resolved-run-plan/v1/vectors/valid/camera-viewer.json"));

    Assert(ProductRunIdentityProjection.ComputeProductLaunchDigest(launch).Tagged == "sha256:651374812a80c8c7712714c981ce0dcc481e465de2efb3504bf8ea17567d0e1f", "Product Launch digest drifted.");
    Assert(ProductRunIdentityProjection.ComputeEngineeringKitSnapshotDigest(kit).Tagged == "sha256:f412bfe0a8146331bcef61e2d8dc431f1154b2d034f4c169ff4195d92c015f92", "Engineering Kit digest drifted.");
    Assert(ProductRunIdentityProjection.ComputeDevelopmentRunConfigurationDigest(config).Tagged == "sha256:4f2b5b0d556d7598b03a9e16730382c15701761a4bcbb4d8e0091ca70f2bdd56", "Development Run Configuration digest drifted.");
    var planDigest = ProductRunIdentityProjection.ComputeResolvedRunPlanDigest(plan);
    Assert(planDigest.Tagged == "sha256:8a82b3af716b0f85521541e893af676c7fcd65f291f9dcc0ea218287326693c6", "Resolved Run Plan digest drifted.");
    Assert(ProductRunIdentityProjection.ComputeResolvedRunPlanId(plan) == $"run-plan-sha256-{planDigest.Hex}", "Resolved Run Plan ID is not digest-derived.");

    var changed = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(launch).Replace("--product-mode", "--changed", StringComparison.Ordinal));
    changed = Canonical(changed);
    Assert(ProductRunIdentityProjection.ComputeProductLaunchDigest(changed) != ProductRunIdentityProjection.ComputeProductLaunchDigest(launch),
        "Changing the signed launch entrypoint arguments did not change launch identity.");
}

static void DocumentWrappersBindProjectionDigestAndConfigurationScope()
{
    var launchBytes = Canonical(ReadContract("product-launch/v1/vectors/valid/camera-viewer.json"));
    var kitBytes = Canonical(ReadContract("engineering-kit/v1/vectors/valid/windows-msvc.json"));
    var configBytes = Canonical(ReadContract("development-run-config/v1/vectors/valid/team-camera.json"));
    var planBytes = Canonical(ReadContract("resolved-run-plan/v1/vectors/valid/camera-viewer.json"));
    var launch = new CanonicalDocument(ProjectionVersions.ProductLaunch, ProductRunIdentityProjection.ComputeProductLaunchDigest(launchBytes), launchBytes);
    var kit = new CanonicalDocument(ProjectionVersions.EngineeringKit, ProductRunIdentityProjection.ComputeEngineeringKitSnapshotDigest(kitBytes), kitBytes);
    var config = new CanonicalDocument(ProjectionVersions.DevelopmentRunConfiguration, ProductRunIdentityProjection.ComputeDevelopmentRunConfigurationDigest(configBytes), configBytes);
    var plan = new CanonicalDocument(ProjectionVersions.ResolvedRunPlan, ProductRunIdentityProjection.ComputeResolvedRunPlanDigest(planBytes), planBytes);
    _ = new ProductRunResolutionRequest(
        new CandidateId("candidate-sha256-" + new string('1', 64)),
        new DistributionId("distribution-sha256-" + new string('2', 64)),
        launch, kit, [new(DevelopmentRunConfigurationScope.Team, config)]);
    _ = new ResolvedProductRunPlan(ProductRunIdentityProjection.ComputeResolvedRunPlanId(planBytes), plan);
    Expect<ArgumentException>(() => new ScopedDevelopmentRunConfiguration(DevelopmentRunConfigurationScope.User, config));
    var falseDigest = new CanonicalDocument(ProjectionVersions.ProductLaunch, new Sha256Digest(new string('0', 64)), launchBytes);
    Expect<ArgumentException>(() => new ProductRunResolutionRequest(
        new CandidateId("candidate-sha256-" + new string('1', 64)),
        new DistributionId("distribution-sha256-" + new string('2', 64)), falseDigest, kit, []));
}

static void RunSessionDtoRejectsImpossibleStates()
{
    var candidate = new CandidateId("candidate-sha256-" + new string('1', 64));
    var distribution = new DistributionId("distribution-sha256-" + new string('2', 64));
    var digest = new Sha256Digest("sha256:" + new string('3', 64));
    var readiness = new ProductRunObservation<ProductRunReadinessState>(ProductRunReadinessState.Unknown, []);
    var liveness = new ProductRunObservation<ProductRunLivenessState>(ProductRunLivenessState.Unknown, []);
    var pending = new ProductRunObservation<ProductRunCleanupState>(ProductRunCleanupState.Pending, []);
    Expect<ArgumentException>(() => new ProductRunSessionSnapshot(
        "run-11111111-1111-4111-8111-111111111111", candidate, distribution, digest, digest,
        ProductRunDesiredState.Stopped, ProductRunObservedState.Cleaned, 1, 2,
        DateTimeOffset.Parse("2026-08-24T12:00:00Z"), ProductRunStartupState.Complete,
        readiness, liveness, null, null, 0, pending, []));

    var process = new ProductRunProcessIdentity(42, DateTimeOffset.Parse("2026-08-24T12:00:00Z"), "0123456789abcdef", "job-1");
    Expect<ArgumentException>(() => new ProductRunSessionSnapshot(
        "run-11111111-1111-4111-8111-111111111111", candidate, distribution, digest, digest,
        ProductRunDesiredState.Running, ProductRunObservedState.Planned, 0, 1,
        DateTimeOffset.Parse("2026-08-24T12:00:00Z"), ProductRunStartupState.Pending,
        readiness, liveness, process, null, null, pending, []));
    Expect<ArgumentException>(() => new ProductRunSessionSnapshot(
        "run-11111111-1111-4111-8111-111111111111", candidate, distribution, digest, digest,
        ProductRunDesiredState.Running, ProductRunObservedState.Ready, 1, 4,
        DateTimeOffset.Parse("2026-08-24T12:00:03Z"), ProductRunStartupState.Complete,
        new(ProductRunReadinessState.Accepting, []), new(ProductRunLivenessState.Progressing, []),
        null, null, null, pending, []));
    Expect<ArgumentOutOfRangeException>(() => new ProductRunSessionEvent(
        "event-1", "run-11111111-1111-4111-8111-111111111111", -1, 1, "started", DateTimeOffset.Parse("2026-08-24T12:00:00Z")));
}

static void ResultDtosRejectIllegalOutcomePayloadCombinations()
{
    var session = CreatePlannedSession();
    Expect<ArgumentException>(() => new ProductRunSessionCreateResult(ProductRunSessionCreateOutcome.Created, null));
    Expect<ArgumentException>(() => new ProductRunSessionMutationResult(ProductRunSessionMutationOutcome.Succeeded, null));
    Expect<ArgumentException>(() => new ProductRunSessionMutationResult(ProductRunSessionMutationOutcome.NotFound, session));
    Expect<ArgumentException>(() => new ProductRunStopRequestResult(ProductRunStopRequestOutcome.Requested, null));
    Expect<ArgumentException>(() => new ProductRunStopRequestResult(ProductRunStopRequestOutcome.NotFound, session));
}

static void LocalSupervisionFramingIsBoundedCanonicalAndExact()
{
    var canonical = Canonical(ReadContract("local-supervision/v1/vectors/valid/hello.json"));
    var frame = LocalSupervisionFrameCodec.Encode(canonical);
    Assert(frame.Length == canonical.Length + LocalSupervisionFrameCodec.HeaderBytes, "Frame size is not exact.");
    Assert(LocalSupervisionFrameCodec.Decode(frame).AsSpan().SequenceEqual(canonical), "Frame round trip changed payload bytes.");
    Expect<ArgumentException>(() => LocalSupervisionFrameCodec.Decode(frame.AsSpan(0, frame.Length - 1)));
    Expect<ArgumentException>(() => LocalSupervisionFrameCodec.Encode(ReadContract("local-supervision/v1/vectors/valid/hello.json")));
    Expect<ArgumentOutOfRangeException>(() => LocalSupervisionFrameCodec.Encode(new byte[LocalSupervisionFrameCodec.MaximumFrameBytes + 1]));
}

static void TransportProfileMatchesFramingAndCrashContainment()
{
    using var profile = JsonDocument.Parse(ReadContract("local-supervision/v1/windows-inherited-duplex.profile.json"));
    var root = profile.RootElement;
    Assert(root.GetProperty("maximum_frame_bytes").GetInt32() == LocalSupervisionFrameCodec.MaximumFrameBytes, "Transport profile and codec bounds differ.");
    Assert(root.GetProperty("transport").GetString() == "inherited_duplex_handles", "Transport is not a separate inherited duplex control channel.");
    Assert(root.GetProperty("stdout_role").GetString() == "bounded_diagnostics_only" && root.GetProperty("stderr_role").GetString() == "bounded_diagnostics_only", "stdout/stderr were assigned protocol responsibility.");
    Assert(root.GetProperty("breakaway").GetString() == "forbidden" && root.GetProperty("job_close_behavior").GetString() == "kill_process_tree", "Windows crash containment was weakened.");
}

static void PortsExposePlanningConfigurationAndFencedSessionOwnershipOnly()
{
    var sessionMethods = typeof(IProductRunSessionStore).GetMethods().Select(method => method.Name).ToHashSet(StringComparer.Ordinal);
    var required = new[]
    {
        "CreateIfAbsentAsync", "GetAsync", "TryAcquireOwnerAsync", "GetOwnerAsync", "TryTakeoverExpiredOwnerAsync",
        "RenewOwnerAsync", "ReleaseOwnerAsync", "RequestStopAsync", "CompareExchangeWithOutboxAsync", "ListNonTerminalAsync"
    };
    Assert(required.All(sessionMethods.Contains) && sessionMethods.Count == required.Length, "Session Store public operations drifted.");
    var takeover = typeof(IProductRunSessionStore).GetMethod("TryTakeoverExpiredOwnerAsync")!;
    Assert(takeover.GetParameters().Any(parameter => parameter.ParameterType == typeof(ProductRunAbsenceAttestation)),
        "Expired-owner takeover does not require exact absence evidence.");
    var stop = typeof(IProductRunSessionStore).GetMethod("RequestStopAsync")!;
    Assert(stop.GetParameters().Any(parameter => parameter.Name == "reasonId") &&
           stop.GetParameters().Any(parameter => parameter.Name == "deadlineHintUtc"),
        "Stop request lost its stable reason or deadline hint.");
    Assert(typeof(IProductRunSessionStore).Assembly.GetTypes().All(type => !type.Name.Contains("Runner", StringComparison.Ordinal) && !type.Name.Contains("JobObject", StringComparison.Ordinal)),
        "CV-A1a accidentally implemented a Runner or OS Job owner.");
}

static ProductRunSessionSnapshot CreatePlannedSession()
{
    var digest = new Sha256Digest("sha256:" + new string('3', 64));
    return new ProductRunSessionSnapshot(
        "run-11111111-1111-4111-8111-111111111111",
        new CandidateId("candidate-sha256-" + new string('1', 64)),
        new DistributionId("distribution-sha256-" + new string('2', 64)),
        digest, digest, ProductRunDesiredState.Running, ProductRunObservedState.Planned, 0, 1,
        DateTimeOffset.Parse("2026-08-24T12:00:00Z"), ProductRunStartupState.Pending,
        new(ProductRunReadinessState.Unknown, []), new(ProductRunLivenessState.Unknown, []),
        null, null, null, new(ProductRunCleanupState.Pending, []), []);
}

static byte[] ReadContract(string relative) => File.ReadAllBytes(ContractPath(relative));
static string ContractPath(string relative) => Path.Combine(AppContext.BaseDirectory, "contracts", "product-run", relative.Replace('/', Path.DirectorySeparatorChar));
static byte[] Canonical(byte[] json) => CanonicalJson.Canonicalize(json);
static void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
static void Expect<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

static class MiniJsonSchema
{
    public static bool IsValid(JsonElement schema, JsonElement value, JsonElement root)
    {
        try { Validate(schema, value, root); return true; }
        catch (SchemaFailure) { return false; }
    }

    private static void Validate(JsonElement schema, JsonElement value, JsonElement root)
    {
        if (schema.TryGetProperty("$ref", out var reference))
        {
            var segments = reference.GetString()![2..].Split('/');
            var target = root;
            foreach (var segment in segments) target = target.GetProperty(segment);
            Validate(target, value, root);
        }
        if (schema.TryGetProperty("type", out var type) && !MatchesType(type.GetString()!, value)) Fail();
        if (schema.TryGetProperty("const", out var constant) && !JsonElement.DeepEquals(constant, value)) Fail();
        if (schema.TryGetProperty("enum", out var choices) && !choices.EnumerateArray().Any(choice => JsonElement.DeepEquals(choice, value))) Fail();
        if (schema.TryGetProperty("oneOf", out var oneOf) && oneOf.EnumerateArray().Count(option => IsValid(option, value, root)) != 1) Fail();
        if (schema.TryGetProperty("allOf", out var allOf)) foreach (var item in allOf.EnumerateArray()) Validate(item, value, root);
        if (schema.TryGetProperty("if", out var condition) && IsValid(condition, value, root) && schema.TryGetProperty("then", out var thenSchema)) Validate(thenSchema, value, root);

        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = value.EnumerateObject().Select(property => property.Name).ToArray();
            if (names.Distinct(StringComparer.Ordinal).Count() != names.Length) Fail();
            if (schema.TryGetProperty("required", out var required))
                foreach (var item in required.EnumerateArray()) if (!names.Contains(item.GetString(), StringComparer.Ordinal)) Fail();
            var hasProperties = schema.TryGetProperty("properties", out var properties);
            foreach (var property in value.EnumerateObject())
            {
                if (schema.TryGetProperty("propertyNames", out var propertyNameSchema))
                {
                    Validate(propertyNameSchema, JsonSerializer.SerializeToElement(property.Name), root);
                }
                if (hasProperties && properties.TryGetProperty(property.Name, out var propertySchema))
                {
                    Validate(propertySchema, property.Value, root);
                }
                else if (schema.TryGetProperty("additionalProperties", out var additional))
                {
                    if (additional.ValueKind == JsonValueKind.False) Fail();
                    if (additional.ValueKind == JsonValueKind.Object) Validate(additional, property.Value, root);
                }
            }
            if (schema.TryGetProperty("maxProperties", out var maxProperties) && names.Length > maxProperties.GetInt32()) Fail();
        }
        if (value.ValueKind == JsonValueKind.Array)
        {
            var items = value.EnumerateArray().ToArray();
            if (schema.TryGetProperty("minItems", out var minItems) && items.Length < minItems.GetInt32()) Fail();
            if (schema.TryGetProperty("maxItems", out var maxItems) && items.Length > maxItems.GetInt32()) Fail();
            if (schema.TryGetProperty("uniqueItems", out var unique) && unique.GetBoolean())
            {
                var keys = items.Select(item => Convert.ToHexString(CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(item.GetRawText()))));
                if (keys.Distinct(StringComparer.Ordinal).Count() != items.Length) Fail();
            }
            if (schema.TryGetProperty("items", out var itemSchema)) foreach (var item in items) Validate(itemSchema, item, root);
        }
        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString()!;
            if (schema.TryGetProperty("minLength", out var minLength) && text.Length < minLength.GetInt32()) Fail();
            if (schema.TryGetProperty("maxLength", out var maxLength) && text.Length > maxLength.GetInt32()) Fail();
            if (schema.TryGetProperty("pattern", out var pattern) && !Regex.IsMatch(text, pattern.GetString()!, RegexOptions.CultureInvariant)) Fail();
            if (schema.TryGetProperty("format", out var format) && format.GetString() == "date-time" &&
                (!DateTimeOffset.TryParse(text, out var parsed) || parsed.Offset != TimeSpan.Zero)) Fail();
        }
        if (value.ValueKind == JsonValueKind.Number && schema.TryGetProperty("minimum", out var minimum) && value.GetInt64() < minimum.GetInt64()) Fail();
    }

    private static bool MatchesType(string type, JsonElement value) => type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        "null" => value.ValueKind == JsonValueKind.Null,
        _ => false
    };

    private static void Fail() => throw new SchemaFailure();
    private sealed class SchemaFailure : Exception;
}
