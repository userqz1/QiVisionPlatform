using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using QiVision.Pep.Application;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Contracts.Serialization;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Domain.ProductComposition;
using QiVision.Pep.Validator;
using QiVision.Pep.Workbench;
using QiVision.Pep.Workbench.Conformance;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Presentation;
using QiVision.Pep.Workbench.ProductComposer;
using QiVision.Pep.Workbench.UiModels;
using QiVision.Pep.Workbench.ViewModels;

Console.OutputEncoding = Encoding.UTF8;

var scenarios = new (string Name, Func<Task> Run)[]
{
    // --- boundary -------------------------------------------------------------------------
    ("workbench_reference_graph_has_no_store_module_or_spike", ReferenceGraphAsync),
    ("gateway_operations_map_one_to_one_onto_the_application_api", GatewayMappingAsync),
    ("operation_history_is_never_reconstructed_by_scanning", NoHistoryScanAsync),
    ("first_run_can_create_a_definition_without_hidden_or_circular_entry_points", FirstRunEntryAsync),
    ("bundled_sample_is_explicit_idempotent_and_stops_before_derivation_or_publish", BundledSampleAsync),
    ("product_composer_parameter_mapping_is_total_and_schema_driven", ComposerParameterMappingAsync),
    ("product_composer_first_create_filter_and_closed_ui_round_trip_use_only_public_apis", ComposerRoundTripAsync),
    ("first_run_empty_root_render_and_keyboard_gates_pass", FirstRunRenderGatesAsync),

    // --- state model / errors -------------------------------------------------------------
    ("eight_states_are_exclusive_and_modifiers_are_orthogonal", StateModelAsync),
    ("validation_severity_comes_from_the_contract_field_not_the_text", SeverityAsync),
    ("unknown_error_code_degrades_conservatively", UnknownErrorAsync),
    ("retryability_alone_decides_whether_retry_is_offered", RetryProjectionAsync),
    ("offline_is_reported_from_host_availability_not_from_a_message", OfflineAsync),

    // --- analysis / staleness / conflicts --------------------------------------------------
    ("saving_a_new_revision_makes_prior_analysis_stale_without_recomputing", StaleAnalysisAsync),
    ("catalog_snapshot_mismatch_presents_as_stale_and_never_refetches_current", SnapshotMismatchAsync),
    ("conflict_view_shows_only_the_resolver_minimal_conflict_set", MinimalConflictSetAsync),

    // --- async / lifecycle -----------------------------------------------------------------
    ("three_overlapping_loads_only_the_newest_publishes_status", OverlappingLoadsAsync),
    ("stale_dispatcher_callback_cannot_repaint_a_newer_generation", StaleDispatcherCallbackAsync),
    ("all_status_writes_are_marshalled_to_the_dispatcher", MarshallingAsync),
    ("host_stop_then_start_still_processes_new_work", HostRestartAsync),
    ("pipeline_start_activation_tracks_the_open_definition", PipelineStartActivationAsync),

    // --- pipeline / publish ----------------------------------------------------------------
    ("pipeline_shows_all_nine_contract_stages_exactly_once", NineStagesAsync),
    ("cancel_request_is_idempotent_and_reaches_pipeline", CancelRequestAsync),
    ("event_stream_is_deduplicated_and_the_cursor_is_monotonic", EventDedupAsync),
    ("reattach_rejects_delayed_events_before_cursor_mutation", ReattachEventIsolationAsync),
    ("successful_build_does_not_publish", NoAutoPublishAsync),
    ("sealed_candidate_runs_locally_before_publish_or_export", LocalRunBeforePublishAsync),
    ("tampered_candidate_is_rejected_before_local_process_start", TamperedLocalRunAsync),
    ("publish_happens_only_on_the_explicit_user_command", ExplicitPublishAsync),
    ("identities_are_stable_across_page_reload_and_host_restart", IdentityStabilityAsync),
    ("provenance_lookup_accepts_five_locators_and_fails_decidably", ProvenanceAsync),

    // --- visual / accessibility ------------------------------------------------------------
    ("both_theme_dictionaries_declare_the_same_keys_and_hold_no_stray_literals", TokenHygieneAsync),
    ("used_foreground_background_pairs_clear_wcag_contrast_in_both_themes", ContrastGateAsync),
    ("render_virtualization_and_keyboard_gates_pass_with_negative_controls", RenderGatesAsync)
};

var failures = new List<string>();
foreach (var (name, run) in scenarios)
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

Console.WriteLine($"RESULT {scenarios.Length - failures.Count}/{scenarios.Length} PASS");
return failures.Count == 0 ? 0 : 1;

// =================================================================================================
// Boundary
// =================================================================================================

/// <summary>
/// Reads the PRODUCT assembly's own metadata. TypeReferences cover every type the IL touches —
/// including method bodies — so a store/module/spike dependency cannot hide inside an
/// implementation detail. Assembly references are checked separately.
/// </summary>
static Task ReferenceGraphAsync()
{
    var assemblyPath = typeof(RenderGates).Assembly.Location;
    Check.True(File.Exists(assemblyPath), "The Workbench assembly must exist to be inspected.");

    string[] forbiddenAssemblies =
    [
        "QiVision.Pep.Storage", "QiVision.Pep.Catalog", "QiVision.Pep.Pipeline", "QiVision.Pep.Publish",
        "QiVision.Pep.Package", "QiVision.Pep.Provenance", "QiVision.Pep.Materializer",
        "QiVision.Pep.Validator", "QiVision.Pep.Resolver", "QiVision.Pep.MockBuildExecutor",
        "QiVision.Pep.MockBuildRunner", "QiVision.Pep.Conformance", "QiVision.Pep.WorkbenchUi"
    ];

    using var stream = File.OpenRead(assemblyPath);
    using var peReader = new PEReader(stream);
    var reader = peReader.GetMetadataReader();

    foreach (var handle in reader.AssemblyReferences)
    {
        var name = reader.GetString(reader.GetAssemblyReference(handle).Name);
        Check.True(
            !forbiddenAssemblies.Any(forbidden => name.StartsWith(forbidden, StringComparison.Ordinal)),
            $"Workbench directly references forbidden assembly '{name}'.");
    }

    foreach (var handle in reader.TypeReferences)
    {
        var typeReference = reader.GetTypeReference(handle);
        var ns = reader.GetString(typeReference.Namespace);
        Check.True(
            !forbiddenAssemblies.Any(forbidden => ns.StartsWith(forbidden, StringComparison.Ordinal)),
            $"Workbench IL references type '{ns}.{reader.GetString(typeReference.Name)}' from a forbidden module.");
        Check.True(
            !ns.Contains("WorkbenchUi", StringComparison.Ordinal),
            $"Workbench IL references the Spike namespace '{ns}'.");
    }

    // The project file must not reach into spikes/** either.
    var projectPath = Path.Combine(
        WorkbenchHarness.RepositoryRoot, "pep-dotnet", "src", "QiVision.Pep.Workbench",
        "QiVision.Pep.Workbench.csproj");
    var projectText = File.ReadAllText(projectPath);
    // Only actual reference PATHS matter here; the word may legitimately appear in a comment
    // explaining why the spike is not referenced.
    var spikePath = new Regex("(Include|Source|HintPath)\\s*=\\s*\"[^\"]*spikes", RegexOptions.IgnoreCase);
    Check.True(!spikePath.IsMatch(projectText), "The Workbench project file references a path under spikes/**.");
    Check.Equal(1, Regex.Matches(projectText, "<ProjectReference").Count,
        "The Workbench must have exactly one ProjectReference (the Application composition root).");

    return Task.CompletedTask;
}

static async Task FirstRunEntryAsync()
{
    await using var harness = WorkbenchHarness.CreateEmpty();
    var dispatcher = new RecordingDispatcher();
    var shell = new ShellViewModel(harness.Gateway, dispatcher, new WorkbenchSession(), harness.Controller);
    var catalog = shell.Pages.OfType<ProductCatalogViewModel>().Single();

    await catalog.LoadAsync();
    Check.Equal(WorkbenchSurfaceState.Empty, catalog.Status.State, "A fresh root has an empty Product Catalog.");
    Check.True(catalog.NewCommand.CanExecute(null), "The empty Catalog must keep its new-definition entry available.");

    catalog.NewCommand.Execute(null);
    Check.True(ReferenceEquals(shell.Designer, shell.CurrentPage), "New definition navigation reaches the Designer.");
    Check.True(shell.Designer.SourceText.Contains("pep.product-definition/v0.1", StringComparison.Ordinal),
        "The versioned minimal template is visible without reading a private fixture path.");
    Check.Equal(WorkbenchSurfaceState.Ready, shell.Designer.Status.State,
        "Filling the template leaves Empty before any persistence occurs.");
    Check.True(shell.Designer.CreateCommand.CanExecute(null), "The prepared first definition can be created.");

    await shell.Designer.CreateCommand.ExecuteAsync();
    Check.Equal(WorkbenchHarness.ProductId, shell.Designer.ProductId, "The public create path reopens the created identity.");
    Check.True(!shell.Designer.IsNewDefinition, "After creation the Designer is bound to the persisted definition.");

    await catalog.LoadAsync();
    Check.Equal(WorkbenchSurfaceState.Ready, catalog.Status.State, "The Catalog observes the new definition through the public query.");
    Check.Equal(1, catalog.Definitions.Count, "Exactly the user-created Definition is listed.");
}

static async Task BundledSampleAsync()
{
    await using var harness = WorkbenchHarness.CreateEmpty();
    var sampleGateway = new WorkbenchForgeGateway(
        harness.Controller.Application,
        harness.Controller,
        actor: "pep-workbench");
    var shell = new ShellViewModel(
        sampleGateway,
        new RecordingDispatcher(),
        new WorkbenchSession(),
        harness.Controller);

    var before = await harness.Gateway.ListAssetsAsync(ValidatorAssetKinds.Capability, null, null, default);
    Check.Equal(0, before.Value!.Items.Count, "A fresh root contains no implicit sample assets.");

    await shell.InstallBundledSampleCommand.ExecuteAsync();
    Check.Equal(WorkbenchHarness.ProductId, shell.Designer.ProductId, "The explicit action opens the bundled sample Definition.");
    Check.Equal(0, shell.Designer.Validation!.Findings.Count, "The installed sample validates without findings.");
    Check.True(shell.Designer.Resolution?.Plan is not null, "The installed sample resolves to a real Plan.");

    var operations = await harness.Gateway.ListDerivationOperationsAsync(null, null, 64, default);
    var distributions = await harness.Gateway.ListDistributionsAsync(null, null, default);
    Check.Equal(0, operations.Value!.Items.Count, "Preparing the sample must not start derivation.");
    Check.Equal(0, distributions.Value!.Items.Count, "Preparing the sample must not publish.");

    shell.Composer.ProductId = WorkbenchHarness.ProductId;
    shell.Composer.ProductVersion = WorkbenchHarness.ProductVersion;
    await shell.Composer.LoadAsync();
    Check.Equal(1, shell.Composer.AvailableComponents.Count,
        "The real bundled sample did not expose its Product Component in the Composer.");
    Check.Equal(1, shell.Composer.AvailableCompositionAssets.Count,
        "The real bundled sample did not expose an exact Product Composition choice.");
    Check.Equal(1, shell.Composer.AvailableUiCompositionAssets.Count,
        "The real bundled sample did not expose an exact Product UI Composition choice.");
    Check.True(shell.Composer.CreateAssemblyCommand.CanExecute(null),
        "The explicit sample could not reach first Product Assembly creation without test-only repository seeding.");
    await shell.Composer.CreateAssemblyCommand.ExecuteAsync();
    Check.True(shell.Composer.HasAssembly,
        "The real bundled sample did not create and reopen its Product Assembly through the public API. " +
        $"state={shell.Composer.Status.State} headline={shell.Composer.Status.Headline} detail={shell.Composer.Status.Detail}");

    await shell.InstallBundledSampleCommand.ExecuteAsync();
    Check.True(shell.BundledSampleStatusText.Contains("新增 0 项资产，复用 13 项", StringComparison.Ordinal),
        "Repeating the explicit action reuses all immutable sample assets.");
    Check.Equal(0, (await harness.Gateway.ListDistributionsAsync(null, null, default)).Value!.Items.Count,
        "Idempotent preparation still must not publish.");
}

static async Task FirstRunRenderGatesAsync()
{
    await using var harness = WorkbenchHarness.CreateEmpty();
    var output = Path.Combine(Path.GetTempPath(), "qivision-pep-first-run-gates", Guid.NewGuid().ToString("N"));
    var startInfo = new ProcessStartInfo
    {
        FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    startInfo.ArgumentList.Add(typeof(RenderGates).Assembly.Location);
    startInfo.ArgumentList.Add("--render-gates");
    startInfo.ArgumentList.Add(output);
    startInfo.ArgumentList.Add("--theme");
    startInfo.ArgumentList.Add("light");
    startInfo.ArgumentList.Add("--root");
    startInfo.ArgumentList.Add(harness.Root);

    using var process = Process.Start(startInfo)
        ?? throw new InvalidOperationException("The empty-root render-gate child process did not start.");
    var standardOutput = process.StandardOutput.ReadToEndAsync();
    var standardError = process.StandardError.ReadToEndAsync();
    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
    try
    {
        await process.WaitForExitAsync(timeout.Token);
    }
    catch (OperationCanceledException)
    {
        process.Kill(entireProcessTree: true);
        throw new TimeoutException("The empty-root render-gate child process did not exit within three minutes.");
    }

    var stdout = await standardOutput;
    var stderr = await standardError;
    Check.Equal(0, process.ExitCode,
        $"A published-style first run on an empty data root must pass every page gate. stderr={stderr} stdout={stdout}");
    Check.True(stdout.Contains("Render gates: 11 page render(s)", StringComparison.Ordinal) &&
               stdout.Contains("0 failure(s).", StringComparison.Ordinal),
        "The empty-root child did not report the complete successful light-theme render run.");
    Check.Equal(11, Directory.GetFiles(output, "*.png").Length,
        "A fresh data root must render every page once in the selected theme.");
}

/// <summary>
/// The seven allowed value_type values are one data-driven total function. The test changes Hint
/// presentation metadata and proves the semantic assignment bytes stay identical; an unknown
/// required type fails closed instead of degrading to a text box.
/// </summary>
static Task ComposerParameterMappingAsync()
{
    var vectors = new (string Type, ProductParameterValue Value, ParameterEditorKind Kind)[]
    {
        ("boolean", new ProductParameterValue { Kind = "boolean", BooleanValue = true }, ParameterEditorKind.Boolean),
        ("integer", new ProductParameterValue { Kind = "integer", IntegerValue = 7 }, ParameterEditorKind.Integer),
        ("number", new ProductParameterValue { Kind = "number", NumberValue = "1.5" }, ParameterEditorKind.Number),
        ("string", new ProductParameterValue { Kind = "string", StringValue = "camera" }, ParameterEditorKind.String),
        ("enum", new ProductParameterValue { Kind = "enum", EnumValue = "mode.auto" }, ParameterEditorKind.Enum),
        ("resource-reference", new ProductParameterValue { Kind = "resource-reference", ResourceReference = new ExactContentReference { ResourceId = "resource.camera", ContentDigest = "sha256:" + new string('a', 64) } }, ParameterEditorKind.ResourceReference),
        ("secret-reference", new ProductParameterValue { Kind = "secret-reference", SecretSlot = "secret.camera" }, ParameterEditorKind.SecretReference)
    };

    foreach (var (type, value, kind) in vectors)
    {
        var definition = new ProductParameterDefinition
        {
            ParameterId = "parameter-" + type,
            ValueType = type,
            Required = true,
            DefaultValue = value,
            Constraints = new ProductParameterConstraints { AllowedValues = type == "enum" ? ["mode.auto", "mode.manual"] : null },
            Exposure = "operator-write",
            UpdatePolicy = "hot-reloadable"
        };
        var plain = ParameterEditorViewModel.Create(definition, value, null, null, 4, () => { });
        var group = new EditorHintGroup { GroupId = "advanced", TitleKey = "group.advanced", Order = 3, Parameters = [] };
        var hint = new ParameterEditorHint { ParameterId = definition.ParameterId, EditorKind = type == "boolean" ? "checkbox" : "text", HelpKey = "help.changed", Order = 99 };
        var hinted = ParameterEditorViewModel.Create(definition, value, group, hint, 4, () => { });
        Check.Equal(kind, plain.EditorKind, $"value_type '{type}' mapped to the wrong editor kind.");
        Check.True(CanonicalJson.Serialize(plain.ToAssignment(), PepContractJson.Options).AsSpan().SequenceEqual(
                CanonicalJson.Serialize(hinted.ToAssignment(), PepContractJson.Options)),
            "Hint-only changes altered the semantic Product Parameter assignment.");
    }

    try
    {
        _ = ParameterEditorViewModel.Create(new ProductParameterDefinition
        {
            ParameterId = "unknown",
            ValueType = "future-required-type",
            Required = true,
            Constraints = new ProductParameterConstraints(),
            Exposure = "engineering-only",
            UpdatePolicy = "design-time-only"
        }, new ProductParameterValue { Kind = "string", StringValue = "x" }, null, null, 0, () => { });
        throw new InvalidOperationException("Unknown required value_type silently degraded instead of failing closed.");
    }
    catch (InvalidDataException)
    {
        // Expected fail-closed boundary.
    }

    return Task.CompletedTask;
}

static async Task ComposerRoundTripAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    var assets = new QiVision.Pep.Catalog.FileAssetRepository(Path.Combine(harness.Root, "assets"));
    var fixture = await Fixture.CreateAsync(assets);
    var gateway = new WorkbenchForgeGateway(harness.Controller.Application, harness.Controller, actor: "pep-workbench");
    var composer = new ProductComposerViewModel(gateway, new RecordingDispatcher())
    {
        ProductId = "mock.camera-viewer",
        ProductVersion = "0.1.0"
    };
    SetCreationReferences(composer, fixture);
    await composer.LoadAsync();
    Check.True(!composer.HasAssembly && composer.CreateAssemblyCommand.CanExecute(null),
        "A missing Assembly did not expose the first-create journey after its Definition and Catalog assets existed.");

    var concurrent = new ProductComposerViewModel(gateway, new RecordingDispatcher())
    {
        ProductId = "mock.camera-viewer",
        ProductVersion = "0.1.0"
    };
    SetCreationReferences(concurrent, fixture);
    await concurrent.LoadAsync();
    await composer.CreateAssemblyCommand.ExecuteAsync();
    await concurrent.CreateAssemblyCommand.ExecuteAsync();
    Check.True(composer.HasAssembly && concurrent.HasAssembly,
        "A stale first-create caller did not converge on the Assembly committed by the first caller.");
    Check.Equal(composer.AssemblyRevision, concurrent.AssemblyRevision,
        "First-create callers observed different persisted Assembly revisions.");
    Check.Equal(WorkbenchSurfaceState.Ready, composer.Status.State, "Composer did not open the newly-created public Assembly.");
    Check.Equal(1, composer.Instances.Count, "Composer did not project the stored component instance.");

    var filtered = new ProductComposerViewModel(gateway, new RecordingDispatcher())
    {
        ProductId = "mock.camera-viewer",
        ProductVersion = "0.1.0",
        Filter = "does-not-match-reference-component"
    };
    await filtered.LoadAsync();
    Check.Equal(WorkbenchSurfaceState.Ready, filtered.Status.State,
        "A display-only component filter corrupted Assembly identity binding.");
    Check.Equal(0, filtered.AvailableComponents.Count, "The display filter did not filter the visible Catalog list.");
    Check.Equal(1, filtered.Instances.Count,
        "Assembly opening used the filtered display list instead of the full exact Catalog snapshot.");

    var integer = composer.Instances[0].Parameters.Single(item => item.ParameterId == "integer-threshold");
    integer.TextValue = "6";

    var page = composer.UiPages.Single();
    page.PageId = "operations";
    page.TitleKey = "product.operations.title";
    composer.SelectedUiPage = page;
    composer.AddRegionCommand.Execute(null);
    var region = composer.SelectedUiRegion ?? throw new InvalidOperationException("Composer did not select the newly added Region.");
    region.RegionId = "primary";
    composer.AddWidgetCommand.Execute(null);
    var widget = composer.SelectedUiWidget ?? throw new InvalidOperationException("Composer did not select the newly added Widget.");
    widget.WidgetId = "operator-enabled";
    widget.WidgetType = "status-indicator";
    widget.BindingKind = "product-parameter";
    widget.SourceId = "shell";
    widget.FieldId = "operator-enabled";
    widget.Access = "read";

    Check.True(composer.IsDirty, "A parameter edit did not mark the Assembly dirty.");
    var before = composer.AssemblyRevision;
    await composer.ValidateCommand.ExecuteAsync();
    Check.True(composer.Status.State is WorkbenchSurfaceState.Ready,
        "Workbench invented a validation failure instead of showing the Application result.");
    await composer.SaveCommand.ExecuteAsync();
    Check.Equal(WorkbenchSurfaceState.Ready, composer.Status.State, "Composer save/reopen did not complete.");
    Check.True(!composer.IsDirty, "Successful save/reopen did not clear dirty state.");
    Check.NotEqual(before, composer.AssemblyRevision, "Parameter edit did not propagate to Assembly revision.");

    var reopened = new ProductComposerViewModel(gateway, new RecordingDispatcher())
    {
        ProductId = "mock.camera-viewer",
        ProductVersion = "0.1.0"
    };
    await reopened.LoadAsync();
    Check.Equal("6", reopened.Instances[0].Parameters.Single(item => item.ParameterId == "integer-threshold").TextValue,
        "Saved schema-driven parameter did not survive public API reopen.");
    var reopenedPage = reopened.UiPages.Single();
    Check.Equal("operations", reopenedPage.PageId, "Edited Page identity did not survive public API reopen.");
    Check.Equal("product.operations.title", reopenedPage.TitleKey, "Edited Page title key did not survive public API reopen.");
    var reopenedRegion = reopenedPage.Regions.Single();
    Check.Equal("primary", reopenedRegion.RegionId, "Added Region did not survive public API reopen.");
    var reopenedWidget = reopenedRegion.Widgets.Single();
    Check.Equal("operator-enabled", reopenedWidget.WidgetId, "Added Widget did not survive public API reopen.");
    Check.Equal("status-indicator", reopenedWidget.WidgetType, "Widget type did not survive public API reopen.");
    Check.Equal("product-parameter", reopenedWidget.BindingKind, "Widget binding kind did not survive public API reopen.");
    Check.Equal("shell", reopenedWidget.SourceId, "Widget binding source did not survive public API reopen.");
    Check.Equal("operator-enabled", reopenedWidget.FieldId, "Widget binding field did not survive public API reopen.");
    Check.Equal("read", reopenedWidget.Access, "Widget access did not survive public API reopen.");

    // The closed editor must support removal as well as creation. Exercise every structural
    // removal and restore a valid Page/Region/Widget tree before the second durable save.
    reopened.SelectedUiPage = reopenedPage;
    reopened.SelectedUiRegion = reopenedRegion;
    reopened.SelectedUiWidget = reopenedWidget;
    reopened.RemoveWidgetCommand.Execute(null);
    Check.Equal(0, reopenedRegion.Widgets.Count, "Remove Widget did not change the closed UI model.");
    reopened.RemoveRegionCommand.Execute(null);
    Check.Equal(0, reopenedPage.Regions.Count, "Remove Region did not change the closed UI model.");
    await reopened.SaveCommand.ExecuteAsync();
    Check.Equal(WorkbenchSurfaceState.Ready, reopened.Status.State,
        $"Structural removal was not durably saved: {reopened.Status.Headline} / {reopened.Status.Detail}");
    reopenedPage = reopened.UiPages.Single();
    Check.Equal(0, reopenedPage.Regions.Count, "Removed Region/Widget reappeared after public save/reopen.");
    reopened.SelectedUiPage = reopenedPage;
    reopened.AddRegionCommand.Execute(null);
    var restoredRegion = reopened.SelectedUiRegion ?? throw new InvalidOperationException("Restored Region was not selected.");
    restoredRegion.RegionId = "primary";
    reopened.AddWidgetCommand.Execute(null);
    var restoredWidget = reopened.SelectedUiWidget ?? throw new InvalidOperationException("Restored Widget was not selected.");
    SetWidget(restoredWidget);
    reopened.AddUiPageCommand.Execute(null);
    Check.Equal(2, reopened.UiPages.Count, "Add Page did not extend the closed UI model.");
    reopened.RemoveUiPageCommand.Execute(null);
    Check.Equal(1, reopened.UiPages.Count, "Remove Page did not restore the closed UI model.");
    await reopened.SaveCommand.ExecuteAsync();
    Check.Equal(WorkbenchSurfaceState.Ready, reopened.Status.State,
        $"Structural removal/save/reopen did not complete: {reopened.Status.Headline} / {reopened.Status.Detail}");
    Check.Equal(1, reopened.UiPages.Single().Regions.Single().Widgets.Count,
        "The restored closed UI structure did not survive the second public save/reopen.");

    var driftBytes = System.Text.Encoding.UTF8.GetBytes("feature-added-after-composer-load");
    await assets.PutImmutableAsync(new AssetSnapshot(
        new AssetIdentity(ProductCatalogAssetKinds.Feature, "feature.composer.drift", "1.0.0", Sha256Digest.Compute(driftBytes)),
        driftBytes), default);
    await reopened.ValidateCommand.ExecuteAsync();
    Check.True(reopened.IsSnapshotStale && reopened.Status.State == WorkbenchSurfaceState.Stale,
        "Catalog drift did not surface as the API-owned stale state.");

    static void SetCreationReferences(ProductComposerViewModel composer, Fixture fixture)
    {
        composer.CreationCompositionId = fixture.Bundle.Composition.Identity.Id;
        composer.CreationCompositionVersion = fixture.Bundle.Composition.Identity.Version;
        composer.CreationCompositionDigest = fixture.Bundle.Composition.Identity.Digest.Tagged;
        composer.CreationUiCompositionId = fixture.Bundle.UiComposition.Identity.Id;
        composer.CreationUiCompositionVersion = fixture.Bundle.UiComposition.Identity.Version;
        composer.CreationUiCompositionDigest = fixture.Bundle.UiComposition.Identity.Digest.Tagged;
    }

    static void SetWidget(UiWidgetEditorViewModel widget)
    {
        // Keep the restored state semantically distinct from the already persisted earlier
        // revision: Assembly revisions are content-addressed and may not be rebound to new audit
        // bytes even when an editor later returns to identical semantic content.
        widget.WidgetId = "operator-enabled-restored";
        widget.WidgetType = "status-indicator";
        widget.BindingKind = "product-parameter";
        widget.SourceId = "shell";
        widget.FieldId = "operator-enabled";
        widget.Access = "read";
    }
}

/// <summary>Every gateway member calls exactly its one Application counterpart, and nothing else.</summary>
static async Task GatewayMappingAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    var fixture = await Fixture.CreateAsync(new QiVision.Pep.Catalog.FileAssetRepository(Path.Combine(harness.Root, "assets")));
    var assembly = ProductAssemblyRevisionIdentity.Open(fixture.Bundle);
    var recorder = new RecordingForgeApplication(harness.Controller.Application);
    var gateway = new WorkbenchForgeGateway(recorder, harness.Controller, actor: "mapping");
    var definition = await harness.OpenDefinitionAsync();
    var digest = definition.Summary.SourceRevision;
    var identity = new AssetIdentity("capability", "cap.studio.shell", "1.0.0", digest);

    (string Expected, Func<Task> Invoke)[] cases =
    [
        (nameof(IForgeApplication.GetProductCatalogSnapshotAsync), async () => await gateway.GetProductCatalogSnapshotAsync(default)),
        (nameof(IForgeApplication.ListProductComponentsAsync), async () => await gateway.ListProductComponentsAsync("catalog-sha256-" + new string('0', 64), null, null, default)),
        (nameof(IForgeApplication.OpenProductAssemblyAsync), async () => await gateway.OpenProductAssemblyAsync(new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0"), default)),
        (nameof(IForgeApplication.ValidateProductAssemblyAsync), async () => await gateway.ValidateProductAssemblyAsync(assembly, "catalog-sha256-" + new string('0', 64), default)),
        (nameof(IForgeApplication.ResolveProductAssemblyAsync), async () => await gateway.ResolveProductAssemblyAsync(assembly, "catalog-sha256-" + new string('0', 64), default)),
        (nameof(IForgeApplication.SaveProductAssemblyAsync), async () => await gateway.SaveProductAssemblyAsync(new ProductAssemblyIdentity("mock.camera-viewer", "0.2.0"), fixture.Bundle, new Sha256Digest(new string('0', 64)), "map-assembly-save", default)),
        (nameof(IForgeApplication.ListDefinitionsAsync), async () => await gateway.ListDefinitionsAsync(null, null, default)),
        (nameof(IForgeApplication.OpenDefinitionAsync), async () => await gateway.OpenDefinitionAsync(WorkbenchHarness.ProductId, WorkbenchHarness.ProductVersion, default)),
        (nameof(IForgeApplication.CreateDefinitionAsync), async () => await gateway.CreateDefinitionAsync(definition.SourceBytes, "map-create", default)),
        (nameof(IForgeApplication.SaveDefinitionAsync), async () => await gateway.SaveDefinitionAsync(new DefinitionIdentity(WorkbenchHarness.ProductId, WorkbenchHarness.ProductVersion), definition.SourceBytes, digest, "map-save", default)),
        (nameof(IForgeApplication.ListAssetsAsync), async () => await gateway.ListAssetsAsync("capability", null, null, default)),
        (nameof(IForgeApplication.GetAssetAsync), async () => await gateway.GetAssetAsync(identity, default)),
        (nameof(IForgeApplication.GetCatalogSnapshotAsync), async () => await gateway.GetCatalogSnapshotAsync(default)),
        (nameof(IForgeApplication.ValidateDefinitionAsync), async () => await gateway.ValidateDefinitionAsync(definition, default)),
        (nameof(IForgeApplication.ResolveDefinitionAsync), async () => await gateway.ResolveDefinitionAsync(definition, "catalog-sha256-" + new string('0', 64), default)),
        (nameof(IForgeApplication.StartDerivationAsync), async () => await gateway.StartDerivationAsync(new DefinitionIdentity(WorkbenchHarness.ProductId, WorkbenchHarness.ProductVersion), digest, WorkbenchHarness.Target, "map-derive", default)),
        (nameof(IForgeApplication.CancelDerivationAsync), async () => await gateway.CancelDerivationAsync(OperationId.New(), default)),
        (nameof(IForgeApplication.GetOperationAsync), async () => await gateway.GetOperationAsync(OperationId.New(), default)),
        (nameof(IForgeApplication.ListDerivationOperationsAsync), async () => await gateway.ListDerivationOperationsAsync(null, null, 8, default)),
        (nameof(IForgeApplication.GetOperationEventsAsync), async () => await gateway.GetOperationEventsAsync(OperationKind.Derivation, OperationId.New().ToString(), 0, 8, default)),
        (nameof(IForgeApplication.GetBuildRecordAsync), async () => await gateway.GetBuildRecordAsync(new BuildRecordId("br-sha256-" + new string('0', 64)), default)),
        (nameof(IForgeApplication.LookupProvenanceAsync), async () => await gateway.LookupProvenanceAsync("br-sha256-" + new string('0', 64), default)),
        (nameof(IForgeApplication.ListOperationArtifactsAsync), async () => await gateway.ListOperationArtifactsAsync(OperationId.New(), null, null, default)),
        (nameof(IForgeApplication.GetCandidateAsync), async () => await gateway.GetCandidateAsync(new CandidateId("candidate-sha256-" + new string('0', 64)), default)),
        (nameof(IForgeApplication.PreviewManifestAsync), async () => await gateway.PreviewManifestAsync(new CandidateId("candidate-sha256-" + new string('0', 64)), default)),
        (nameof(IForgeApplication.PublishCandidateAsync), async () => await gateway.PublishCandidateAsync(new CandidateId("candidate-sha256-" + new string('0', 64)), "map-release", "map-publish", default)),
        (nameof(IForgeApplication.GetPublishOperationAsync), async () => await gateway.GetPublishOperationAsync(PublishOperationId.New(), default)),
        (nameof(IForgeApplication.ListPublishOperationsAsync), async () => await gateway.ListPublishOperationsAsync(null, null, null, null, null, 8, default)),
        (nameof(IForgeApplication.GetResolvedPlanViewAsync), async () => await gateway.GetResolvedPlanViewAsync(new BuildRecordId("br-sha256-" + new string('0', 64)), default)),
        (nameof(IForgeApplication.GetReleaseCapabilityIndexAsync), async () => await gateway.GetReleaseCapabilityIndexAsync(
            "catalog-sha256-" + new string('0', 64),
            new AssetIdentity("platform-release", "release-a", "1.0.0", new Sha256Digest(new string('0', 64))), default)),
        (nameof(IForgeApplication.ListDistributionsAsync), async () => await gateway.ListDistributionsAsync(null, null, default)),
        (nameof(IForgeApplication.ExportDistributionAsync), async () => await gateway.ExportDistributionAsync("map-release", new CandidateId("candidate-sha256-" + new string('0', 64)), Path.Combine(Path.GetTempPath(), "map-export"), "map-export", default))
    ];

    var apiMembers = typeof(IForgeApplication).GetMethods().Select(method => method.Name).ToHashSet(StringComparer.Ordinal);
    var gatewayMembers = typeof(IWorkbenchGateway).GetMethods().Select(method => method.Name).ToHashSet(StringComparer.Ordinal);
    Check.Equal(32, apiMembers.Count, "The Application contract must expose 26 established and six Product Assembly operations.");
    Check.Equal(32, cases.Length, "The formal Composer gateway must cover every Application operation.");
    Check.True(apiMembers.SetEquals(gatewayMembers), "The formal Workbench gateway and Application API method sets diverged.");

    foreach (var (expected, invoke) in cases)
    {
        recorder.Reset();
        await invoke();
        var calls = recorder.Calls;
        Check.Equal(1, calls.Count, $"Gateway.{expected} must make exactly one Application call (made {calls.Count}: {string.Join(",", calls)}).");
        Check.Equal(expected, calls[0], $"Gateway.{expected} called the wrong Application operation.");
    }
}

/// <summary>
/// A new session over a root that already holds a completed Operation must know nothing about it:
/// the Workbench never reconstructs history by scanning the Store. The assembly is also checked for
/// directory-enumeration APIs, which it must not use at all.
/// </summary>
static async Task NoHistoryScanAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    await harness.Controller.StartAsync();
    var terminal = await harness.RunDerivationAsync("history-seed");
    Check.Equal(DerivationState.Succeeded, terminal.State, "The seeding derivation must succeed.");

    // A fresh session over the same durable root.
    var session = new WorkbenchSession();
    var dispatcher = new RecordingDispatcher();
    var dashboard = new HomeDashboardViewModel(harness.Gateway, dispatcher, session);
    await dashboard.LoadAsync();
    Check.Equal(0, session.KnownOperations.Count, "A new session must not discover past Operations.");

    var pipeline = new PipelineViewModel(harness.Gateway, dispatcher, session);
    await pipeline.LoadAsync();
    Check.Equal(WorkbenchSurfaceState.Empty, pipeline.Status.State,
        "With no session-known Operation the pipeline must be Empty, not populated from a scan.");
    Check.Equal(0, pipeline.SessionOperations.Count, "The session ledger must stay empty.");

    // The user supplying an explicit id is the only other way in.
    var attached = new PipelineViewModel(harness.Gateway, dispatcher, session) { AttachText = terminal.OperationId.ToString() };
    await attached.AttachCommand.ExecuteAsync();
    Check.Equal(1, session.KnownOperations.Count, "An explicitly supplied Operation id must be remembered.");
    Check.Equal(terminal.OperationId, session.KnownOperations[0].OperationId, "The remembered Operation must be the one supplied.");
    Check.Equal("user-attach", session.KnownOperations[0].Source, "The ledger must record how the Operation became known.");

    // No enumeration API anywhere in the product assembly.
    string[] forbiddenMembers =
    [
        "EnumerateFiles", "GetFiles", "EnumerateDirectories", "GetDirectories", "EnumerateFileSystemEntries", "GetFileSystemEntries"
    ];
    using var stream = File.OpenRead(typeof(RenderGates).Assembly.Location);
    using var peReader = new PEReader(stream);
    var reader = peReader.GetMetadataReader();
    foreach (var handle in reader.MemberReferences)
    {
        var member = reader.GetMemberReference(handle);
        var name = reader.GetString(member.Name);
        if (!forbiddenMembers.Contains(name, StringComparer.Ordinal))
        {
            continue;
        }

        var parent = member.Parent;
        var owner = parent.Kind == HandleKind.TypeReference
            ? reader.GetString(reader.GetTypeReference((TypeReferenceHandle)parent).Name)
            : parent.Kind.ToString();
        Check.True(owner is not ("Directory" or "DirectoryInfo"),
            $"Workbench uses a directory-enumeration API ({owner}.{name}); history must never come from a scan.");
    }
}

// =================================================================================================
// State model / errors
// =================================================================================================

static Task StateModelAsync()
{
    Check.Equal(8, Enum.GetValues<WorkbenchSurfaceState>().Length, "Exactly eight presentation states.");

    // Read-only and disabled compose with any state; they are not states themselves.
    var conflict = new SurfaceStatus(WorkbenchSurfaceState.Conflict);
    var readOnlyConflict = conflict.With(isReadOnly: true);
    Check.Equal(WorkbenchSurfaceState.Conflict, readOnlyConflict.State, "Read-only must not change the state.");
    Check.True(readOnlyConflict.IsReadOnly, "Read-only modifier applied.");
    Check.True(!readOnlyConflict.AllowsDomainWrite, "Read-only must block domain writes.");
    Check.True(!new SurfaceStatus(WorkbenchSurfaceState.Ready, isDisabled: true).AllowsDomainWrite,
        "Disabled must block writes even when Ready.");

    Check.True(new SurfaceStatus(WorkbenchSurfaceState.Ready).AllowsDomainWrite, "Ready allows writes.");
    foreach (var state in Enum.GetValues<WorkbenchSurfaceState>().Where(value => value != WorkbenchSurfaceState.Ready))
    {
        Check.True(!new SurfaceStatus(state).AllowsDomainWrite, $"{state} must not permit a domain write.");
    }

    // Content visibility: only ExecutionError hides content outright.
    Check.True(!new SurfaceStatus(WorkbenchSurfaceState.ExecutionError).HasUsableContent, "Failed content is untrustworthy.");
    Check.True(new SurfaceStatus(WorkbenchSurfaceState.Conflict).HasUsableContent, "Conflict keeps content visible.");
    Check.True(new SurfaceStatus(WorkbenchSurfaceState.Stale).HasUsableContent, "Stale keeps content visible.");
    Check.True(new SurfaceStatus(WorkbenchSurfaceState.Offline).HasUsableContent, "Offline keeps last-known content visible.");

    return Task.CompletedTask;
}

/// <summary>
/// Error vs warning comes from the contract Severity field alone. A warning whose MESSAGE reads
/// like an error must not push the surface into ValidationError, and an error whose message reads
/// benign must.
/// </summary>
static Task SeverityAsync()
{
    var warningWithScaryText = new ValidationFinding("rule.a", "/x", "ERROR: 严重错误，构建将失败", ValidationSeverity.Warning);
    var errorWithBenignText = new ValidationFinding("rule.b", "/y", "note: looks harmless", ValidationSeverity.Error);

    var warningOnly = WorkbenchErrorPresenter.ToValidationStatus([warningWithScaryText]);
    Check.Equal(WorkbenchSurfaceState.Ready, warningOnly.State, "Warning-only findings must not block the surface.");
    Check.Equal(1, warningOnly.Errors.Count, "The warning must still be surfaced.");
    Check.Equal(UiSeverity.Warning, warningOnly.Errors[0].Severity, "Severity must come from the field, not the text.");

    var withError = WorkbenchErrorPresenter.ToValidationStatus([warningWithScaryText, errorWithBenignText]);
    Check.Equal(WorkbenchSurfaceState.ValidationError, withError.State, "Any error-severity finding blocks the surface.");
    Check.Equal(2, withError.Errors.Count, "Validation must not short-circuit on the first finding.");
    Check.Equal(UiSeverity.Error, withError.Errors[1].Severity, "The error finding keeps error severity.");

    var undefined = new ValidationFinding("rule.c", "/z", "unknown severity", (ValidationSeverity)9999);
    Check.Equal(WorkbenchSurfaceState.ValidationError, WorkbenchErrorPresenter.ToValidationStatus([undefined]).State,
        "An undefined severity must degrade conservatively to error, never to warning.");

    Check.Equal(WorkbenchSurfaceState.Ready, WorkbenchErrorPresenter.ToValidationStatus([]).State, "No findings means Ready.");
    return Task.CompletedTask;
}

static Task UnknownErrorAsync()
{
    var future = new PepError(
        "PEP.FUTURE.UNSEEN_CODE",
        (PepErrorCategory)9999,
        "F-UNKNOWN",
        "future.rule",
        "Some message that must NOT be parsed for a business branch.",
        (PepRetryability)9999,
        []);

    Check.Equal(WorkbenchSurfaceState.ExecutionError, WorkbenchErrorPresenter.MapState(future),
        "An unknown category must degrade to ExecutionError.");
    Check.Equal(WorkbenchRetryAffordance.None, WorkbenchErrorPresenter.MapRetry(future),
        "An unknown retryability must offer no retry.");

    var status = WorkbenchErrorPresenter.ToStatus(future);
    Check.Equal(1, status.Errors.Count, "The unknown error is still surfaced.");
    Check.Equal("PEP.FUTURE.UNSEEN_CODE", status.Errors[0].Code, "The raw code stays visible verbatim.");
    Check.Equal(future.Message, status.Errors[0].Message, "The message is passed through unchanged.");

    // Every code in the real registry must map without throwing, and never invent a retry.
    var registryPath = Path.Combine(WorkbenchHarness.RepositoryRoot, "pep-dotnet", "contracts", "registries", "error-registry.json");
    Check.True(File.Exists(registryPath), "NOT_VERIFIED: error-registry.json was not found.");
    using var document = JsonDocument.Parse(File.ReadAllBytes(registryPath));
    var entries = document.RootElement.GetProperty("errors").EnumerateArray().ToArray();
    Check.True(entries.Length > 0, "The registry must not be empty.");

    foreach (var entry in entries)
    {
        var code = entry.GetProperty("code").GetString()!;
        var category = ParseCategory(entry.GetProperty("category").GetString()!);
        var retryability = ParseRetryability(entry.GetProperty("retryability").GetString()!);
        var error = new PepError(code, category, entry.GetProperty("owner_module").GetString()!, code, "message", retryability, []);

        Check.True(Enum.IsDefined(WorkbenchErrorPresenter.MapState(error)), $"{code} must map to a defined state.");
        Check.True(Enum.IsDefined(WorkbenchErrorPresenter.MapRetry(error)), $"{code} must map to a defined retry affordance.");
        if (retryability == PepRetryability.Never)
        {
            Check.Equal(WorkbenchRetryAffordance.None, WorkbenchErrorPresenter.MapRetry(error),
                $"{code} is retryability=never; no retry may be offered.");
        }

        Check.Equal(code, WorkbenchErrorPresenter.ToLine(error).Code, $"{code} must be displayed verbatim.");
    }

    return Task.CompletedTask;
}

static Task RetryProjectionAsync()
{
    Check.Equal(WorkbenchRetryAffordance.None,
        WorkbenchErrorPresenter.MapRetry(Errors.Make("X", PepErrorCategory.Integrity, PepRetryability.Never)), "never -> None");
    Check.Equal(WorkbenchRetryAffordance.RetrySameRequest,
        WorkbenchErrorPresenter.MapRetry(Errors.Make("X", PepErrorCategory.Internal, PepRetryability.SameRequest)), "same_request -> retry");
    Check.Equal(WorkbenchRetryAffordance.StartNewOperation,
        WorkbenchErrorPresenter.MapRetry(Errors.Make("X", PepErrorCategory.Execution, PepRetryability.NewOperation)), "new_operation -> new operation");
    Check.Equal(WorkbenchRetryAffordance.ReloadThenRetry,
        WorkbenchErrorPresenter.MapRetry(Errors.Make("X", PepErrorCategory.Concurrency, PepRetryability.AfterExternalChange)), "after_external_change -> reload");

    // The affordance follows retryability even when the CATEGORY would suggest otherwise.
    Check.Equal(WorkbenchRetryAffordance.None,
        WorkbenchErrorPresenter.MapRetry(Errors.Make("X", PepErrorCategory.Execution, PepRetryability.Never)),
        "An execution failure marked never-retryable must not offer a retry.");

    return Task.CompletedTask;
}

static async Task OfflineAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    var availability = new SwitchableAvailability();
    var gateway = new WorkbenchForgeGateway(harness.Controller.Application, availability, actor: "offline");

    var online = await gateway.ListDefinitionsAsync(null, null, default);
    Check.True(online.IsCompleted, "While available the gateway completes normally.");

    availability.IsAvailable = false;
    var offline = await gateway.ListDefinitionsAsync(null, null, default);
    Check.Equal(GatewayOutcome.Offline, offline.Outcome, "An unavailable host yields Offline.");
    Check.True(offline.Error is null, "Offline is a lifecycle fact, not a contract error.");

    var page = new ProbePageViewModel(gateway, new RecordingDispatcher(), (_, _) =>
        Task.FromResult(WorkbenchErrorPresenter.OfflineStatus()));
    await page.LoadAsync();
    Check.Equal(WorkbenchSurfaceState.Offline, page.Status.State, "The offline projection reaches the surface.");
    Check.True(page.Status.HasUsableContent, "Offline keeps last-known content visible.");
    Check.True(!page.Status.AllowsDomainWrite, "Offline must forbid domain writes.");
}

// =================================================================================================
// Analysis / staleness / conflicts
// =================================================================================================

static async Task StaleAnalysisAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    var recorder = new RecordingForgeApplication(harness.Controller.Application);
    var gateway = new WorkbenchForgeGateway(recorder, harness.Controller, actor: "stale");
    var session = new WorkbenchSession();
    var designer = new ProductDesignerViewModel(gateway, new RecordingDispatcher(), session);
    designer.SelectDefinition(WorkbenchHarness.ProductId, WorkbenchHarness.ProductVersion);

    await designer.LoadAsync();
    Check.Equal(WorkbenchSurfaceState.Ready, designer.Status.State, "A successful open is Ready.");

    await designer.ValidateCommand.ExecuteAsync();
    await designer.ResolveCommand.ExecuteAsync();
    Check.True(designer.Validation is not null, "Validation produced a result.");
    Check.True(session.LastResolution is not null, "Resolution produced a result.");
    Check.True(!designer.IsValidationStale, "A fresh analysis is not stale.");
    Check.True(!designer.IsResolutionStale, "A fresh resolution is not stale.");

    // Edit + conditional save produces a new revision through the public API.
    var source = JsonNode.Parse(designer.SourceText)!.AsObject();
    source["identity"]!.AsObject()["display_name"] = "Renamed after analysis";
    designer.SourceText = source.ToJsonString();
    Check.True(designer.IsDirty, "The editor reports unsaved changes.");
    Check.True(!designer.ValidateCommand.CanExecute(null), "Analysis is disabled while local edits are unsaved.");

    recorder.Reset();
    await designer.SaveCommand.ExecuteAsync();

    Check.True(designer.IsValidationStale, "After a new revision the prior validation must be stale.");
    Check.True(designer.IsResolutionStale, "After a new revision the prior resolution must be stale.");
    Check.True(designer.Validation is not null, "A stale analysis stays visible rather than being dropped.");

    var calls = recorder.Calls;
    Check.Equal(0, calls.Count(call => call == nameof(IForgeApplication.ValidateDefinitionAsync)),
        "Saving must not silently re-run validation.");
    Check.Equal(0, calls.Count(call => call == nameof(IForgeApplication.ResolveDefinitionAsync)),
        "Saving must not silently re-run resolution.");
    Check.True(calls.Contains(nameof(IForgeApplication.SaveDefinitionAsync)), "The save went through the public API.");
    Check.True(calls.Contains(nameof(IForgeApplication.OpenDefinitionAsync)), "The page reopened through the public API.");
}

/// <summary>
/// A resolve bound to a stale Catalog Snapshot must present as Stale — and the page must NOT
/// silently fetch the current snapshot and retry.
/// </summary>
static async Task SnapshotMismatchAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    var definition = await harness.OpenDefinitionAsync();

    var rejected = await harness.Gateway.ResolveDefinitionAsync(definition, "catalog-sha256-" + new string('0', 64), default);
    Check.True(rejected.IsRejected, "A snapshot mismatch must be rejected, not silently accepted.");
    Check.Equal("PEP.RESOLVER.INPUT_INTEGRITY", rejected.Error!.Code, "The stable code identifies the mismatch.");
    Check.Equal(WorkbenchSurfaceState.Stale, WorkbenchErrorPresenter.MapState(rejected.Error),
        "A Catalog Snapshot mismatch presents as Stale, never as an implicit upgrade to current.");
    Check.Equal(WorkbenchRetryAffordance.ReloadThenRetry, WorkbenchErrorPresenter.MapRetry(rejected.Error),
        "The user must reload inputs before retrying.");

    var recorder = new RecordingForgeApplication(harness.Controller.Application);
    var gateway = new WorkbenchForgeGateway(recorder, harness.Controller, actor: "snapshot");
    var designer = new ProductDesignerViewModel(gateway, new RecordingDispatcher(), new WorkbenchSession());
    designer.SelectDefinition(WorkbenchHarness.ProductId, WorkbenchHarness.ProductVersion);
    await designer.LoadAsync();

    recorder.Reset();
    await designer.ResolveCommand.ExecuteAsync();
    Check.Equal(1, recorder.Calls.Count(call => call == nameof(IForgeApplication.ResolveDefinitionAsync)),
        "One resolve command performs exactly one resolve call — never a retry loop.");
    Check.Equal(0, recorder.Calls.Count(call => call == nameof(IForgeApplication.GetCatalogSnapshotAsync)),
        "Resolving must not implicitly refetch the Catalog Snapshot behind the user's back.");
}

static async Task MinimalConflictSetAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();

    // A definition rooted on a capability that exists in the Catalog but not in the Release.
    var source = JsonNode.Parse(File.ReadAllBytes(WorkbenchHarness.DefinitionFixturePath))!.AsObject();
    source["identity"]!.AsObject()["product_version"] = "0.3.0";
    source["capabilities"]!.AsArray().Add("cap.synthetic.sample0000");
    var created = await harness.Gateway.CreateDefinitionAsync(
        Encoding.UTF8.GetBytes(source.ToJsonString()), "conflict-definition", default);
    Check.True(created.IsCompleted, "The conflicting definition was created: " + created.Error?.Message);

    var opened = await harness.Gateway.OpenDefinitionAsync(WorkbenchHarness.ProductId, "0.3.0", default);
    var snapshot = await harness.Gateway.GetCatalogSnapshotAsync(default);
    var resolution = await harness.Gateway.ResolveDefinitionAsync(opened.Value!, snapshot.Value!.SnapshotId, default);
    Check.True(resolution.IsCompleted, "An unsatisfiable input is a completed result carrying a conflict set.");
    Check.True(resolution.Value!.Plan is null, "No plan is produced for an unsatisfiable input.");
    Check.True(resolution.Value.MinimalConflictSet.Count > 0, "The Resolver returned a non-empty conflict set.");

    var session = new WorkbenchSession
    {
        CurrentDefinition = opened.Value,
        LastResolution = resolution.Value,
        LastResolutionCatalogSnapshotId = snapshot.Value.SnapshotId
    };
    var viewer = new DependencyConflictViewModel(harness.Gateway, new RecordingDispatcher(), session);
    await viewer.LoadAsync();

    Check.Equal(WorkbenchSurfaceState.Conflict, viewer.Status.State, "A non-empty conflict set puts the page in Conflict.");
    Check.True(viewer.Conflicts.SequenceEqual(resolution.Value.MinimalConflictSet, StringComparer.Ordinal),
        "The viewer must show exactly the Resolver's conflict set, verbatim and in order.");
    Check.Equal(0, viewer.Closure.Count, "No plan closure is shown for an unsatisfiable input.");

    // Determinism: the same input resolves to the same set.
    var again = await harness.Gateway.ResolveDefinitionAsync(opened.Value!, snapshot.Value.SnapshotId, default);
    Check.True(again.Value!.MinimalConflictSet.SequenceEqual(resolution.Value.MinimalConflictSet, StringComparer.Ordinal),
        "The conflict set must be stable across identical resolves.");
}

// =================================================================================================
// Async / lifecycle
// =================================================================================================

/// <summary>
/// Three overlapping loads where an OLDER load is still inside the install window when a NEWER one
/// starts, completing out of order. Only the newest generation may publish.
/// </summary>
static async Task OverlappingLoadsAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    using var enteredWindow = new ManualResetEventSlim(false);
    using var releaseWindow = new ManualResetEventSlim(false);

    var gates = new[]
    {
        new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously),
        new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously),
        new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously)
    };

    var page = new ProbePageViewModel(harness.Gateway, new RecordingDispatcher(), (call, token) =>
    {
        if (call == 1)
        {
            // Runs when a later load cancels load 1's source, holding that load inside the window.
            token.Register(() =>
            {
                enteredWindow.Set();
                releaseWindow.Wait(TimeSpan.FromSeconds(5));
            });
        }

        return gates[call - 1].Task;
    });

    var load1 = page.LoadAsync();
    Check.Equal(1, page.CallCount, "Load 1 reached LoadCoreAsync.");

    var load2 = Task.Run(() => page.LoadAsync());
    Check.True(enteredWindow.Wait(TimeSpan.FromSeconds(5)), "Load 2 must reach the install window.");
    Check.Equal(1, page.CallCount, "Load 2 is still in the window and has not reached LoadCoreAsync.");

    var load3 = page.LoadAsync();
    Check.Equal(2, page.CallCount, "Load 3 reached LoadCoreAsync while load 2 was still parked.");

    releaseWindow.Set();
    Check.True(SpinWait.SpinUntil(() => page.CallCount == 3, TimeSpan.FromSeconds(5)),
        "Load 2 must resume and reach LoadCoreAsync.");

    // Out-of-order completion: the newest request settles first, the older ones after.
    gates[1].SetResult(new SurfaceStatus(WorkbenchSurfaceState.Ready, "load-3"));
    await load3;
    gates[2].SetResult(new SurfaceStatus(WorkbenchSurfaceState.Conflict, "load-2"));
    await load2;
    gates[0].SetResult(new SurfaceStatus(WorkbenchSurfaceState.Stale, "load-1"));
    await load1;

    Check.Equal("load-3", page.Status.Headline, "Only the newest load may publish the final status.");
    Check.Equal(WorkbenchSurfaceState.Ready, page.Status.State, "A stale result must not repaint the page.");
    Check.True(load1.IsCompletedSuccessfully && load2.IsCompletedSuccessfully && load3.IsCompletedSuccessfully,
        "Superseded loads must unwind cleanly.");

    // A superseded load that FAULTS must not repaint either.
    var older = new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
    var newer = new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
    var faultPage = new ProbePageViewModel(harness.Gateway, new RecordingDispatcher(),
        (call, _) => call == 1 ? older.Task : newer.Task);

    var first = faultPage.LoadAsync();
    var second = faultPage.LoadAsync();
    newer.SetResult(new SurfaceStatus(WorkbenchSurfaceState.Ready, "winner"));
    await second;
    older.SetException(new InvalidOperationException("stale load blew up"));
    await first;

    Check.Equal("winner", faultPage.Status.Headline, "A superseded fault must not repaint the page.");
    Check.True(first.IsCompletedSuccessfully, "The fault is absorbed, not rethrown to the caller.");
}

/// <summary>
/// A load's result is queued on the dispatcher, a NEWER load then publishes, and only afterwards
/// does the older callback run. The real WPF dispatcher always lands later, so this is the ordering
/// production actually sees.
/// </summary>
static async Task StaleDispatcherCallbackAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    var dispatcher = new QueuedDispatcher();
    var older = new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
    var newer = new TaskCompletionSource<SurfaceStatus>(TaskCreationOptions.RunContinuationsAsynchronously);

    var page = new ProbePageViewModel(harness.Gateway, dispatcher, (call, _) => call == 1 ? older.Task : newer.Task);

    var load1 = page.LoadAsync();
    older.SetResult(new SurfaceStatus(WorkbenchSurfaceState.Conflict, "stale-load-1"));
    await load1;

    var load2 = page.LoadAsync();
    newer.SetResult(new SurfaceStatus(WorkbenchSurfaceState.Ready, "winner-load-2"));
    await load2;

    Check.Equal(4, dispatcher.Count, "Two loads queued a Loading callback and a result callback each.");
    Check.Equal(WorkbenchSurfaceState.Loading, page.Status.State, "No callback has run yet, so the page is untouched.");

    dispatcher.Run(2);
    dispatcher.Run(3);
    Check.Equal("winner-load-2", page.Status.Headline, "The newest generation published.");

    dispatcher.RunAllRemaining();
    Check.Equal("winner-load-2", page.Status.Headline, "A stale queued callback must not repaint the page.");
    Check.Equal(WorkbenchSurfaceState.Ready, page.Status.State, "A stale queued Loading must not reset the state.");
    Check.Equal(0, dispatcher.PendingCount, "Every queued callback ran.");
}

static async Task MarshallingAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    var dispatcher = new AlwaysOffThreadDispatcher();
    var designer = new ProductDesignerViewModel(harness.Gateway, dispatcher, new WorkbenchSession());
    designer.SelectDefinition(WorkbenchHarness.ProductId, WorkbenchHarness.ProductVersion);

    await designer.LoadAsync();
    await designer.ValidateCommand.ExecuteAsync();

    Check.True(dispatcher.PostedCount > 0, "State changes were marshalled rather than written directly.");
    Check.Equal(WorkbenchSurfaceState.Ready, designer.Status.State, "Marshalled writes still land.");
}

static async Task HostRestartAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    await harness.Controller.StartAsync();
    await harness.Controller.StopAsync();
    Check.True(!harness.Controller.IsProcessorRunning, "The processor is stopped.");
    Check.True(harness.Controller.IsAvailable, "A stopped host is still available for queries and acceptance.");

    await harness.Controller.StartAsync();
    Check.True(harness.Controller.IsProcessorRunning, "The processor restarted.");

    var terminal = await harness.RunDerivationAsync("post-restart");
    Check.Equal(DerivationState.Succeeded, terminal.State,
        $"Work accepted after a restart must reach a terminal state through the processor alone (got {terminal.State}).");

    // The Workbench keeps submitting and observing after the restart.
    var session = new WorkbenchSession();
    var pipeline = new PipelineViewModel(harness.Gateway, new RecordingDispatcher(), session)
    {
        AttachText = terminal.OperationId.ToString()
    };
    await pipeline.AttachCommand.ExecuteAsync();
    Check.True(SpinWait.SpinUntil(() => pipeline.IsTerminal, TimeSpan.FromSeconds(30)),
        "The reattached page observes the terminal Operation.");
}

static async Task PipelineStartActivationAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    var session = new WorkbenchSession();
    var pipeline = new PipelineViewModel(harness.Gateway, new RecordingDispatcher(), session);

    Check.True(!pipeline.CanStart && !pipeline.StartCommand.CanExecute(null),
        "A Pipeline without an open Definition must not offer derivation.");

    session.CurrentDefinition = await harness.OpenDefinitionAsync();
    Check.True(pipeline.CanStart && pipeline.StartCommand.CanExecute(null),
        "Opening a Definition must activate the already-created Pipeline command without rebuilding the page.");

    session.CurrentDefinition = null;
    Check.True(!pipeline.CanStart && !pipeline.StartCommand.CanExecute(null),
        "Closing the Definition must deactivate the same command again.");
}

// =================================================================================================
// Pipeline / publish
// =================================================================================================

static Task NineStagesAsync()
{
    var rows = PipelineStageRows.Create();
    var contractStages = Enum.GetValues<DerivationStage>();

    Check.Equal(9, contractStages.Length, "The contract defines nine derivation stages.");
    Check.Equal(9, rows.Count, "The timeline shows one row per contract stage.");
    Check.Equal(9, rows.Select(row => row.Stage).Distinct().Count(), "No stage appears twice.");

    foreach (var stage in contractStages)
    {
        Check.Equal(1, rows.Count(row => row.Stage == stage), $"Stage {stage} must have exactly one row.");
    }

    for (var index = 0; index < rows.Count; index++)
    {
        Check.Equal(contractStages[index], rows[index].Stage, "Rows follow contract stage order.");
        Check.Equal(index + 1, rows[index].Ordinal, "Row ordinals are 1..9 in order.");
    }

    // Mechanical projection: earlier stages passed, current carries the state, later not run.
    PipelineStageRows.Apply(rows, DerivationState.Running, DerivationStage.Package);
    Check.Equal(StageRowOutcome.Passed, rows[0].Outcome, "Stages before the current one are passed.");
    Check.Equal(StageRowOutcome.Running, rows[6].Outcome, "The current stage is running.");
    Check.Equal(StageRowOutcome.NotRun, rows[8].Outcome, "Later stages have not run.");

    PipelineStageRows.Apply(rows, DerivationState.Succeeded, DerivationStage.FinalizeRecord);
    Check.True(rows.All(row => row.Outcome == StageRowOutcome.Passed), "A succeeded derivation passes every stage.");

    PipelineStageRows.Apply(rows, DerivationState.Failed, DerivationStage.Build);
    Check.Equal(StageRowOutcome.Failed, rows[4].Outcome, "A failure marks the stage it failed on.");
    Check.Equal(StageRowOutcome.NotRun, rows[5].Outcome, "Stages after a failure did not run.");

    return Task.CompletedTask;
}

static async Task CancelRequestAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    var definition = await harness.OpenDefinitionAsync();
    var accepted = await harness.Gateway.StartDerivationAsync(
        new DefinitionIdentity(WorkbenchHarness.ProductId, WorkbenchHarness.ProductVersion),
        definition.Summary.SourceRevision,
        WorkbenchHarness.Target,
        idempotencyKey: "cancel-request-operation",
        CancellationToken.None);
    var operation = accepted.Value ?? throw new InvalidOperationException("The derivation was not accepted.");

    // The processor is deliberately not started: the queued operation cannot race to a terminal
    // state, so this proves the Workbench request reaches the Pipeline cancellation path.
    var first = await harness.Gateway.CancelDerivationAsync(operation.OperationId, CancellationToken.None);
    var replay = await harness.Gateway.CancelDerivationAsync(operation.OperationId, CancellationToken.None);

    Check.True(first.IsAccepted && first.Value is { CancelRequested: true },
        $"Cancellation must be durably accepted (outcome={first.Outcome}, code={first.Error?.Code}, rule={first.Error?.RuleId}).");
    Check.True(replay.IsAccepted && replay.Value is not null, "The same logical cancellation must be replayable.");
    Check.Equal(first.Value, replay.Value, "Repeated Workbench cancellation converges on the first persisted response.");
}

static async Task EventDedupAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    await harness.Controller.StartAsync();
    var terminal = await harness.RunDerivationAsync("event-dedup");
    var expected = await ReadCompleteEventStreamAsync(harness.Gateway, terminal);

    var session = new WorkbenchSession();
    var pipeline = new PipelineViewModel(harness.Gateway, new RecordingDispatcher(), session)
    {
        AttachText = terminal.OperationId.ToString()
    };
    await pipeline.AttachCommand.ExecuteAsync();
    WaitForEventDrain(pipeline, expected, "The page drained the complete terminal event stream.");

    var appliedBefore = pipeline.AppliedEventCount;
    var sequenceBefore = pipeline.LastSequence;
    var logBefore = pipeline.Log.Count;

    // At-least-once delivery: re-read the whole stream from the beginning.
    foreach (var operationEvent in expected)
    {
        pipeline.ApplyEvent(operationEvent);
    }

    Check.Equal(appliedBefore, pipeline.AppliedEventCount, "Re-read events are de-duplicated on event id.");
    Check.Equal(sequenceBefore, pipeline.LastSequence, "The cursor is monotonic.");
    Check.Equal(logBefore, pipeline.Log.Count, "A replay must not duplicate log lines.");

    var sequences = expected.Select(item => item.Sequence).ToArray();
    for (var index = 1; index < sequences.Length; index++)
    {
        Check.True(sequences[index] > sequences[index - 1], "Sequences increase strictly.");
    }
}

static async Task ReattachEventIsolationAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    await harness.Controller.StartAsync();
    var first = await harness.RunDerivationAsync("reattach-first");
    var second = await harness.RunDerivationAsync("reattach-second");

    var firstEvents = await ReadCompleteEventStreamAsync(harness.Gateway, first);
    var secondEvents = await ReadCompleteEventStreamAsync(harness.Gateway, second);

    var pipeline = new PipelineViewModel(harness.Gateway, new RecordingDispatcher(), new WorkbenchSession())
    {
        AttachText = first.OperationId.ToString()
    };
    await pipeline.AttachCommand.ExecuteAsync();
    var firstGeneration = pipeline.AttachGeneration;
    WaitForEventDrain(pipeline, firstEvents, "The first operation event stream was attached.");

    pipeline.AttachText = second.OperationId.ToString();
    await pipeline.AttachCommand.ExecuteAsync();
    var secondGeneration = pipeline.AttachGeneration;
    WaitForEventDrain(pipeline, secondEvents, "The second operation event stream was attached.");

    var sequenceBefore = pipeline.LastSequence;
    var appliedBefore = pipeline.AppliedEventCount;
    var logBefore = pipeline.Log.Count;
    var delayed = firstEvents[^1] with
    {
        EventId = EventId.New(),
        Sequence = checked(sequenceBefore + 100)
    };

    pipeline.ApplyEvent(firstGeneration, delayed);

    Check.True(secondGeneration > firstGeneration, "The second attach owns a newer generation.");
    Check.Equal(sequenceBefore, pipeline.LastSequence, "A delayed old event cannot advance the new operation cursor.");
    Check.Equal(appliedBefore, pipeline.AppliedEventCount, "A delayed old event cannot consume a dedup identity.");
    Check.Equal(logBefore, pipeline.Log.Count, "A delayed old event cannot repaint the new operation log.");
}

static void WaitForEventDrain(PipelineViewModel pipeline, IReadOnlyList<OperationEvent> expected, string message)
{
    var expectedCount = expected.Select(item => item.EventId).Distinct().Count();
    var expectedSequence = expected.Count == 0 ? 0 : expected.Max(item => item.Sequence);
    Check.True(SpinWait.SpinUntil(
            () => pipeline.IsTerminal &&
                  pipeline.AppliedEventCount == expectedCount &&
                  pipeline.LastSequence == expectedSequence &&
                  pipeline.Log.Count == expectedCount,
            TimeSpan.FromSeconds(30)),
        $"{message} expected count={expectedCount}, sequence={expectedSequence}; " +
        $"got count={pipeline.AppliedEventCount}, sequence={pipeline.LastSequence}, log={pipeline.Log.Count}.");
}

static async Task<IReadOnlyList<OperationEvent>> ReadCompleteEventStreamAsync(
    IWorkbenchGateway gateway,
    DerivationOperationSnapshot terminal)
{
    var terminalSequence = checked(terminal.NextEventSequence - 1);
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    while (true)
    {
        var response = await gateway.GetOperationEventsAsync(
            OperationKind.Derivation,
            terminal.OperationId.ToString(),
            afterSequence: 0,
            pageSize: 256,
            timeout.Token);
        var items = response.Value?.Items;
        if (items is { Count: > 0 } && items[^1].Sequence == terminalSequence)
        {
            return items;
        }

        await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
    }
}

static async Task NoAutoPublishAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    await harness.Controller.StartAsync();

    var recorder = new RecordingForgeApplication(harness.Controller.Application);
    var gateway = new WorkbenchForgeGateway(recorder, harness.Controller, actor: "no-auto-publish");
    var session = new WorkbenchSession();
    var dispatcher = new RecordingDispatcher();

    var designer = new ProductDesignerViewModel(gateway, dispatcher, session);
    designer.SelectDefinition(WorkbenchHarness.ProductId, WorkbenchHarness.ProductVersion);
    await designer.LoadAsync();

    var pipeline = new PipelineViewModel(gateway, dispatcher, session);
    recorder.Reset();
    await pipeline.StartCommand.ExecuteAsync();
    Check.True(pipeline.AttachedOperationId is not null, "The derivation was accepted and attached.");
    Check.True(!pipeline.IsTerminal, "accepted is not a terminal state.");

    Check.True(SpinWait.SpinUntil(() => pipeline.IsTerminal, TimeSpan.FromSeconds(60)),
        "The derivation reached a terminal state.");
    Check.Equal(DerivationState.Succeeded, pipeline.State, "The derivation succeeded.");
    Check.True(SpinWait.SpinUntil(() => !string.IsNullOrEmpty(pipeline.CandidateIdText), TimeSpan.FromSeconds(10)),
        "The terminal Record and its sealed Candidate become visible after the Operation reaches success.");

    // Give any (illegitimate) follow-up call a chance to appear before asserting.
    await Task.Delay(TimeSpan.FromMilliseconds(300));

    Check.Equal(0, recorder.Calls.Count(call => call == nameof(IForgeApplication.PublishCandidateAsync)),
        "A successful build must never publish by itself.");

    var distributions = await harness.Gateway.ListDistributionsAsync(null, null, default);
    Check.Equal(0, distributions.Value!.Items.Count, "No Release binding may exist without an explicit publish.");
}

static async Task LocalRunBeforePublishAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    await harness.Controller.StartAsync();
    var terminal = await harness.RunDerivationAsync("local-run-before-publish");
    Check.Equal(DerivationState.Succeeded, terminal.State, "The Candidate source derivation succeeded.");

    var record = await harness.Gateway.GetBuildRecordAsync(terminal.BuildRecordId, default);
    var candidateId = record.Value!.Candidate!.CandidateId;
    var packaging = new PackagingPublishingViewModel(
        harness.Gateway,
        new RecordingDispatcher(),
        new WorkbenchSession(),
        harness.Controller);
    packaging.PrefillCandidate(candidateId.Value);
    await packaging.InspectCommand.ExecuteAsync();
    Check.True(packaging.StartLocalRunCommand.CanExecute(null), "An inspected sealed Candidate can be run locally.");

    Check.Equal(0, (await harness.Gateway.ListDistributionsAsync(null, null, default)).Value!.Items.Count,
        "No Release binding exists before local run.");
    await packaging.StartLocalRunCommand.ExecuteAsync();

    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    LocalRunSessionSnapshot observed;
    while (true)
    {
        var current = packaging.LocalRun
            ?? throw new InvalidOperationException("The Workbench did not expose the local-run session.");
        observed = await harness.Controller.GetLocalRunAsync(current.SessionId, timeout.Token)
            ?? throw new InvalidOperationException("The Host forgot the local-run session.");
        if (observed.State == LocalRunState.Running &&
            observed.Logs.Any(line => line.Text == "MOCK_CAMERA_VIEWER_READY"))
        {
            break;
        }
        await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
    }

    Check.Equal(candidateId, observed.CandidateId, "The child process runs the exact inspected Candidate.");
    Check.True(observed.ProcessId is > 0, "A real independent child-process PID is observable.");
    Check.True(Directory.Exists(observed.WorkspacePath), "The verified Candidate was materialized into a managed run workspace.");
    Check.True(!File.Exists(Path.Combine(observed.WorkspacePath, "publication-binding.json")),
        "Local run must not forge an export/publication sidecar.");
    Check.Equal(0, (await harness.Gateway.ListDistributionsAsync(null, null, default)).Value!.Items.Count,
        "Running locally must not publish the Candidate.");

    await packaging.StopLocalRunCommand.ExecuteAsync();
    var stopped = await harness.Controller.GetLocalRunAsync(observed.SessionId, timeout.Token)
        ?? throw new InvalidOperationException("The stopped session disappeared.");
    Check.Equal(LocalRunState.Stopped, stopped.State, "Explicit stop reaches the cooperative stopped state.");
    Check.Equal(0, stopped.ExitCode, "The child product exits cleanly after explicit stop.");
    Check.True(stopped.Logs.Any(line => line.Text == "MOCK_CAMERA_VIEWER_STOPPED"),
        "The child product acknowledged the fixed cooperative stop command.");
    var replay = await harness.Controller.StopLocalRunAsync(observed.SessionId, timeout.Token);
    Check.Equal(stopped.SessionId, replay!.SessionId, "Repeated stop keeps the same session identity.");
    Check.Equal(stopped.State, replay.State, "Repeated stop keeps the same terminal state.");
    Check.Equal(stopped.ExitCode, replay.ExitCode, "Repeated stop keeps the same exit code.");

    var accepted = await harness.Gateway.PublishCandidateAsync(candidateId, "local-run-release", "local-run-publish", default);
    var published = await harness.Gateway.GetPublishOperationAsync(accepted.Value!.OperationId, default);
    Check.Equal(candidateId, published.Value!.CommittedBinding!.CandidateId,
        "A later explicit Publish binds the same Candidate that was locally run.");
}

static async Task TamperedLocalRunAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    await harness.Controller.StartAsync();
    var terminal = await harness.RunDerivationAsync("local-run-tamper");
    var record = await harness.Gateway.GetBuildRecordAsync(terminal.BuildRecordId, default);
    var candidateId = record.Value!.Candidate!.CandidateId;

    var stored = Directory.EnumerateFiles(
        Path.Combine(harness.Root, "candidates"),
        "distribution.bin",
        SearchOption.AllDirectories).Single();
    var bytes = await File.ReadAllBytesAsync(stored);
    bytes[^1] ^= 0x01;
    await File.WriteAllBytesAsync(stored, bytes);

    try
    {
        _ = await harness.Controller.StartLocalRunAsync(candidateId, default);
        throw new InvalidOperationException("A tampered sealed Candidate started a child process.");
    }
    catch (LocalRunException exception)
    {
        Check.Equal("PEP.LOCAL_RUN.CANDIDATE_UNAVAILABLE", exception.Code,
            "Store-level Candidate integrity failure is preserved as a fail-closed local-run rejection.");
    }

    var localRoot = Path.Combine(harness.Root, "local-runs");
    Check.True(!Directory.Exists(localRoot) || !Directory.EnumerateFiles(localRoot, "mock-camera-viewer.exe", SearchOption.AllDirectories).Any(),
        "No child-product executable is materialized after Candidate integrity failure.");
}

static async Task ExplicitPublishAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    await harness.Controller.StartAsync();
    var terminal = await harness.RunDerivationAsync("explicit-publish");
    var record = await harness.Gateway.GetBuildRecordAsync(terminal.BuildRecordId, default);
    var candidateId = record.Value!.Candidate!.CandidateId;

    var recorder = new RecordingForgeApplication(harness.Controller.Application);
    var gateway = new WorkbenchForgeGateway(recorder, harness.Controller, actor: "explicit-publish");
    var packaging = new PackagingPublishingViewModel(gateway, new RecordingDispatcher(), new WorkbenchSession());

    packaging.PrefillCandidate(candidateId.Value);
    recorder.Reset();
    await packaging.InspectCommand.ExecuteAsync();
    Check.True(packaging.Candidate is not null, "Inspecting the Candidate succeeded.");
    Check.True(!string.IsNullOrEmpty(packaging.ManifestPreview), "Previewing the Manifest succeeded.");
    Check.Equal(0, recorder.Calls.Count(call => call == nameof(IForgeApplication.PublishCandidateAsync)),
        "Inspecting and previewing must never publish.");

    // Publish requires an explicit release key AND the explicit command.
    Check.True(!packaging.PublishCommand.CanExecute(null), "Publish stays unavailable without a release key.");
    packaging.ReleaseKey = "explicit-release";
    Check.True(packaging.PublishCommand.CanExecute(null), "Publish becomes available once the user supplies a key.");

    recorder.Reset();
    await packaging.PublishCommand.ExecuteAsync();
    Check.Equal(1, recorder.Calls.Count(call => call == nameof(IForgeApplication.PublishCandidateAsync)),
        "The explicit command publishes exactly once.");
    Check.Equal(PublishState.Succeeded, packaging.PublishOperation!.State, "The publish operation succeeded.");
    Check.True(packaging.CommittedBinding is not null, "A committed binding is visible.");
    Check.Equal("explicit-release", packaging.CommittedBinding!.ReleaseKey, "The binding carries the user's release key.");
}

static async Task IdentityStabilityAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    await harness.Controller.StartAsync();
    var terminal = await harness.RunDerivationAsync("identity-stability");
    var record = await harness.Gateway.GetBuildRecordAsync(terminal.BuildRecordId, default);
    var candidateId = record.Value!.Candidate!.CandidateId;

    var published = await harness.Gateway.PublishCandidateAsync(candidateId, "identity-release", "identity-publish", default);
    var publishOperation = await harness.Gateway.GetPublishOperationAsync(published.Value!.OperationId, default);
    var binding = publishOperation.Value!.CommittedBinding!;

    // Page reload: the same identities come back.
    var releaseCenter = new ReleaseCenterViewModel(harness.Gateway, new RecordingDispatcher());
    await releaseCenter.LoadAsync();
    await releaseCenter.LoadAsync();
    Check.Equal(1, releaseCenter.Bindings.Count, "A reload must not duplicate the binding.");
    Check.Equal(binding, releaseCenter.Bindings[0], "The binding is identical after a page reload.");

    // Host restart: a second Workbench over the same root observes the same identities.
    await using var restarted = harness.Reopen("restarted-workbench");
    await restarted.Controller.StartAsync();

    var operationAfter = await restarted.Gateway.GetOperationAsync(terminal.OperationId, default);
    Check.Equal(terminal.OperationId, operationAfter.Value!.OperationId, "Operation identity survives a host restart.");
    Check.Equal(terminal.BuildRecordId, operationAfter.Value.BuildRecordId, "Build Record identity survives a host restart.");

    var recordAfter = await restarted.Gateway.GetBuildRecordAsync(terminal.BuildRecordId, default);
    Check.Equal(record.Value.RecordHash, recordAfter.Value!.RecordHash, "The Record hash is unchanged after a restart.");
    Check.Equal(candidateId, recordAfter.Value.Candidate!.CandidateId, "Candidate identity survives a host restart.");

    var distributionsAfter = await restarted.Gateway.ListDistributionsAsync(null, null, default);
    Check.Equal(1, distributionsAfter.Value!.Items.Count, "The publication binding survives a host restart.");
    Check.Equal(binding, distributionsAfter.Value.Items[0], "The binding is field-for-field identical after a restart.");
}

static async Task ProvenanceAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync();
    await harness.Controller.StartAsync();
    var terminal = await harness.RunDerivationAsync("provenance");
    var record = await harness.Gateway.GetBuildRecordAsync(terminal.BuildRecordId, default);
    var candidate = record.Value!.Candidate!;
    var published = await harness.Gateway.PublishCandidateAsync(candidate.CandidateId, "provenance-release", "provenance-publish", default);
    var binding = (await harness.Gateway.GetPublishOperationAsync(published.Value!.OperationId, default)).Value!.CommittedBinding!;

    var page = new ProvenanceViewModel(harness.Gateway, new RecordingDispatcher());

    (string Locator, string ExpectedKind)[] locators =
    [
        (terminal.BuildRecordId.Value, "build_record_id"),
        ("pep://build-records/" + terminal.BuildRecordId.Value, "build_record_locator"),
        (candidate.CandidateId.Value, "candidate_id"),
        (candidate.DistributionId.Value, "distribution_id"),
        (binding.PublicationId.Value, "publication_id")
    ];

    foreach (var (locator, expectedKind) in locators)
    {
        page.Locator = locator;
        await page.LookupCommand.ExecuteAsync();
        Check.Equal(WorkbenchSurfaceState.Ready, page.Status.State, $"Locator '{locator}' resolved.");
        Check.Equal(expectedKind, page.Result!.LocatorKind, $"Locator '{locator}' matched the wrong grammar.");
        Check.Equal(terminal.BuildRecordId, page.Result.BuildRecordId, "Every locator chains to the same Build Record.");
        Check.True(page.Trace.Count > 0, "The provenance trace is populated from the typed view.");
    }

    // Unknown and malformed locators fail decidably, with their stable codes.
    page.Locator = "br-sha256-" + new string('0', 64);
    await page.LookupCommand.ExecuteAsync();
    Check.Equal(WorkbenchSurfaceState.ExecutionError, page.Status.State, "An unknown Record fails, not-found.");
    Check.Equal("PEP.RESOURCE.NOT_FOUND", page.Status.Errors[0].Code, "The stable not-found code is displayed.");
    Check.True(page.Result is null, "A failed lookup shows no partial facts.");

    page.Locator = "just-some-text";
    await page.LookupCommand.ExecuteAsync();
    Check.Equal(WorkbenchSurfaceState.ValidationError, page.Status.State, "An unrecognised grammar is a schema violation.");
    Check.Equal("PEP.SCHEMA.INVALID", page.Status.Errors[0].Code, "The stable schema code is displayed.");
}

// =================================================================================================
// Visual / accessibility
// =================================================================================================

static Task TokenHygieneAsync()
{
    var themes = ThemesDirectory();
    var dark = ExtractKeys(Path.Combine(themes, "Tokens.Dark.xaml"));
    var light = ExtractKeys(Path.Combine(themes, "Tokens.Light.xaml"));

    Check.True(dark.Count > 30, "The dark theme declares a substantial token set.");
    var missingInLight = dark.Except(light, StringComparer.Ordinal).ToArray();
    var missingInDark = light.Except(dark, StringComparer.Ordinal).ToArray();
    Check.True(missingInLight.Length == 0, $"Light theme is missing: {string.Join(", ", missingInLight)}");
    Check.True(missingInDark.Length == 0, $"Dark theme is missing: {string.Join(", ", missingInDark)}");

    // Only the two token dictionaries may contain a colour literal.
    var workbenchRoot = Path.Combine(WorkbenchHarness.RepositoryRoot, "pep-dotnet", "src", "QiVision.Pep.Workbench");
    var exempt = new[] { "Tokens.Dark.xaml", "Tokens.Light.xaml" };
    var hexColour = new Regex("\"#[0-9A-Fa-f]{3,8}\"", RegexOptions.Compiled);
    var violations = new List<string>();

    foreach (var file in Directory.EnumerateFiles(workbenchRoot, "*.xaml", SearchOption.AllDirectories))
    {
        var name = Path.GetFileName(file);
        if (exempt.Contains(name, StringComparer.Ordinal) ||
            file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
            file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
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
    var themes = ThemesDirectory();
    var failures = new List<string>();
    foreach (var themeFile in new[] { "Tokens.Light.xaml", "Tokens.Dark.xaml" })
    {
        failures.AddRange(EvaluateContrast(themeFile, ExtractColors(Path.Combine(themes, themeFile))));
    }

    Check.True(failures.Count == 0, $"Contrast gate failed:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");

    // Controlled mutation: the gate is only evidence if it can fail. Re-evaluating with a known-bad
    // tertiary value must produce violations that name the mutated token.
    var mutated = ExtractColors(Path.Combine(themes, "Tokens.Light.xaml"));
    mutated["Color.Text.Tertiary"] = "#79828F";
    var mutationFailures = EvaluateContrast("Tokens.Light.xaml(mutated)", mutated);
    Check.True(mutationFailures.Count > 0 && mutationFailures.All(line => line.Contains("Tertiary", StringComparison.Ordinal)),
        "The contrast gate did not fail under a known-bad tertiary value; its matrix no longer covers the real combinations.");

    return Task.CompletedTask;
}

/// <summary>
/// Renders every page against the real gateway in both themes, measures realized container counts
/// on a 1000-row list, and runs the declared keyboard gate plus its three negative controls.
/// </summary>
static async Task RenderGatesAsync()
{
    await using var harness = await WorkbenchHarness.CreateAsync(syntheticCapabilities: 1000);
    var assets = await harness.Gateway.ListAssetsAsync("capability", null, null, default);
    Check.True(assets.IsCompleted, "The seeded capability catalog is readable.");

    var output = Path.Combine(Path.GetTempPath(), "qivision-pep4-workbench-gates", Guid.NewGuid().ToString("N"));
    var startInfo = new ProcessStartInfo
    {
        FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    startInfo.ArgumentList.Add(typeof(RenderGates).Assembly.Location);
    startInfo.ArgumentList.Add("--render-gates");
    startInfo.ArgumentList.Add(output);
    startInfo.ArgumentList.Add("--theme");
    startInfo.ArgumentList.Add("both");
    startInfo.ArgumentList.Add("--root");
    startInfo.ArgumentList.Add(harness.Root);

    using var process = Process.Start(startInfo)
        ?? throw new InvalidOperationException("The Workbench render-gate child process did not start.");
    var standardOutput = process.StandardOutput.ReadToEndAsync();
    var standardError = process.StandardError.ReadToEndAsync();
    // This pass materializes 1,000 real Product Component Manifests and Parameter Schemas before
    // measuring the Composer. Slow developer disks must not turn that stronger evidence into a
    // false timeout; this is a test budget, not a product performance promise.
    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(25));
    try
    {
        await process.WaitForExitAsync(timeout.Token);
    }
    catch (OperationCanceledException)
    {
        process.Kill(entireProcessTree: true);
        throw new TimeoutException("The Workbench render-gate child process did not exit within twenty-five minutes.");
    }

    var stdout = await standardOutput;
    var stderr = await standardError;
    foreach (var line in stdout.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries))
    {
        Console.WriteLine("    " + line);
    }

    Check.Equal(0, process.ExitCode,
        $"The render-gate child process failed. stderr={stderr} stdout={stdout}");
    Check.True(stdout.Contains("Render gates: 22 page render(s)", StringComparison.Ordinal) &&
               stdout.Contains("0 failure(s).", StringComparison.Ordinal),
        "The child process did not report the complete successful render-gate result.");
    Check.Equal(11, Regex.Matches(
            stdout,
            "^PASS keyboard (?!negative-control|degraded-control|composer-degraded-control)",
            RegexOptions.Multiline).Count,
        "Every page must be keyboard-gated once.");
    var composerKeyboard = Regex.Match(
        stdout,
        "^PASS keyboard ProductComposer: (?<count>[0-9]+)/\\k<count> declared required action",
        RegexOptions.Multiline);
    Check.True(composerKeyboard.Success && int.Parse(composerKeyboard.Groups["count"].Value, System.Globalization.CultureInfo.InvariantCulture) >= 20,
        "The Composer gate did not audit its loaded-state editing surface; the old refresh-only 1/1 proof may have returned.");
    Check.True(stdout.Contains("PASS virtualization ProductComposer/ListBox", StringComparison.Ordinal) &&
               stdout.Contains("of 1000 items", StringComparison.Ordinal),
        "The formal Composer's real 1000-component list was not measured for bounded realization.");

    // The negative controls must be visible as failures in the log, or the gate proves nothing.
    Check.True(stdout.Contains("negative-control: disabling the page host makes the probe fail", StringComparison.Ordinal),
        "The severed-host negative control did not demonstrate a failure.");
    Check.True(stdout.Split(Environment.NewLine).Any(line =>
            line.Contains("degraded-control:", StringComparison.Ordinal) &&
            line.StartsWith("PASS", StringComparison.Ordinal)),
        "The degraded-mark negative control did not demonstrate a failure.");
    Check.True(stdout.Contains(
            "PASS keyboard composer-degraded-control: degrading Composer save makes the probe fail",
            StringComparison.Ordinal),
        "The Composer-specific degraded action did not demonstrate a keyboard-gate failure.");

    var pngs = Directory.GetFiles(output, "*.png");
    Check.Equal(22, pngs.Length, "One PNG per page per theme was written.");
}

// =================================================================================================
// Helpers
// =================================================================================================

static string ThemesDirectory() =>
    Path.Combine(WorkbenchHarness.RepositoryRoot, "pep-dotnet", "src", "QiVision.Pep.Workbench", "Themes");

static PepErrorCategory ParseCategory(string value) => value switch
{
    "validation" => PepErrorCategory.Validation,
    "conflict" => PepErrorCategory.Conflict,
    "concurrency" => PepErrorCategory.Concurrency,
    "not_found" => PepErrorCategory.NotFound,
    "integrity" => PepErrorCategory.Integrity,
    "execution" => PepErrorCategory.Execution,
    "canceled" => PepErrorCategory.Canceled,
    "publication" => PepErrorCategory.Publication,
    "internal" => PepErrorCategory.Internal,
    _ => throw new InvalidOperationException($"Registry declares an unmapped category '{value}'.")
};

static PepRetryability ParseRetryability(string value) => value switch
{
    "never" => PepRetryability.Never,
    "same_request" => PepRetryability.SameRequest,
    "new_operation" => PepRetryability.NewOperation,
    "after_external_change" => PepRetryability.AfterExternalChange,
    _ => throw new InvalidOperationException($"Registry declares an unmapped retryability '{value}'.")
};

/// <summary>
/// The pair matrix mirrors combinations components actually render, not just token adjacency:
/// tertiary captions sit on Surface, on the Canvas between cards, and inside SurfaceSunken wells;
/// secondary captions appear on all three as well. WCAG 2.x AA, computed — all gated text renders
/// at caption/micro sizes, so text pairs must clear 4.5:1; the focus ring is non-text (1.4.11) and
/// must clear 3:1. Disabled text is exempt by the standard and is deliberately absent.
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
    var pattern = new Regex("<Color x:Key=\"([^\"]+)\">(#[0-9A-Fa-f]{6,8})</Color>");
    foreach (Match match in pattern.Matches(File.ReadAllText(path)))
    {
        colors[match.Groups[1].Value] = match.Groups[2].Value;
    }

    return colors;
}

static HashSet<string> ExtractKeys(string path)
{
    var keys = new HashSet<string>(StringComparer.Ordinal);
    var pattern = new Regex("x:Key=\"([^\"]+)\"");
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
