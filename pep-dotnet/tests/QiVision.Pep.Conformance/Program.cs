using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Contracts.Serialization;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Errors;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Domain.ProductComposition;
using QiVision.Pep.Testing;

var tests = new (string Name, Func<Task> Run)[]
{
    ("canonical_object_order_and_nfc", CanonicalObjectOrderAndNfc),
    ("canonical_duplicate_key_after_nfc_rejected", CanonicalDuplicateKeyRejected),
    ("canonical_floating_number_rejected", CanonicalFloatingNumberRejected),
    ("canonical_jcs_control_character_encoding", CanonicalJcsControlCharacterEncoding),
    ("canonical_unsafe_integer_rejected", CanonicalUnsafeIntegerRejected),
    ("definition_source_revision_normalizes_bom_and_line_endings", DefinitionSourceRevisionNormalizes),
    ("canonical_relative_path_rules", CanonicalRelativePathRules),
    ("product_definition_valid_vector", ProductDefinitionValidVector),
    ("product_definition_unknown_field_rejected", ProductDefinitionUnknownFieldRejected),
    ("product_definition_missing_required_rejected", ProductDefinitionMissingRequiredRejected),
    ("product_definition_duplicate_key_rejected", ProductDefinitionDuplicateKeyRejected),
    ("product_definition_legacy_schema_hint_rejected", ProductDefinitionLegacySchemaHintRejected),
    ("pep8_machine_contracts_are_executable", Pep8MachineContractsAreExecutable),
    ("pep8_schema_syntax_matches_domain", Pep8SchemaSyntaxMatchesDomain),
    ("pep8_identity_goldens_are_stable", Pep8IdentityGoldensAreStable),
    ("pep8_editor_hints_do_not_change_semantic_identity", Pep8EditorHintsDoNotChangeSemanticIdentity),
    ("pep8_definition_migration_is_additive_and_recoverable", Pep8DefinitionMigrationIsAdditiveAndRecoverable),
    ("pep8_identity_changes_follow_schema_parameter_and_manifest", Pep8IdentityChangesFollowSchemaParameterAndManifest),
    ("pep8_bc0_catalog_snapshot_v2_is_deterministic_and_semantic", Pep8Bc0CatalogSnapshotV2IsDeterministicAndSemantic),
    ("pep8_bc0_component_bundle_carries_full_parameter_schema", Pep8Bc0ComponentBundleCarriesFullParameterSchema),
    ("pep8_bc0_assembly_revision_binds_the_atomic_bundle", Pep8Bc0AssemblyRevisionBindsTheAtomicBundle),
    ("pep8_bc0_application_messages_are_additive_without_api_stubs", Pep8Bc0ApplicationMessagesAreAdditiveWithoutApiStubs),
    ("projection_registry_matches_code", ProjectionRegistryMatchesCode),
    ("error_registry_is_unique", ErrorRegistryIsUnique),
    ("application_schema_covers_public_messages", ApplicationSchemaCoversPublicMessages),
    ("contract_json_uses_machine_scalar_shapes", ContractJsonUsesMachineScalarShapes),
    ("approved_definition_identity_golden", ApprovedDefinitionIdentityGolden),
    ("approved_plan_identity_golden", ApprovedPlanIdentityGolden),
    ("approved_distribution_identity_golden", ApprovedDistributionIdentityGolden),
    ("payload_manifest_rejects_invalid_or_colliding_paths", PayloadManifestRejectsInvalidOrCollidingPaths),
    ("approved_build_record_hash_goldens", ApprovedBuildRecordHashGoldens),
    ("derivation_terminal_state_is_irreversible", DerivationTerminalStateIsIrreversible),
    ("publish_committing_uses_binding_visibility", PublishCommittingUsesBindingVisibility),
    ("candidate_published_is_not_mutable_storage_state", CandidatePublishedIsNotMutableStorageState),
    ("definition_conditional_save_result_rejects_invalid_combinations", DefinitionConditionalSaveResultRejectsInvalidCombinations),
    ("definition_conditional_save_allows_only_one_writer", DefinitionConditionalSaveAllowsOnlyOneWriter),
    ("idempotency_same_request_returns_original_identity", IdempotencySameRequestReturnsOriginalIdentity),
    ("idempotency_same_key_different_digest_conflicts", IdempotencySameKeyDifferentDigestConflicts),
    ("plan_blob_before_record_reference_is_unobservable", PlanBlobBeforeRecordReferenceIsUnobservable),
    ("record_plan_reference_is_append_once", RecordPlanReferenceIsAppendOnce),
    ("sealed_candidate_before_record_finalize_is_quarantined", SealedCandidateBeforeRecordFinalizeIsQuarantined),
    ("finalized_record_recovery_only_advances_operation", FinalizedRecordRecoveryOnlyAdvancesOperation),
    ("release_key_cannot_bind_another_candidate", ReleaseKeyCannotBindAnotherCandidate),
    ("publication_receipt_rebuild_is_deterministic", PublicationReceiptRebuildIsDeterministic),
    ("event_reconnect_reads_after_sequence", EventReconnectReadsAfterSequence),
    ("cancel_requested_is_not_canceled", CancelRequestedIsNotCanceled),
    ("crash_injection_exposes_five_commit_boundaries", CrashInjectionExposesFiveCommitBoundaries),
    ("reusable_port_contracts_pass_in_memory_adapters", ReusablePortContractsPassInMemoryAdapters),
    ("outbox_replays_after_state_cas_before_event_append", OutboxReplaysAfterStateCas),
    ("outbox_replay_after_event_append_is_idempotent", OutboxReplayAfterEventAppendIsIdempotent),
    ("expired_owner_requires_explicit_attested_takeover", ExpiredOwnerRequiresExplicitAttestedTakeover),
    ("owner_takeover_fences_out_old_host", OwnerTakeoverFencesOutOldHost),
    ("build_stage_takeover_requires_executor_exit_attestation", BuildStageTakeoverRequiresExecutorExitAttestation),
    ("owner_renew_and_release_results_are_distinguishable", OwnerRenewAndReleaseResultsAreDistinguishable),
    ("ownerless_cas_is_only_initializing_to_queued", OwnerlessCasIsOnlyInitializingToQueued),
    ("running_stage_progress_is_fenced_and_monotonic", RunningStageProgressIsFencedAndMonotonic),
    ("cancellation_request_is_durable_limited_and_idempotent", CancellationRequestIsDurableLimitedAndIdempotent),
    ("success_commit_and_cancellation_are_linearized", SuccessCommitAndCancellationAreLinearized),
    ("nonterminal_listing_is_stable_and_read_only", NonterminalListingIsStableAndReadOnly),
    ("candidate_content_result_enforces_valid_combinations", CandidateContentResultEnforcesValidCombinations),
    ("sealed_candidate_content_is_readable_until_quarantined", SealedCandidateContentIsReadableUntilQuarantined),
    ("staging_artifacts_are_immutable_verified_and_quarantinable", StagingArtifactsAreImmutableVerifiedAndQuarantinable),
    ("release_writer_takeover_fences_old_host", ReleaseWriterTakeoverFencesOldHost),
    ("release_writer_epoch_survives_clean_release", ReleaseWriterEpochSurvivesCleanRelease),
    ("pep3_machine_contract_vectors_are_executable", Pep3MachineContractVectorsAreExecutable),
    ("pep7_machine_contract_vectors_are_executable", Pep7MachineContractVectorsAreExecutable),
    ("pep7_machine_contract_goldens_are_stable", Pep7MachineContractGoldensAreStable),
    ("signer_and_trust_ports_have_separate_authority", SignerAndTrustPortsHaveSeparateAuthority)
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

Console.WriteLine($"TOTAL={tests.Length} PASSED={tests.Length - failures.Count} FAILED={failures.Count}");
return failures.Count == 0 ? 0 : 1;

static Task CanonicalObjectOrderAndNfc()
{
    var a = ReadFixture("canonicalization/equivalent-a.json");
    var b = ReadFixture("canonicalization/equivalent-b.json");
    var canonicalA = CanonicalJson.Canonicalize(a);
    var canonicalB = CanonicalJson.Canonicalize(b);
    Assert(canonicalA.AsSpan().SequenceEqual(canonicalB), "Equivalent documents produced different canonical bytes.");
    Assert(Encoding.UTF8.GetString(canonicalA) == "{\"a\":1,\"b\":\"é\"}", "Unexpected canonical encoding.");
    Assert(Sha256Digest.Compute(canonicalA) == Sha256Digest.Compute(canonicalB), "Equivalent documents produced different digests.");
    return Task.CompletedTask;
}

static Task CanonicalDuplicateKeyRejected()
{
    Expect<PepCanonicalizationException>(() => CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes("{\"é\":1,\"é\":2}")));
    return Task.CompletedTask;
}

static Task CanonicalFloatingNumberRejected()
{
    Expect<PepCanonicalizationException>(() => CanonicalJson.Canonicalize("{\"value\":1.5}"u8));
    return Task.CompletedTask;
}

static Task CanonicalJcsControlCharacterEncoding()
{
    var actual = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes("{\"a\":\"\\u001f\\u007f\\u0085\"}"));
    var expected = Encoding.UTF8.GetBytes("{\"a\":\"\\u001f\u007f\u0085\"}");
    Assert(actual.AsSpan().SequenceEqual(expected), "JCS string escaping changed DEL/C1 bytes or used non-lowercase control escapes.");
    return Task.CompletedTask;
}

static Task CanonicalUnsafeIntegerRejected()
{
    Expect<PepCanonicalizationException>(() => CanonicalJson.Canonicalize("{\"value\":9007199254740992}"u8));
    Expect<PepCanonicalizationException>(() => CanonicalJson.Canonicalize("{\"value\":9007199254740993}"u8));
    Expect<PepCanonicalizationException>(() => CanonicalJson.Canonicalize("{\"value\":-9007199254740992}"u8));
    Assert(
        Encoding.UTF8.GetString(CanonicalJson.Canonicalize("{\"value\":9007199254740991}"u8)) == "{\"value\":9007199254740991}",
        "Largest exact IEEE-754 integer was rejected or changed.");
    return Task.CompletedTask;
}

static Task DefinitionSourceRevisionNormalizes()
{
    var lf = Encoding.UTF8.GetBytes("a\nb\n");
    var crlfWithBom = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("a\r\nb\r\n")).ToArray();
    Assert(DefinitionRevision.ComputeSourceRevision(lf) == DefinitionRevision.ComputeSourceRevision(crlfWithBom), "Source revision did not normalize BOM/CRLF.");
    return Task.CompletedTask;
}

static Task CanonicalRelativePathRules()
{
    Assert(new CanonicalRelativePath("bin/product.exe").Value == "bin/product.exe", "Valid path rejected.");
    Expect<ArgumentException>(() => _ = new CanonicalRelativePath("../product.exe"));
    Expect<ArgumentException>(() => _ = new CanonicalRelativePath("C:/product.exe"));
    Expect<ArgumentException>(() => _ = new CanonicalRelativePath("bin\\product.exe"));
    return Task.CompletedTask;
}

static Task ProductDefinitionValidVector()
{
    var definition = ProductDefinitionParser.Parse(ReadContract("product-definition/v0.1/vectors/valid/minimal.json"));
    var digest = ProductDefinitionParser.ComputeSemanticDigest(definition);
    Assert(digest.Hex.Length == 64, "Semantic digest is not SHA-256.");
    return Task.CompletedTask;
}

static Task ProductDefinitionUnknownFieldRejected()
{
    Expect<PepCanonicalizationException>(() => ProductDefinitionParser.Parse(ReadContract("product-definition/v0.1/vectors/invalid/unknown-field.json")));
    return Task.CompletedTask;
}

static Task ProductDefinitionMissingRequiredRejected()
{
    Expect<PepCanonicalizationException>(() => ProductDefinitionParser.Parse(ReadContract("product-definition/v0.1/vectors/invalid/missing-product-id.json")));
    return Task.CompletedTask;
}

static Task ProductDefinitionDuplicateKeyRejected()
{
    var source = ReadContract("product-definition/v0.1/vectors/valid/minimal.json");
    var json = Encoding.UTF8.GetString(source).Replace(
        "\"product_id\": \"mock.camera-viewer\"",
        "\"product_id\": \"mock.camera-viewer\", \"product_id\": \"mock.other\"",
        StringComparison.Ordinal);
    Expect<PepCanonicalizationException>(() => ProductDefinitionParser.Parse(Encoding.UTF8.GetBytes(json)));
    return Task.CompletedTask;
}

static Task ProductDefinitionLegacySchemaHintRejected()
{
    Expect<PepCanonicalizationException>(() => ProductDefinitionParser.Parse(ReadContract("product-definition/v0.1/vectors/invalid/legacy-schema-hint.json")));
    return Task.CompletedTask;
}

static Task Pep8MachineContractsAreExecutable()
{
    var schemas = new[]
    {
        new Pep8Schema("product-component-manifest/v1/schema.json", "https://qivision.local/schemas/pep/product-component-manifest/v1", new[] { "schema", "component_id", "version", "component_kind", "owner", "targets", "payloads", "dependencies", "conflicts", "parameter_schema", "conformance_profiles", "required_signer_roles" }),
        new Pep8Schema("product-parameter-schema/v1/schema.json", "https://qivision.local/schemas/pep/product-parameter-schema/v1", new[] { "schema", "schema_id", "version", "owner_component_id", "parameters" }),
        new Pep8Schema("product-composition/v1/schema.json", "https://qivision.local/schemas/pep/product-composition/v1", new[] { "schema", "composition_id", "version", "instances", "relations" }),
        new Pep8Schema("product-ui-composition/v1/schema.json", "https://qivision.local/schemas/pep/product-ui-composition/v1", new[] { "schema", "ui_composition_id", "version", "shell_template", "pages" }),
        new Pep8Schema("editor-hints/v1/schema.json", "https://qivision.local/schemas/pep/editor-hints/v1", new[] { "schema", "target_parameter_schema", "groups" }),
        new Pep8Schema("product-definition/v0.2/schema.json", "https://qivision.local/schemas/pep/product-definition/v0.2", new[] { "schema", "identity", "platform_release", "capabilities", "extensions", "template", "brand", "licensing", "product_composition", "product_ui_composition" }),
        new Pep8Schema("product-composition-resolution/v1/schema.json", "https://qivision.local/schemas/pep/product-composition-resolution/v1", new[] { "projection", "definition_semantic_digest", "composition_digest", "ui_composition_digest", "components" })
    };
    foreach (var schema in schemas)
    {
        AssertSchema(schema.Path, schema.Id, schema.Required);
        using var document = JsonDocument.Parse(ReadContract(schema.Path));
        AssertAllObjectSchemasAreClosed(document.RootElement, schema.Id);
    }

    _ = ProductCompositionContractParser.ParseComponentManifest(ReadContract("product-component-manifest/v1/vectors/valid/reference-shell.json"));
    var parameterSchema = ProductCompositionContractParser.ParseParameterSchema(ReadContract("product-parameter-schema/v1/vectors/valid/reference-shell.json"));
    _ = ProductCompositionContractParser.ParseComposition(ReadContract("product-composition/v1/vectors/valid/reference-product.json"));
    _ = ProductCompositionContractParser.ParseUiComposition(ReadContract("product-ui-composition/v1/vectors/valid/reference-product.json"));
    _ = ProductCompositionContractParser.ParseEditorHints(ReadContract("editor-hints/v1/vectors/valid/reference-shell.json"));
    _ = ProductCompositionContractParser.ParseProductDefinitionV02(ReadContract("product-definition/v0.2/vectors/valid/reference-product.json"));
    _ = ProductCompositionContractParser.ParseResolution(ReadContract("product-composition-resolution/v1/vectors/valid/reference-product.json"), ParameterSchemaMap(parameterSchema));

    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseComponentManifest(ReadContract("product-component-manifest/v1/vectors/invalid/absolute-payload-path.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseComponentManifest(ReadContract("product-component-manifest/v1/vectors/invalid/runtime-node-shape.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseComponentManifest(ReadContract("product-component-manifest/v1/vectors/invalid/unsupported-version-range.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseParameterSchema(ReadContract("product-parameter-schema/v1/vectors/invalid/secret-literal.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseParameterSchema(ReadContract("product-parameter-schema/v1/vectors/invalid/unknown-value-type.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseParameterSchema(ReadContract("product-parameter-schema/v1/vectors/invalid/default-outside-range.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseParameterSchema(ReadContract("product-parameter-schema/v1/vectors/invalid/noncanonical-number.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseParameterSchema(ReadContract("product-parameter-schema/v1/vectors/invalid/negative-min-length.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseComposition(ReadContract("product-composition/v1/vectors/invalid/arbitrary-command.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseComposition(ReadContract("product-composition/v1/vectors/invalid/duplicate-instance.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseUiComposition(ReadContract("product-ui-composition/v1/vectors/invalid/arbitrary-xaml.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseUiComposition(ReadContract("product-ui-composition/v1/vectors/invalid/clr-widget-type.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseEditorHints(ReadContract("editor-hints/v1/vectors/invalid/script-editor.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseProductDefinitionV02(ReadContract("product-definition/v0.2/vectors/invalid/missing-composition.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseProductDefinitionV02(ReadContract("product-definition/v0.2/vectors/invalid/unknown-required-field.json")));
    Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseResolution(ReadContract("product-composition-resolution/v1/vectors/invalid/missing-expanded-default.json"), ParameterSchemaMap(parameterSchema)));

    using var rangeContract = JsonDocument.Parse(ReadContract("version-range/v1/vectors.json"));
    foreach (var accepted in rangeContract.RootElement.GetProperty("accepted").EnumerateArray())
    {
        _ = ProductCompositionContractParser.ParseComponentManifest(ComponentManifestWithDependencyRange(accepted.GetProperty("range").GetString()!));
    }
    foreach (var rejected in rangeContract.RootElement.GetProperty("rejected").EnumerateArray())
    {
        Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseComponentManifest(ComponentManifestWithDependencyRange(rejected.GetString()!)));
    }
    return Task.CompletedTask;
}

static Task Pep8SchemaSyntaxMatchesDomain()
{
    string[] schemaPaths =
    [
        "product-component-manifest/v1/schema.json",
        "product-parameter-schema/v1/schema.json",
        "product-composition/v1/schema.json",
        "product-ui-composition/v1/schema.json",
        "editor-hints/v1/schema.json",
        "product-definition/v0.2/schema.json",
        "product-composition-resolution/v1/schema.json"
    ];
    foreach (var path in schemaPaths)
    {
        using var schema = JsonDocument.Parse(ReadContract(path));
        var pattern = schema.RootElement.GetProperty("$defs").GetProperty("semver").GetProperty("pattern").GetString()!;
        var regex = new Regex(pattern, RegexOptions.CultureInvariant);
        Assert(regex.IsMatch("1.0.0-alpha.1+build.7"), $"Schema SemVer rejected a valid value: {path}");
        Assert(!regex.IsMatch("1.0.0-alpha..x") && !regex.IsMatch("01.0.0") && !regex.IsMatch("1.0.0-01"), $"Schema SemVer accepted a value rejected by the Domain parser: {path}");
    }

    using var componentSchema = JsonDocument.Parse(ReadContract("product-component-manifest/v1/schema.json"));
    using var definitionSchema = JsonDocument.Parse(ReadContract("product-definition/v0.2/schema.json"));
    var componentPattern = componentSchema.RootElement.GetProperty("$defs").GetProperty("versionRange").GetProperty("pattern").GetString()!;
    var definitionPattern = definitionSchema.RootElement.GetProperty("$defs").GetProperty("versionRange").GetProperty("pattern").GetString()!;
    using var vectors = JsonDocument.Parse(ReadContract("version-range/v1/vectors.json"));
    foreach (var accepted in vectors.RootElement.GetProperty("accepted").EnumerateArray())
    {
        var value = accepted.GetProperty("range").GetString()!;
        Assert(Regex.IsMatch(value, componentPattern, RegexOptions.CultureInvariant) && Regex.IsMatch(value, definitionPattern, RegexOptions.CultureInvariant), $"Schema version range rejected shared accepted vector: {value}");
    }
    foreach (var rejected in vectors.RootElement.GetProperty("rejected").EnumerateArray())
    {
        var value = rejected.GetString()!;
        Assert(!Regex.IsMatch(value, componentPattern, RegexOptions.CultureInvariant) && !Regex.IsMatch(value, definitionPattern, RegexOptions.CultureInvariant), $"Schema version range accepted shared rejected vector: {value}");
    }
    foreach (var value in new[] { " >=1.0.0 <2.0.0", ">=1.0.0  <2.0.0", "1.2.3 =2.0.0" })
    {
        Assert(!Regex.IsMatch(value, componentPattern, RegexOptions.CultureInvariant) && !Regex.IsMatch(value, definitionPattern, RegexOptions.CultureInvariant), $"Schema version range accepted non-canonical syntax: {value}");
        Expect<PepCanonicalizationException>(() => ProductCompositionContractParser.ParseComponentManifest(ComponentManifestWithDependencyRange(value)));
    }
    return Task.CompletedTask;
}

static Task Pep8IdentityGoldensAreStable()
{
    var component = ProductCompositionContractParser.ParseComponentManifest(ReadContract("product-component-manifest/v1/vectors/valid/reference-shell.json"));
    var parameters = ProductCompositionContractParser.ParseParameterSchema(ReadContract("product-parameter-schema/v1/vectors/valid/reference-shell.json"));
    var composition = ProductCompositionContractParser.ParseComposition(ReadContract("product-composition/v1/vectors/valid/reference-product.json"));
    var ui = ProductCompositionContractParser.ParseUiComposition(ReadContract("product-ui-composition/v1/vectors/valid/reference-product.json"));
    var definition = ProductCompositionContractParser.ParseProductDefinitionV02(ReadContract("product-definition/v0.2/vectors/valid/reference-product.json"));
    var resolution = ProductCompositionContractParser.ParseResolution(ReadContract("product-composition-resolution/v1/vectors/valid/reference-product.json"), ParameterSchemaMap(parameters));

    var parameterDigest = Pep8IdentityProjection.ComputeParameterSchemaDigest(parameters).Tagged;
    var componentDigest = Pep8IdentityProjection.ComputeComponentManifestDigest(component).Tagged;
    var compositionDigest = Pep8IdentityProjection.ComputeCompositionDigest(composition).Tagged;
    var uiDigest = Pep8IdentityProjection.ComputeUiCompositionDigest(ui).Tagged;
    var definitionDigest = Pep8IdentityProjection.ComputeProductDefinitionV02SemanticDigest(definition).Tagged;
    Assert(component.ParameterSchema.ContentDigest == parameterDigest, "Component Manifest does not bind the exact Parameter Schema bytes.");
    Assert(composition.Instances.Single().ParameterSchemaDigest == parameterDigest, "Composition does not bind the exact Parameter Schema bytes.");
    Assert(composition.Instances.Single().ManifestDigest == componentDigest, "Composition does not bind the exact Component Manifest bytes.");
    Assert(definition.ProductComposition.ContentDigest == compositionDigest, "Definition v0.2 does not bind the exact Composition bytes.");
    Assert(definition.ProductUiComposition.ContentDigest == uiDigest, "Definition v0.2 does not bind the exact UI Composition bytes.");
    Assert(resolution.Value.DefinitionSemanticDigest == definitionDigest && resolution.Value.CompositionDigest == compositionDigest && resolution.Value.UiCompositionDigest == uiDigest, "Resolution header does not bind the exact Definition/Composition/UI bytes.");
    Assert(resolution.Value.Components.Single().ManifestDigest == componentDigest && resolution.Value.Components.Single().ParameterSchemaDigest == parameterDigest, "Resolution component does not bind the exact Manifest/Schema bytes.");

    var goldens = new[]
    {
        new Pep8Golden(Pep8IdentityProjection.CreateComponentManifestProjection(component), "product-component-manifest/v1/golden/reference-shell.canonical.json", "4e56efb7c46135e478576edb3fc5e16be1007dd063c2bdf62080a1796f04f3dd"),
        new Pep8Golden(Pep8IdentityProjection.CreateParameterSchemaProjection(parameters), "product-parameter-schema/v1/golden/reference-shell.canonical.json", "83f271e79ec8437746c92cf2910b0381281203eddd5b37bd2dff5b714d32d781"),
        new Pep8Golden(Pep8IdentityProjection.CreateCompositionProjection(composition), "product-composition/v1/golden/reference-product.canonical.json", "1e0ce21c9207988aab3e4b2d4c005eea55d986dcd36a69f457c77b38ac078941"),
        new Pep8Golden(Pep8IdentityProjection.CreateUiCompositionProjection(ui), "product-ui-composition/v1/golden/reference-product.canonical.json", "bd2ebc023e189ad9670fb7550b2b95ed17b36cf033325167f0856638763c2a54"),
        new Pep8Golden(Pep8IdentityProjection.CreateProductDefinitionV02SemanticProjection(definition), "product-definition/v0.2/golden/reference-product.semantic.canonical.json", "c238b01380e2fac4001b95657851172e5bc5527191317470cd70cd51a1f28548"),
        new Pep8Golden(Pep8IdentityProjection.CreateResolutionProjection(resolution), "product-composition-resolution/v1/golden/reference-product.canonical.json", "2c25d183c23ca5d5d01061e38b4443fcff5114c7223c243f05261a8d1cbd8e3f")
    };
    foreach (var golden in goldens)
    {
        var frozen = TrimSingleFinalLineEnding(ReadContract(golden.Path));
        Assert(golden.Actual.AsSpan().SequenceEqual(frozen), $"PEP-8 Golden bytes changed: {golden.Path}");
        var actualHash = Sha256Digest.Compute(frozen).Hex;
        Assert(actualHash == golden.ExpectedSha256, $"PEP-8 Golden hash changed: {golden.Path}");
        Console.WriteLine($"EVIDENCE pep8-golden {golden.Path} sha256:{actualHash}");
    }
    return Task.CompletedTask;
}

static Task Pep8EditorHintsDoNotChangeSemanticIdentity()
{
    var parameterSchema = ProductCompositionContractParser.ParseParameterSchema(ReadContract("product-parameter-schema/v1/vectors/valid/reference-shell.json"));
    var composition = ProductCompositionContractParser.ParseComposition(ReadContract("product-composition/v1/vectors/valid/reference-product.json"));
    var definition = ProductCompositionContractParser.ParseProductDefinitionV02(ReadContract("product-definition/v0.2/vectors/valid/reference-product.json"));
    var hints = ProductCompositionContractParser.ParseEditorHints(ReadContract("editor-hints/v1/vectors/valid/reference-shell.json"));
    var hintsBytes = Pep8IdentityProjection.CreateEditorHintsStorageBytes(hints);
    var changedHintBytes = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(hintsBytes).Replace("editor.general.title", "editor.appearance.title", StringComparison.Ordinal));
    var changedHints = ProductCompositionContractParser.ParseEditorHints(changedHintBytes);

    Assert(!Pep8IdentityProjection.CreateEditorHintsStorageBytes(changedHints).AsSpan().SequenceEqual(hintsBytes), "Hint mutation did not change the hint asset bytes.");
    var semanticTypes = new[] { typeof(ProductParameterSchema), typeof(ProductComposition), typeof(ProductDefinitionV02), typeof(ResolvedProductComposition) };
    Assert(semanticTypes.All(type => type.GetProperties().All(property => property.PropertyType != typeof(EditorHints))), "Editor Hints leaked into a semantic identity model.");
    Assert(Pep8IdentityProjection.ComputeParameterSchemaDigest(parameterSchema).Hex == "83f271e79ec8437746c92cf2910b0381281203eddd5b37bd2dff5b714d32d781", "Hint mutation changed parameter semantics.");
    Assert(Pep8IdentityProjection.ComputeCompositionDigest(composition).Hex == "1e0ce21c9207988aab3e4b2d4c005eea55d986dcd36a69f457c77b38ac078941", "Hint mutation changed composition semantics.");
    Assert(Pep8IdentityProjection.ComputeProductDefinitionV02SemanticDigest(definition).Hex == "c238b01380e2fac4001b95657851172e5bc5527191317470cd70cd51a1f28548", "Hint mutation changed definition semantics.");
    return Task.CompletedTask;
}

static Task Pep8DefinitionMigrationIsAdditiveAndRecoverable()
{
    var sourceBytes = ReadContract("product-definition/v0.1/vectors/valid/minimal.json");
    var original = sourceBytes.ToArray();
    var source = ProductDefinitionParser.Parse(sourceBytes);
    var definitionV02 = ProductCompositionContractParser.ParseProductDefinitionV02(ReadContract("product-definition/v0.2/vectors/valid/reference-product.json"));
    var migration = ProductDefinitionV02Migration.Migrate(source, definitionV02.ProductComposition, definitionV02.ProductUiComposition);

    Assert(sourceBytes.AsSpan().SequenceEqual(original), "Migration modified the v0.1 source bytes.");
    _ = ProductCompositionContractParser.ParseProductDefinitionV02(migration.CanonicalSourceBytes);
    Assert(migration.SourceRevision != DefinitionRevision.ComputeSourceRevision(sourceBytes), "Migration reused the v0.1 source revision.");
    Assert(migration.SemanticDigest == Pep8IdentityProjection.ComputeProductDefinitionV02SemanticDigest(migration.Definition), "Migration semantic digest is not the v2 projection digest.");
    Assert(ProductDefinitionParser.ComputeSemanticDigest(source) == Sha256Digest.Compute(ProductDefinitionParser.CreateSemanticProjection(source)), "v0.1 semantic projection changed during migration.");

    var legacyRangeBytes = ReplaceUtf8(sourceBytes, ">=0.1.0 <0.2.0", "*");
    var legacyRangeSource = ProductDefinitionParser.Parse(legacyRangeBytes);
    var preservedLegacyBytes = legacyRangeBytes.ToArray();
    Expect<PepCanonicalizationException>(() => ProductDefinitionV02Migration.Migrate(legacyRangeSource, definitionV02.ProductComposition, definitionV02.ProductUiComposition));
    Assert(legacyRangeBytes.AsSpan().SequenceEqual(preservedLegacyBytes), "Rejected legacy-range migration modified the v0.1 source bytes.");
    return Task.CompletedTask;
}

static Task Pep8IdentityChangesFollowSchemaParameterAndManifest()
{
    var schemaBytes = ReadContract("product-parameter-schema/v1/vectors/valid/reference-shell.json");
    var schema = ProductCompositionContractParser.ParseParameterSchema(schemaBytes);
    var changedSchema = ProductCompositionContractParser.ParseParameterSchema(ReplaceUtf8(schemaBytes, "\"enum_value\":\"theme.system\"", "\"enum_value\":\"theme.dark\""));
    Assert(Pep8IdentityProjection.ComputeParameterSchemaDigest(schema) != Pep8IdentityProjection.ComputeParameterSchemaDigest(changedSchema), "Parameter default change did not change Schema identity.");

    var componentBytes = ReadContract("product-component-manifest/v1/vectors/valid/reference-shell.json");
    var component = ProductCompositionContractParser.ParseComponentManifest(componentBytes);
    var changedComponent = ProductCompositionContractParser.ParseComponentManifest(ReplaceUtf8(componentBytes, "\"version\": \"1.0.0\",\n  \"component_kind\"", "\"version\": \"1.0.1\",\n  \"component_kind\""));
    Assert(Pep8IdentityProjection.ComputeComponentManifestDigest(component) != Pep8IdentityProjection.ComputeComponentManifestDigest(changedComponent), "Manifest version change did not change component identity.");

    var resolutionBytes = ReadContract("product-composition-resolution/v1/vectors/valid/reference-product.json");
    var parameterSchema = ProductCompositionContractParser.ParseParameterSchema(ReadContract("product-parameter-schema/v1/vectors/valid/reference-shell.json"));
    var schemas = ParameterSchemaMap(parameterSchema);
    var resolution = ProductCompositionContractParser.ParseResolution(resolutionBytes, schemas);
    var changedResolution = ProductCompositionContractParser.ParseResolution(ReplaceUtf8(resolutionBytes, "theme.system", "theme.dark"), schemas);
    var verifiedDigest = Pep8IdentityProjection.ComputeResolutionDigest(resolution);
    Assert(verifiedDigest != Pep8IdentityProjection.ComputeResolutionDigest(changedResolution), "Resolved parameter change did not change resolution identity.");

    var mutableAssignments = resolution.Value.Components[0].Parameters as IList<ProductParameterAssignment>
        ?? throw new InvalidOperationException("Resolution fixture did not deserialize to a mutable collection for the post-verification mutation probe.");
    mutableAssignments[0] = changedResolution.Value.Components[0].Parameters[0];
    Assert(resolution.Value.Components[0].Parameters[0].Value.EnumValue == "theme.system", "Verified Resolution exposed a mutable semantic value instead of a defensive snapshot.");
    Assert(Pep8IdentityProjection.ComputeResolutionDigest(resolution) == verifiedDigest, "Verified Resolution identity did not remain bound to the bytes validated at verification time.");
    return Task.CompletedTask;
}

static Task Pep8Bc0CatalogSnapshotV2IsDeterministicAndSemantic()
{
    var manifest = ProductCompositionContractParser.ParseComponentManifest(
        ReadContract("product-component-manifest/v1/vectors/valid/reference-shell.json"));
    var parameterSchema = ProductCompositionContractParser.ParseParameterSchema(
        ReadContract("product-parameter-schema/v1/vectors/valid/reference-shell.json"));
    var manifestIdentity = new AssetIdentity(
        ProductCatalogAssetKinds.ProductComponentManifest,
        manifest.ComponentId,
        manifest.Version,
        Pep8IdentityProjection.ComputeComponentManifestDigest(manifest));
    var schemaIdentity = new AssetIdentity(
        ProductCatalogAssetKinds.ProductParameterSchema,
        parameterSchema.SchemaId,
        parameterSchema.Version,
        Pep8IdentityProjection.ComputeParameterSchemaDigest(parameterSchema));

    var first = ProductCatalogSnapshotIdentity.Create([schemaIdentity, manifestIdentity]);
    var second = ProductCatalogSnapshotIdentity.Create([manifestIdentity, schemaIdentity]);
    Assert(first.SnapshotId == second.SnapshotId &&
           first.Projection.Digest == second.Projection.Digest &&
           first.Projection.CanonicalBytes.Span.SequenceEqual(second.Projection.CanonicalBytes.Span),
        "Catalog Snapshot v2 depends on enumeration order.");
    Assert(first.Projection.Projection == ProjectionVersions.CatalogSnapshotV2 &&
           first.SnapshotId == "catalog-sha256-" + first.Projection.Digest.Hex,
        "Catalog Snapshot v2 identity shape is invalid.");
    var frozen = TrimSingleFinalLineEnding(ReadContract("catalog-snapshot/v2/golden/minimal.canonical.json"));
    Assert(first.Projection.CanonicalBytes.Span.SequenceEqual(frozen) &&
           first.Projection.Digest.Hex == "c4c91fe338c24474af3859005f38947ed05f5e0031e8c9f2916e025b09fbf948",
        "Catalog Snapshot v2 Golden changed.");

    var vector = JsonSerializer.Deserialize<ProductCatalogSnapshotProjection>(
        ReadContract("catalog-snapshot/v2/vectors/valid/minimal.json"),
        PepContractJson.Options) ?? throw new InvalidOperationException("Catalog Snapshot v2 vector was empty.");
    Assert(vector.Assets.Count == 2 &&
           vector.Assets.All(item => item.Kind is ProductCatalogAssetKinds.ProductComponentManifest or ProductCatalogAssetKinds.ProductParameterSchema),
        "Catalog Snapshot v2 admitted non-semantic Product Assembly assets.");

    ExpectAny(() => JsonSerializer.Deserialize<ProductCatalogSnapshotProjection>(
        ReadContract("catalog-snapshot/v2/vectors/invalid/editor-hints-in-semantic-snapshot.json"),
        PepContractJson.Options));
    ExpectAny(() => JsonSerializer.Deserialize<ProductCatalogSnapshotProjection>(
        ReadContract("catalog-snapshot/v2/vectors/invalid/duplicate-exact-identity.json"),
        PepContractJson.Options));
    ExpectAny(() => JsonSerializer.Deserialize<ProductCatalogSnapshotProjection>(
        ReadContract("catalog-snapshot/v2/vectors/invalid/out-of-order.json"),
        PepContractJson.Options));

    Expect<ArgumentException>(() => ProductCatalogSnapshotIdentity.Create([
        manifestIdentity,
        new AssetIdentity(ProductCatalogAssetKinds.EditorHints, "hints.reference.shell", "1.0.0", schemaIdentity.Digest)
    ]));
    Expect<ArgumentException>(() => ProductCatalogSnapshotIdentity.Create([
        new AssetIdentity(ProductCatalogAssetKinds.Capability, "cap.invalid-digest", "1.0.0", default)
    ]));
    return Task.CompletedTask;
}

static Task Pep8Bc0ComponentBundleCarriesFullParameterSchema()
{
    var manifestBytes = Pep8IdentityProjection.CreateComponentManifestProjection(
        ProductCompositionContractParser.ParseComponentManifest(
            ReadContract("product-component-manifest/v1/vectors/valid/reference-shell.json")));
    var parameterBytes = Pep8IdentityProjection.CreateParameterSchemaProjection(
        ProductCompositionContractParser.ParseParameterSchema(
            ReadContract("product-parameter-schema/v1/vectors/valid/reference-shell.json")));
    var hintBytes = Pep8IdentityProjection.CreateEditorHintsStorageBytes(
        ProductCompositionContractParser.ParseEditorHints(
            ReadContract("editor-hints/v1/vectors/valid/reference-shell.json")));
    var bundle = new ProductComponentReadBundle(
        Snapshot(ProductCatalogAssetKinds.ProductComponentManifest, "component.reference.shell", "1.0.0", manifestBytes),
        Snapshot(ProductCatalogAssetKinds.ProductParameterSchema, "schema.reference.shell-parameters", "1.0.0", parameterBytes),
        Snapshot(ProductCatalogAssetKinds.EditorHints, "hints.reference.shell", "1.0.0", hintBytes));

    var schema = ProductCompositionContractParser.ParseParameterSchema(bundle.ParameterSchema.Bytes.Span);
    Assert(schema.Parameters.Count == 3 &&
           schema.Parameters.All(parameter => !string.IsNullOrWhiteSpace(parameter.ValueType) &&
                                               !string.IsNullOrWhiteSpace(parameter.Exposure)),
        "Component Bundle omitted the data required for schema-driven controls.");

    var changedSchemaBytes = ReplaceUtf8(parameterBytes, "\"enum_value\":\"theme.system\"", "\"enum_value\":\"theme.dark\"");
    Expect<ArgumentException>(() => _ = new ProductComponentReadBundle(
        bundle.Manifest,
        new AssetSnapshot(bundle.ParameterSchema.Identity, changedSchemaBytes),
        bundle.EditorHints));

    var wrongHintSource = ReplaceUtf8(hintBytes, "schema.reference.shell-parameters", "schema.reference.other-parameters");
    var wrongHint = ProductCompositionContractParser.ParseEditorHints(wrongHintSource);
    var wrongHintBytes = Pep8IdentityProjection.CreateEditorHintsStorageBytes(wrongHint);
    Expect<ArgumentException>(() => _ = new ProductComponentReadBundle(
        bundle.Manifest,
        bundle.ParameterSchema,
        Snapshot(ProductCatalogAssetKinds.EditorHints, "hints.reference.shell", "1.0.0", wrongHintBytes)));
    return Task.CompletedTask;
}

static Task Pep8Bc0AssemblyRevisionBindsTheAtomicBundle()
{
    var assembly = CreateReferenceProductAssembly();
    var opened = ProductAssemblyRevisionIdentity.Open(assembly);
    var revisionProjection = new ProductAssemblyRevisionProjection(
        ProjectionVersions.ProductAssemblyRevision,
        assembly.Definition.Summary.SourceRevision,
        assembly.Definition.Summary.SemanticDigest,
        assembly.Composition.Identity,
        assembly.UiComposition.Identity,
        assembly.EditorHints?.Identity);
    var revisionBytes = CanonicalJson.Serialize(revisionProjection, PepContractJson.Options);
    var frozenRevision = TrimSingleFinalLineEnding(
        ReadContract("application/product-assembly-revision/v1/golden/reference-product.canonical.json"));
    Assert(revisionBytes.AsSpan().SequenceEqual(frozenRevision) &&
           opened.AssemblyRevision.Hex == "0c339ab64437cce05e2e63e645e06aae0e9c4083d8f8cff417729afc40807815",
        "Product Assembly Revision Golden changed.");
    var roundTrip = JsonSerializer.Deserialize<OpenedProductAssembly>(
        JsonSerializer.Serialize(opened, PepContractJson.Options),
        PepContractJson.Options) ?? throw new InvalidOperationException("Opened Product Assembly round trip was empty.");
    Assert(roundTrip.AssemblyRevision == opened.AssemblyRevision,
        "Opened Product Assembly did not preserve its exact revision.");

    var changedHintSource = ReplaceUtf8(assembly.EditorHints!.Bytes.ToArray(), "editor.general.title", "editor.appearance.title");
    var changedHint = ProductCompositionContractParser.ParseEditorHints(changedHintSource);
    var changedHintBytes = Pep8IdentityProjection.CreateEditorHintsStorageBytes(changedHint);
    var changedBundle = new ProductAssemblyRevisionBundle(
        assembly.Definition,
        assembly.Composition,
        assembly.UiComposition,
        Snapshot(ProductCatalogAssetKinds.EditorHints, "hints.reference.shell", "1.0.0", changedHintBytes),
        assembly.Actor,
        assembly.SavedUtc);
    Assert(ProductAssemblyRevisionIdentity.Compute(changedBundle) != opened.AssemblyRevision &&
           changedBundle.Definition.Summary.SourceRevision == assembly.Definition.Summary.SourceRevision &&
           changedBundle.Definition.Summary.SemanticDigest == assembly.Definition.Summary.SemanticDigest,
        "Hint-only change was not fenced by the Assembly Revision.");

    var saved = ProductAssemblySaveResult.From(opened);
    _ = new ProductAssemblyConditionalSaveResult(ProductAssemblySaveOutcome.Saved, saved);
    _ = new ProductAssemblyConditionalSaveResult(ProductAssemblySaveOutcome.NotFound, null);
    _ = new ProductAssemblyConditionalSaveResult(ProductAssemblySaveOutcome.RevisionConflict, null);
    Expect<ArgumentException>(() => _ = new ProductAssemblyConditionalSaveResult(ProductAssemblySaveOutcome.Saved, null));
    Expect<ArgumentException>(() => _ = new ProductAssemblyConditionalSaveResult(ProductAssemblySaveOutcome.NotFound, saved));
    Expect<ArgumentOutOfRangeException>(() => _ = new ProductAssemblyConditionalSaveResult((ProductAssemblySaveOutcome)999, null));
    Expect<ArgumentException>(() => _ = new OpenedProductAssembly(assembly, Sha256Digest.Compute("wrong"u8)));
    Expect<ArgumentException>(() => _ = new ProductAssemblySaveResult(
        saved.Identity,
        default,
        saved.DefinitionSourceRevision,
        saved.DefinitionSemanticDigest,
        saved.Composition,
        saved.UiComposition,
        saved.EditorHints));
    Expect<ArgumentException>(() => _ = new ProductAssemblySaveResult(
        saved.Identity,
        saved.AssemblyRevision,
        saved.DefinitionSourceRevision,
        saved.DefinitionSemanticDigest,
        saved.Composition with { Kind = ProductCatalogAssetKinds.EditorHints },
        saved.UiComposition with { Kind = ProductCatalogAssetKinds.ProductComponentManifest },
        saved.EditorHints));

    var commandIdentity = new ProductAssemblyIdentity(
        assembly.Definition.Summary.ProductId,
        assembly.Definition.Summary.ProductVersion);
    _ = new SaveProductAssemblyCommand(commandIdentity, assembly, opened.AssemblyRevision);
    Expect<ArgumentException>(() => _ = new SaveProductAssemblyCommand(
        new ProductAssemblyIdentity("different.product", commandIdentity.ProductVersion),
        assembly,
        opened.AssemblyRevision));
    return Task.CompletedTask;
}

static Task Pep8Bc0ApplicationMessagesAreAdditiveWithoutApiStubs()
{
    using var schema = JsonDocument.Parse(ReadContract("application/v0.1/schema.json"));
    var messages = schema.RootElement.GetProperty("properties").GetProperty("message_type").GetProperty("enum")
        .EnumerateArray().Select(item => item.GetString()!).ToHashSet(StringComparer.Ordinal);
    string[] required =
    [
        "get_product_catalog_snapshot_query",
        "list_product_components_query",
        "product_component_page",
        "open_product_assembly_query",
        "opened_product_assembly",
        "validate_product_assembly_query",
        "product_assembly_validation_result",
        "resolve_product_assembly_query",
        "product_assembly_resolution_result",
        "save_product_assembly_command",
        "product_assembly_save_result",
        "product_assembly_conditional_save_result"
    ];
    Assert(required.All(messages.Contains), "Application Schema omitted a BC-0 Product Assembly message.");
    var definitions = schema.RootElement.GetProperty("$defs");
    Assert(definitions.GetProperty("composition_asset_identity").GetProperty("properties").GetProperty("kind").GetProperty("const").GetString() == ProductCatalogAssetKinds.ProductComposition &&
           definitions.GetProperty("ui_composition_asset_identity").GetProperty("properties").GetProperty("kind").GetProperty("const").GetString() == ProductCatalogAssetKinds.ProductUiComposition &&
           definitions.GetProperty("component_manifest_asset_identity").GetProperty("properties").GetProperty("kind").GetProperty("const").GetString() == ProductCatalogAssetKinds.ProductComponentManifest &&
           definitions.GetProperty("parameter_schema_asset_identity").GetProperty("properties").GetProperty("kind").GetProperty("const").GetString() == ProductCatalogAssetKinds.ProductParameterSchema,
        "Application Schema lost a Product Assembly field-specific asset kind.");

    var applicationMethods = typeof(IForgeApplication).GetMethods().Select(method => method.Name).ToHashSet(StringComparer.Ordinal);
    Assert(applicationMethods.Count == 26 &&
           !applicationMethods.Contains("GetProductCatalogSnapshotAsync") &&
           !applicationMethods.Contains("ListProductComponentsAsync") &&
           !applicationMethods.Contains("OpenProductAssemblyAsync") &&
           !applicationMethods.Contains("ValidateProductAssemblyAsync") &&
           !applicationMethods.Contains("ResolveProductAssemblyAsync") &&
           !applicationMethods.Contains("SaveProductAssemblyAsync"),
        "BC-0 changed IForgeApplication or installed an implementation stub before B4.");

    var opened = ProductAssemblyRevisionIdentity.Open(CreateReferenceProductAssembly());
    var identity = new ProductAssemblyIdentity(
        opened.Bundle.Definition.Summary.ProductId,
        opened.Bundle.Definition.Summary.ProductVersion);
    var snapshotId = "catalog-sha256-" + new string('0', 64);
    _ = RoundTrip(opened);
    _ = RoundTrip(new ValidateProductAssemblyQuery(opened, snapshotId));
    _ = RoundTrip(new ResolveProductAssemblyQuery(opened, snapshotId));
    _ = RoundTrip(new SaveProductAssemblyCommand(identity, opened.Bundle, opened.AssemblyRevision));

    _ = ReadApplicationPayload<GetProductCatalogSnapshotQuery>(
        "application/v0.1/vectors/bc0-valid/get-product-catalog-snapshot-query.json");
    var validList = ReadApplicationPayload<ListProductComponentsQuery>(
        "application/v0.1/vectors/bc0-valid/list-product-components-query.json");
    Assert(validList.CatalogSnapshotId.EndsWith(new string('0', 64), StringComparison.Ordinal),
        "List Product Components vector lost the explicit Snapshot binding.");
    _ = ReadApplicationPayload<ProductComponentPage>(
        "application/v0.1/vectors/bc0-valid/product-component-page-empty.json");
    _ = ReadApplicationPayload<OpenProductAssemblyQuery>(
        "application/v0.1/vectors/bc0-valid/open-product-assembly-query.json");
    _ = ReadApplicationPayload<ProductAssemblyValidationResult>(
        "application/v0.1/vectors/bc0-valid/product-assembly-validation-result.json");
    _ = ReadApplicationPayload<ProductAssemblyResolutionResult>(
        "application/v0.1/vectors/bc0-valid/product-assembly-resolution-conflict.json");
    _ = ReadApplicationPayload<ProductAssemblySaveResult>(
        "application/v0.1/vectors/bc0-valid/product-assembly-save-result.json");
    _ = ReadApplicationPayload<ProductAssemblyConditionalSaveResult>(
        "application/v0.1/vectors/bc0-valid/product-assembly-conditional-save-conflict.json");

    var digest = Sha256Digest.Compute("bc0-contract-negative"u8);
    Expect<ArgumentException>(() => _ = new ProductAssemblyFinding(
        "NOT_A_PEP_CODE", PepErrorCategory.Validation, "rule", "/path", "message", ValidationSeverity.Error));
    Expect<ArgumentException>(() => _ = new ProductAssemblyResolutionResult(
        digest, "current", null, ["conflict"]));
    Expect<ArgumentException>(() => _ = new ProductAssemblyResolutionResult(
        digest, snapshotId, null, ["z-conflict", "a-conflict"]));
    Expect<ArgumentException>(() => _ = new ProductAssemblyValidationResult(
        default, snapshotId, []));
    Expect<ArgumentException>(() => _ = new ProductAssemblyResolutionResult(
        default, snapshotId, null, ["conflict"]));
    Expect<ArgumentException>(() => _ = new SaveProductAssemblyCommand(
        identity, opened.Bundle, default));

    ExpectAny(() => ReadApplicationPayload<ListProductComponentsQuery>(
        "application/v0.1/vectors/bc0-invalid/list-product-components-missing-snapshot.json"));
    ExpectAny(() => ReadApplicationPayload<ProductAssemblyResolutionResult>(
        "application/v0.1/vectors/bc0-invalid/product-assembly-resolution-empty-failure.json"));
    ExpectAny(() => ReadApplicationPayload<ProductAssemblyConditionalSaveResult>(
        "application/v0.1/vectors/bc0-invalid/product-assembly-conditional-save-saved-without-payload.json"));
    ExpectAny(() => ReadApplicationPayload<OpenProductAssemblyQuery>(
        "application/v0.1/vectors/bc0-invalid/product-assembly-query-unknown-field.json"));
    ExpectAny(() => ReadApplicationPayload<ProductAssemblySaveResult>(
        "application/v0.1/vectors/bc0-invalid/product-assembly-save-wrong-asset-kinds.json"));
    return Task.CompletedTask;
}

static T RoundTrip<T>(T value) where T : notnull =>
    JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, PepContractJson.Options), PepContractJson.Options)
    ?? throw new InvalidOperationException($"{typeof(T).Name} round trip was empty.");

static T ReadApplicationPayload<T>(string path)
{
    using var document = JsonDocument.Parse(ReadContract(path));
    return document.RootElement.GetProperty("payload").Deserialize<T>(PepContractJson.Options)
        ?? throw new InvalidOperationException($"Application vector payload was empty: {path}");
}

static ProductAssemblyRevisionBundle CreateReferenceProductAssembly()
{
    var definition = ProductCompositionContractParser.ParseProductDefinitionV02(
        ReadContract("product-definition/v0.2/vectors/valid/reference-product.json"));
    var definitionBytes = Pep8IdentityProjection.CreateProductDefinitionV02SemanticProjection(definition);
    var definitionDigest = Pep8IdentityProjection.ComputeProductDefinitionV02SemanticDigest(definition);
    var openedDefinition = new OpenedDefinition(
        new DefinitionSummary(
            definition.Identity.ProductId,
            definition.Identity.ProductVersion,
            definition.Identity.DisplayName,
            definitionDigest,
            DefinitionRevision.ComputeSourceRevision(definitionBytes)),
        definitionBytes,
        new CanonicalDocument(ProjectionVersions.DefinitionSemanticV2, definitionDigest, definitionBytes));

    var compositionBytes = Pep8IdentityProjection.CreateCompositionProjection(
        ProductCompositionContractParser.ParseComposition(
            ReadContract("product-composition/v1/vectors/valid/reference-product.json")));
    var uiBytes = Pep8IdentityProjection.CreateUiCompositionProjection(
        ProductCompositionContractParser.ParseUiComposition(
            ReadContract("product-ui-composition/v1/vectors/valid/reference-product.json")));
    var hintBytes = Pep8IdentityProjection.CreateEditorHintsStorageBytes(
        ProductCompositionContractParser.ParseEditorHints(
            ReadContract("editor-hints/v1/vectors/valid/reference-shell.json")));
    return new ProductAssemblyRevisionBundle(
        openedDefinition,
        Snapshot(ProductCatalogAssetKinds.ProductComposition, definition.ProductComposition.AssetId, definition.ProductComposition.Version, compositionBytes),
        Snapshot(ProductCatalogAssetKinds.ProductUiComposition, definition.ProductUiComposition.AssetId, definition.ProductUiComposition.Version, uiBytes),
        Snapshot(ProductCatalogAssetKinds.EditorHints, "hints.reference.shell", "1.0.0", hintBytes),
        "pep8-bc0-conformance",
        new DateTimeOffset(2026, 8, 26, 0, 0, 0, TimeSpan.Zero));
}

static AssetSnapshot Snapshot(string kind, string id, string version, ReadOnlySpan<byte> bytes)
{
    var copy = bytes.ToArray();
    return new AssetSnapshot(new AssetIdentity(kind, id, version, Sha256Digest.Compute(copy)), copy);
}

static void ExpectAny(Action action)
{
    try
    {
        action();
    }
    catch (Exception)
    {
        return;
    }
    throw new Exception("Expected an exception, but the action succeeded.");
}

static Task ProjectionRegistryMatchesCode()
{
    using var document = JsonDocument.Parse(ReadContract("registries/projection-registry.json"));
    var registered = document.RootElement.GetProperty("projections").EnumerateArray()
        .Select(item => item.GetString()!)
        .Order(StringComparer.Ordinal)
        .ToArray();
    var code = ProjectionVersions.All.Order(StringComparer.Ordinal).ToArray();
    Assert(registered.SequenceEqual(code, StringComparer.Ordinal), "Projection registry differs from code constants.");
    return Task.CompletedTask;
}

static Task ErrorRegistryIsUnique()
{
    using var document = JsonDocument.Parse(ReadContract("registries/error-registry.json"));
    var errors = document.RootElement.GetProperty("errors").EnumerateArray().ToArray();
    var codes = errors.Select(item => item.GetProperty("code").GetString()!).ToArray();
    Assert(codes.Length == codes.Distinct(StringComparer.Ordinal).Count(), "Error registry contains duplicate codes.");
    Assert(PepDomainErrorCodes.All.All(code => codes.Contains(code, StringComparer.Ordinal)), "A Domain error code is not registered.");
    var categories = new HashSet<string>(["validation", "conflict", "concurrency", "not_found", "integrity", "execution", "canceled", "publication", "internal"], StringComparer.Ordinal);
    Assert(errors.All(item => categories.Contains(item.GetProperty("category").GetString()!)), "Error registry contains an unknown category.");
    return Task.CompletedTask;
}

static Task ApplicationSchemaCoversPublicMessages()
{
    using var document = JsonDocument.Parse(ReadContract("application/v0.1/schema.json"));
    var root = document.RootElement;
    var messages = root.GetProperty("properties").GetProperty("message_type").GetProperty("enum")
        .EnumerateArray().Select(item => item.GetString()!).ToArray();
    var definitions = root.GetProperty("$defs");
    Assert(messages.Length == messages.Distinct(StringComparer.Ordinal).Count(), "Application Schema contains duplicate message types.");
    Assert(messages.All(message => definitions.TryGetProperty(message, out _)), "Application Schema message has no payload definition.");
    Assert(root.GetProperty("allOf").GetArrayLength() == messages.Length, "Application Schema does not bind every discriminator to its payload.");
    return Task.CompletedTask;
}

static Task ContractJsonUsesMachineScalarShapes()
{
    var operation = new DerivationOperationSnapshot(
        new OperationId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
        new BuildRecordId("br-json"),
        DerivationState.CancelRequested,
        DerivationStage.SealCandidate,
        "sha256:request",
        true,
        3,
        new DateTimeOffset(2026, 8, 13, 0, 0, 0, TimeSpan.Zero));
    var json = JsonSerializer.Serialize(operation, PepContractJson.Options);
    using var document = JsonDocument.Parse(json);
    var root = document.RootElement;
    Assert(root.GetProperty("operation_id").GetString() == "op-11111111-1111-1111-1111-111111111111", "Operation ID did not serialize as an opaque scalar.");
    Assert(root.GetProperty("build_record_id").GetString() == "br-json", "Build Record ID did not serialize as an opaque scalar.");
    Assert(root.GetProperty("state").GetString() == "cancel_requested", "Enum did not serialize as snake-case text.");
    Assert(root.GetProperty("stage").GetString() == "seal_candidate", "Stage did not serialize as snake-case text.");

    var source = new byte[] { 1, 2, 3 };
    using var create = JsonDocument.Parse(JsonSerializer.Serialize(new CreateDefinitionCommand(source), PepContractJson.Options));
    Assert(create.RootElement.GetProperty("source_bytes").GetString() == Convert.ToBase64String(source), "Binary source did not use the machine Schema field.");
    using var open = JsonDocument.Parse(JsonSerializer.Serialize(new OpenDefinitionQuery(new DefinitionIdentity("mock.camera-viewer", "0.1.0")), PepContractJson.Options));
    Assert(open.RootElement.GetProperty("identity").GetProperty("product_id").GetString() == "mock.camera-viewer", "Nested Definition identity does not match the machine Schema.");
    using var save = JsonDocument.Parse(JsonSerializer.Serialize(
        new SaveDefinitionCommand(new DefinitionIdentity("mock.camera-viewer", "0.1.0"), source, Sha256Digest.Compute(source)),
        PepContractJson.Options));
    Assert(save.RootElement.GetProperty("expected_source_revision").GetString()?.StartsWith("sha256:", StringComparison.Ordinal) == true, "SHA-256 did not serialize as the registered scalar.");

    AssertJsonRejected<OperationId>("\"11111111-1111-1111-1111-111111111111\"", "Operation ID without its canonical prefix was accepted.");
    AssertJsonRejected<PublishOperationId>("\"11111111-1111-1111-1111-111111111111\"", "Publish operation ID without its canonical prefix was accepted.");
    AssertJsonRejected<EventId>("\"11111111-1111-1111-1111-111111111111\"", "Event ID without its canonical prefix was accepted.");
    AssertJsonRejected<Sha256Digest>($"\"{Sha256Digest.Compute(source).Hex}\"", "SHA-256 without its canonical prefix was accepted.");

    var error = new PepError(
        "PEP.TEST.INVALID",
        PepErrorCategory.Validation,
        "F-MODEL",
        "TEST-001",
        "Invalid test input.",
        PepRetryability.Never,
        Array.Empty<string>());
    using var serializedError = JsonDocument.Parse(JsonSerializer.Serialize(error, PepContractJson.Options));
    Assert(serializedError.RootElement.GetProperty("evidence_refs").ValueKind == JsonValueKind.Array, "PepError omitted the required evidence_refs array.");
    return Task.CompletedTask;
}

static Task ApprovedDefinitionIdentityGolden()
{
    var yamlSource = ReadApprovedExample("product-definition.example.yaml");
    var semanticGolden = TrimSingleFinalLineEnding(ReadApprovedExample("definition-semantic.canonical.json"));
    var formalJson = ReadContract("product-definition/v0.1/vectors/valid/minimal.json");
    var parsed = ProductDefinitionParser.Parse(formalJson);
    var actualSemantic = ProductDefinitionParser.CreateSemanticProjection(parsed);
    Assert(actualSemantic.AsSpan().SequenceEqual(semanticGolden), "Formal Product Definition v0.1 vector differs from the migrated YAML semantic object.");

    using var record = JsonDocument.Parse(ReadApprovedExample("build-record.example.json"));
    var derivation = record.RootElement.GetProperty("derivation");
    Assert($"sha256:{Sha256Digest.Compute(semanticGolden).Hex}" == derivation.GetProperty("definition_semantic_digest").GetString(), "Definition semantic digest differs from the approved Build Record.");
    Assert($"sha256:{DefinitionRevision.ComputeSourceRevision(yamlSource).Hex}" == derivation.GetProperty("definition_source_revision").GetString(), "Definition source revision differs from the migrated YAML bytes.");
    return Task.CompletedTask;
}

static Task ApprovedPlanIdentityGolden()
{
    var source = ReadApprovedExample("resolved-product-plan.example.json");
    using var document = JsonDocument.Parse(source);
    var expectedVariant = document.RootElement.GetProperty("variant_id").GetString();
    var expectedDigest = document.RootElement.GetProperty("plan_digest").GetString();
    var actualDigest = PepIdentityProjection.ComputePlanDigest(source);
    Assert(PepIdentityProjection.ComputeVariantId(source) == expectedVariant, "Variant ID differs from the approved example.");
    Assert($"sha256:{actualDigest.Hex}" == expectedDigest, "Plan digest differs from the approved example.");

    var golden = TrimSingleFinalLineEnding(ReadApprovedExample("plan-core.canonical.json"));
    var actual = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(document.RootElement.GetProperty("plan_core").GetRawText()));
    Assert(actual.AsSpan().SequenceEqual(golden), "Plan Core canonical bytes differ from the approved Golden.");
    return Task.CompletedTask;
}

static Task ApprovedDistributionIdentityGolden()
{
    var manifest = ReadApprovedExample("distribution-manifest.example.json");
    using var document = JsonDocument.Parse(manifest);
    var root = document.RootElement;
    var payloadDigest = PepIdentityProjection.ComputePayloadManifestDigest(manifest);
    var unsignedDigest = PepIdentityProjection.ComputeUnsignedManifestDigest(manifest);
    Assert($"sha256:{payloadDigest.Hex}" == root.GetProperty("payload_manifest_digest").GetString(), "Payload Manifest digest differs from the approved example.");
    Assert(PepIdentityProjection.ComputeDistributionId(manifest) == root.GetProperty("distribution_id").GetString(), "Distribution ID differs from the approved example.");

    var successfulRecord = ReadApprovedExample("build-record.example.json");
    using var record = JsonDocument.Parse(successfulRecord);
    var candidate = record.RootElement.GetProperty("candidate_distribution");
    Assert($"sha256:{unsignedDigest.Hex}" == candidate.GetProperty("unsigned_manifest_digest").GetString(), $"Unsigned Manifest digest differs: actual={unsignedDigest.Hex}.");
    var candidateId = PepIdentityProjection.ComputeCandidateId(
        root.GetProperty("distribution_id").GetString()!,
        unsignedDigest,
        root.GetProperty("signature").GetString()!);
    Assert(candidateId == candidate.GetProperty("candidate_id").GetString(), $"Candidate ID differs: actual={candidateId}.");
    return Task.CompletedTask;
}

static Task PayloadManifestRejectsInvalidOrCollidingPaths()
{
    Expect<PepCanonicalizationException>(() => PepIdentityProjection.ComputePayloadManifestDigest(
        CreatePayloadManifest("windows-x64", "{\"path\":\"bin/a.dll\",\"type\":\"library\",\"sha256\":\"aa\",\"size_bytes\":1},{\"path\":\"bin/a.dll\",\"type\":\"library\",\"sha256\":\"bb\",\"size_bytes\":1}")));
    Expect<PepCanonicalizationException>(() => PepIdentityProjection.ComputePayloadManifestDigest(
        CreatePayloadManifest("windows-x64", "{\"path\":\"Bin/App.dll\",\"type\":\"library\",\"sha256\":\"aa\",\"size_bytes\":1},{\"path\":\"bin/APP.DLL\",\"type\":\"library\",\"sha256\":\"bb\",\"size_bytes\":1}")));
    Expect<PepCanonicalizationException>(() => PepIdentityProjection.ComputePayloadManifestDigest(
        CreatePayloadManifest("windows-x64", "{\"path\":\"../evil.dll\",\"type\":\"library\",\"sha256\":\"aa\",\"size_bytes\":1}")));
    Expect<PepCanonicalizationException>(() => PepIdentityProjection.ComputePayloadManifestDigest(
        CreatePayloadManifest("windows-x64", "{\"path\":\"bin\\\\evil.dll\",\"type\":\"library\",\"sha256\":\"aa\",\"size_bytes\":1}")));

    _ = PepIdentityProjection.ComputePayloadManifestDigest(
        CreatePayloadManifest("linux-x64", "{\"path\":\"Bin/App.dll\",\"type\":\"library\",\"sha256\":\"aa\",\"size_bytes\":1},{\"path\":\"bin/APP.DLL\",\"type\":\"library\",\"sha256\":\"bb\",\"size_bytes\":1}"));
    return Task.CompletedTask;
}

static Task ApprovedBuildRecordHashGoldens()
{
    foreach (var name in new[]
             {
                 "build-record.example.json",
                 "build-record.failed.example.json",
                 "build-record.canceled.example.json",
                 "build-record.process-lost.example.json"
             })
    {
        var source = ReadApprovedExample(name);
        using var document = JsonDocument.Parse(source);
        var expected = document.RootElement.GetProperty("record_hash").GetString();
        var actual = PepIdentityProjection.ComputeBuildRecordHash(source);
        Assert($"sha256:{actual.Hex}" == expected, $"Build Record hash differs for {name}: actual={actual.Hex}.");
    }

    return Task.CompletedTask;
}

static Task DerivationTerminalStateIsIrreversible()
{
    Assert(OperationStateMachine.CanTransition(DerivationState.Running, DerivationState.Succeeded), "Expected running -> succeeded.");
    Assert(!OperationStateMachine.CanTransition(DerivationState.Succeeded, DerivationState.Running), "Terminal state regressed.");
    Assert(!OperationStateMachine.CanTransition(DerivationState.Failed, DerivationState.Queued), "Terminal state retried in place.");
    return Task.CompletedTask;
}

static Task PublishCommittingUsesBindingVisibility()
{
    Assert(OperationStateMachine.CanTransition(PublishState.Validating, PublishState.Failed, bindingVisible: false), "Pre-binding validation failure must be expressible.");
    Assert(OperationStateMachine.CanTransition(PublishState.Committing, PublishState.Failed, bindingVisible: false), "Committing operation could not fail before binding visibility.");
    Assert(OperationStateMachine.CanTransition(PublishState.Committing, PublishState.Succeeded, bindingVisible: true), "Committing must close to succeeded after binding visibility.");
    Assert(!OperationStateMachine.CanTransition(PublishState.Committing, PublishState.Failed, bindingVisible: true), "Binding-visible operation could report failed.");
    Assert(!OperationStateMachine.CanTransition(PublishState.Committing, PublishState.Succeeded, bindingVisible: false), "Publish succeeded without a visible binding.");
    return Task.CompletedTask;
}

static Task CandidatePublishedIsNotMutableStorageState()
{
    Assert(Enum.GetNames<CandidateStorageState>().SequenceEqual(["Staging", "Sealed", "Quarantined"]), "Candidate storage state invented mutable Published state.");
    Assert(!OperationStateMachine.CanTransition(CandidateStorageState.Quarantined, CandidateStorageState.Sealed), "Quarantined candidate became sealed again.");
    return Task.CompletedTask;
}

static Task DefinitionConditionalSaveResultRejectsInvalidCombinations()
{
    var saved = new DefinitionSaveResult(new Sha256Digest(new string('a', 64)), new Sha256Digest(new string('b', 64)));
    Expect<ArgumentException>(() => _ = new DefinitionConditionalSaveResult(DefinitionSaveOutcome.Saved, null));
    Expect<ArgumentException>(() => _ = new DefinitionConditionalSaveResult(DefinitionSaveOutcome.NotFound, saved));
    Expect<ArgumentException>(() => _ = new DefinitionConditionalSaveResult(DefinitionSaveOutcome.RevisionConflict, saved));
    Expect<ArgumentOutOfRangeException>(() => _ = new DefinitionConditionalSaveResult((DefinitionSaveOutcome)999, null));
    return Task.CompletedTask;
}

static async Task DefinitionConditionalSaveAllowsOnlyOneWriter()
{
    var repository = new InMemoryDefinitionRepository();
    var source = ReadContract("product-definition/v0.1/vectors/valid/minimal.json");
    var opened = InMemoryDefinitionRepository.Open(source);
    Assert(await repository.CreateIfAbsentAsync(opened, default), "Definition create failed.");

    var updatedText = Encoding.UTF8.GetString(source).Replace("Mock Camera Viewer", "Mock Camera Viewer Updated", StringComparison.Ordinal);
    var updated = Encoding.UTF8.GetBytes(updatedText);
    var first = await repository.ConditionalSaveAsync(
        opened.Summary.ProductId,
        opened.Summary.ProductVersion,
        opened.Summary.SourceRevision,
        updated,
        default);
    var second = await repository.ConditionalSaveAsync(
        opened.Summary.ProductId,
        opened.Summary.ProductVersion,
        opened.Summary.SourceRevision,
        source,
        default);

    Assert(first.Outcome == DefinitionSaveOutcome.Saved && first.Saved is not null, "First conditional writer was rejected.");
    Assert(second.Outcome == DefinitionSaveOutcome.RevisionConflict && second.Saved is null,
        "Stale source revision did not produce the approved concurrency outcome.");

    var missingSource = Encoding.UTF8.GetBytes(
        Encoding.UTF8.GetString(source).Replace("mock.camera-viewer", "mock.missing-viewer", StringComparison.Ordinal));
    var missing = await repository.ConditionalSaveAsync(
        "mock.missing-viewer",
        opened.Summary.ProductVersion,
        opened.Summary.SourceRevision,
        missingSource,
        default);
    Assert(missing.Outcome == DefinitionSaveOutcome.NotFound && missing.Saved is null,
        "Missing Definition was not distinguishable from a stale revision.");
    Assert(await repository.OpenAsync("mock.missing-viewer", opened.Summary.ProductVersion, default) is null,
        "Rejected missing save created repository bytes.");
}

static async Task IdempotencySameRequestReturnsOriginalIdentity()
{
    var store = new InMemoryIdempotencyStore();
    var original = new IdempotencyEntry(OperationKind.Derivation, "key-1", "digest-a", IdempotencyState.Pending, "op-original", null);
    var retry = original with { OperationIdentity = "op-must-not-replace" };
    var first = await store.BeginAsync(original, default);
    var second = await store.BeginAsync(retry, default);
    Assert(first.Status == IdempotencyBeginStatus.Created, "Initial idempotency entry was not created.");
    Assert(second.Status == IdempotencyBeginStatus.ExistingSameRequest, "Same request was not recognized.");
    Assert(second.Entry.OperationIdentity == "op-original", "Retry replaced the original operation identity.");
}

static async Task IdempotencySameKeyDifferentDigestConflicts()
{
    var store = new InMemoryIdempotencyStore();
    var original = new IdempotencyEntry(OperationKind.Publish, "key-1", "digest-a", IdempotencyState.Pending, "pub-original", null);
    await store.BeginAsync(original, default);
    var conflict = await store.BeginAsync(original with { RequestDigest = "digest-b", OperationIdentity = "pub-other" }, default);
    Assert(conflict.Status == IdempotencyBeginStatus.Conflict, "Same key with another request digest did not conflict.");
    Assert(conflict.Entry.OperationIdentity == "pub-original", "Conflict changed the original identity.");
}

static async Task PlanBlobBeforeRecordReferenceIsUnobservable()
{
    var planStore = new InMemoryPlanBlobStore();
    var recordStore = new InMemoryRecordStore();
    var plan = CreatePlanDocument("{\"capabilities\":[\"cap.a\"],\"version\":1}");
    var planRef = await planStore.PutIfAbsentAsync(plan, default);
    var recordId = new BuildRecordId("br-plan-orphan");
    await recordStore.CreateDraftIfAbsentAsync(recordId, OperationId.New(), "request-a", default);
    var record = await recordStore.GetAsync(recordId, default);
    Assert(await planStore.VerifyAsync(planRef, default), "Plan blob was not stored by digest.");
    Assert(record is not null && !record.Contains("plan", StringComparison.OrdinalIgnoreCase), "Unattached Plan became visible through the Record.");
}

static async Task RecordPlanReferenceIsAppendOnce()
{
    var recordStore = new InMemoryRecordStore();
    var recordId = new BuildRecordId("br-plan-attach");
    await recordStore.CreateDraftIfAbsentAsync(recordId, OperationId.New(), "request-a", default);
    const string fact = "{\"plan_ref\":\"pep://plan/one\"}";
    Assert(await recordStore.AppendFactOnceAsync(recordId, "plan_ref", fact, default), "Initial Plan reference append failed.");
    Assert(await recordStore.AppendFactOnceAsync(recordId, "plan_ref", fact, default), "Idempotent Plan reference replay failed.");
    Assert(!await recordStore.AppendFactOnceAsync(recordId, "plan_ref", "{\"plan_ref\":\"pep://plan/two\"}", default), "Plan reference was overwritten.");
    var recovered = await recordStore.GetAsync(recordId, default);
    Assert(recovered?.Contains("pep://plan/one", StringComparison.Ordinal) == true, "Attached Plan reference was not recoverable from the draft Record.");
    using var recoveredDocument = JsonDocument.Parse(recovered!);
    Assert(
        recoveredDocument.RootElement.GetProperty("facts").GetProperty("plan_ref").ValueKind == JsonValueKind.Object,
        "Draft Record encoded an appended fact as a JSON string instead of an embedded fact object.");
}

static async Task SealedCandidateBeforeRecordFinalizeIsQuarantined()
{
    var candidateStore = new InMemoryCandidateStore();
    var recordStore = new InMemoryRecordStore();
    var operationStore = new InMemoryOperationStore();
    var operationId = OperationId.New();
    var recordId = new BuildRecordId("br-seal-window");
    var operation = new DerivationOperationSnapshot(operationId, recordId, DerivationState.Running, DerivationStage.FinalizeRecord, "request", false, 1, DateTimeOffset.UtcNow);
    await operationStore.CreateIfAbsentAsync(operation, default);
    var lease = await operationStore.TryAcquireOwnerAsync(operationId, "recovery-host", default)
        ?? throw new InvalidOperationException("Recovery owner lease not acquired.");
    await recordStore.CreateDraftIfAbsentAsync(recordId, operationId, "request", default);
    var candidate = CreateCandidate("candidate-seal-window", "distribution-seal-window", recordId);
    await candidateStore.SealAsync(candidate, "distribution"u8.ToArray(), default);

    // Recovery after Candidate seal but before a succeeded Record finalization.
    Assert(await candidateStore.QuarantineAsync(candidate.CandidateId, "process_lost", default), "Orphan Candidate was not quarantined.");
    Assert(await recordStore.FinalizeOnceAsync(recordId, "failed", "{\"outcome\":\"failed\",\"code\":\"process_lost\"}", default), "Failed Record finalization failed.");
    var failed = operation with { State = DerivationState.Failed, NextEventSequence = 2 };
    Assert(await operationStore.CompareExchangeWithOutboxAsync(operationId, 0, failed, CreateOutbox(operationId, 1, "operation.failed"), OwnerFence.FromLease(lease), default), "Operation did not close as failed.");
    var stored = await candidateStore.GetAsync(candidate.CandidateId, default);
    Assert(stored?.StorageState == CandidateStorageState.Quarantined, "Recovery exposed a false successful Candidate.");
}

static async Task FinalizedRecordRecoveryOnlyAdvancesOperation()
{
    var recordStore = new InMemoryRecordStore();
    var operationStore = new InMemoryOperationStore();
    var operationId = OperationId.New();
    var recordId = new BuildRecordId("br-finalized-window");
    var running = new DerivationOperationSnapshot(operationId, recordId, DerivationState.Running, DerivationStage.FinalizeRecord, "request", false, 1, DateTimeOffset.UtcNow);
    await operationStore.CreateIfAbsentAsync(running, default);
    var lease = await operationStore.TryAcquireOwnerAsync(operationId, "recovery-host", default)
        ?? throw new InvalidOperationException("Recovery owner lease not acquired.");
    await recordStore.CreateDraftIfAbsentAsync(recordId, operationId, "request", default);
    Assert(await recordStore.FinalizeOnceAsync(recordId, "succeeded", "{\"outcome\":\"succeeded\"}", default), "Record finalization failed.");

    var succeeded = running with { State = DerivationState.Succeeded, NextEventSequence = 2 };
    Assert(await operationStore.CompareExchangeWithOutboxAsync(operationId, 0, succeeded, CreateOutbox(operationId, 1, "operation.succeeded"), OwnerFence.FromLease(lease), default), "Recovery did not advance Operation.");
    Assert(await recordStore.FinalizeOnceAsync(recordId, "succeeded", "{\"outcome\":\"succeeded\"}", default), "Idempotent Record readback failed.");
    Assert(!await recordStore.FinalizeOnceAsync(recordId, "failed", "{\"outcome\":\"failed\"}", default), "Recovery rewrote a finalized Record.");
}

static async Task ReleaseKeyCannotBindAnotherCandidate()
{
    var repository = new InMemoryReleaseRepository();
    var lease = await repository.TryAcquireWriterAsync("test-owner", default) ?? throw new InvalidOperationException("Writer lease not acquired.");
    var first = CreateBindingRequest("stable", "candidate-a", "distribution-shared", "publication-a");
    var second = CreateBindingRequest("stable", "candidate-b", "distribution-shared", "publication-b");
    await repository.CommitBindingAsync(OwnerFence.FromLease(lease), first, default);
    await ExpectAsync<InvalidOperationException>(() => repository.CommitBindingAsync(OwnerFence.FromLease(lease), second, default).AsTask());
    var stored = await repository.ReadBindingAsync("stable", default);
    Assert(stored is not null && stored.CandidateId == first.CandidateId, "Release key binding changed after conflict.");
}

static async Task PublicationReceiptRebuildIsDeterministic()
{
    var publishedUtc = new DateTimeOffset(2026, 8, 13, 0, 0, 7, TimeSpan.Zero);
    var repository = new InMemoryReleaseRepository(() => publishedUtc);
    var lease = await repository.TryAcquireWriterAsync("test-owner", default) ?? throw new InvalidOperationException("Writer lease not acquired.");
    var request = CreateBindingRequest("stable", "candidate-a", "distribution-a", "publication-a");
    var committed = await repository.CommitBindingAsync(OwnerFence.FromLease(lease), request, default);
    var recovered = await repository.ReadBindingAsync("stable", default) ?? throw new InvalidOperationException("Binding not recoverable.");
    Assert(PublicationReceipt.FromBinding(committed) == PublicationReceipt.FromBinding(recovered), "Receipt reconstruction changed binding facts.");
    Assert(committed.PublishedUtc == publishedUtc && committed.BindingVersion == 1, "ReleaseRepo did not determine immutable commit facts.");
}

static async Task EventReconnectReadsAfterSequence()
{
    var store = new InMemoryEventStore();
    var operationId = OperationId.New();
    for (var sequence = 1; sequence <= 3; sequence++)
    {
        var eventId = EventId.New();
        await store.AppendIfAbsentAsync(new OperationEvent(eventId, OperationKind.Derivation, operationId.ToString(), sequence, $"event.{sequence}", DateTimeOffset.UtcNow, null, null, null, null, [], null), default);
    }

    var first = await store.ReadAfterAsync(OperationKind.Derivation, operationId.ToString(), 0, 2, default);
    var second = await store.ReadAfterAsync(OperationKind.Derivation, operationId.ToString(), first.Items[^1].Sequence, 2, default);
    Assert(first.Items.Select(item => item.Sequence).SequenceEqual([1L, 2L]), "First event page is not ordered.");
    Assert(second.Items.Select(item => item.Sequence).SequenceEqual([3L]), "Reconnect did not continue after sequence.");
}

static Task CancelRequestedIsNotCanceled()
{
    Assert(!DerivationState.CancelRequested.IsTerminal(), "A cancellation request was reported as terminal.");
    Assert(OperationStateMachine.CanTransition(DerivationState.Running, DerivationState.CancelRequested), "Running Operation cannot request cancellation.");
    Assert(!OperationStateMachine.CanTransition(DerivationState.CancelRequested, DerivationState.Succeeded), "Cancel-requested Operation skipped executor confirmation and Record closure.");
    return Task.CompletedTask;
}

static async Task CrashInjectionExposesFiveCommitBoundaries()
{
    var points = Enum.GetValues<PepCrashPoint>();
    Assert(points.SequenceEqual([
        PepCrashPoint.StartAfterRecordDraft,
        PepCrashPoint.AttachPlanAfterBlobPut,
        PepCrashPoint.SealAfterCandidateSeal,
        PepCrashPoint.FinalizeAfterRecordFinalize,
        PepCrashPoint.PublishAfterBindingCommit
    ]), "Crash injection boundary set changed.");

    foreach (var point in points)
    {
        var injector = new SelectedPointCrashInjector(point);
        await ExpectAsync<PepInjectedCrashException>(() => injector.HitAsync(point, "operation", default).AsTask());
    }
}

static async Task ReusablePortContractsPassInMemoryAdapters()
{
    await PepPortContract.VerifyIdempotencyStoreAsync(new InMemoryIdempotencyStore());
    var operationId = OperationId.New();
    var first = new OperationEvent(EventId.New(), OperationKind.Derivation, operationId.ToString(), 1, "one", DateTimeOffset.UtcNow, null, null, null, null, [], null);
    var second = new OperationEvent(EventId.New(), OperationKind.Derivation, operationId.ToString(), 2, "two", DateTimeOffset.UtcNow, null, null, null, null, [], null);
    await PepPortContract.VerifyEventStoreAsync(new InMemoryEventStore(), first, second);
}

static async Task OutboxReplaysAfterStateCas()
{
    var operationStore = new InMemoryOperationStore();
    var eventStore = new InMemoryEventStore();
    var (initial, running, outbox, operationEvent) = CreateOperationTransition();
    Assert(await operationStore.CreateIfAbsentAsync(initial, default), "Operation create failed.");
    var lease = await operationStore.TryAcquireOwnerAsync(initial.OperationId, "test-host", default)
        ?? throw new InvalidOperationException("Owner lease not acquired.");
    Assert(await operationStore.CompareExchangeWithOutboxAsync(initial.OperationId, 0, running, outbox, OwnerFence.FromLease(lease), default), "CAS with outbox failed.");

    // Crash window: state CAS is durable, EventStore append has not happened.
    var pending = await operationStore.ReadPendingOutboxAsync(initial.OperationId, default);
    Assert(pending.Count == 1, "State transition lost its durable outbox event.");
    Assert(await eventStore.AppendIfAbsentAsync(pending[0].Payload, default), "Recovery append failed.");
    Assert(pending[0].Payload == operationEvent, "Outbox did not preserve the exact OperationEvent payload.");
    Assert(await operationStore.AcknowledgeOutboxAsync(initial.OperationId, outbox.EventId, default), "Outbox ack failed.");
    var page = await eventStore.ReadAfterAsync(OperationKind.Derivation, initial.OperationId.ToString(), 0, 10, default);
    Assert(page.Items.Count == 1, "Recovered event is not readable.");
}

static async Task OutboxReplayAfterEventAppendIsIdempotent()
{
    var operationStore = new InMemoryOperationStore();
    var eventStore = new InMemoryEventStore();
    var (initial, running, outbox, operationEvent) = CreateOperationTransition();
    Assert(await operationStore.CreateIfAbsentAsync(initial, default), "Operation create failed.");
    var lease = await operationStore.TryAcquireOwnerAsync(initial.OperationId, "test-host", default)
        ?? throw new InvalidOperationException("Owner lease not acquired.");
    Assert(await operationStore.CompareExchangeWithOutboxAsync(initial.OperationId, 0, running, outbox, OwnerFence.FromLease(lease), default), "CAS with outbox failed.");
    Assert(await eventStore.AppendIfAbsentAsync(outbox.Payload, default), "First append failed.");

    // Crash window: append succeeded, outbox ack did not.
    Assert(!await eventStore.AppendIfAbsentAsync(outbox.Payload, default), "Replay created a duplicate event.");
    Assert(await operationStore.AcknowledgeOutboxAsync(initial.OperationId, outbox.EventId, default), "Outbox ack failed.");
    var page = await eventStore.ReadAfterAsync(OperationKind.Derivation, initial.OperationId.ToString(), 0, 10, default);
    Assert(page.Items.Count == 1 && page.Items[0].Sequence == 1, "Replay changed sequence or event count.");
}

static async Task ExpiredOwnerRequiresExplicitAttestedTakeover()
{
    var now = new DateTimeOffset(2026, 8, 14, 8, 0, 0, TimeSpan.Zero);
    var store = new InMemoryOperationStore(() => now, TimeSpan.FromSeconds(30));
    var operation = CreateOperation(DerivationState.Queued, DerivationStage.Resolve);
    Assert(await store.CreateIfAbsentAsync(operation, default), "Operation create failed.");
    var original = await store.TryAcquireOwnerAsync(operation.OperationId, "host-a", default)
        ?? throw new InvalidOperationException("Initial owner lease not acquired.");
    now = now.AddMinutes(1);

    Assert(await store.TryAcquireOwnerAsync(operation.OperationId, "host-b", default) is null, "Ordinary acquire stole an expired owner slot.");
    var observed = await store.GetOwnerAsync(operation.OperationId, default);
    Assert(observed is not null && observed.Epoch == original.Epoch && observed.OwnerIdentity == "host-a", "Read-only owner observation changed or hid the expired owner.");
    Assert(await store.TryTakeoverExpiredOwnerAsync(
        operation.OperationId,
        original.Epoch,
        "host-b",
        new PreBuildNoExecutorAttestation(99),
        default) is null, "Takeover accepted a stale Operation version.");
}

static async Task OwnerTakeoverFencesOutOldHost()
{
    var now = new DateTimeOffset(2026, 8, 14, 8, 0, 0, TimeSpan.Zero);
    var store = new InMemoryOperationStore(() => now, TimeSpan.FromSeconds(30));
    var operation = CreateOperation(DerivationState.Queued, DerivationStage.Resolve);
    Assert(await store.CreateIfAbsentAsync(operation, default), "Operation create failed.");
    var oldLease = await store.TryAcquireOwnerAsync(operation.OperationId, "host-a", default)
        ?? throw new InvalidOperationException("Initial owner lease not acquired.");
    now = now.AddMinutes(1);

    var attestation = new PreBuildNoExecutorAttestation(0);
    var attempts = await Task.WhenAll(
        store.TryTakeoverExpiredOwnerAsync(operation.OperationId, oldLease.Epoch, "host-b", attestation, default).AsTask(),
        store.TryTakeoverExpiredOwnerAsync(operation.OperationId, oldLease.Epoch, "host-c", attestation, default).AsTask());
    var newLease = attempts.Single(item => item is not null)!;
    Assert(attempts.Count(item => item is not null) == 1 && newLease.Epoch == oldLease.Epoch + 1, "Concurrent takeover did not elect exactly one monotonically newer owner.");

    var oldFence = OwnerFence.FromLease(oldLease);
    Assert((await store.RenewOwnerAsync(operation.OperationId, oldFence, default)).Outcome == OwnerLeaseChangeOutcome.FenceMismatch, "Old owner renewed after takeover.");
    Assert((await store.ReleaseOwnerAsync(operation.OperationId, oldFence, default)).Outcome == OwnerLeaseChangeOutcome.FenceMismatch, "Old owner released the new owner.");
    var failed = operation with { State = DerivationState.Failed, NextEventSequence = 2 };
    var outbox = CreateOutbox(operation.OperationId, 1, "operation.failed");
    Assert(!await store.CompareExchangeWithOutboxAsync(operation.OperationId, 0, failed, outbox, oldFence, default), "Old owner changed state after takeover.");
    Assert((await store.ReadPendingOutboxAsync(operation.OperationId, default)).Count == 0, "Fenced-out write leaked an outbox event.");
    Assert(await store.CompareExchangeWithOutboxAsync(operation.OperationId, 0, failed, outbox, OwnerFence.FromLease(newLease), default), "New owner could not close process_lost state.");
}

static async Task BuildStageTakeoverRequiresExecutorExitAttestation()
{
    var now = new DateTimeOffset(2026, 8, 14, 8, 0, 0, TimeSpan.Zero);
    var store = new InMemoryOperationStore(() => now, TimeSpan.FromSeconds(30));
    var operation = CreateOperation(DerivationState.Running, DerivationStage.Build);
    Assert(await store.CreateIfAbsentAsync(operation, default), "Operation create failed.");
    var oldLease = await store.TryAcquireOwnerAsync(operation.OperationId, "host-a", default)
        ?? throw new InvalidOperationException("Initial owner lease not acquired.");
    now = now.AddMinutes(1);

    Assert(await store.TryTakeoverExpiredOwnerAsync(
        operation.OperationId,
        oldLease.Epoch,
        "host-b",
        new PreBuildNoExecutorAttestation(0),
        default) is null, "Build-stage takeover guessed that no executor existed.");
    var attestation = new ExecutorConfirmedExitedAttestation(
        0,
        new BuildExecutionHandle("execution-1", "pid:42;start:2026-08-14T08:00:00Z"),
        now,
        "evidence://executor-exit/execution-1");
    Assert(await store.TryTakeoverExpiredOwnerAsync(operation.OperationId, oldLease.Epoch, "host-b", attestation, default) is not null, "Confirmed executor exit did not permit Build-stage takeover.");
}

static async Task OwnerRenewAndReleaseResultsAreDistinguishable()
{
    var now = new DateTimeOffset(2026, 8, 14, 8, 0, 0, TimeSpan.Zero);
    var store = new InMemoryOperationStore(() => now, TimeSpan.FromSeconds(30));
    var missing = await store.RenewOwnerAsync(OperationId.New(), new OwnerFence("missing", 1), default);
    Assert(missing.Outcome == OwnerLeaseChangeOutcome.OperationNotFound, "Missing operation result was not distinguishable.");

    var operation = CreateOperation(DerivationState.Queued, DerivationStage.Resolve);
    await store.CreateIfAbsentAsync(operation, default);
    var noOwner = await store.ReleaseOwnerAsync(operation.OperationId, new OwnerFence("none", 1), default);
    Assert(noOwner.Outcome == OwnerLeaseChangeOutcome.NoOwner, "No-owner result was not distinguishable.");
    var lease = await store.TryAcquireOwnerAsync(operation.OperationId, "host-a", default)
        ?? throw new InvalidOperationException("Owner lease not acquired.");
    now = now.AddMinutes(1);
    var expired = await store.RenewOwnerAsync(operation.OperationId, OwnerFence.FromLease(lease), default);
    Assert(expired.Outcome == OwnerLeaseChangeOutcome.LeaseExpired, "Expired lease result was not distinguishable.");
}

static async Task OwnerlessCasIsOnlyInitializingToQueued()
{
    var store = new InMemoryOperationStore();
    var initializing = CreateOperation(DerivationState.Initializing, DerivationStage.Initialize);
    await store.CreateIfAbsentAsync(initializing, default);
    var skippedToBuild = initializing with { State = DerivationState.Queued, Stage = DerivationStage.Build, NextEventSequence = 2 };
    Assert(!await store.CompareExchangeWithOutboxAsync(
        initializing.OperationId,
        0,
        skippedToBuild,
        CreateOutbox(initializing.OperationId, 1, "operation.queued"),
        null,
        default), "Ownerless bootstrap skipped directly into a build stage.");
    var queued = initializing with { State = DerivationState.Queued, NextEventSequence = 2 };
    Assert(await store.CompareExchangeWithOutboxAsync(
        initializing.OperationId,
        0,
        queued,
        CreateOutbox(initializing.OperationId, 1, "operation.queued"),
        null,
        default), "Ownerless initializing-to-queued bootstrap was rejected.");
    var running = queued with { State = DerivationState.Running, Stage = DerivationStage.Validate, NextEventSequence = 3 };
    Assert(!await store.CompareExchangeWithOutboxAsync(
        initializing.OperationId,
        1,
        running,
        CreateOutbox(initializing.OperationId, 2, "operation.running"),
        null,
        default), "Ownerless CAS escaped the single bootstrap exception.");
    Assert((await store.ReadPendingOutboxAsync(initializing.OperationId, default)).Count == 1, "Rejected ownerless CAS changed outbox state.");
}

static async Task RunningStageProgressIsFencedAndMonotonic()
{
    var store = new InMemoryOperationStore();
    var running = CreateOperation(DerivationState.Running, DerivationStage.Validate);
    await store.CreateIfAbsentAsync(running, default);
    var lease = await store.TryAcquireOwnerAsync(running.OperationId, "pipeline-host", default)
        ?? throw new InvalidOperationException("Pipeline owner was not acquired.");
    var resolve = running with { Stage = DerivationStage.Resolve, NextEventSequence = 2 };
    Assert(await store.CompareExchangeWithOutboxAsync(
        running.OperationId, 0, resolve, CreateOutbox(running.OperationId, 1, "stage.resolve"), OwnerFence.FromLease(lease), default),
        "Running Operation could not advance its stage.");
    var progress = resolve with { NextEventSequence = 3 };
    Assert(await store.CompareExchangeWithOutboxAsync(
        running.OperationId, 1, progress, CreateOutbox(running.OperationId, 2, "stage.resolve.progress"), OwnerFence.FromLease(lease), default),
        "Fenced same-stage progress event was rejected.");
    var regression = progress with { Stage = DerivationStage.Validate, NextEventSequence = 4 };
    Assert(!await store.CompareExchangeWithOutboxAsync(
        running.OperationId, 2, regression, CreateOutbox(running.OperationId, 3, "stage.regression"), OwnerFence.FromLease(lease), default),
        "Running Operation regressed its stage.");
    var materialize = progress with { Stage = DerivationStage.Materialize, NextEventSequence = 4 };
    Assert(!await store.CompareExchangeWithOutboxAsync(
        running.OperationId, 2, materialize, CreateOutbox(running.OperationId, 3, "stage.materialize"), new OwnerFence("wrong", lease.Epoch), default),
        "Stage progress bypassed owner fencing.");
    Assert((await store.ReadPendingOutboxAsync(running.OperationId, default)).Count == 2, "Rejected progress leaked an outbox event.");
}

static async Task CancellationRequestIsDurableLimitedAndIdempotent()
{
    var now = new DateTimeOffset(2026, 8, 16, 4, 0, 0, TimeSpan.Zero);
    var store = new InMemoryOperationStore(() => now);
    var running = CreateOperation(DerivationState.Running, DerivationStage.Build) with { UpdatedUtc = now };
    await store.CreateIfAbsentAsync(running, default);
    var lease = await store.TryAcquireOwnerAsync(running.OperationId, "pipeline-host", default)
        ?? throw new InvalidOperationException("Pipeline owner was not acquired.");
    var auditTime = now.AddMinutes(-5);
    var eventId = EventId.New();
    var requested = await store.RequestCancellationAsync(running.OperationId, eventId, auditTime, default);
    var requestedOperation = requested.Operation ?? throw new InvalidOperationException("Cancellation returned no Operation.");
    Assert(requested.Outcome == DerivationCancelRequestOutcome.Requested &&
           requestedOperation.Value.State == DerivationState.CancelRequested &&
           requestedOperation.Value.Stage == DerivationStage.Build &&
           requestedOperation.Value.CancelRequested,
        "Cancellation did not durably narrow the Operation state.");
    Assert(requestedOperation.Value.UpdatedUtc == now, "Caller audit time was used as Store operational time.");
    var pending = await store.ReadPendingOutboxAsync(running.OperationId, default);
    Assert(pending.Count == 1 && pending[0].Payload.OccurredUtc == auditTime && pending[0].EventId == eventId,
        "Cancellation audit event was not atomically persisted.");

    var replay = await store.RequestCancellationAsync(running.OperationId, EventId.New(), now, default);
    Assert(replay.Outcome == DerivationCancelRequestOutcome.AlreadyRequested && replay.Operation?.Version == 1,
        "Repeated cancellation was not a zero-write idempotent result.");
    Assert(!await store.CompareExchangeWithOutboxAsync(
        running.OperationId, 0, running with { Stage = DerivationStage.Package, NextEventSequence = 2 },
        CreateOutbox(running.OperationId, 1, "stale-owner-progress"), OwnerFence.FromLease(lease), default),
        "Owner progress CAS ignored the cancellation version change.");
    var canceled = requestedOperation.Value with
    {
        State = DerivationState.Canceled,
        Stage = DerivationStage.FinalizeRecord,
        NextEventSequence = 3,
        UpdatedUtc = now.AddSeconds(1)
    };
    Assert(await store.CompareExchangeWithOutboxAsync(
        running.OperationId, 1, canceled, CreateOutbox(running.OperationId, 2, "operation.canceled"), OwnerFence.FromLease(lease), default),
        "Owner could not close a confirmed cancellation.");
    var terminal = await store.RequestCancellationAsync(running.OperationId, EventId.New(), now, default);
    Assert(terminal.Outcome == DerivationCancelRequestOutcome.AlreadyTerminal && terminal.Operation?.Version == 2,
        "Terminal cancellation request was not a zero-write result.");

    var missing = await store.RequestCancellationAsync(OperationId.New(), EventId.New(), now, default);
    Assert(missing.Outcome == DerivationCancelRequestOutcome.OperationNotFound && missing.Operation is null,
        "Missing Operation cancellation outcome is ambiguous.");
    Expect<ArgumentException>(() => _ = new DerivationCancelRequestResult(DerivationCancelRequestOutcome.Requested, null));
    Expect<ArgumentException>(() => _ = new DerivationCancelRequestResult(
        DerivationCancelRequestOutcome.OperationNotFound,
        new Versioned<DerivationOperationSnapshot>(running, 0)));
}

static async Task SuccessCommitAndCancellationAreLinearized()
{
    var now = new DateTimeOffset(2026, 8, 16, 7, 50, 52, TimeSpan.Zero);

    var commitFirstStore = new InMemoryOperationStore(() => now);
    var commitFirst = CreateOperation(DerivationState.Running, DerivationStage.SealCandidate) with { UpdatedUtc = now };
    await commitFirstStore.CreateIfAbsentAsync(commitFirst, default);
    var commitLease = await commitFirstStore.TryAcquireOwnerAsync(commitFirst.OperationId, "pipeline-host", default)
        ?? throw new InvalidOperationException("Pipeline owner was not acquired.");
    var finalizing = commitFirst with
    {
        Stage = DerivationStage.FinalizeRecord,
        NextEventSequence = 2,
        UpdatedUtc = now.AddSeconds(1)
    };
    Assert(await commitFirstStore.CompareExchangeWithOutboxAsync(
        commitFirst.OperationId,
        0,
        finalizing,
        CreateOutbox(commitFirst.OperationId, 1, "success.commit.started"),
        OwnerFence.FromLease(commitLease),
        default), "Success commit intent was not persisted.");
    var beforeCancel = await commitFirstStore.GetAsync(commitFirst.OperationId, default)
        ?? throw new InvalidOperationException("Finalizing Operation disappeared.");
    var outboxBeforeCancel = await commitFirstStore.ReadPendingOutboxAsync(commitFirst.OperationId, default);
    var commitWon = await commitFirstStore.RequestCancellationAsync(
        commitFirst.OperationId,
        EventId.New(),
        now.AddYears(-1),
        default);
    var afterCancel = await commitFirstStore.GetAsync(commitFirst.OperationId, default)
        ?? throw new InvalidOperationException("Finalizing Operation disappeared after cancellation.");
    var outboxAfterCancel = await commitFirstStore.ReadPendingOutboxAsync(commitFirst.OperationId, default);
    Assert(commitWon.Outcome == DerivationCancelRequestOutcome.SuccessCommitStarted &&
           commitWon.Operation == beforeCancel &&
           afterCancel == beforeCancel,
        "Cancellation rewrote a success commit already in progress.");
    Assert(outboxAfterCancel.SequenceEqual(outboxBeforeCancel),
        "SuccessCommitStarted emitted a cancellation event or changed the outbox.");

    var cancelFirstStore = new InMemoryOperationStore(() => now);
    var cancelFirst = CreateOperation(DerivationState.Running, DerivationStage.SealCandidate) with { UpdatedUtc = now };
    await cancelFirstStore.CreateIfAbsentAsync(cancelFirst, default);
    var cancelLease = await cancelFirstStore.TryAcquireOwnerAsync(cancelFirst.OperationId, "pipeline-host", default)
        ?? throw new InvalidOperationException("Pipeline owner was not acquired.");
    var cancelWon = await cancelFirstStore.RequestCancellationAsync(cancelFirst.OperationId, EventId.New(), now, default);
    Assert(cancelWon.Outcome == DerivationCancelRequestOutcome.Requested, "Cancellation did not win before success commit intent.");
    Assert(!await cancelFirstStore.CompareExchangeWithOutboxAsync(
        cancelFirst.OperationId,
        0,
        cancelFirst with { Stage = DerivationStage.FinalizeRecord, NextEventSequence = 2 },
        CreateOutbox(cancelFirst.OperationId, 1, "success.commit.started"),
        OwnerFence.FromLease(cancelLease),
        default), "Success commit bypassed an accepted cancellation.");
    var canceledOutbox = await cancelFirstStore.ReadPendingOutboxAsync(cancelFirst.OperationId, default);
    Assert(canceledOutbox.Count == 1 && canceledOutbox[0].Payload.State == "cancel_requested",
        "Rejected success commit leaked an outbox event.");
    Assert(!OperationStateMachine.CanTransition(DerivationState.CancelRequested, DerivationState.Succeeded),
        "Success linearization accidentally enabled cancel_requested -> succeeded.");
}

static async Task NonterminalListingIsStableAndReadOnly()
{
    var store = new InMemoryOperationStore();
    var first = CreateOperation(DerivationState.Queued, DerivationStage.Initialize) with
    {
        OperationId = new OperationId(Guid.Parse("00000000-0000-0000-0000-000000000001"))
    };
    var second = first with
    {
        OperationId = new OperationId(Guid.Parse("00000000-0000-0000-0000-000000000002")),
        BuildRecordId = new BuildRecordId("record-list-2")
    };
    var terminal = first with
    {
        OperationId = new OperationId(Guid.Parse("00000000-0000-0000-0000-000000000003")),
        BuildRecordId = new BuildRecordId("record-list-3"),
        State = DerivationState.Failed
    };
    await store.CreateIfAbsentAsync(second, default);
    await store.CreateIfAbsentAsync(terminal, default);
    await store.CreateIfAbsentAsync(first, default);

    var page1 = await store.ListNonTerminalAsync(null, 1, default);
    var page2 = await store.ListNonTerminalAsync(page1.NextCursor, 1, default);
    Assert(page1.Items.Single().Value.OperationId == first.OperationId && page1.NextCursor == first.OperationId.ToString(),
        "First nonterminal page was not stable.");
    Assert(page2.Items.Single().Value.OperationId == second.OperationId && page2.NextCursor is null,
        "Nonterminal cursor repeated, skipped or included a terminal Operation.");
    Assert(await store.GetOwnerAsync(first.OperationId, default) is null && await store.GetOwnerAsync(second.OperationId, default) is null,
        "Read-only listing acquired or renewed an owner.");
}

static Task CandidateContentResultEnforcesValidCombinations()
{
    var snapshot = CreateCandidate("candidate-content-shape", "distribution-content-shape", new BuildRecordId("br-content-shape"));
    var content = new SealedCandidateContent(snapshot, "distribution"u8.ToArray());
    _ = new CandidateContentReadResult(CandidateContentReadOutcome.Available, content);
    _ = new CandidateContentReadResult(CandidateContentReadOutcome.NotFound, null);
    Expect<ArgumentException>(() => _ = new CandidateContentReadResult(CandidateContentReadOutcome.Available, null));
    Expect<ArgumentException>(() => _ = new CandidateContentReadResult(CandidateContentReadOutcome.NotSealed, content));
    Expect<ArgumentOutOfRangeException>(() => _ = new CandidateContentReadResult((CandidateContentReadOutcome)999, null));
    Expect<ArgumentException>(() => _ = new SealedCandidateContent(
        snapshot with { StorageState = CandidateStorageState.Quarantined },
        "distribution"u8.ToArray()));
    return Task.CompletedTask;
}

static async Task SealedCandidateContentIsReadableUntilQuarantined()
{
    var store = new InMemoryCandidateStore();
    var candidate = CreateCandidate("candidate-readable", "distribution-readable", new BuildRecordId("br-readable"));
    var bytes = Encoding.UTF8.GetBytes("sealed-distribution");
    await store.SealAsync(candidate, bytes, default);
    bytes[0] = (byte)'X';

    var available = await store.ReadSealedContentAsync(candidate.CandidateId, default);
    Assert(available.Outcome == CandidateContentReadOutcome.Available && available.Content is not null, "Sealed Candidate content is not available.");
    var content = available.Content ?? throw new InvalidOperationException("Available Candidate omitted content.");
    Assert(Encoding.UTF8.GetString(content.DistributionBytes.Span) == "sealed-distribution", "CandidateStore did not preserve exact immutable bytes.");
    Assert((await store.ReadSealedContentAsync(new CandidateId("candidate-missing"), default)).Outcome == CandidateContentReadOutcome.NotFound, "Missing Candidate was not distinguished.");

    Assert(await store.QuarantineAsync(candidate.CandidateId, "process_lost", default), "Candidate quarantine failed.");
    var quarantined = await store.ReadSealedContentAsync(candidate.CandidateId, default);
    Assert(quarantined.Outcome == CandidateContentReadOutcome.NotSealed && quarantined.Content is null, "Quarantined Candidate content remained publishable.");
}

static async Task StagingArtifactsAreImmutableVerifiedAndQuarantinable()
{
    var store = new InMemoryStagingArtifactStore();
    var operationId = OperationId.New();
    var bytes = Encoding.UTF8.GetBytes("artifact-bytes");
    var reference = new BuildOutputRef(
        new CanonicalRelativePath("bin/mock-product.exe"),
        new ArtifactRef("artifact-mock-product", "application/vnd.microsoft.portable-executable", Sha256Digest.Compute(bytes)));

    Assert(await store.PutImmutableAsync(operationId, reference, bytes, default), "First staging put did not create content.");
    Assert(!await store.PutImmutableAsync(operationId, reference, bytes, default), "Identical staging replay was not idempotent.");
    bytes[0] = (byte)'X';
    var read = await store.ReadVerifiedAsync(operationId, reference.RelativePath, default);
    Assert(read is not null && Encoding.UTF8.GetString(read.Bytes.Span) == "artifact-bytes", "Staging bytes were mutable or unreadable.");
    var listed = await store.ListAsync(operationId, default);
    Assert(listed.Count == 1 && listed[0] == reference, "Staging list did not return the immutable reference.");
    Expect<ArgumentNullException>(() => _ = new BuildOutputRef(reference.RelativePath, null!));
    Expect<ArgumentException>(() => _ = new BuildOutputRef(
        reference.RelativePath,
        new ArtifactRef("", reference.Artifact.MediaType, reference.Artifact.Digest)));
    Expect<ArgumentException>(() => _ = new BuildOutputRef(
        reference.RelativePath,
        new ArtifactRef(reference.Artifact.ArtifactId, "", reference.Artifact.Digest)));

    var conflictingBytes = Encoding.UTF8.GetBytes("other-bytes");
    var conflictingReference = new BuildOutputRef(
        reference.RelativePath,
        reference.Artifact with { Digest = Sha256Digest.Compute(conflictingBytes) });
    await ExpectAsync<InvalidOperationException>(() => store.PutImmutableAsync(operationId, conflictingReference, conflictingBytes, default).AsTask());
    await ExpectAsync<ArgumentException>(() => store.PutImmutableAsync(
        operationId,
        new BuildOutputRef(reference.RelativePath, reference.Artifact with { Digest = Sha256Digest.ComputeUtf8("wrong") }),
        "not-wrong"u8.ToArray(),
        default).AsTask());

    Assert(await store.QuarantineAsync(operationId, "process_lost", default), "Staging quarantine failed.");
    Assert(await store.QuarantineAsync(operationId, "process_lost", default), "Same quarantine fact was not idempotent.");
    Assert(!await store.QuarantineAsync(operationId, "different_reason", default), "Quarantine reason was silently rewritten.");
    await ExpectAsync<InvalidOperationException>(() => store.ReadVerifiedAsync(operationId, reference.RelativePath, default).AsTask());
    await ExpectAsync<InvalidOperationException>(() => store.PutImmutableAsync(operationId, reference, "artifact-bytes"u8.ToArray(), default).AsTask());
}

static async Task ReleaseWriterTakeoverFencesOldHost()
{
    var now = new DateTimeOffset(2026, 8, 14, 12, 0, 0, TimeSpan.Zero);
    var repository = new InMemoryReleaseRepository(() => now, TimeSpan.FromSeconds(30));
    var oldLease = await repository.TryAcquireWriterAsync("host-a", default)
        ?? throw new InvalidOperationException("Initial release writer was not acquired.");
    Assert(await repository.TryTakeoverExpiredWriterAsync(oldLease.Epoch, "host-b", default) is null, "Active release writer was stolen.");
    now = now.AddMinutes(1);
    Assert(await repository.TryAcquireWriterAsync("host-b", default) is null, "Ordinary acquire stole an expired release writer.");
    var observation = await repository.GetWriterAsync(default);
    Assert(observation is not null && observation.Epoch == oldLease.Epoch && observation.OwnerIdentity == "host-a", "Writer observation changed or exposed the wrong owner.");

    var attempts = await Task.WhenAll(
        repository.TryTakeoverExpiredWriterAsync(oldLease.Epoch, "host-b", default).AsTask(),
        repository.TryTakeoverExpiredWriterAsync(oldLease.Epoch, "host-c", default).AsTask());
    var newLease = attempts.Single(item => item is not null)!;
    Assert(attempts.Count(item => item is not null) == 1 && newLease.Epoch == oldLease.Epoch + 1, "Expired release writer takeover did not elect one newer epoch.");

    var oldFence = OwnerFence.FromLease(oldLease);
    Assert((await repository.RenewWriterAsync(oldFence, default)).Outcome == ReleaseWriterLeaseChangeOutcome.FenceMismatch, "Old release writer renewed after takeover.");
    Assert((await repository.ReleaseWriterAsync(oldFence, default)).Outcome == ReleaseWriterLeaseChangeOutcome.FenceMismatch, "Old release writer released the new writer.");
    var request = CreateBindingRequest("stable", "candidate-new-writer", "distribution-new-writer", "publication-new-writer");
    await ExpectAsync<InvalidOperationException>(() => repository.CommitBindingAsync(oldFence, request, default).AsTask());
    Assert(await repository.ReadBindingAsync("stable", default) is null, "Fenced-out release writer changed a binding.");

    var binding = await repository.CommitBindingAsync(OwnerFence.FromLease(newLease), request, default);
    Assert(PublicationReceipt.FromBinding(binding) == PublicationReceipt.FromBinding(await repository.ReadBindingAsync("stable", default) ?? throw new InvalidOperationException("Binding vanished.")), "Binding did not rebuild the same Receipt.");
}

static async Task ReleaseWriterEpochSurvivesCleanRelease()
{
    var now = new DateTimeOffset(2026, 8, 14, 12, 0, 0, TimeSpan.Zero);
    var repository = new InMemoryReleaseRepository(() => now, TimeSpan.FromSeconds(30));
    var first = await repository.TryAcquireWriterAsync("host-a", default)
        ?? throw new InvalidOperationException("First release writer was not acquired.");
    var renewed = await repository.RenewWriterAsync(OwnerFence.FromLease(first), default);
    Assert(renewed.Outcome == ReleaseWriterLeaseChangeOutcome.Succeeded && renewed.Lease?.Epoch == first.Epoch, "Release writer renewal changed epoch.");
    Expect<ArgumentOutOfRangeException>(() => _ = new ReleaseWriterLeaseChangeResult((ReleaseWriterLeaseChangeOutcome)999));
    Expect<ArgumentException>(() => _ = new ReleaseWriterLeaseChangeResult(ReleaseWriterLeaseChangeOutcome.FenceMismatch, renewed.Lease));
    Assert((await repository.ReleaseWriterAsync(OwnerFence.FromLease(renewed.Lease!), default)).Outcome == ReleaseWriterLeaseChangeOutcome.Succeeded, "Release writer clean release failed.");
    var second = await repository.TryAcquireWriterAsync("host-b", default)
        ?? throw new InvalidOperationException("Second release writer was not acquired.");
    Assert(second.Epoch == first.Epoch + 1, "Clean release reused a writer epoch.");
    now = now.AddMinutes(1);
    Assert((await repository.RenewWriterAsync(OwnerFence.FromLease(second), default)).Outcome == ReleaseWriterLeaseChangeOutcome.LeaseExpired, "Expired release writer renewed itself.");
}

static Task Pep3MachineContractVectorsAreExecutable()
{
    AssertSchema("build-execution-request/v1/schema.json", "pep.build-execution-request/v1", [
        "schema", "operation_id", "build_record_id", "plan_ref", "target", "staging_scope_id", "executor_profile_id", "executor_profile_version"
    ]);
    AssertSchema("payload-manifest/v1/schema.json", "pep.payload-manifest/v1", ["schema", "target", "payloads"]);
    AssertSchema("distribution-manifest/v1/schema.json", "pep.distribution-manifest/v1", [
        "schema", "distribution_projection", "variant_projection", "distribution_id", "product_id", "product_version",
        "release_channel", "variant_id", "platform_release_id", "target", "payload_manifest_digest",
        "packaging_profile_id", "packaging_profile_version", "capabilities", "extensions", "payloads",
        "build_record_locator", "created_utc", "signature_algorithm", "signer_key_id", "signature"
    ]);
    AssertSchema("conformance-report/v1/schema.json", "pep.conformance-report/v1", ["schema", "plan_digest", "checks"]);

    Assert(ValidateBuildExecutionRequest(ReadContract("build-execution-request/v1/vectors/valid/minimal.json")), "Valid Build Execution Request was rejected.");
    Assert(!ValidateBuildExecutionRequest(ReadContract("build-execution-request/v1/vectors/invalid/arbitrary-command.json")), "Arbitrary command entered the Build Execution Request.");
    Assert(!ValidateBuildExecutionRequest(ReadContract("build-execution-request/v1/vectors/invalid/host-path.json")), "Host path entered the Build Execution Request.");

    var payload = ReadContract("payload-manifest/v1/vectors/valid/minimal.json");
    Assert(ValidatePayloadManifest(payload), "Valid Payload Manifest was rejected.");
    Assert(PepIdentityProjection.ComputePayloadManifestDigest(payload).Tagged == "sha256:24464f214fd7964151ce0daf6c6878803972fd653dfc67f74ad7c906ae94df15", "Payload Manifest projection changed.");
    Assert(!ValidatePayloadManifest(ReadContract("payload-manifest/v1/vectors/invalid/path-escape.json")), "Escaping payload path was accepted.");
    Assert(!ValidatePayloadManifest(ReadContract("payload-manifest/v1/vectors/invalid/windows-case-collision.json")), "Windows path collision was accepted.");

    var distribution = ReadContract("distribution-manifest/v1/vectors/valid/minimal.json");
    Assert(ValidateDistributionManifest(distribution), "Valid Distribution Manifest was rejected.");
    Assert(PepIdentityProjection.ComputeDistributionId(distribution) == "distribution-sha256-edd09aa47035f05dc31c3ac74ca7f8cfc3d3a2de1c62a41a58fd79f485f04fb6", "Distribution ID projection changed.");
    Assert(!ValidateDistributionManifest(ReadContract("distribution-manifest/v1/vectors/invalid/missing-packaging-profile-version.json")), "Distribution without packaging profile version was accepted.");
    Assert(!ValidateDistributionManifest(ReadContract("distribution-manifest/v1/vectors/invalid/sensitive-host-path.json")), "Sensitive host path entered the Distribution Manifest.");

    Assert(ValidateConformanceReport(ReadContract("conformance-report/v1/vectors/valid/minimal.json")), "Valid Conformance Report was rejected.");
    Assert(!ValidateConformanceReport(ReadContract("conformance-report/v1/vectors/invalid/skipped-without-reason.json")), "Skipped check without reason was accepted.");
    Assert(!ValidateConformanceReport(ReadContract("conformance-report/v1/vectors/invalid/unknown-outcome.json")), "Waiver-like unknown outcome was accepted.");
    return Task.CompletedTask;
}

static Task Pep7MachineContractVectorsAreExecutable()
{
    var contracts = new[]
    {
        new Pep7Contract(
            "qivision-signature-envelope/v1",
            "qivision.signature-envelope/v1",
            new[] { "schema", "trust_domain", "root_generation", "signed_projection", "signatures", "verification_material" },
            "minimal.json",
            new[] { "signer-claims-trust.json", "duplicate-role-key.json" },
            json => ValidateSignatureEnvelope(json)),
        new Pep7Contract(
            "qivision-trust-root/v1",
            "qivision.trust-root/v1",
            new[] { "schema", "trust_domain", "root_generation", "previous_root_digest", "valid_from_utc", "expires_utc", "keys", "roles" },
            "minimal.json",
            new[] { "threshold-exceeds-keys.json", "generation-chain-mismatch.json" },
            json => ValidateTrustRoot(json)),
        new Pep7Contract(
            "qivision-trust-update/v1",
            "qivision.trust-update/v1",
            new[] { "schema", "trust_domain", "previous_root", "next_root", "reason", "signed_projection", "old_root_signatures", "new_root_signatures" },
            "rotation.json",
            new[] { "missing-new-authorization.json", "generation-not-incremented.json" },
            json => ValidateTrustUpdate(json)),
        new Pep7Contract(
            "qivision-verification-report/v1",
            "qivision.verification-report/v1",
            new[] { "schema", "trust_domain", "subject", "local_root", "cryptographic_status", "role_authorization", "policy_trust", "temporal_status", "authenticode_status", "decision", "reasons", "verified_utc" },
            "accepted.json",
            new[] { "accept-with-invalid-signature.json", "reject-without-reason.json" },
            json => ValidateVerificationReport(json)),
        new Pep7Contract(
            "qivision-build-provenance/v1",
            "qivision.build-provenance/v1",
            new[] { "schema", "builder", "invocation", "started_utc", "finished_utc", "result", "subjects", "network_policy", "inherited_environment", "environment_allowlist", "diagnostics", "failure_reason" },
            "succeeded.json",
            new[] { "arbitrary-command.json", "absolute-subject-path.json", "succeeded-without-subject.json", "inherited-environment.json" },
            json => ValidateBuildProvenance(json))
    };

    foreach (var contract in contracts)
    {
        var schemaPath = $"{contract.Directory}/schema.json";
        AssertSchema(schemaPath, contract.SchemaId, contract.Required);
        using var schema = JsonDocument.Parse(ReadContract(schemaPath));
        AssertAllObjectSchemasAreClosed(schema.RootElement, contract.SchemaId);
        Assert(contract.Validator(ReadContract($"{contract.Directory}/vectors/valid/{contract.ValidVector}")), $"Valid {contract.SchemaId} vector was rejected.");
        foreach (var invalid in contract.InvalidVectors)
        {
            Assert(!contract.Validator(ReadContract($"{contract.Directory}/vectors/invalid/{invalid}")), $"Invalid {contract.SchemaId} vector was accepted: {invalid}");
        }
    }

    return Task.CompletedTask;
}

static Task Pep7MachineContractGoldensAreStable()
{
    var goldens = new[]
    {
        new Pep7Golden("qivision-signature-envelope/v1/vectors/valid/minimal.json", "qivision-signature-envelope/v1/golden/minimal.canonical.json", "d123debf8fe5c87325a1937b53f177026195860aba5530a4c13b32f731aeefbf"),
        new Pep7Golden("qivision-trust-root/v1/vectors/valid/minimal.json", "qivision-trust-root/v1/golden/minimal.canonical.json", "fcb07780aef3a3c4359e0ace0810a9b828dff924d62a7d41cb37b9730718ce4f"),
        new Pep7Golden("qivision-trust-update/v1/vectors/valid/rotation.json", "qivision-trust-update/v1/golden/rotation.canonical.json", "b492b615d36a83bec7f7b0aa9c59a2fc177e1745ee8b0963dd354bec793eebb1"),
        new Pep7Golden("qivision-verification-report/v1/vectors/valid/accepted.json", "qivision-verification-report/v1/golden/accepted.canonical.json", "c78418d270b97b015e3e3b0bf8eb08604143f3135444c90cbb45c2e8398d52ee"),
        new Pep7Golden("qivision-build-provenance/v1/vectors/valid/succeeded.json", "qivision-build-provenance/v1/golden/succeeded.canonical.json", "f8d75a3fd1d15d4d7d79a01686f2f0abf38ca4b5205fefd2361626f89ae2b4ea")
    };

    foreach (var golden in goldens)
    {
        var canonical = CanonicalJson.Canonicalize(ReadContract(golden.Vector));
        var frozen = TrimSingleFinalLineEnding(ReadContract(golden.Golden));
        Assert(canonical.AsSpan().SequenceEqual(frozen), $"Golden bytes changed: {golden.Golden}");
        Assert(Sha256Digest.Compute(frozen).Hex == golden.ExpectedSha256, $"Golden digest changed: {golden.Golden}");
    }

    return Task.CompletedTask;
}

static Task SignerAndTrustPortsHaveSeparateAuthority()
{
    var signerMethods = typeof(ISigner).GetMethods().Select(method => method.Name).ToArray();
    Assert(signerMethods.SequenceEqual(["SignAsync", "DescribeIdentityAsync"]), "ISigner gained verification or policy authority.");
    Assert(
        typeof(SignatureResult).GetProperties().All(property =>
            !property.Name.Contains("Trust", StringComparison.OrdinalIgnoreCase) &&
            !property.Name.Contains("Production", StringComparison.OrdinalIgnoreCase) &&
            !property.Name.Contains("Policy", StringComparison.OrdinalIgnoreCase)),
        "SignatureResult carries a trust or production policy decision.");

    var verifierMethods = typeof(ITrustPolicyVerifier).GetMethods().Select(method => method.Name).ToHashSet(StringComparer.Ordinal);
    Assert(verifierMethods.SetEquals(["VerifyAsync", "ApplyUpdateAsync", "DescribeLocalTrustAsync"]), "Target-local trust verifier surface changed.");
    Assert(
        typeof(ITrustPolicyVerifier).GetMethods().SelectMany(method => method.GetParameters()).All(parameter => parameter.ParameterType != typeof(LocalTrustState)),
        "Caller can inject local trust state into the verifier.");
    return Task.CompletedTask;
}

static bool ValidateSignatureEnvelope(ReadOnlySpan<byte> json)
{
    try
    {
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        if (!HasExactProperties(root, ["schema", "trust_domain", "root_generation", "signed_projection", "signatures", "verification_material"]) ||
            root.GetProperty("schema").GetString() != "qivision.signature-envelope/v1" ||
            !IsMachineId(root.GetProperty("trust_domain").GetString()) ||
            !root.GetProperty("root_generation").TryGetInt64(out var generation) || generation < 1 ||
            !ValidateProjectionReference(root.GetProperty("signed_projection")) ||
            root.GetProperty("signatures").GetArrayLength() == 0)
        {
            return false;
        }

        var identities = new List<string>();
        foreach (var signature in root.GetProperty("signatures").EnumerateArray())
        {
            if (!HasExactProperties(signature, ["role", "key_id", "algorithm", "signature_base64"]) ||
                !IsMachineId(signature.GetProperty("role").GetString()) ||
                !IsMachineId(signature.GetProperty("key_id").GetString()) ||
                !IsMachineId(signature.GetProperty("algorithm").GetString()) ||
                !IsBase64(signature.GetProperty("signature_base64").GetString()) ||
                !AddUnique(identities, $"{signature.GetProperty("role").GetString()}\0{signature.GetProperty("key_id").GetString()}"))
            {
                return false;
            }
        }

        if (!identities.SequenceEqual(identities.Order(StringComparer.Ordinal)))
        {
            return false;
        }

        var materialIds = new List<string>();
        foreach (var material in root.GetProperty("verification_material").EnumerateArray())
        {
            if (!HasExactProperties(material, ["kind", "material_id", "digest", "content_base64"]) ||
                material.GetProperty("kind").GetString() is not ("certificate-chain" or "public-key" or "timestamp-evidence") ||
                !IsMachineId(material.GetProperty("material_id").GetString()) ||
                !IsTaggedSha256(material.GetProperty("digest").GetString()) ||
                !TryDecodeBase64(material.GetProperty("content_base64").GetString(), out var content) || content.Length == 0 ||
                Sha256Digest.Compute(content).Tagged != material.GetProperty("digest").GetString())
            {
                return false;
            }

            materialIds.Add(material.GetProperty("material_id").GetString()!);
        }

        return materialIds.Distinct(StringComparer.Ordinal).Count() == materialIds.Count &&
            materialIds.SequenceEqual(materialIds.Order(StringComparer.Ordinal));
    }
    catch (Exception)
    {
        return false;
    }
}

static bool ValidateTrustRoot(ReadOnlySpan<byte> json)
{
    try
    {
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        if (!HasExactProperties(root, ["schema", "trust_domain", "root_generation", "previous_root_digest", "valid_from_utc", "expires_utc", "keys", "roles"]) ||
            root.GetProperty("schema").GetString() != "qivision.trust-root/v1" ||
            !IsMachineId(root.GetProperty("trust_domain").GetString()) ||
            !root.GetProperty("root_generation").TryGetInt64(out var generation) || generation < 1 ||
            (generation == 1) != (root.GetProperty("previous_root_digest").ValueKind == JsonValueKind.Null) ||
            (generation > 1 && !IsTaggedSha256(root.GetProperty("previous_root_digest").GetString())) ||
            !TryUtc(root.GetProperty("valid_from_utc").GetString(), out var validFrom) ||
            !TryUtc(root.GetProperty("expires_utc").GetString(), out var expires) || validFrom >= expires)
        {
            return false;
        }

        var keys = new Dictionary<string, bool>(StringComparer.Ordinal);
        var keyOrder = new List<string>();
        foreach (var key in root.GetProperty("keys").EnumerateArray())
        {
            if (!HasExactProperties(key, ["key_id", "algorithm", "public_key_format", "public_key_base64", "status"]) ||
                !IsMachineId(key.GetProperty("key_id").GetString()) ||
                !IsMachineId(key.GetProperty("algorithm").GetString()) ||
                key.GetProperty("public_key_format").GetString() != "spki-der" ||
                !IsBase64(key.GetProperty("public_key_base64").GetString()) ||
                key.GetProperty("status").GetString() is not ("active" or "revoked") ||
                !keys.TryAdd(key.GetProperty("key_id").GetString()!, key.GetProperty("status").GetString() == "active"))
            {
                return false;
            }

            keyOrder.Add(key.GetProperty("key_id").GetString()!);
        }

        var roles = new List<string>();
        foreach (var role in root.GetProperty("roles").EnumerateArray())
        {
            if (!HasExactProperties(role, ["role", "threshold", "key_ids"]) ||
                !IsMachineId(role.GetProperty("role").GetString()) ||
                !AddUnique(roles, role.GetProperty("role").GetString()!) ||
                !role.GetProperty("threshold").TryGetInt32(out var threshold) || threshold < 1)
            {
                return false;
            }

            var keyIds = role.GetProperty("key_ids").EnumerateArray().Select(item => item.GetString()).ToArray();
            if (keyIds.Length == 0 || keyIds.Any(id => id is null || !keys.ContainsKey(id)) || keyIds.Distinct(StringComparer.Ordinal).Count() != keyIds.Length || keyIds.Count(id => keys[id!]) < threshold)
            {
                return false;
            }
        }

        return keys.Count > 0 && roles.Contains("root", StringComparer.Ordinal) &&
            keyOrder.SequenceEqual(keyOrder.Order(StringComparer.Ordinal)) &&
            roles.SequenceEqual(roles.Order(StringComparer.Ordinal));
    }
    catch (Exception)
    {
        return false;
    }
}

static bool ValidateTrustUpdate(ReadOnlySpan<byte> json)
{
    try
    {
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        if (!HasExactProperties(root, ["schema", "trust_domain", "previous_root", "next_root", "reason", "signed_projection", "old_root_signatures", "new_root_signatures"]) ||
            root.GetProperty("schema").GetString() != "qivision.trust-update/v1" ||
            !IsMachineId(root.GetProperty("trust_domain").GetString()) ||
            root.GetProperty("reason").GetString() is not ("rotation" or "revocation" or "expiry-replacement" or "emergency") ||
            !ValidateProjectionReference(root.GetProperty("signed_projection")) ||
            root.GetProperty("signed_projection").GetProperty("projection").GetString() != "qivision.trust-update/v1")
        {
            return false;
        }

        var previous = root.GetProperty("previous_root");
        var next = root.GetProperty("next_root");
        if (!HasExactProperties(previous, ["generation", "digest"]) ||
            !HasExactProperties(next, ["generation", "digest", "canonical_bytes_base64"]) ||
            !previous.GetProperty("generation").TryGetInt64(out var previousGeneration) ||
            !next.GetProperty("generation").TryGetInt64(out var nextGeneration) || previousGeneration < 1 || nextGeneration != previousGeneration + 1 ||
            !IsTaggedSha256(previous.GetProperty("digest").GetString()) ||
            !IsTaggedSha256(next.GetProperty("digest").GetString()) ||
            !TryDecodeBase64(next.GetProperty("canonical_bytes_base64").GetString(), out var nextRootBytes) ||
            Sha256Digest.Compute(nextRootBytes).Tagged != next.GetProperty("digest").GetString() ||
            !CanonicalJson.Canonicalize(nextRootBytes).AsSpan().SequenceEqual(nextRootBytes) ||
            !ValidateTrustRoot(nextRootBytes) ||
            !ValidateUpdateSignatures(root.GetProperty("old_root_signatures")) ||
            !ValidateUpdateSignatures(root.GetProperty("new_root_signatures")))
        {
            return false;
        }

        using var nextRootDocument = JsonDocument.Parse(nextRootBytes);
        var nextRoot = nextRootDocument.RootElement;
        return nextRoot.GetProperty("trust_domain").GetString() == root.GetProperty("trust_domain").GetString() &&
            nextRoot.GetProperty("root_generation").GetInt64() == nextGeneration &&
            nextRoot.GetProperty("previous_root_digest").GetString() == previous.GetProperty("digest").GetString();
    }
    catch (Exception)
    {
        return false;
    }
}

static bool ValidateVerificationReport(ReadOnlySpan<byte> json)
{
    try
    {
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        if (!HasExactProperties(root, ["schema", "trust_domain", "subject", "local_root", "cryptographic_status", "role_authorization", "policy_trust", "temporal_status", "authenticode_status", "decision", "reasons", "verified_utc"]) ||
            root.GetProperty("schema").GetString() != "qivision.verification-report/v1" ||
            !IsMachineId(root.GetProperty("trust_domain").GetString()) ||
            !ValidateProjectionReference(root.GetProperty("subject")) ||
            !TryUtc(root.GetProperty("verified_utc").GetString(), out _))
        {
            return false;
        }

        var localRoot = root.GetProperty("local_root");
        if (!HasExactProperties(localRoot, ["generation", "digest"]) ||
            !localRoot.GetProperty("generation").TryGetInt64(out var generation) || generation < 1 ||
            !IsTaggedSha256(localRoot.GetProperty("digest").GetString()))
        {
            return false;
        }

        var reasons = root.GetProperty("reasons").EnumerateArray().Select(item => item.GetString()).ToArray();
        if (reasons.Any(reason => !IsMachineId(reason)) ||
            reasons.Distinct(StringComparer.Ordinal).Count() != reasons.Length ||
            !reasons.SequenceEqual(reasons.Order(StringComparer.Ordinal)))
        {
            return false;
        }

        var accepted = root.GetProperty("decision").GetString() == "accept";
        var gatesPass = root.GetProperty("cryptographic_status").GetString() == "valid" &&
            root.GetProperty("role_authorization").GetString() == "authorized" &&
            root.GetProperty("policy_trust").GetString() == "trusted" &&
            root.GetProperty("temporal_status").GetString() == "current" &&
            root.GetProperty("authenticode_status").GetString() is "passed" or "not_applicable";
        return accepted ? gatesPass && reasons.Length == 0 : reasons.Length > 0;
    }
    catch (Exception)
    {
        return false;
    }
}

static bool ValidateBuildProvenance(ReadOnlySpan<byte> json)
{
    try
    {
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        if (!HasExactProperties(root, ["schema", "builder", "invocation", "started_utc", "finished_utc", "result", "subjects", "network_policy", "inherited_environment", "environment_allowlist", "diagnostics", "failure_reason"]) ||
            root.GetProperty("schema").GetString() != "qivision.build-provenance/v1" ||
            root.GetProperty("inherited_environment").ValueKind != JsonValueKind.False ||
            root.GetProperty("network_policy").GetString() is not ("disabled" or "approved-profile") ||
            !TryUtc(root.GetProperty("started_utc").GetString(), out var started) ||
            !TryUtc(root.GetProperty("finished_utc").GetString(), out var finished) || started > finished)
        {
            return false;
        }

        var builder = root.GetProperty("builder");
        var invocation = root.GetProperty("invocation");
        if (!HasExactProperties(builder, ["builder_id", "builder_version", "adapter_digest"]) ||
            !IsMachineId(builder.GetProperty("builder_id").GetString()) ||
            !Regex.IsMatch(builder.GetProperty("builder_version").GetString() ?? string.Empty, "^[0-9]+\\.[0-9]+\\.[0-9]+(?:-[0-9A-Za-z.-]+)?$", RegexOptions.CultureInvariant) ||
            !IsTaggedSha256(builder.GetProperty("adapter_digest").GetString()) ||
            !HasExactProperties(invocation, ["build_input_digest", "build_profile_digest", "plan_digest", "target", "toolchain_digest"]) ||
            !invocation.EnumerateObject().Where(property => property.Name.EndsWith("_digest", StringComparison.Ordinal)).All(property => IsTaggedSha256(property.Value.GetString())))
        {
            return false;
        }

        var subjectPaths = new List<string>();
        foreach (var subject in root.GetProperty("subjects").EnumerateArray())
        {
            if (!HasExactProperties(subject, ["path", "digest", "size_bytes", "media_type"]) ||
                !TryCanonicalRelativePath(subject.GetProperty("path").GetString()) ||
                !IsTaggedSha256(subject.GetProperty("digest").GetString()) ||
                !subject.GetProperty("size_bytes").TryGetInt64(out var size) || size < 0 ||
                string.IsNullOrWhiteSpace(subject.GetProperty("media_type").GetString()))
            {
                return false;
            }

            subjectPaths.Add(subject.GetProperty("path").GetString()!);
        }

        if (subjectPaths.Distinct(StringComparer.Ordinal).Count() != subjectPaths.Count ||
            !subjectPaths.SequenceEqual(subjectPaths.Order(StringComparer.Ordinal)))
        {
            return false;
        }

        var environment = root.GetProperty("environment_allowlist").EnumerateArray().Select(item => item.GetString()).ToArray();
        if (environment.Any(value => value is null || !Regex.IsMatch(value, "^[A-Z][A-Z0-9_]*$", RegexOptions.CultureInvariant)) ||
            environment.Distinct(StringComparer.Ordinal).Count() != environment.Length ||
            !environment.SequenceEqual(environment.OrderBy(value => value, StringComparer.Ordinal)))
        {
            return false;
        }

        var result = root.GetProperty("result").GetString();
        var failureIsNull = root.GetProperty("failure_reason").ValueKind == JsonValueKind.Null;
        return result == "succeeded"
            ? root.GetProperty("subjects").GetArrayLength() > 0 && failureIsNull
            : result is ("failed" or "canceled" or "process_lost") && !failureIsNull && IsMachineId(root.GetProperty("failure_reason").GetString());
    }
    catch (Exception)
    {
        return false;
    }
}

static bool ValidateProjectionReference(JsonElement element) =>
    HasExactProperties(element, ["projection", "digest"]) &&
    Regex.IsMatch(element.GetProperty("projection").GetString() ?? string.Empty, "^[a-z][a-z0-9.-]*/v[1-9][0-9]*$", RegexOptions.CultureInvariant) &&
    IsTaggedSha256(element.GetProperty("digest").GetString());

static bool ValidateUpdateSignatures(JsonElement signatures)
{
    if (signatures.ValueKind != JsonValueKind.Array || signatures.GetArrayLength() == 0)
    {
        return false;
    }

    var keys = new List<string>();
    var valid = signatures.EnumerateArray().All(signature =>
        HasExactProperties(signature, ["key_id", "algorithm", "signature_base64"]) &&
        IsMachineId(signature.GetProperty("key_id").GetString()) &&
        IsMachineId(signature.GetProperty("algorithm").GetString()) &&
        IsBase64(signature.GetProperty("signature_base64").GetString()) &&
        AddUnique(keys, signature.GetProperty("key_id").GetString()!));
    return valid && keys.SequenceEqual(keys.Order(StringComparer.Ordinal));
}

static bool AddUnique(List<string> values, string value)
{
    if (values.Contains(value, StringComparer.Ordinal))
    {
        return false;
    }

    values.Add(value);
    return true;
}

static void AssertAllObjectSchemasAreClosed(JsonElement element, string schemaId)
{
    if (element.ValueKind == JsonValueKind.Object)
    {
        if (element.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String && type.GetString() == "object")
        {
            Assert(element.TryGetProperty("additionalProperties", out var closed) && closed.ValueKind == JsonValueKind.False, $"{schemaId} contains an open object schema.");
        }

        foreach (var property in element.EnumerateObject())
        {
            AssertAllObjectSchemasAreClosed(property.Value, schemaId);
        }
    }
    else if (element.ValueKind == JsonValueKind.Array)
    {
        foreach (var item in element.EnumerateArray())
        {
            AssertAllObjectSchemasAreClosed(item, schemaId);
        }
    }
}

static bool IsMachineId(string? value) =>
    value is not null && Regex.IsMatch(value, "^[a-z0-9]+(?:[._-][a-z0-9]+)*$", RegexOptions.CultureInvariant);

static bool IsBase64(string? value) => TryDecodeBase64(value, out var bytes) && bytes.Length > 0;

static bool TryDecodeBase64(string? value, out byte[] bytes)
{
    try
    {
        bytes = value is null ? [] : Convert.FromBase64String(value);
        return value is not null;
    }
    catch (FormatException)
    {
        bytes = [];
        return false;
    }
}

static bool TryUtc(string? value, out DateTimeOffset parsed) =>
    DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out parsed) &&
    value is not null && value.EndsWith('Z');

static bool TryCanonicalRelativePath(string? value)
{
    try
    {
        return value is not null && new CanonicalRelativePath(value).Value == value;
    }
    catch (ArgumentException)
    {
        return false;
    }
}

static void AssertSchema(string relativePath, string expectedId, IReadOnlyCollection<string> expectedRequired)
{
    using var document = JsonDocument.Parse(ReadContract(relativePath));
    var root = document.RootElement;
    Assert(root.GetProperty("$schema").GetString() == "https://json-schema.org/draft/2020-12/schema", $"{expectedId} does not declare JSON Schema 2020-12.");
    Assert(root.GetProperty("$id").GetString() == expectedId, $"{expectedId} schema ID changed.");
    Assert(root.GetProperty("additionalProperties").ValueKind == JsonValueKind.False, $"{expectedId} permits unknown root fields.");
    var required = root.GetProperty("required").EnumerateArray().Select(item => item.GetString()!).ToHashSet(StringComparer.Ordinal);
    Assert(required.SetEquals(expectedRequired), $"{expectedId} required field set changed.");
}

static bool ValidateBuildExecutionRequest(ReadOnlySpan<byte> json)
{
    try
    {
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        if (!HasExactProperties(root, [
            "schema", "operation_id", "build_record_id", "plan_ref", "target", "staging_scope_id", "executor_profile_id", "executor_profile_version"
        ]) ||
            root.GetProperty("schema").GetString() != "pep.build-execution-request/v1" ||
            !TryCanonicalOperationId(root.GetProperty("operation_id").GetString(), out var operationId) ||
            root.GetProperty("staging_scope_id").GetString() != operationId ||
            string.IsNullOrWhiteSpace(root.GetProperty("build_record_id").GetString()) ||
            !Regex.IsMatch(root.GetProperty("target").GetString() ?? string.Empty, "^[a-z0-9]+(?:-[a-z0-9]+)+$", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(root.GetProperty("executor_profile_id").GetString() ?? string.Empty, "^[a-z0-9]+(?:[._-][a-z0-9]+)*$", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(root.GetProperty("executor_profile_version").GetString() ?? string.Empty, "^[0-9]+(?:\\.[0-9]+){0,2}$", RegexOptions.CultureInvariant))
        {
            return false;
        }

        var plan = root.GetProperty("plan_ref");
        return HasExactProperties(plan, ["uri", "projection", "digest"]) &&
            (plan.GetProperty("uri").GetString()?.StartsWith("pep://plans/", StringComparison.Ordinal) ?? false) &&
            plan.GetProperty("projection").GetString() == ProjectionVersions.PlanCore &&
            IsTaggedSha256(plan.GetProperty("digest").GetString());
    }
    catch (Exception exception) when (exception is JsonException or InvalidOperationException)
    {
        return false;
    }
}

static bool ValidatePayloadManifest(ReadOnlySpan<byte> json)
{
    try
    {
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        if (!HasExactProperties(root, ["schema", "target", "payloads"]) ||
            root.GetProperty("schema").GetString() != "pep.payload-manifest/v1" ||
            root.GetProperty("payloads").GetArrayLength() == 0 ||
            !ValidatePayloadEntries(root.GetProperty("payloads")))
        {
            return false;
        }

        _ = PepIdentityProjection.ComputePayloadManifestDigest(json);
        return true;
    }
    catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException or PepCanonicalizationException)
    {
        return false;
    }
}

static bool ValidateDistributionManifest(ReadOnlySpan<byte> json)
{
    try
    {
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        if (!HasExactProperties(root, [
            "schema", "distribution_projection", "variant_projection", "distribution_id", "product_id", "product_version",
            "release_channel", "variant_id", "platform_release_id", "target", "payload_manifest_digest",
            "packaging_profile_id", "packaging_profile_version", "capabilities", "extensions", "payloads",
            "build_record_locator", "created_utc", "signature_algorithm", "signer_key_id", "signature"
        ]) ||
            root.GetProperty("schema").GetString() != "pep.distribution-manifest/v1" ||
            root.GetProperty("distribution_projection").GetString() != ProjectionVersions.Distribution ||
            root.GetProperty("variant_projection").GetString() != ProjectionVersions.PlanCore ||
            string.IsNullOrWhiteSpace(root.GetProperty("packaging_profile_id").GetString()) ||
            !Regex.IsMatch(root.GetProperty("packaging_profile_version").GetString() ?? string.Empty, "^[0-9]+(?:\\.[0-9]+){0,2}$", RegexOptions.CultureInvariant) ||
            root.GetProperty("signature_algorithm").GetString() != "mock-sha256/v1" ||
            root.GetProperty("signer_key_id").GetString() != "mock.pep3" ||
            !Regex.IsMatch(root.GetProperty("signature").GetString() ?? string.Empty, "^mock-sha256-[0-9a-f]{64}$", RegexOptions.CultureInvariant) ||
            !ValidatePayloadEntries(root.GetProperty("payloads")))
        {
            return false;
        }

        var payloadDigest = PepIdentityProjection.ComputePayloadManifestDigest(json);
        return root.GetProperty("payload_manifest_digest").GetString() == payloadDigest.Tagged &&
            root.GetProperty("distribution_id").GetString() == PepIdentityProjection.ComputeDistributionId(json) &&
            (root.GetProperty("build_record_locator").GetString()?.StartsWith("pep://build-records/", StringComparison.Ordinal) ?? false);
    }
    catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException or PepCanonicalizationException)
    {
        return false;
    }
}

static bool ValidateConformanceReport(ReadOnlySpan<byte> json)
{
    try
    {
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        if (!HasExactProperties(root, ["schema", "plan_digest", "checks"]) ||
            root.GetProperty("schema").GetString() != "pep.conformance-report/v1" ||
            !IsTaggedSha256(root.GetProperty("plan_digest").GetString()))
        {
            return false;
        }

        foreach (var check in root.GetProperty("checks").EnumerateArray())
        {
            if (!HasExactProperties(check, ["check_id", "check_version", "input_digest", "outcome", "reason", "evidence"]) ||
                string.IsNullOrWhiteSpace(check.GetProperty("check_id").GetString()) ||
                string.IsNullOrWhiteSpace(check.GetProperty("check_version").GetString()) ||
                !IsTaggedSha256(check.GetProperty("input_digest").GetString()))
            {
                return false;
            }

            var outcome = check.GetProperty("outcome").GetString();
            if (outcome is not ("pass" or "fail" or "skipped" or "not_applicable"))
            {
                return false;
            }

            if (outcome is "skipped" or "not_applicable" &&
                (check.GetProperty("reason").ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(check.GetProperty("reason").GetString())))
            {
                return false;
            }

            foreach (var evidence in check.GetProperty("evidence").EnumerateArray())
            {
                if (!HasExactProperties(evidence, ["artifact_id", "media_type", "digest"]) ||
                    string.IsNullOrWhiteSpace(evidence.GetProperty("artifact_id").GetString()) ||
                    string.IsNullOrWhiteSpace(evidence.GetProperty("media_type").GetString()) ||
                    !IsTaggedSha256(evidence.GetProperty("digest").GetString()))
                {
                    return false;
                }
            }
        }

        return true;
    }
    catch (Exception exception) when (exception is JsonException or InvalidOperationException)
    {
        return false;
    }
}

static bool ValidatePayloadEntries(JsonElement payloads)
{
    foreach (var payload in payloads.EnumerateArray())
    {
        if (!HasExactProperties(payload, ["path", "type", "media_type", "sha256", "size_bytes"]) ||
            string.IsNullOrWhiteSpace(payload.GetProperty("type").GetString()) ||
            string.IsNullOrWhiteSpace(payload.GetProperty("media_type").GetString()) ||
            !IsTaggedSha256(payload.GetProperty("sha256").GetString()) ||
            !payload.GetProperty("size_bytes").TryGetInt64(out var size) ||
            size < 0 || size > 9_007_199_254_740_991)
        {
            return false;
        }

        _ = new CanonicalRelativePath(payload.GetProperty("path").GetString()!);
    }

    return true;
}

static bool HasExactProperties(JsonElement element, IReadOnlyCollection<string> expected)
{
    if (element.ValueKind != JsonValueKind.Object)
    {
        return false;
    }

    var actual = element.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
    return actual.SetEquals(expected);
}

static bool IsTaggedSha256(string? value)
{
    if (value is null || !value.StartsWith("sha256:", StringComparison.Ordinal))
    {
        return false;
    }

    try
    {
        _ = new Sha256Digest(value["sha256:".Length..]);
        return true;
    }
    catch (ArgumentException)
    {
        return false;
    }
}

static bool TryCanonicalOperationId(string? value, out string canonical)
{
    canonical = string.Empty;
    if (value is null || !value.StartsWith("op-", StringComparison.Ordinal) || !Guid.TryParseExact(value[3..], "D", out var guid))
    {
        return false;
    }

    canonical = $"op-{guid:D}";
    return value == canonical;
}

static DerivationOperationSnapshot CreateOperation(DerivationState state, DerivationStage stage)
{
    var operationId = OperationId.New();
    return new DerivationOperationSnapshot(
        operationId,
        new BuildRecordId($"br-{operationId}"),
        state,
        stage,
        "request-digest",
        false,
        1,
        DateTimeOffset.UtcNow);
}

static (DerivationOperationSnapshot Initial, DerivationOperationSnapshot Running, OutboxEvent Outbox, OperationEvent Event) CreateOperationTransition()
{
    var operationId = OperationId.New();
    var recordId = new BuildRecordId("br-test-0001");
    var now = DateTimeOffset.UtcNow;
    var initial = new DerivationOperationSnapshot(operationId, recordId, DerivationState.Queued, DerivationStage.Initialize, "digest", false, 1, now);
    var running = initial with { State = DerivationState.Running, Stage = DerivationStage.Validate, NextEventSequence = 2, UpdatedUtc = now.AddSeconds(1) };
    var eventId = EventId.New();
    var operationEvent = new OperationEvent(eventId, OperationKind.Derivation, operationId.ToString(), 1, "operation.running", now.AddSeconds(1), DerivationStage.Validate, "running", null, null, [], null);
    var outbox = new OutboxEvent(operationEvent);
    return (initial, running, outbox, operationEvent);
}

static CanonicalDocument CreatePlanDocument(string json)
{
    var bytes = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(json));
    return new CanonicalDocument(ProjectionVersions.PlanCore, Sha256Digest.Compute(bytes), bytes);
}

static CandidateSnapshot CreateCandidate(string candidateId, string distributionId, BuildRecordId recordId)
{
    var digest = Sha256Digest.ComputeUtf8(candidateId);
    return new CandidateSnapshot(
        new CandidateId(candidateId),
        new DistributionId(distributionId),
        CandidateStorageState.Sealed,
        recordId,
        digest,
        Sha256Digest.ComputeUtf8(distributionId),
        DateTimeOffset.UtcNow);
}

static PublicationBindingRequest CreateBindingRequest(
    string releaseKey,
    string candidateId,
    string distributionId,
    string publicationId) =>
    new(
        releaseKey,
        new CandidateId(candidateId),
        new DistributionId(distributionId),
        new PublicationId(publicationId));

static OutboxEvent CreateOutbox(OperationId operationId, long sequence, string eventType) =>
    new(new OperationEvent(
        EventId.New(),
        OperationKind.Derivation,
        operationId.ToString(),
        sequence,
        eventType,
        DateTimeOffset.UtcNow,
        null,
        null,
        null,
        null,
        [],
        null));

static byte[] CreatePayloadManifest(string target, string payloadItems) =>
    Encoding.UTF8.GetBytes($"{{\"target\":\"{target}\",\"payloads\":[{payloadItems}]}}");

static byte[] ReadContract(string relativePath) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "contracts", relativePath.Replace('/', Path.DirectorySeparatorChar)));
static byte[] ReadFixture(string relativePath) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", relativePath.Replace('/', Path.DirectorySeparatorChar)));
static byte[] ReadApprovedExample(string relativePath) => ReadFixture($"approved-examples/{relativePath}");

static byte[] ReplaceUtf8(byte[] source, string oldValue, string newValue, int expectedCount = 1)
{
    var text = Encoding.UTF8.GetString(source);
    var actualCount = Regex.Matches(text, Regex.Escape(oldValue), RegexOptions.CultureInvariant).Count;
    Assert(actualCount == expectedCount, $"Mutation precondition failed for '{oldValue}': expected {expectedCount}, found {actualCount}.");
    return Encoding.UTF8.GetBytes(text.Replace(oldValue, newValue, StringComparison.Ordinal));
}

static byte[] ComponentManifestWithDependencyRange(string versionRange)
{
    var manifest = JsonNode.Parse(ReadContract("product-component-manifest/v1/vectors/valid/reference-shell.json"))!.AsObject();
    manifest["dependencies"] = new JsonArray(new JsonObject
    {
        ["component_id"] = "component.runtime.base",
        ["version_range"] = versionRange
    });
    return Encoding.UTF8.GetBytes(manifest.ToJsonString());
}

static IReadOnlyDictionary<string, ProductParameterSchema> ParameterSchemaMap(ProductParameterSchema schema) =>
    new Dictionary<string, ProductParameterSchema>(StringComparer.Ordinal)
    {
        [Pep8IdentityProjection.ComputeParameterSchemaDigest(schema).Tagged] = schema
    };

static byte[] TrimSingleFinalLineEnding(byte[] bytes)
{
    if (bytes.Length > 0 && bytes[^1] == (byte)'\n')
    {
        return bytes.Length > 1 && bytes[^2] == (byte)'\r' ? bytes[..^2] : bytes[..^1];
    }

    return bytes;
}

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

static void AssertJsonRejected<T>(string json, string message)
{
    try
    {
        _ = JsonSerializer.Deserialize<T>(json, PepContractJson.Options);
    }
    catch (JsonException)
    {
        return;
    }

    throw new InvalidOperationException(message);
}

static void Expect<TException>(Action action) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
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

file sealed record Pep7Contract(
    string Directory,
    string SchemaId,
    IReadOnlyCollection<string> Required,
    string ValidVector,
    IReadOnlyCollection<string> InvalidVectors,
    Func<byte[], bool> Validator);

file sealed record Pep7Golden(string Vector, string Golden, string ExpectedSha256);

file sealed record Pep8Schema(string Path, string Id, IReadOnlyCollection<string> Required);

file sealed record Pep8Golden(byte[] Actual, string Path, string ExpectedSha256);
