using System.Text;
using System.Text.Json;
using QiVision.Pep.WorkbenchUi.Core.Contracts;
using QiVision.Pep.WorkbenchUi.Core.Gateway;
using QiVision.Pep.WorkbenchUi.Core.Mvvm;
using QiVision.Pep.WorkbenchUi.Core.Presentation;
using QiVision.Pep.WorkbenchUi.Core.UiModels;
using QiVision.Pep.WorkbenchUi.Core.ViewModels;
using QiVision.Pep.WorkbenchUi.Tests;

Console.OutputEncoding = Encoding.UTF8;

var scenarios = new (string Name, Func<Task> Run)[]
{
    // --- state model ---------------------------------------------------------------------
    ("pipeline_stage_map_is_total_and_non_overlapping", StageMapAsync),
    ("eight_states_are_mutually_exclusive_and_modifiers_are_orthogonal", StateModelAsync),

    // --- error projection ----------------------------------------------------------------
    ("every_registered_error_code_maps_without_guessing", ErrorRegistryAsync),
    ("unknown_error_code_degrades_and_offers_no_retry", UnknownErrorAsync),
    ("retry_affordance_is_projected_from_retryability", RetryProjectionAsync),
    ("validation_findings_do_not_short_circuit", ValidationAsync),

    // --- designer ------------------------------------------------------------------------
    ("designer_opens_definition_and_marks_selection", DesignerOpenAsync),
    ("requires_closure_member_is_not_reported_as_conflict", ClosureAsync),
    ("editing_after_resolve_marks_plan_stale_and_blocks_derive", StaleAsync),
    ("resolve_conflict_yields_minimal_conflict_set", ConflictAsync),
    ("conditional_save_uses_source_revision_and_conflict_is_stale", SaveConflictAsync),

    // --- pipeline ------------------------------------------------------------------------
    ("accepted_is_not_success_terminal_comes_from_events", AcceptedNotSuccessAsync),
    ("event_stream_is_deduplicated_and_cursor_is_monotonic", EventDedupAsync),
    ("cancel_requires_confirmation_before_showing_canceled", CancelAsync),
    ("derivation_failure_surfaces_stable_code_and_new_operation", FailureAsync),
    ("idempotent_start_returns_the_original_operation", IdempotencyAsync),

    // --- threading / commands ------------------------------------------------------------
    ("three_overlapping_loads_only_the_newest_publishes_status", OverlappingLoadsAsync),
    ("superseded_load_cannot_publish_even_when_it_faults", SupersededFaultAsync),
    ("stale_dispatcher_callback_cannot_repaint_a_newer_generation", StaleDispatcherCallbackAsync),
    ("all_status_writes_are_marshalled_to_the_dispatcher", MarshallingAsync),
    ("async_command_is_single_flight_and_cancellation_is_not_a_fault", CommandAsync),

    // --- determinism ---------------------------------------------------------------------
    ("demonstration_data_is_reproducible_across_instances", DeterminismAsync),
    ("capability_catalogue_is_large_enough_to_exercise_virtualization", CatalogueSizeAsync),

    // --- design tokens -------------------------------------------------------------------
    ("light_and_dark_token_dictionaries_declare_the_same_keys", TokenParityAsync),
    ("no_colour_literal_escapes_the_token_dictionaries", TokenHygieneAsync),
    ("used_foreground_background_pairs_clear_wcag_contrast_in_both_themes", ContrastGateAsync)
};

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
        Console.Error.WriteLine($"FAIL {scenario.Name}: {exception.Message}");
    }
}

Console.WriteLine($"Workbench UI spike: {scenarios.Length - failures}/{scenarios.Length} PASS");
return failures == 0 ? 0 : 1;

// =================================================================================================
// State model
// =================================================================================================

static Task StageMapAsync()
{
    // Proves the seven display rows cover all nine contract stages exactly once. If a contract
    // stage were added and not mapped, the timeline would silently stop reporting it.
    PipelineStageMap.Verify();

    Check.Equal(7, PipelineStageMap.DisplayRows.Count, "Wireframe specifies seven display rows.");
    Check.Equal(9, Enum.GetValues<DerivationStage>().Length, "Contract specifies nine stages.");

    var covered = PipelineStageMap.DisplayRows.SelectMany(row => row.ContractStages).ToArray();
    Check.Equal(9, covered.Length, "Every contract stage must be covered exactly once.");

    foreach (var stage in Enum.GetValues<DerivationStage>())
    {
        var rowIndex = PipelineStageMap.RowIndexOf(stage);
        Check.True(rowIndex is >= 0 and < 7, $"Stage {stage} maps to a valid row.");
    }

    return Task.CompletedTask;
}

static Task StateModelAsync()
{
    Check.Equal(8, Enum.GetValues<UiSurfaceState>().Length, "Exactly eight presentation states.");

    // Read-only and disabled compose with any state; they are not states themselves.
    var conflict = new SurfaceStatus(UiSurfaceState.Conflict);
    var readOnlyConflict = conflict.With(isReadOnly: true);
    Check.Equal(UiSurfaceState.Conflict, readOnlyConflict.State, "Read-only must not change the state.");
    Check.True(readOnlyConflict.IsReadOnly, "Read-only modifier applied.");

    // Only Ready and Warning may permit a domain write. Stale and Failed must not.
    Check.True(new SurfaceStatus(UiSurfaceState.Ready).AllowsDomainWrite, "Ready allows writes.");
    Check.True(new SurfaceStatus(UiSurfaceState.Warning).AllowsDomainWrite, "Warning allows writes.");
    Check.True(!new SurfaceStatus(UiSurfaceState.Stale).AllowsDomainWrite, "Stale must block writes.");
    Check.True(!new SurfaceStatus(UiSurfaceState.Failed).AllowsDomainWrite, "Failed must block writes.");
    Check.True(!new SurfaceStatus(UiSurfaceState.Conflict).AllowsDomainWrite, "Conflict must block writes.");
    Check.True(!readOnlyConflict.AllowsDomainWrite, "Read-only must block writes.");
    Check.True(
        !new SurfaceStatus(UiSurfaceState.Ready, isDisabled: true).AllowsDomainWrite,
        "Disabled must block writes even when Ready.");

    // Content visibility: Failed hides content, the other four "problem" states keep it.
    Check.True(!new SurfaceStatus(UiSurfaceState.Failed).HasUsableContent, "Failed content is untrustworthy.");
    Check.True(new SurfaceStatus(UiSurfaceState.Conflict).HasUsableContent, "Conflict keeps content visible.");
    Check.True(new SurfaceStatus(UiSurfaceState.Stale).HasUsableContent, "Stale keeps content visible.");

    return Task.CompletedTask;
}

// =================================================================================================
// Error projection
// =================================================================================================

/// <summary>
/// Cross-checks the UI mapping against the REAL Error Registry in
/// pep-dotnet/contracts/registries/error-registry.json (read-only).
///
/// This is what keeps the Workbench honest as the registry grows: every registered code must
/// produce a state and a retry affordance, and no code may crash the presenter.
/// </summary>
static Task ErrorRegistryAsync()
{
    var registryPath = LocateRepositoryFile("pep-dotnet/contracts/registries/error-registry.json");
    if (registryPath is null)
    {
        // Honest: a missing source is NOT_VERIFIED, not a silent pass.
        throw new FileNotFoundException(
            "NOT_VERIFIED: error-registry.json was not found, so registry parity could not be checked.");
    }

    using var document = JsonDocument.Parse(File.ReadAllBytes(registryPath));
    var entries = document.RootElement.GetProperty("errors").EnumerateArray().ToArray();
    Check.True(entries.Length > 0, "Registry must not be empty.");

    foreach (var entry in entries)
    {
        var code = entry.GetProperty("code").GetString()!;
        var category = ParseCategory(entry.GetProperty("category").GetString()!);
        var retryability = ParseRetryability(entry.GetProperty("retryability").GetString()!);
        var owner = entry.GetProperty("owner_module").GetString()!;

        var error = new ForgeError(code, category, owner, code, "message", retryability, []);

        var state = UiErrorPresenter.MapState(error);
        Check.True(Enum.IsDefined(state), $"{code} must map to a defined state.");

        var retry = UiErrorPresenter.MapRetry(error);
        Check.True(Enum.IsDefined(retry), $"{code} must map to a defined retry affordance.");

        // "never" must never become a retry button.
        if (retryability == ForgeRetryability.Never)
        {
            Check.Equal(UiRetryAffordance.None, retry, $"{code} is retryability=never; no retry may be offered.");
        }

        // The code is shown verbatim so an operator can quote it into the registry.
        var line = UiErrorPresenter.ToLine(error);
        Check.Equal(code, line.Code, $"{code} must be displayed verbatim.");
    }

    // Spot-check the four overrides that carry real operational meaning.
    Check.Equal(
        UiSurfaceState.Stale,
        UiErrorPresenter.MapState(MakeError("PEP.DEFINITION.REVISION_CONFLICT", ForgeErrorCategory.Concurrency, ForgeRetryability.AfterExternalChange)),
        "A concurrent writer makes content stale, not failed.");

    Check.Equal(
        UiSurfaceState.Conflict,
        UiErrorPresenter.MapState(MakeError("PEP.RESOLVER.UNSATISFIABLE", ForgeErrorCategory.Conflict, ForgeRetryability.AfterExternalChange)),
        "An unsatisfiable resolve is a user-resolvable conflict.");

    Check.Equal(
        UiSurfaceState.Conflict,
        UiErrorPresenter.MapState(MakeError("PEP.PUBLICATION.RELEASE_KEY_CONFLICT", ForgeErrorCategory.Publication, ForgeRetryability.Never)),
        "A release-key clash is a conflict.");

    Check.Equal(
        UiSurfaceState.Failed,
        UiErrorPresenter.MapState(MakeError("PEP.OPERATION.PROCESS_LOST", ForgeErrorCategory.Execution, ForgeRetryability.NewOperation)),
        "process_lost is a failure, not a fourth terminal state.");

    return Task.CompletedTask;
}

static Task UnknownErrorAsync()
{
    // A code the registry does not contain, with out-of-range enum values, as would happen when an
    // older Workbench meets a newer engine.
    var future = new ForgeError(
        "PEP.FUTURE.UNSEEN_CODE",
        (ForgeErrorCategory)9999,
        "F-UNKNOWN",
        "future.rule",
        "Some message that must NOT be parsed for a business branch.",
        (ForgeRetryability)9999,
        []);

    Check.Equal(UiSurfaceState.Failed, UiErrorPresenter.MapState(future), "Unknown category degrades to Failed.");
    Check.Equal(UiRetryAffordance.None, UiErrorPresenter.MapRetry(future), "Unknown retryability offers no retry.");

    var status = UiErrorPresenter.ToStatus(future);
    Check.Equal(1, status.Errors.Count, "The unknown error is still surfaced.");
    Check.Equal("PEP.FUTURE.UNSEEN_CODE", status.Errors[0].Code, "Raw code stays visible.");

    // The message must be passed through untouched — the Workbench visualises, it does not rewrite.
    Check.Equal(future.Message, status.Errors[0].Message, "Message is not rewritten.");

    return Task.CompletedTask;
}

static Task RetryProjectionAsync()
{
    Check.Equal(UiRetryAffordance.None,
        UiErrorPresenter.MapRetry(MakeError("X", ForgeErrorCategory.Integrity, ForgeRetryability.Never)), "never -> None");
    Check.Equal(UiRetryAffordance.RetrySameRequest,
        UiErrorPresenter.MapRetry(MakeError("X", ForgeErrorCategory.Internal, ForgeRetryability.SameRequest)), "same_request -> Retry");
    Check.Equal(UiRetryAffordance.StartNewOperation,
        UiErrorPresenter.MapRetry(MakeError("X", ForgeErrorCategory.Execution, ForgeRetryability.NewOperation)), "new_operation -> new op");
    Check.Equal(UiRetryAffordance.ReloadThenRetry,
        UiErrorPresenter.MapRetry(MakeError("X", ForgeErrorCategory.Concurrency, ForgeRetryability.AfterExternalChange)), "after_external_change -> reload");

    return Task.CompletedTask;
}

static async Task ValidationAsync()
{
    var gateway = new MockForgeGateway(MockScenario.ValidationErrors);
    var findings = await gateway.ValidateAsync(MockFixtures.Definition, CancellationToken.None);

    Check.True(!findings.IsRejected, "Validation returns findings as a completed result, not a rejection.");
    Check.True(findings.Value!.Count > 1, "Validation must not short-circuit on the first error.");

    var status = UiErrorPresenter.ToValidationStatus(findings.Value!);
    Check.Equal(UiSurfaceState.Invalid, status.State, "Non-empty findings put the surface in Invalid.");
    Check.Equal(findings.Value!.Count, status.Errors.Count, "Every finding is surfaced.");

    var empty = UiErrorPresenter.ToValidationStatus([]);
    Check.Equal(UiSurfaceState.Ready, empty.State, "No findings means Ready.");
}

// =================================================================================================
// Designer
// =================================================================================================

static async Task DesignerOpenAsync()
{
    var (designer, _) = NewDesigner(MockScenario.Success);
    await designer.LoadAsync();

    Check.Equal(UiSurfaceState.Ready, designer.Status.State, "A successful open is Ready.");
    Check.True(designer.Definition is not null, "Definition is projected.");
    Check.Equal(MockFixtures.ProductId, designer.Identity!.ProductId, "Identity comes from the fixture.");
    Check.Equal(3, designer.SelectedCapabilityCount, "The three fixture capabilities are pre-selected.");
    Check.Equal(MockFixtures.SourceRevision, designer.OpenedSourceRevision, "Source revision captured at open.");
}

/// <summary>
/// Asserts the UI RENDERS the engine's origin distinction. The plan is a precomputed engine output;
/// nothing in this test (or in the gateway) walks a closure or evaluates an excludes constraint —
/// that is F-RESOLVER's job. What is under test is that a required-closure member arrives at the
/// selector marked as such, and is not mistaken for a conflict.
/// </summary>
static async Task ClosureAsync()
{
    var (designer, _) = NewDesigner(MockScenario.ResolveRequiredClosure);
    await designer.LoadAsync();
    await designer.ResolveCommand.ExecuteAsync();

    Check.Equal(UiSurfaceState.Ready, designer.Status.State, "A requires closure is not a conflict.");
    Check.Equal(0, designer.Conflicts.Count, "No conflict entries.");

    var core = designer.Plan!.Closure.Single(node => node.CapabilityId == "cap.runtime.core");
    Check.Equal(CapabilityOrigin.RequiredClosure, core.Origin, "The engine reported runtime.core as a closure member.");
    Check.True(core.Explanation.Contains("不是冲突", StringComparison.Ordinal),
        "The engine's explanation reaches the UI verbatim.");

    // The UI projection: a closure member must show as selected AND be marked so the checkbox can
    // be locked, because clearing it directly would contradict the requires edge that added it.
    var coreItem = designer.Capabilities.Single(item => item.CapabilityId == "cap.runtime.core");
    Check.True(coreItem.IsSelected, "Closure member shows as selected.");
    Check.True(coreItem.IsClosureMember, "Closure member is marked so the checkbox can be locked.");

    // An explicit pick must NOT be relabelled as a closure member.
    var engineItem = designer.Capabilities.Single(item => item.CapabilityId == "cap.workflow.engine");
    Check.True(engineItem.IsSelected, "The explicit pick shows as selected.");
    Check.True(!engineItem.IsClosureMember, "The explicit pick stays user-clearable.");

    var engineNode = designer.Plan!.Closure.Single(node => node.CapabilityId == "cap.workflow.engine");
    Check.Equal(CapabilityOrigin.RootSelected, engineNode.Origin, "The explicit pick stays a root selection.");

    // A capability outside the plan must not be marked at all.
    var unrelated = designer.Capabilities.First(item =>
        designer.Plan!.Closure.All(node => node.CapabilityId != item.CapabilityId));
    Check.True(!unrelated.IsClosureMember, "Capabilities outside the plan carry no closure marking.");
}

static async Task StaleAsync()
{
    var (designer, _) = NewDesigner(MockScenario.Success);
    await designer.LoadAsync();
    await designer.ResolveCommand.ExecuteAsync();

    Check.Equal(UiSurfaceState.Ready, designer.Status.State, "Resolve succeeded.");
    Check.True(designer.IsPlanCurrent(), "The plan matches the on-screen selection.");

    // Any edit after a resolve invalidates the plan.
    var candidate = designer.Capabilities.First(item => !item.IsSelected && item.Row.Requires.Count == 0);
    candidate.IsSelected = true;

    Check.Equal(UiSurfaceState.Stale, designer.Status.State, "Editing after resolve marks the surface Stale.");
    Check.True(!designer.IsPlanCurrent(), "The displayed plan no longer matches the selection.");
    Check.True(designer.Plan is not null, "Stale keeps the old plan visible rather than dropping it.");
    Check.True(!designer.Status.AllowsDomainWrite, "A stale surface must not permit a derive.");
}

static async Task ConflictAsync()
{
    var (designer, _) = NewDesigner(MockScenario.ResolveConflict);
    await designer.LoadAsync();
    await designer.ResolveCommand.ExecuteAsync();

    Check.Equal(UiSurfaceState.Conflict, designer.Status.State, "An unsatisfiable resolve is a Conflict.");
    Check.True(designer.Conflicts.Count > 0, "The minimal conflict set is surfaced.");
    Check.True(designer.Plan is null, "No plan is shown for an unsatisfiable input.");

    foreach (var entry in designer.Conflicts)
    {
        Check.True(!string.IsNullOrWhiteSpace(entry.Explanation), "Every conflict entry explains itself.");
        Check.True(!string.IsNullOrWhiteSpace(entry.Subject), "Every conflict entry names its subject.");
    }

    // Determinism: resolving the same input twice yields the same conflict set.
    var first = designer.Conflicts.Select(entry => entry.Subject).ToArray();
    await designer.ResolveCommand.ExecuteAsync();
    var second = designer.Conflicts.Select(entry => entry.Subject).ToArray();
    Check.True(first.SequenceEqual(second, StringComparer.Ordinal), "The conflict set must be stable.");
}

static async Task SaveConflictAsync()
{
    var (designer, gateway) = NewDesigner(MockScenario.Success);
    await designer.LoadAsync();

    await designer.SaveCommand.ExecuteAsync();
    Check.Equal(UiSurfaceState.Ready, designer.Status.State, "A conditional save on the current revision succeeds.");

    // Another writer moved the source revision — including a comment-only edit.
    gateway.Scenario = MockScenario.RevisionConflict;
    await designer.SaveCommand.ExecuteAsync();

    Check.Equal(UiSurfaceState.Stale, designer.Status.State, "A revision conflict presents as Stale.");
    Check.Equal(UiRetryAffordance.ReloadThenRetry, designer.Status.Retry, "The user must reload before retrying.");
    Check.Equal("PEP.DEFINITION.REVISION_CONFLICT", designer.Status.Errors[0].Code, "The stable code is shown.");
}

// =================================================================================================
// Pipeline
// =================================================================================================

static async Task AcceptedNotSuccessAsync()
{
    var (pipeline, gateway) = NewPipeline(MockScenario.Success);
    await pipeline.LoadAsync();

    Check.Equal(UiSurfaceState.Empty, pipeline.Status.State, "No operation yet is Empty, not Ready.");

    await pipeline.StartCommand.ExecuteAsync();

    // accepted only means the Operation and Record draft are durable.
    Check.True(pipeline.OperationId is not null, "An operation id is returned.");
    Check.True(pipeline.BuildRecordId is not null, "A build record id is returned.");
    Check.True(!pipeline.IsTerminal, "accepted is not a terminal state.");
    Check.NotEqual(DerivationState.Succeeded, pipeline.State, "accepted must not be shown as succeeded.");

    // Drive the event stream to completion the way the poller does.
    await DrainAsync(pipeline, gateway);

    Check.Equal(DerivationState.Succeeded, pipeline.State, "The terminal state comes from the event stream.");
    Check.Equal(UiSurfaceState.Ready, pipeline.Status.State, "A successful derivation is Ready.");
    Check.Equal(PipelineStageOutcome.Passed, pipeline.Stages[^1].Outcome, "The last display row settles.");
}

static async Task EventDedupAsync()
{
    var (pipeline, gateway) = NewPipeline(MockScenario.Success);
    await pipeline.StartCommand.ExecuteAsync();
    await DrainAsync(pipeline, gateway);

    var appliedBefore = pipeline.AppliedEventCount;
    var sequenceBefore = pipeline.LastSequence;
    var logBefore = pipeline.Log.Count;

    // At-least-once delivery: re-read the whole stream from the beginning. Nothing may be
    // double-counted, and the cursor must not move backwards.
    var replay = await gateway.GetOperationEventsAsync(pipeline.OperationId!, 0, 128, CancellationToken.None);
    foreach (var evt in replay.Value!.Items)
    {
        pipeline.ApplyEvent(evt);
    }

    Check.Equal(appliedBefore, pipeline.AppliedEventCount, "Re-read events are de-duplicated on event_id.");
    Check.Equal(sequenceBefore, pipeline.LastSequence, "The cursor is monotonic.");
    Check.Equal(logBefore, pipeline.Log.Count, "A replay must not duplicate log lines.");

    // Sequence starts at 1 and increases strictly.
    var all = await gateway.GetOperationEventsAsync(pipeline.OperationId!, 0, 128, CancellationToken.None);
    var sequences = all.Value!.Items.Select(evt => evt.Sequence).ToArray();
    Check.Equal(1L, sequences[0], "Sequence starts at 1.");
    for (var index = 1; index < sequences.Length; index++)
    {
        Check.True(sequences[index] > sequences[index - 1], "Sequence increases strictly.");
    }
}

static async Task CancelAsync()
{
    var (pipeline, gateway) = NewPipeline(MockScenario.Success);
    await pipeline.StartCommand.ExecuteAsync();

    // Advance a little so the operation is genuinely mid-flight.
    var page = await gateway.GetOperationEventsAsync(pipeline.OperationId!, pipeline.LastSequence, 8, CancellationToken.None);
    foreach (var evt in page.Value!.Items)
    {
        pipeline.ApplyEvent(evt);
    }

    Check.Equal(DerivationState.Running, pipeline.State, "The operation is running before cancel.");

    await pipeline.CancelCommand.ExecuteAsync();

    // The engine has only accepted the REQUEST. Showing canceled here would be a false terminal.
    Check.NotEqual(DerivationState.Canceled, pipeline.State, "canceled must not appear on request alone.");

    await DrainAsync(pipeline, gateway);

    Check.Equal(DerivationState.Canceled, pipeline.State, "canceled appears once the engine confirms.");
    Check.Equal(UiSurfaceState.Warning, pipeline.Status.State, "A cancelled derivation is a Warning, not a Failure.");
    Check.Equal(UiRetryAffordance.StartNewOperation, pipeline.Status.Retry, "Retry requires a NEW operation.");
}

static async Task FailureAsync()
{
    var (pipeline, gateway) = NewPipeline(MockScenario.DerivationFailure);
    await pipeline.StartCommand.ExecuteAsync();
    await DrainAsync(pipeline, gateway);

    Check.Equal(DerivationState.Failed, pipeline.State, "The failure scenario reaches failed.");
    Check.Equal(UiSurfaceState.Failed, pipeline.Status.State, "A failed derivation is Failed.");
    Check.Equal(UiRetryAffordance.StartNewOperation, pipeline.Status.Retry, "Terminal states are irreversible.");

    var buildRow = pipeline.Stages[PipelineStageMap.RowIndexOf(DerivationStage.Build)];
    Check.Equal(PipelineStageOutcome.Failed, buildRow.Outcome, "The build row shows the failure.");

    var errorLine = pipeline.Log.FirstOrDefault(line => line.Level == UiLogLevel.Error);
    Check.True(errorLine is not null, "The stable error code reaches the log.");
    Check.True(errorLine!.Message.Contains("PEP.OPERATION.PROCESS_LOST", StringComparison.Ordinal),
        "The log carries the stable code verbatim.");
}

static async Task IdempotencyAsync()
{
    var gateway = new MockForgeGateway(MockScenario.Success);
    const string key = "idem-key-fixed";

    var first = await gateway.StartDerivationAsync(
        MockFixtures.ProductId, MockFixtures.ProductVersion, MockFixtures.SourceRevision,
        MockFixtures.Target, key, CancellationToken.None);

    var repeat = await gateway.StartDerivationAsync(
        MockFixtures.ProductId, MockFixtures.ProductVersion, MockFixtures.SourceRevision,
        MockFixtures.Target, key, CancellationToken.None);

    Check.Equal(first.Value!.OperationId, repeat.Value!.OperationId, "Same key + same digest returns the original operation.");
    Check.Equal(first.Value!.BuildRecordId, repeat.Value!.BuildRecordId, "And the original build record.");

    // Same key, different content must be rejected rather than silently reusing the old result.
    var divergent = await gateway.StartDerivationAsync(
        MockFixtures.ProductId, MockFixtures.ProductVersion, MockFixtures.SourceRevision,
        "linux-x64", key, CancellationToken.None);

    Check.True(divergent.IsRejected, "Same key + different digest must be rejected.");
    Check.Equal("PEP.IDEMPOTENCY.CONFLICT", divergent.Error!.Code, "And with the registered code.");
    Check.Equal(UiSurfaceState.Conflict, UiErrorPresenter.MapState(divergent.Error!), "Presented as a Conflict.");
}

// =================================================================================================
// Threading / commands
// =================================================================================================

/// <summary>
/// Three overlapping loads where an OLDER load is still inside the install window when a NEWER one
/// starts, and the loads then complete out of order.
///
/// This is the exact interleaving the ownership race needed. The previous implementation cleared
/// _loadCts, awaited the old cancellation, and only then installed its own source. The test parks
/// load 2 inside that window by registering a blocking callback on load 1's token, so load 2 is
/// suspended in `await previous.CancelAsync()` when load 3 arrives. Load 3 then swaps out a null
/// (load 2 already took it), so load 3 cancels nothing; when load 2 resumes it installs its source
/// over load 3's. Neither is cancelled, and whichever finishes last wins — a stale request
/// repainting the page.
///
/// Determinism comes from explicit signalling, not from timing: every step waits for the previous
/// one to be observably complete.
/// </summary>
static async Task OverlappingLoadsAsync()
{
    using var enteredWindow = new ManualResetEventSlim(false);
    using var releaseWindow = new ManualResetEventSlim(false);

    var gates = new[]
    {
        new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously),
        new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously),
        new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously)
    };

    var page = new ProbePageViewModel(
        new MockForgeGateway(MockScenario.Success),
        new RecordingDispatcher(),
        (call, token) =>
        {
            if (call == 1)
            {
                // Runs when a later load cancels load 1's source. Holding here holds that later
                // load inside the install window.
                token.Register(() =>
                {
                    enteredWindow.Set();
                    releaseWindow.Wait(TimeSpan.FromSeconds(5));
                });
            }

            return gates[call - 1].Task;
        });

    // Load 1 parks on its gate, with a cancellation callback armed.
    var load1 = page.LoadAsync();
    Check.Equal(1, page.CallCount, "Load 1 reached LoadCoreAsync.");

    // Load 2 runs on another thread because cancelling load 1 executes that callback synchronously
    // on whichever thread starts load 2; holding the test thread there would stop the test.
    var load2 = Task.Run(() => page.LoadAsync());
    Check.True(enteredWindow.Wait(TimeSpan.FromSeconds(5)), "Load 2 must reach the install window.");
    Check.Equal(1, page.CallCount, "Load 2 is still in the window and has not reached LoadCoreAsync.");

    // Load 3 starts while load 2 is parked in the window. This is call 2.
    var load3 = page.LoadAsync();
    Check.Equal(2, page.CallCount, "Load 3 reached LoadCoreAsync while load 2 was still parked.");

    // Let load 2 out; it now installs its own source (call 3).
    releaseWindow.Set();
    Check.True(SpinUntil(() => page.CallCount == 3), "Load 2 must resume and reach LoadCoreAsync.");

    Check.Equal(3L, page.CurrentLoadGeneration, "Three loads claimed three monotonic generations.");

    // Out-of-order completion: the newest request (load 3) settles first, the older ones after.
    gates[1].SetResult(new SurfaceStatus(UiSurfaceState.Ready, "load-3"));
    await load3;

    gates[2].SetResult(new SurfaceStatus(UiSurfaceState.Warning, "load-2"));
    await load2;

    gates[0].SetResult(new SurfaceStatus(UiSurfaceState.Conflict, "load-1"));
    await load1;

    Check.Equal("load-3", page.Status.Headline, "Only the newest load may publish the final status.");
    Check.Equal(UiSurfaceState.Ready, page.Status.State, "A stale result must not repaint the page.");

    // Cancelling a superseded load must not dispose a source another load is still awaiting.
    Check.True(load1.IsCompletedSuccessfully, "Superseded load 1 unwound cleanly.");
    Check.True(load2.IsCompletedSuccessfully, "Superseded load 2 unwound cleanly.");
    Check.True(load3.IsCompletedSuccessfully, "The winning load unwound cleanly.");
}

/// <summary>Waits for a condition without depending on a fixed sleep.</summary>
static bool SpinUntil(Func<bool> condition) =>
    System.Threading.SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(5));

/// <summary>
/// The exception branch is subject to the same ownership rule: a superseded load that faults must
/// not paint the page Failed. Previously that write was unconditional.
/// </summary>
static async Task SupersededFaultAsync()
{
    var older = new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
    var newer = new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously);

    var page = new ProbePageViewModel(
        new MockForgeGateway(MockScenario.Success),
        new RecordingDispatcher(),
        (call, _) => call == 1 ? older.Task : newer.Task);

    var load1 = page.LoadAsync();
    var load2 = page.LoadAsync();

    // The newest load settles first.
    newer.SetResult(new SurfaceStatus(UiSurfaceState.Ready, "winner"));
    await load2;

    // The superseded load then fails. Its Failed status must be discarded, not published.
    older.SetException(new InvalidOperationException("stale load blew up"));
    await load1;

    Check.Equal("winner", page.Status.Headline, "A superseded fault must not repaint the page.");
    Check.Equal(UiSurfaceState.Ready, page.Status.State, "The page keeps the winning status.");
    Check.True(load1.IsCompletedSuccessfully, "The fault is absorbed, not rethrown to the caller.");
}

/// <summary>
/// A load's result is queued on the dispatcher, a NEWER load then starts and publishes, and only
/// afterwards does the older callback finally run.
///
/// This is the window an inline dispatcher cannot show. If the ownership check runs on the calling
/// thread and only the write is posted, the older callback is already queued carrying an
/// unconditional write: it passed its check before the newer load existed, and it repaints the page
/// when it eventually lands. The real WPF dispatcher always lands later, so this is the ordering
/// production would actually see.
/// </summary>
static async Task StaleDispatcherCallbackAsync()
{
    var dispatcher = new QueuedDispatcher();
    var older = new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
    var newer = new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously);

    var page = new ProbePageViewModel(
        new MockForgeGateway(MockScenario.Success),
        dispatcher,
        (call, _) => call == 1 ? older.Task : newer.Task);

    // Generation 1 runs to completion and QUEUES its result. Nothing has been applied yet.
    var load1 = page.LoadAsync();
    older.SetResult(new SurfaceStatus(UiSurfaceState.Conflict, "stale-load-1"));
    await load1;

    // Generation 2 starts after generation 1's callback is already sitting in the queue.
    var load2 = page.LoadAsync();
    newer.SetResult(new SurfaceStatus(UiSurfaceState.Ready, "winner-load-2"));
    await load2;

    Check.Equal(4, dispatcher.Count, "Two loads queued a Loading callback and a result callback each.");
    Check.Equal(UiSurfaceState.Loading, page.Status.State, "No callback has run yet, so the page is untouched.");

    // The newer generation's callbacks land first: indices 2 (its Loading) and 3 (its result).
    dispatcher.Run(2);
    dispatcher.Run(3);
    Check.Equal("winner-load-2", page.Status.Headline, "The newest generation published.");

    // Now the deliberately delayed older callbacks land. They must change nothing — neither the
    // stale result nor the stale Loading may repaint a page a newer generation already owns.
    dispatcher.RunAllRemaining();

    Check.Equal("winner-load-2", page.Status.Headline, "A stale queued callback must not repaint the page.");
    Check.Equal(UiSurfaceState.Ready, page.Status.State, "A stale queued Loading must not reset the state.");
    Check.Equal(0, dispatcher.PendingCount, "Every queued callback ran.");
}

static async Task MarshallingAsync()
{
    // A dispatcher that always claims to be off the UI thread: every state write must be posted.
    var dispatcher = new AlwaysOffThreadDispatcher();
    var gateway = new MockForgeGateway(MockScenario.Success);
    var designer = new ProductDesignerViewModel(gateway, dispatcher);

    await designer.LoadAsync();
    await designer.ResolveCommand.ExecuteAsync();

    Check.True(dispatcher.PostedCount > 0, "State changes were marshalled rather than written directly.");
    Check.Equal(UiSurfaceState.Ready, designer.Status.State, "Marshalled writes still land.");

    // And the fast path: when already on the UI thread, nothing needs posting for the inline call.
    var onThread = new RecordingDispatcher(pretendCallerIsUiThread: true);
    Check.True(onThread.IsOnUiThread, "The recording dispatcher reports the caller thread as UI.");

    var executed = false;
    onThread.OnUi(() => executed = true);
    Check.True(executed, "The inline path executes.");
    Check.Equal(0, onThread.PostedCount, "On the UI thread, no post is required.");
}

static async Task CommandAsync()
{
    var dispatcher = new RecordingDispatcher();
    var started = 0;
    var gate = new TaskCompletionSource();

    var command = new AsyncRelayCommand(dispatcher, async token =>
    {
        Interlocked.Increment(ref started);
        await gate.Task.WaitAsync(token);
    });

    Check.True(command.CanExecute(null), "The command is initially executable.");

    var running = command.ExecuteAsync();

    // Single-flight: a second click while running must not start a second operation.
    Check.True(!command.CanExecute(null), "A running command is not executable.");
    await command.ExecuteAsync();
    Check.Equal(1, started, "A double invocation must not start two operations.");

    // Cancellation is a normal outcome and must not surface as a fault.
    var faulted = false;
    command.ExecutionFaulted += (_, _) => faulted = true;
    command.Cancel();
    await running;

    Check.True(!faulted, "A requested cancellation is not a fault.");
    Check.True(command.CanExecute(null), "The command is executable again after unwinding.");

    // A genuine fault must be surfaced, never swallowed.
    Exception? observed = null;
    var faulting = new AsyncRelayCommand(dispatcher, _ => throw new InvalidOperationException("boom"));
    faulting.ExecutionFaulted += (_, exception) => observed = exception;
    await faulting.ExecuteAsync();

    Check.True(observed is InvalidOperationException, "A real fault is reported, not swallowed.");
}

// =================================================================================================
// Determinism
// =================================================================================================

static async Task DeterminismAsync()
{
    // Two independently constructed gateways must produce identical projections. If any fixture
    // used Random, DateTime.Now or Guid.NewGuid, this fails.
    var first = new MockForgeGateway(MockScenario.Success);
    var second = new MockForgeGateway(MockScenario.Success);

    var a = await first.ResolveAsync(MockFixtures.Definition, CancellationToken.None);
    var b = await second.ResolveAsync(MockFixtures.Definition, CancellationToken.None);

    Check.Equal(a.Value!.Plan!.VariantId, b.Value!.Plan!.VariantId, "Variant id is reproducible.");
    Check.Equal(a.Value!.InputSemanticDigest, b.Value!.InputSemanticDigest, "Input digest is reproducible.");

    var capsA = await first.ListCapabilitiesAsync(MockFixtures.PlatformReleaseId, CancellationToken.None);
    var capsB = await second.ListCapabilitiesAsync(MockFixtures.PlatformReleaseId, CancellationToken.None);

    Check.Equal(capsA.Value!.Count, capsB.Value!.Count, "Catalogue size is reproducible.");
    for (var index = 0; index < capsA.Value!.Count; index++)
    {
        Check.Equal(capsA.Value[index].CapabilityId, capsB.Value[index].CapabilityId, $"Row {index} id is reproducible.");
        Check.Equal(capsA.Value[index].Version, capsB.Value[index].Version, $"Row {index} version is reproducible.");
    }

    // Ordering is ordinal and stable, which is what a cursor-paged list contract requires.
    var ids = capsA.Value!.Select(row => row.CapabilityId).ToArray();
    var sorted = ids.OrderBy(id => id, StringComparer.Ordinal).ToArray();
    Check.True(ids.SequenceEqual(sorted, StringComparer.Ordinal), "Catalogue order is ordinal and stable.");

    // Event streams are reproducible too.
    var opA = await first.StartDerivationAsync(MockFixtures.ProductId, MockFixtures.ProductVersion,
        MockFixtures.SourceRevision, MockFixtures.Target, "k", CancellationToken.None);
    var opB = await second.StartDerivationAsync(MockFixtures.ProductId, MockFixtures.ProductVersion,
        MockFixtures.SourceRevision, MockFixtures.Target, "k", CancellationToken.None);

    Check.Equal(opA.Value!.RequestDigest, opB.Value!.RequestDigest, "Request digest is reproducible.");
}

static async Task CatalogueSizeAsync()
{
    var gateway = new MockForgeGateway(MockScenario.Success);
    var caps = await gateway.ListCapabilitiesAsync(MockFixtures.PlatformReleaseId, CancellationToken.None);

    Check.Equal(1000, caps.Value!.Count, "The virtualization sample must be 1000 rows.");
    Check.True(
        caps.Value!.Any(row => row.CapabilityId == "cap.studio.shell"),
        "The real fixture capabilities are still present alongside the synthetic ones.");
    Check.True(
        caps.Value!.Any(row => row.Excludes.Count > 0),
        "At least one excludes edge exists so a real conflict is reachable.");
}

// =================================================================================================
// Design tokens
// =================================================================================================

static Task TokenParityAsync()
{
    var themesRoot = LocateSpikeDirectory("src/QiVision.Pep.WorkbenchUi.Gallery/Themes");
    if (themesRoot is null)
    {
        throw new DirectoryNotFoundException("NOT_VERIFIED: theme directory not found; token parity unchecked.");
    }

    var dark = ExtractKeys(Path.Combine(themesRoot, "Tokens.Dark.xaml"));
    var light = ExtractKeys(Path.Combine(themesRoot, "Tokens.Light.xaml"));

    Check.True(dark.Count > 30, "The dark theme declares a substantial token set.");

    var missingInLight = dark.Except(light, StringComparer.Ordinal).ToArray();
    var missingInDark = light.Except(dark, StringComparer.Ordinal).ToArray();

    // A key present in one theme only would throw the moment a user toggles the theme.
    Check.True(missingInLight.Length == 0, $"Light theme is missing: {string.Join(", ", missingInLight)}");
    Check.True(missingInDark.Length == 0, $"Dark theme is missing: {string.Join(", ", missingInDark)}");

    return Task.CompletedTask;
}

static Task TokenHygieneAsync()
{
    var galleryRoot = LocateSpikeDirectory("src/QiVision.Pep.WorkbenchUi.Gallery");
    if (galleryRoot is null)
    {
        throw new DirectoryNotFoundException("NOT_VERIFIED: gallery directory not found; token hygiene unchecked.");
    }

    // Only the two token dictionaries may contain a colour literal. Everything else must reference
    // a token. This is the enforceable half of "所有设计值必须集中管理" — see the component-system
    // document for exactly what this check does and does not cover.
    var exempt = new[] { "Tokens.Dark.xaml", "Tokens.Light.xaml" };
    var hexColour = new System.Text.RegularExpressions.Regex(
        "\"#[0-9A-Fa-f]{3,8}\"",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    var violations = new List<string>();

    foreach (var file in Directory.EnumerateFiles(galleryRoot, "*.xaml", SearchOption.AllDirectories))
    {
        var name = Path.GetFileName(file);
        if (exempt.Contains(name, StringComparer.Ordinal) ||
            file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
            continue;
        }

        var lines = File.ReadAllLines(file);
        for (var index = 0; index < lines.Length; index++)
        {
            if (hexColour.IsMatch(lines[index]))
            {
                violations.Add($"{name}:{index + 1}: {lines[index].Trim()}");
            }
        }
    }

    Check.True(violations.Count == 0,
        $"Colour literals must live only in the token dictionaries. Found:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");

    return Task.CompletedTask;
}

static Task ContrastGateAsync()
{
    var themesRoot = LocateSpikeDirectory("src/QiVision.Pep.WorkbenchUi.Gallery/Themes");
    if (themesRoot is null)
    {
        throw new DirectoryNotFoundException("NOT_VERIFIED: theme directory not found; contrast unchecked.");
    }

    var failures = new List<string>();
    foreach (var themeFile in new[] { "Tokens.Light.xaml", "Tokens.Dark.xaml" })
    {
        failures.AddRange(EvaluateContrast(themeFile, ExtractColors(Path.Combine(themesRoot, themeFile))));
    }

    Check.True(failures.Count == 0,
        $"Contrast gate failed:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");

    // Controlled mutation: the gate is only evidence if it can fail. Re-evaluating with the
    // pre-fix tertiary value (#79828F, RV-PEPUIVIS-P1-02) must produce violations that name the
    // mutated token; a silent pass here means the matrix stopped covering the real combinations.
    var mutated = ExtractColors(Path.Combine(themesRoot, "Tokens.Light.xaml"));
    mutated["Color.Text.Tertiary"] = "#79828F";
    var mutationFailures = EvaluateContrast("Tokens.Light.xaml(mutated)", mutated);
    Check.True(mutationFailures.Count > 0 && mutationFailures.All(f => f.Contains("Tertiary", StringComparison.Ordinal)),
        "The contrast gate did not fail under a known-bad tertiary value; its matrix no longer covers the real combinations.");

    return Task.CompletedTask;
}

/// <summary>
/// The pair matrix mirrors combinations components actually render, not just token adjacency:
/// tertiary captions sit on Surface, on the Canvas between cards, and inside SurfaceSunken wells
/// (state gallery, log wells); secondary captions appear on all three as well. WCAG 2.x AA,
/// computed — all gated text renders at caption/micro sizes, so text pairs must clear 4.5:1;
/// the focus ring is non-text (1.4.11) and must clear 3:1. Disabled text is exempt by the
/// standard itself and is deliberately absent.
/// </summary>
static List<string> EvaluateContrast(string label, Dictionary<string, string> colors)
{
    var pairs = new (string Fg, string Bg, double Minimum)[]
    {
        ("Color.Text.Primary", "Color.Background.Canvas", 4.5),
        ("Color.Text.Primary", "Color.Background.Surface", 4.5),
        ("Color.Text.Primary", "Color.Background.SurfaceSunken", 4.5),
        ("Color.Text.Secondary", "Color.Background.Surface", 4.5),
        ("Color.Text.Secondary", "Color.Background.Canvas", 4.5),
        ("Color.Text.Secondary", "Color.Background.SurfaceSunken", 4.5),
        ("Color.Text.Tertiary", "Color.Background.Surface", 4.5),
        ("Color.Text.Tertiary", "Color.Background.Canvas", 4.5),
        ("Color.Text.Tertiary", "Color.Background.SurfaceSunken", 4.5),
        ("Color.Text.OnAccent", "Color.Accent.Default", 4.5),
        ("Color.Text.Primary", "Color.State.Hover", 4.5),
        ("Color.Text.Primary", "Color.State.Selected", 4.5),
        ("Color.Text.Primary", "Color.State.ReadOnly", 4.5),
        ("Color.Status.Success", "Color.Status.SuccessSubtle", 4.5),
        ("Color.Status.Warning", "Color.Status.WarningSubtle", 4.5),
        ("Color.Status.Error", "Color.Status.ErrorSubtle", 4.5),
        ("Color.Status.Info", "Color.Status.InfoSubtle", 4.5),
        ("Color.Status.Neutral", "Color.Status.NeutralSubtle", 4.5),
        ("Color.Status.Canceled", "Color.Status.CanceledSubtle", 4.5),
        ("Color.Status.Offline", "Color.Status.OfflineSubtle", 4.5),
        ("Color.Accent.Default", "Color.Accent.Subtle", 4.5),
        ("Color.Border.Focus", "Color.Background.Canvas", 3.0),
        ("Color.Border.Focus", "Color.Background.Surface", 3.0)
    };

    var failures = new List<string>();
    foreach (var (fg, bg, minimum) in pairs)
    {
        if (!colors.TryGetValue(fg, out var fgHex) || !colors.TryGetValue(bg, out var bgHex))
        {
            failures.Add($"{label}: token missing for pair {fg} on {bg}");
            continue;
        }

        var ratio = ContrastRatio(fgHex, bgHex);
        if (ratio < minimum)
        {
            failures.Add($"{label}: {fg} ({fgHex}) on {bg} ({bgHex}) = {ratio:F2}:1 < {minimum:F1}:1");
        }
    }

    return failures;
}

static Dictionary<string, string> ExtractColors(string path)
{
    var colors = new Dictionary<string, string>(StringComparer.Ordinal);
    var pattern = new System.Text.RegularExpressions.Regex(
        "<Color x:Key=\"([^\"]+)\">(#[0-9A-Fa-f]{6,8})</Color>");
    foreach (System.Text.RegularExpressions.Match match in pattern.Matches(File.ReadAllText(path)))
    {
        colors[match.Groups[1].Value] = match.Groups[2].Value;
    }

    return colors;
}

static double ContrastRatio(string fgHex, string bgHex)
{
    var lighter = Math.Max(RelativeLuminance(fgHex), RelativeLuminance(bgHex));
    var darker = Math.Min(RelativeLuminance(fgHex), RelativeLuminance(bgHex));
    return (lighter + 0.05) / (darker + 0.05);
}

static double RelativeLuminance(string hex)
{
    // #RRGGBB or #AARRGGBB; alpha (if any) is ignored because the gate pairs are opaque fills.
    var digits = hex.TrimStart('#');
    var offset = digits.Length == 8 ? 2 : 0;
    var r = Channel(Convert.ToInt32(digits.Substring(offset, 2), 16));
    var g = Channel(Convert.ToInt32(digits.Substring(offset + 2, 2), 16));
    var b = Channel(Convert.ToInt32(digits.Substring(offset + 4, 2), 16));
    return 0.2126 * r + 0.7152 * g + 0.0722 * b;

    static double Channel(int value)
    {
        var c = value / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}

// =================================================================================================
// Helpers
// =================================================================================================

static ForgeError MakeError(string code, ForgeErrorCategory category, ForgeRetryability retryability) =>
    new(code, category, "F-TEST", code, "message", retryability, []);

static ForgeErrorCategory ParseCategory(string value) => value switch
{
    "validation" => ForgeErrorCategory.Validation,
    "conflict" => ForgeErrorCategory.Conflict,
    "concurrency" => ForgeErrorCategory.Concurrency,
    "not_found" => ForgeErrorCategory.NotFound,
    "integrity" => ForgeErrorCategory.Integrity,
    "execution" => ForgeErrorCategory.Execution,
    "canceled" => ForgeErrorCategory.Canceled,
    "publication" => ForgeErrorCategory.Publication,
    "internal" => ForgeErrorCategory.Internal,
    _ => throw new InvalidOperationException($"Registry declares an unmapped category '{value}'.")
};

static ForgeRetryability ParseRetryability(string value) => value switch
{
    "never" => ForgeRetryability.Never,
    "same_request" => ForgeRetryability.SameRequest,
    "new_operation" => ForgeRetryability.NewOperation,
    "after_external_change" => ForgeRetryability.AfterExternalChange,
    _ => throw new InvalidOperationException($"Registry declares an unmapped retryability '{value}'.")
};

static (ProductDesignerViewModel Designer, MockForgeGateway Gateway) NewDesigner(MockScenario scenario)
{
    var gateway = new MockForgeGateway(scenario);
    return (new ProductDesignerViewModel(gateway, new RecordingDispatcher()), gateway);
}

static (PipelineViewModel Pipeline, MockForgeGateway Gateway) NewPipeline(MockScenario scenario)
{
    var gateway = new MockForgeGateway(scenario);
    return (new PipelineViewModel(gateway, new RecordingDispatcher()), gateway);
}

/// <summary>Drives the event stream to a terminal state the way the page's poll loop does.</summary>
static async Task DrainAsync(PipelineViewModel pipeline, MockForgeGateway gateway)
{
    for (var attempt = 0; attempt < 200 && !pipeline.IsTerminal; attempt++)
    {
        var page = await gateway.GetOperationEventsAsync(
            pipeline.OperationId!, pipeline.LastSequence, 32, CancellationToken.None);

        foreach (var evt in page.Value!.Items)
        {
            pipeline.ApplyEvent(evt);
        }
    }

    Check.True(pipeline.IsTerminal, "The event stream must reach a terminal state.");

    // Re-run LoadAsync so Status reflects the terminal state, matching what the poll loop does.
    await pipeline.LoadAsync();
}

/// <summary>
/// Walks up from the test binary to the spike root, identified by the .spike-root sentinel.
///
/// A sentinel walk is used instead of embedding an absolute path via AssemblyMetadata so the build
/// stays deterministic and machine-independent. Returning null (rather than guessing) is what lets
/// the caller report NOT_VERIFIED instead of a false pass.
/// </summary>
static string? LocateSpikeDirectory(string relativePath)
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);

    while (directory is not null)
    {
        if (File.Exists(Path.Combine(directory.FullName, ".spike-root")))
        {
            var candidate = Path.Combine(directory.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar));
            return Directory.Exists(candidate) ? candidate : null;
        }

        directory = directory.Parent;
    }

    return null;
}

/// <summary>Locates a file relative to the repository root (the parent of spikes/).</summary>
static string? LocateRepositoryFile(string relativePath)
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);

    while (directory is not null)
    {
        var candidate = Path.Combine(directory.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(candidate))
        {
            return candidate;
        }

        directory = directory.Parent;
    }

    return null;
}

static HashSet<string> ExtractKeys(string path)
{
    var keys = new HashSet<string>(StringComparer.Ordinal);
    var pattern = new System.Text.RegularExpressions.Regex("x:Key=\"([^\"]+)\"");

    foreach (var line in File.ReadAllLines(path))
    {
        var match = pattern.Match(line);
        if (match.Success)
        {
            keys.Add(match.Groups[1].Value);
        }
    }

    return keys;
}
