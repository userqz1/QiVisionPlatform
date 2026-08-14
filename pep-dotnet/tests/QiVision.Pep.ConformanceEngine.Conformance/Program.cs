using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.Conformance;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

var tests = new (string Name, Func<Task> Run)[]
{
    ("capability_target_and_extension_selection_is_deterministic", CapabilityTargetAndExtensionSelectionIsDeterministic),
    ("missing_required_result_is_skipped_and_blocks", MissingRequiredResultIsSkippedAndBlocks),
    ("fail_and_skipped_block_but_not_applicable_does_not", FailAndSkippedBlockButNotApplicableDoesNot),
    ("applicable_check_cannot_self_downgrade", ApplicableCheckCannotSelfDowngrade),
    ("unexpected_duplicate_and_wrong_version_results_are_rejected", UnexpectedDuplicateAndWrongVersionResultsAreRejected),
    ("matrix_is_complete_and_published_schedule_is_immutable", MatrixIsCompleteAndPublishedScheduleIsImmutable),
    ("plan_projection_canonicality_and_digest_are_enforced", PlanProjectionCanonicalityAndDigestAreEnforced),
    ("report_is_canonical_deterministic_and_schema_shaped", ReportIsCanonicalDeterministicAndSchemaShaped),
    ("provider_result_is_copied_before_publication", ProviderResultIsCopiedBeforePublication)
};

var failed = 0;
foreach (var (name, run) in tests)
{
    try
    {
        await run();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception exception)
    {
        failed++;
        Console.WriteLine($"FAIL {name}: {exception}");
    }
}

Console.WriteLine($"RESULT {tests.Length - failed}/{tests.Length} PASS");
return failed == 0 ? 0 : 1;

static Task CapabilityTargetAndExtensionSelectionIsDeterministic()
{
    var evaluator = Evaluator();
    var schedule = evaluator.CreateSchedule(Input());
    Assert(schedule.Checks.Select(check => check.CheckId).SequenceEqual([
        "PEP3.CONTRACT.VECTORS",
        "PEP3.EXTENSION.ENVELOPE",
        "PEP3.LINUX.SMOKE",
        "PEP3.PAYLOAD.DEVICE",
        "PEP3.PAYLOAD.MISSING",
        "PEP3.PRODUCT.SMOKE"
    ]), "Schedule ordering is not deterministic.");
    Assert(schedule.Checks.Single(check => check.CheckId == "PEP3.CONTRACT.VECTORS").IsApplicable, "Always check was cropped.");
    Assert(schedule.Checks.Single(check => check.CheckId == "PEP3.EXTENSION.ENVELOPE").IsApplicable, "Extension check was cropped despite selected extension.");
    Assert(schedule.Checks.Single(check => check.CheckId == "PEP3.PAYLOAD.DEVICE").IsApplicable, "Selected capability check was cropped.");
    Assert(!schedule.Checks.Single(check => check.CheckId == "PEP3.PAYLOAD.MISSING").IsApplicable, "Missing capability check was scheduled.");
    Assert(schedule.Checks.Single(check => check.CheckId == "PEP3.PAYLOAD.MISSING").NotApplicableReason == "required_capability_not_selected:cap.runtime.plugin", "Capability reason is unstable.");
    Assert(!schedule.Checks.Single(check => check.CheckId == "PEP3.LINUX.SMOKE").IsApplicable, "Wrong-target check was scheduled.");
    Assert(schedule.Checks.Single(check => check.CheckId == "PEP3.LINUX.SMOKE").NotApplicableReason == "target_not_selected", "Target reason is unstable.");
    var noExtension = evaluator.CreateSchedule(Input() with { PlanCore = PlanWithoutExtensions() });
    Assert(!noExtension.Checks.Single(check => check.CheckId == "PEP3.EXTENSION.ENVELOPE").IsApplicable, "Extension check ran without an Extension.");
    Assert(noExtension.Checks.Single(check => check.CheckId == "PEP3.EXTENSION.ENVELOPE").NotApplicableReason == "no_extension_selected", "Extension reason is unstable.");
    return Task.CompletedTask;
}

static Task MissingRequiredResultIsSkippedAndBlocks()
{
    var evaluator = Evaluator();
    var evaluation = evaluator.Evaluate(evaluator.CreateSchedule(Input()), []);
    Assert(!evaluation.CanProceed, "Missing required results did not block.");
    Assert(evaluation.Results.Where(result => result.Outcome == ConformanceOutcome.Skipped).All(result => result.Reason == "required_result_missing"), "Missing result reason is not machine stable.");
    Assert(evaluation.Results.Count(result => result.Outcome == ConformanceOutcome.NotApplicable) == 2, "Cropped checks were not reported as not_applicable.");
    return Task.CompletedTask;
}

static Task FailAndSkippedBlockButNotApplicableDoesNot()
{
    var evaluator = Evaluator();
    var schedule = evaluator.CreateSchedule(Input());
    var pass = Applicable(schedule).Select(check => Result(check, ConformanceOutcome.Pass)).ToArray();
    Assert(evaluator.Evaluate(schedule, pass).CanProceed, "All applicable PASS results did not proceed.");

    var failed = pass.Select((result, index) => index == 0 ? result with { Outcome = ConformanceOutcome.Fail } : result).ToArray();
    Assert(!evaluator.Evaluate(schedule, failed).CanProceed, "FAIL did not block.");
    var skipped = pass.Select((result, index) => index == 0 ? result with { Outcome = ConformanceOutcome.Skipped, Reason = "provider_unavailable" } : result).ToArray();
    Assert(!evaluator.Evaluate(schedule, skipped).CanProceed, "SKIPPED did not block.");
    Assert(!evaluator.Evaluate(schedule, pass).Results.Any(result => result.CheckId == "PEP3.LINUX.SMOKE" && result.Outcome != ConformanceOutcome.NotApplicable), "Inapplicable target was not preserved.");
    return Task.CompletedTask;
}

static Task ApplicableCheckCannotSelfDowngrade()
{
    var evaluator = Evaluator();
    var schedule = evaluator.CreateSchedule(Input());
    var check = Applicable(schedule).First();
    AssertThrows<ConformanceException>(() => evaluator.Evaluate(schedule, [Result(check, ConformanceOutcome.NotApplicable, "provider_declined")]), ConformanceErrorCodes.InvalidResult);
    var inapplicable = schedule.Checks.First(item => !item.IsApplicable);
    AssertThrows<ConformanceException>(() => evaluator.Evaluate(schedule, [Result(inapplicable, ConformanceOutcome.Pass)]), ConformanceErrorCodes.InvalidResult);
    return Task.CompletedTask;
}

static Task UnexpectedDuplicateAndWrongVersionResultsAreRejected()
{
    var evaluator = Evaluator();
    var schedule = evaluator.CreateSchedule(Input());
    var check = Applicable(schedule).First();
    var result = Result(check, ConformanceOutcome.Pass);
    AssertThrows<ConformanceException>(() => evaluator.Evaluate(schedule, [result, result]), ConformanceErrorCodes.InvalidResult);
    AssertThrows<ConformanceException>(() => evaluator.Evaluate(schedule, [result with { CheckId = "PEP3.UNKNOWN" }]), ConformanceErrorCodes.InvalidResult);
    AssertThrows<ConformanceException>(() => evaluator.Evaluate(schedule, [result with { CheckVersion = "999" }]), ConformanceErrorCodes.InvalidResult);
    AssertThrows<ConformanceException>(() => evaluator.Evaluate(schedule, [result with { Outcome = ConformanceOutcome.Skipped, Reason = null }]), ConformanceErrorCodes.InvalidResult);
    return Task.CompletedTask;
}

static Task MatrixIsCompleteAndPublishedScheduleIsImmutable()
{
    AssertThrows<ConformanceException>(() => new ConformanceEvaluator([]), ConformanceErrorCodes.InvalidMatrix);
    var duplicate = new ConformanceCheckDefinition("PEP3.A", "1", ConformanceLayer.ContractVectors);
    AssertThrows<ConformanceException>(() => new ConformanceEvaluator([duplicate, duplicate]), ConformanceErrorCodes.InvalidMatrix);
    AssertThrows<ArgumentException>(() => new ConformanceCheckDefinition("PEP3.A", "1", ConformanceLayer.ContractVectors, ["cap.a", "cap.a"]));
    AssertThrows<ArgumentException>(() => new ConformanceCheckDefinition("pep3.lowercase", "1", ConformanceLayer.ContractVectors));
    var callerCapabilities = new List<string> { "cap.a" };
    var copiedDefinition = new ConformanceCheckDefinition("PEP3.COPIED", "1", ConformanceLayer.PayloadOwner, callerCapabilities);
    callerCapabilities[0] = "cap.changed";
    Assert(copiedDefinition.RequiredCapabilities.SequenceEqual(["cap.a"]), "Caller mutated an accepted matrix definition.");
    AssertThrows<NotSupportedException>(() => ((System.Collections.IList)copiedDefinition.RequiredCapabilities).RemoveAt(0));
    AssertThrows<ConformanceException>(() => new ConformanceEvaluator([
        new("PEP3.CONTRACT", "1", ConformanceLayer.ContractVectors),
        new("PEP3.EXTENSION", "1", ConformanceLayer.ExtensionEnvelope, requiresExtension: true),
        new("PEP3.PAYLOAD", "1", ConformanceLayer.PayloadOwner, ["cap.a"])
    ]), ConformanceErrorCodes.InvalidMatrix);
    AssertThrows<ConformanceException>(() => new ConformanceEvaluator([
        new("PEP3.CONTRACT", "1", ConformanceLayer.ContractVectors, applicableTargets: ["windows-x64"]),
        new("PEP3.EXTENSION", "1", ConformanceLayer.ExtensionEnvelope, requiresExtension: true),
        new("PEP3.PAYLOAD", "1", ConformanceLayer.PayloadOwner, ["cap.a"]),
        new("PEP3.SMOKE", "1", ConformanceLayer.ProductSmoke)
    ]), ConformanceErrorCodes.InvalidMatrix);
    AssertThrows<ConformanceException>(() => new ConformanceEvaluator([
        new("PEP3.CONTRACT", "1", ConformanceLayer.ContractVectors),
        new("PEP3.EXTENSION", "1", ConformanceLayer.ExtensionEnvelope),
        new("PEP3.PAYLOAD", "1", ConformanceLayer.PayloadOwner, ["cap.a"]),
        new("PEP3.SMOKE", "1", ConformanceLayer.ProductSmoke)
    ]), ConformanceErrorCodes.InvalidMatrix);

    var schedule = Evaluator().CreateSchedule(Input());
    Assert(typeof(ConformanceSchedule).GetConstructors().Length == 0, "Caller can forge a Conformance schedule.");
    Assert(typeof(ScheduledConformanceCheck).GetConstructors().Length == 0, "Caller can forge a scheduled check.");
    var mutableView = (System.Collections.IList)schedule.Checks;
    AssertThrows<NotSupportedException>(() => mutableView.RemoveAt(0));
    Assert(schedule.Checks.Count == 6, "Published schedule changed through its read-only view.");
    return Task.CompletedTask;
}

static Task PlanProjectionCanonicalityAndDigestAreEnforced()
{
    var evaluator = Evaluator();
    var plan = Plan();
    AssertThrows<ConformanceException>(() => evaluator.CreateSchedule(Input() with { PlanCore = plan with { Projection = "pep.other/v1" } }), ConformanceErrorCodes.InvalidPlan);
    AssertThrows<ConformanceException>(() => evaluator.CreateSchedule(Input() with { PlanCore = plan with { Digest = Sha256Digest.ComputeUtf8("wrong") } }), ConformanceErrorCodes.InvalidPlan);
    var pretty = JsonSerializer.SerializeToUtf8Bytes(JsonDocument.Parse(plan.CanonicalBytes).RootElement, new JsonSerializerOptions { WriteIndented = true });
    AssertThrows<ConformanceException>(() => evaluator.CreateSchedule(Input() with { PlanCore = plan with { CanonicalBytes = pretty, Digest = Sha256Digest.Compute(pretty) } }), ConformanceErrorCodes.InvalidPlan);
    return Task.CompletedTask;
}

static Task ReportIsCanonicalDeterministicAndSchemaShaped()
{
    var evaluator = Evaluator();
    var schedule = evaluator.CreateSchedule(Input());
    var evidence = new ArtifactRef("evidence-z", "application/json", Sha256Digest.ComputeUtf8("evidence"));
    var results = Applicable(schedule).Reverse().Select(check => Result(check, ConformanceOutcome.Pass, evidence: [evidence])).ToArray();
    var first = evaluator.Evaluate(schedule, results);
    var second = evaluator.Evaluate(schedule, results.Reverse().ToArray());
    Assert(first.Report.Digest == second.Report.Digest && first.Report.CanonicalBytes.Span.SequenceEqual(second.Report.CanonicalBytes.Span), "Report changes with provider result order.");
    Assert(CanonicalJson.Canonicalize(first.Report.CanonicalBytes.Span).AsSpan().SequenceEqual(first.Report.CanonicalBytes.Span), "Report is not canonical JSON.");
    using var document = JsonDocument.Parse(first.Report.CanonicalBytes);
    var root = document.RootElement;
    Assert(root.GetProperty("schema").GetString() == "pep.conformance-report/v1", "Report schema ID drifted.");
    Assert(root.GetProperty("plan_digest").GetString() == schedule.PlanDigest.Tagged, "Report Plan digest drifted.");
    var checks = root.GetProperty("checks").EnumerateArray().ToArray();
    Assert(checks.Select(item => item.GetProperty("check_id").GetString()).SequenceEqual(checks.Select(item => item.GetProperty("check_id").GetString()).Order(StringComparer.Ordinal)), "Report checks are not sorted.");
    Assert(checks.All(item => item.GetProperty("input_digest").GetString() == TestInputDigest().Tagged), "Report lost the exact input digest.");
    return Task.CompletedTask;
}

static Task ProviderResultIsCopiedBeforePublication()
{
    var evaluator = Evaluator();
    var schedule = evaluator.CreateSchedule(Input());
    var check = Applicable(schedule).First();
    var evidence = new List<ArtifactRef> { new("evidence-a", "application/json", Sha256Digest.ComputeUtf8("a")) };
    var evaluation = evaluator.Evaluate(schedule, [new ConformanceResult(check.CheckId, check.CheckVersion, ConformanceOutcome.Pass, null, evidence)]);
    evidence.Add(new ArtifactRef("evidence-b", "application/json", Sha256Digest.ComputeUtf8("b")));
    Assert(evaluation.Results.Single(result => result.CheckId == check.CheckId).Evidence.Count == 1, "Caller mutated a published result.");
    var publishedEvidence = (System.Collections.IList)evaluation.Results.Single(result => result.CheckId == check.CheckId).Evidence;
    AssertThrows<NotSupportedException>(() => publishedEvidence.RemoveAt(0));
    AssertThrows<ConformanceException>(() => evaluator.Evaluate(schedule, [new ConformanceResult(check.CheckId, check.CheckVersion, ConformanceOutcome.Pass, null, [new ArtifactRef("bad", "Application/JSON", Sha256Digest.ComputeUtf8("bad"))])]), ConformanceErrorCodes.InvalidResult);
    return Task.CompletedTask;
}

static ConformanceEvaluator Evaluator() => new([
    new("PEP3.PRODUCT.SMOKE", "1", ConformanceLayer.ProductSmoke, ["cap.studio.shell", "cap.viewer.2d.basic"]),
    new("PEP3.CONTRACT.VECTORS", "1", ConformanceLayer.ContractVectors),
    new("PEP3.EXTENSION.ENVELOPE", "1", ConformanceLayer.ExtensionEnvelope, requiresExtension: true),
    new("PEP3.PAYLOAD.DEVICE", "1", ConformanceLayer.PayloadOwner, ["cap.device.acquisition.core"]),
    new("PEP3.PAYLOAD.MISSING", "1", ConformanceLayer.PayloadOwner, ["cap.runtime.plugin"]),
    new("PEP3.LINUX.SMOKE", "1", ConformanceLayer.ProductSmoke, applicableTargets: ["linux-x64"])
]);

static ConformanceInput Input() => new(Plan(), "windows-x64", TestInputDigest());

static Sha256Digest TestInputDigest() => Sha256Digest.ComputeUtf8("pep3-conformance-input");

static CanonicalDocument Plan()
{
    var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "resolved-product-plan.example.json");
    using var envelope = JsonDocument.Parse(File.ReadAllBytes(path));
    var bytes = CanonicalJson.Canonicalize(JsonSerializer.SerializeToUtf8Bytes(envelope.RootElement.GetProperty("plan_core")));
    return new CanonicalDocument(ProjectionVersions.PlanCore, Sha256Digest.Compute(bytes), bytes);
}

static CanonicalDocument PlanWithoutExtensions()
{
    var node = JsonNode.Parse(Plan().CanonicalBytes.Span)!.AsObject();
    node["extensions"] = new JsonArray();
    var bytes = CanonicalJson.Canonicalize(JsonSerializer.SerializeToUtf8Bytes(node));
    return new CanonicalDocument(ProjectionVersions.PlanCore, Sha256Digest.Compute(bytes), bytes);
}

static IEnumerable<ScheduledConformanceCheck> Applicable(ConformanceSchedule schedule) =>
    schedule.Checks.Where(check => check.IsApplicable);

static ConformanceResult Result(
    ScheduledConformanceCheck check,
    ConformanceOutcome outcome,
    string? reason = null,
    IReadOnlyList<ArtifactRef>? evidence = null) =>
    new(check.CheckId, check.CheckVersion, outcome, reason, evidence ?? []);

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

static void AssertThrows<TException>(Action action, string? expectedCode = null)
    where TException : Exception
{
    try
    {
        action();
    }
    catch (TException exception)
    {
        if (expectedCode is not null && exception is ConformanceException conformance && conformance.Code != expectedCode)
        {
            throw new InvalidOperationException($"Expected error code '{expectedCode}', got '{conformance.Code}'.");
        }
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}
