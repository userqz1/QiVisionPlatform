using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.Conformance;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Materializer;
using QiVision.Pep.Package;
using QiVision.Pep.Provenance;
using QiVision.Pep.Resolver;
using QiVision.Pep.Validator;

namespace QiVision.Pep.Pipeline;

public sealed class DerivationCoordinator
{
    private readonly IDefinitionRepository _definitions;
    private readonly ProductDefinitionValidator _validator;
    private readonly ProductResolver _resolver;
    private readonly CompositionMaterializer _materializer;
    private readonly IMaterializationInputAdapter _materializationInputs;
    private readonly IBuildExecutor _executor;
    private readonly ConformanceEvaluator _conformance;
    private readonly IConformanceProvider _conformanceProvider;
    private readonly DistributionPackager _packager;
    private readonly BuildRecordProvenance _provenance;
    private readonly IOperationStore _operations;
    private readonly IPlanBlobStore _plans;
    private readonly IResolvedPlanViewMetadataStore _planViews;
    private readonly IStagingArtifactStore _staging;
    private readonly ICandidateStore _candidates;
    private readonly IIdempotencyStore _idempotency;
    private readonly IEventStore _events;
    private readonly IUtcClock _clock;
    private readonly DerivationPipelineOptions _options;
    private readonly DerivationIdentifierSource _ids;

    public DerivationCoordinator(
        IDefinitionRepository definitions,
        ProductDefinitionValidator validator,
        ProductResolver resolver,
        CompositionMaterializer materializer,
        IMaterializationInputAdapter materializationInputs,
        IBuildExecutor executor,
        ConformanceEvaluator conformance,
        IConformanceProvider conformanceProvider,
        DistributionPackager packager,
        BuildRecordProvenance provenance,
        IOperationStore operations,
        IPlanBlobStore plans,
        IResolvedPlanViewMetadataStore planViews,
        IStagingArtifactStore staging,
        ICandidateStore candidates,
        IIdempotencyStore idempotency,
        IEventStore events,
        IUtcClock clock,
        DerivationPipelineOptions options,
        DerivationIdentifierSource? identifiers = null)
    {
        _definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
        _materializer = materializer ?? throw new ArgumentNullException(nameof(materializer));
        _materializationInputs = materializationInputs ?? throw new ArgumentNullException(nameof(materializationInputs));
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _conformance = conformance ?? throw new ArgumentNullException(nameof(conformance));
        _conformanceProvider = conformanceProvider ?? throw new ArgumentNullException(nameof(conformanceProvider));
        _packager = packager ?? throw new ArgumentNullException(nameof(packager));
        _provenance = provenance ?? throw new ArgumentNullException(nameof(provenance));
        _operations = operations ?? throw new ArgumentNullException(nameof(operations));
        _plans = plans ?? throw new ArgumentNullException(nameof(plans));
        _planViews = planViews ?? throw new ArgumentNullException(nameof(planViews));
        _staging = staging ?? throw new ArgumentNullException(nameof(staging));
        _candidates = candidates ?? throw new ArgumentNullException(nameof(candidates));
        _idempotency = idempotency ?? throw new ArgumentNullException(nameof(idempotency));
        _events = events ?? throw new ArgumentNullException(nameof(events));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _ids = identifiers ?? DerivationIdentifierSource.Random;
    }

    public async ValueTask<DerivationAccepted> StartAsync(
        CommandEnvelope<StartDerivationCommand> envelope,
        CancellationToken cancellationToken = default)
    {
        ValidateStart(envelope);
        var command = envelope.Command;
        var requestDigest = PipelineJson.ComputeStartRequestDigest(command, _options.BuildExecutionContract);
        var proposedOperation = _ids.NewOperationId();
        var begin = await _idempotency.BeginAsync(
            new IdempotencyEntry(
                OperationKind.Derivation,
                envelope.IdempotencyKey!,
                requestDigest,
                IdempotencyState.Pending,
                proposedOperation.ToString(),
                null),
            cancellationToken).ConfigureAwait(false);
        if (begin.Status == IdempotencyBeginStatus.Conflict)
        {
            throw new PipelineException(PipelineErrorCodes.IdempotencyConflict, "Idempotency key is bound to another derivation request.");
        }

        var operationId = ParseOperationId(begin.Entry.OperationIdentity);
        var buildRecordId = PipelineJson.DeriveBuildRecordId(operationId, requestDigest);
        if (begin.Entry.State == IdempotencyState.Completed)
        {
            var replay = PipelineJson.ReadAccepted(begin.Entry.FinalResponseJson ?? string.Empty);
            if (replay.OperationId != operationId || replay.BuildRecordId != buildRecordId)
            {
                throw new PipelineException(PipelineErrorCodes.StoreConflict, "Completed derivation response disagrees with its idempotency identity.");
            }
            await ReplayOutboxAsync(operationId, cancellationToken).ConfigureAwait(false);
            return replay;
        }

        await _provenance.CreateDraftAsync(buildRecordId, operationId, requestDigest, cancellationToken).ConfigureAwait(false);
        await EnsureDerivationFactAsync(buildRecordId, command, envelope.Actor, cancellationToken).ConfigureAwait(false);

        var initial = new DerivationOperationSnapshot(
            operationId,
            buildRecordId,
            DerivationState.Initializing,
            DerivationStage.Initialize,
            requestDigest,
            false,
            1,
            _clock.UtcNow);
        _ = await _operations.CreateIfAbsentAsync(initial, cancellationToken).ConfigureAwait(false);
        var current = await RequireOperationAsync(operationId, cancellationToken).ConfigureAwait(false);
        EnsureOperationIdentity(current.Value, buildRecordId, requestDigest);
        if (current.Value.State == DerivationState.Initializing)
        {
            current = await TransitionAsync(
                current,
                DerivationState.Queued,
                DerivationStage.Initialize,
                ownerFence: null,
                "derivation.accepted",
                error: null,
                cancellationToken).ConfigureAwait(false);
        }
        if (current.Value.State is not (DerivationState.Queued or DerivationState.Running or DerivationState.CancelRequested) &&
            !current.Value.State.IsTerminal())
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Persisted derivation did not reach an observable accepted state.");
        }

        var accepted = new DerivationAccepted(operationId, buildRecordId);
        var response = PipelineJson.SerializeAccepted(accepted);
        if (!await _idempotency.CompleteAsync(
                OperationKind.Derivation,
                envelope.IdempotencyKey!,
                requestDigest,
                response,
                cancellationToken).ConfigureAwait(false))
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Accepted derivation response could not be persisted idempotently.");
        }
        await ReplayOutboxAsync(operationId, cancellationToken).ConfigureAwait(false);
        return accepted;
    }

    private async ValueTask EnsureDerivationFactAsync(
        BuildRecordId buildRecordId,
        StartDerivationCommand command,
        string actor,
        CancellationToken cancellationToken)
    {
        var recovery = await _provenance.ReadRecoverySnapshotAsync(buildRecordId, cancellationToken).ConfigureAwait(false)
            ?? throw new PipelineException(PipelineErrorCodes.StoreConflict, "Build Record draft is missing after creation.");
        if (PipelineJson.FindFact(recovery, "/derivation") is null)
        {
            var definition = await _definitions.OpenAsync(
                command.Identity.ProductId,
                command.Identity.ProductVersion,
                cancellationToken).ConfigureAwait(false)
                ?? throw new PipelineException(PipelineErrorCodes.DefinitionChanged, "Product Definition does not exist.");
            if (definition.Summary.SourceRevision != command.ExpectedSourceRevision)
            {
                throw new PipelineException(PipelineErrorCodes.DefinitionChanged, "Product Definition source revision changed before derivation acceptance.");
            }

            try
            {
                await _provenance.AppendFactAsync(
                    buildRecordId,
                    PipelineJson.Fact("pipeline.derivation", "/derivation", new
                    {
                        product_id = definition.Summary.ProductId,
                        product_version = definition.Summary.ProductVersion,
                        definition_semantic_digest = definition.Summary.SemanticDigest.Tagged,
                        definition_source_revision = definition.Summary.SourceRevision.Tagged,
                        target = command.Target,
                        actor,
                        started_utc = _clock.UtcNow.UtcDateTime.ToString("O"),
                        build_execution_binding = _options.BuildExecutionContract is null ? null : new
                        {
                            build_input_digest = _options.BuildExecutionContract.BuildInputDigest.Tagged,
                            build_profile_digest = _options.BuildExecutionContract.BuildProfileDigest.Tagged,
                            expected_adapter_digest = _options.BuildExecutionContract.ExpectedAdapterDigest.Tagged,
                            expected_toolchain_closure_digest = _options.BuildExecutionContract.ExpectedToolchainClosureDigest.Tagged
                        }
                    }),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (ProvenanceException)
            {
                // A concurrent replay may have installed the same semantic fact
                // with its own audit timestamp. Validate the winner below rather
                // than allowing audit-only bytes to split one idempotent request.
            }
        }

        var persisted = await ReadDerivationFactAsync(buildRecordId, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(persisted.ProductId, command.Identity.ProductId, StringComparison.Ordinal) ||
            !string.Equals(persisted.ProductVersion, command.Identity.ProductVersion, StringComparison.Ordinal) ||
            persisted.DefinitionSourceRevision != command.ExpectedSourceRevision ||
            !string.Equals(persisted.Target, command.Target, StringComparison.Ordinal) ||
            persisted.BuildExecutionContract != _options.BuildExecutionContract)
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Persisted derivation fact disagrees with its idempotency request.");
        }
    }

    public async ValueTask<DerivationCancelRequestResult> RequestCancellationAsync(
        CommandEnvelope<CancelDerivationCommand> envelope,
        CancellationToken cancellationToken = default)
    {
        if (envelope.Command is null ||
            envelope.Command.OperationId.Value == Guid.Empty ||
            string.IsNullOrWhiteSpace(envelope.IdempotencyKey) ||
            envelope.RequestedUtc.Offset != TimeSpan.Zero)
        {
            throw new PipelineException(PipelineErrorCodes.InvalidRequest, "Cancellation command is incomplete or not UTC.");
        }
        var digest = PipelineJson.ComputeCancelRequestDigest(envelope.Command);
        var begin = await _idempotency.BeginAsync(
            new IdempotencyEntry(
                OperationKind.Derivation,
                envelope.IdempotencyKey,
                digest,
                IdempotencyState.Pending,
                envelope.Command.OperationId.ToString(),
                null),
            cancellationToken).ConfigureAwait(false);
        if (begin.Status == IdempotencyBeginStatus.Conflict)
        {
            throw new PipelineException(PipelineErrorCodes.IdempotencyConflict, "Idempotency key is bound to another cancellation request.");
        }
        if (!string.Equals(begin.Entry.OperationIdentity, envelope.Command.OperationId.ToString(), StringComparison.Ordinal))
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Cancellation idempotency identity disagrees with the command.");
        }

        if (begin.Entry.State == IdempotencyState.Completed)
        {
            var replay = PipelineJson.ReadCancelResult(begin.Entry.FinalResponseJson ?? string.Empty);
            if (replay.Operation?.Value.OperationId != envelope.Command.OperationId)
            {
                throw new PipelineException(PipelineErrorCodes.StoreConflict, "Completed cancellation response disagrees with its idempotency identity.");
            }
            await ReplayOutboxAsync(envelope.Command.OperationId, cancellationToken).ConfigureAwait(false);
            return replay;
        }

        var result = await _operations.RequestCancellationAsync(
            envelope.Command.OperationId,
            _ids.NewEventId(),
            envelope.RequestedUtc,
            cancellationToken).ConfigureAwait(false);
        var operation = result.Operation?.Value
            ?? throw new PipelineException(PipelineErrorCodes.InvalidRequest, "Derivation Operation does not exist.");
        var response = PipelineJson.SerializeCancelResult(result);
        if (!await _idempotency.CompleteAsync(
                OperationKind.Derivation,
                envelope.IdempotencyKey,
                digest,
                response,
                cancellationToken).ConfigureAwait(false))
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Cancellation result could not be persisted idempotently.");
        }
        await ReplayOutboxAsync(operation.OperationId, cancellationToken).ConfigureAwait(false);
        return result;
    }

    public async ValueTask<DerivationOperationSnapshot?> RequestHostShutdownCancellationAsync(
        OperationId operationId,
        CancellationToken cancellationToken = default)
    {
        var result = await _operations.RequestCancellationAsync(
            operationId,
            _ids.NewEventId(),
            _clock.UtcNow,
            cancellationToken).ConfigureAwait(false);
        if (result.Operation is not null)
        {
            await ReplayOutboxAsync(operationId, cancellationToken).ConfigureAwait(false);
        }
        return result.Operation?.Value;
    }

    public async ValueTask<DerivationRunResult> ExecuteAsync(
        OperationId operationId,
        string ownerIdentity,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerIdentity);
        var current = await RequireOperationAsync(operationId, cancellationToken).ConfigureAwait(false);
        await ReplayOutboxAsync(operationId, cancellationToken).ConfigureAwait(false);
        if (current.Value.State.IsTerminal()) return ToRunResult(current.Value);

        var observation = await _operations.GetOwnerAsync(operationId, cancellationToken).ConfigureAwait(false);
        if (observation is not null)
        {
            return new DerivationRunResult(DerivationRunOutcome.PendingOwner, current.Value);
        }
        var lease = await _operations.TryAcquireOwnerAsync(operationId, ownerIdentity, cancellationToken).ConfigureAwait(false);
        if (lease is null)
        {
            return new DerivationRunResult(DerivationRunOutcome.PendingOwner, current.Value);
        }

        var context = new RunContext(current, lease);
        try
        {
            if (current.Value.State == DerivationState.Initializing)
            {
                return await FinalizeFailedAsync(context, "start_incomplete", "Derivation start did not close its accepted boundary.", false, cancellationToken).ConfigureAwait(false);
            }
            if (current.Value.State == DerivationState.CancelRequested)
            {
                return await FinalizeCanceledAsync(context, execution: null, cancellationToken).ConfigureAwait(false);
            }
            if (current.Value.State == DerivationState.Running)
            {
                return await RecoverOwnerlessRunningAsync(context, cancellationToken).ConfigureAwait(false);
            }
            return await RunFreshAsync(context, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            var latest = await _operations.GetAsync(operationId, CancellationToken.None).ConfigureAwait(false);
            if (latest?.Value.State.IsTerminal() == true)
            {
                _ = await _operations.ReleaseOwnerAsync(operationId, OwnerFence.FromLease(context.Lease), CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    public async ValueTask<IReadOnlyList<DerivationRunResult>> RecoverNonTerminalAsync(
        string ownerIdentity,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerIdentity);
        var results = new List<DerivationRunResult>();
        string? cursor = null;
        do
        {
            var page = await _operations.ListNonTerminalAsync(cursor, _options.RecoveryPageSize, cancellationToken).ConfigureAwait(false);
            foreach (var item in page.Items)
            {
                results.Add(await RecoverOneAsync(item, ownerIdentity, cancellationToken).ConfigureAwait(false));
            }
            cursor = page.NextCursor;
        } while (cursor is not null);
        return results;
    }

    private async ValueTask<DerivationRunResult> RunFreshAsync(RunContext context, CancellationToken cancellationToken)
    {
        BuildExecutionHandle? execution = null;
        CandidateSnapshot? candidate = null;
        try
        {
            // The accepted Build Input/Profile/Adapter/toolchain binding is an authorization
            // boundary, not merely a Build-stage consistency check.  Validate it before the
            // first stage transition, Definition read, Plan write, materialization, event, or
            // child-process action so recovery under a drifted Host fails with no pre-build
            // side effects.
            var derivation = await ReadDerivationFactAsync(
                context.Current.Value.BuildRecordId,
                cancellationToken).ConfigureAwait(false);
            var acceptedBuildBinding = RequireAcceptedBuildBinding(derivation);

            context.Current = await TransitionAsync(
                context.Current,
                DerivationState.Running,
                DerivationStage.Validate,
                OwnerFence.FromLease(context.Lease),
                "derivation.stage.validate",
                null,
                cancellationToken).ConfigureAwait(false);
            if (await ObserveCancellationAsync(context, execution, cancellationToken).ConfigureAwait(false) is { } canceled) return canceled;

            var definition = await _definitions.OpenAsync(derivation.ProductId, derivation.ProductVersion, cancellationToken).ConfigureAwait(false)
                ?? throw new PipelineException(PipelineErrorCodes.DefinitionChanged, "Product Definition disappeared before validation.");
            if (definition.Summary.SourceRevision != derivation.DefinitionSourceRevision ||
                definition.Summary.SemanticDigest != derivation.DefinitionSemanticDigest)
            {
                throw new PipelineException(PipelineErrorCodes.DefinitionChanged, "Product Definition changed after derivation acceptance.");
            }
            var validation = await _validator.ValidateAsync(definition, cancellationToken).ConfigureAwait(false);
            await AppendStageFactAsync(context, DerivationStage.Validate, 0, "PASS", new
            {
                findings = validation.Findings.Select(finding => new { finding.RuleId, finding.Location, finding.Message }).ToArray()
            }, cancellationToken).ConfigureAwait(false);
            if (validation.Findings.Count > 0)
            {
                throw new PipelineException(PipelineErrorCodes.ValidationFailed, "Product Definition failed validation.");
            }

            context.Current = await AdvanceAsync(context, DerivationStage.Resolve, "derivation.stage.resolve", cancellationToken).ConfigureAwait(false);
            if (await ObserveCancellationAsync(context, execution, cancellationToken).ConfigureAwait(false) is { } cancelAtResolve) return cancelAtResolve;
            var resolved = await _resolver.ResolveAsync(definition, cancellationToken).ConfigureAwait(false);
            if (!resolved.IsResolved)
            {
                throw new PipelineException(
                    PipelineErrorCodes.ResolutionFailed,
                    "Dependency resolution failed: " + string.Join(',', resolved.Conflict?.ConstraintIds ?? []));
            }
            var envelope = resolved.Plan!;
            var planRef = await _plans.PutIfAbsentAsync(envelope.PlanCore, cancellationToken).ConfigureAwait(false);
            if (!await _plans.VerifyAsync(planRef, cancellationToken).ConfigureAwait(false) ||
                await _plans.GetAsync(planRef, cancellationToken).ConfigureAwait(false) is not { } persistedPlan ||
                persistedPlan.Digest != envelope.PlanCore.Digest)
            {
                throw new PipelineException(PipelineErrorCodes.StoreConflict, "Resolved Plan Blob is not durably readable.");
            }
            var sourceDefinition = ProductDefinitionParser.Parse(definition.SourceBytes.Span);
            _ = await _planViews.PutIfAbsentAsync(
                new ResolvedPlanViewMetadata(
                    envelope.PlanDigest,
                    definition.Summary.SemanticDigest,
                    sourceDefinition.Capabilities.Order(StringComparer.Ordinal).ToArray()),
                cancellationToken).ConfigureAwait(false);
            await _provenance.AppendFactAsync(
                context.Current.Value.BuildRecordId,
                PipelineJson.Fact("pipeline.plan", "/resolved_product_plan", new
                {
                    plan_projection = envelope.PlanCore.Projection,
                    variant_id = envelope.VariantId,
                    plan_digest = envelope.PlanDigest.Tagged,
                    plan_blob_ref = planRef.Uri
                }),
                cancellationToken).ConfigureAwait(false);
            var plan = PipelineJson.ReadPlan(envelope.PlanCore);
            await AppendStageFactAsync(context, DerivationStage.Resolve, 1, "PASS", new
            {
                variant_id = envelope.VariantId,
                platform_release_id = plan.PlatformReleaseId
            }, cancellationToken).ConfigureAwait(false);

            context.Current = await AdvanceAsync(context, DerivationStage.Materialize, "derivation.stage.materialize", cancellationToken).ConfigureAwait(false);
            if (await ObserveCancellationAsync(context, execution, cancellationToken).ConfigureAwait(false) is { } cancelAtMaterialize) return cancelAtMaterialize;
            var materializationAssets = await _materializationInputs.LoadAsync(envelope.PlanCore, cancellationToken).ConfigureAwait(false);
            var materialized = _materializer.Materialize(new MaterializationRequest(envelope.PlanCore, materializationAssets));
            foreach (var artifact in materialized.Artifacts)
            {
                var reference = new BuildOutputRef(
                    artifact.Path,
                    new ArtifactRef("artifact-sha256-" + artifact.Digest.Hex, artifact.MediaType, artifact.Digest));
                _ = await _staging.PutImmutableAsync(context.Current.Value.OperationId, reference, artifact.Bytes, cancellationToken).ConfigureAwait(false);
            }
            await AppendStageFactAsync(context, DerivationStage.Materialize, 2, "PASS", new
            {
                outputs = materialized.Artifacts.Select(artifact => new { path = artifact.Path.Value, hash = artifact.Digest.Tagged }).ToArray()
            }, cancellationToken).ConfigureAwait(false);
            await ReportStageArtifactsAsync(
                context,
                DerivationStage.Materialize,
                "derivation.stage.materialize.outputs",
                materialized.Artifacts.Select(artifact =>
                    new ArtifactRef("artifact-sha256-" + artifact.Digest.Hex, artifact.MediaType, artifact.Digest)).ToArray(),
                cancellationToken).ConfigureAwait(false);

            context.Current = await AdvanceAsync(context, DerivationStage.Build, "derivation.stage.build", cancellationToken).ConfigureAwait(false);
            if (await ObserveCancellationAsync(context, execution, cancellationToken).ConfigureAwait(false) is { } cancelBeforeBuild) return cancelBeforeBuild;
            var buildRequest = PipelineJson.BuildExecutionRequest(
                context.Current.Value.OperationId,
                context.Current.Value.BuildRecordId,
                planRef,
                derivation.Target,
                acceptedBuildBinding);
            execution = await _executor.StartAsync(buildRequest, cancellationToken).ConfigureAwait(false);
            await _provenance.AppendFactAsync(
                context.Current.Value.BuildRecordId,
                PipelineJson.Fact("pipeline.execution", "/execution", new
                {
                    execution_id = execution.ExecutionId,
                    process_identity = execution.ProcessIdentity
                }),
                cancellationToken).ConfigureAwait(false);
            var buildResult = await AwaitBuildResultAsync(context, execution, cancellationToken).ConfigureAwait(false);
            if (context.Current.Value.State == DerivationState.CancelRequested)
            {
                return await FinalizeCanceledAsync(context, execution, cancellationToken).ConfigureAwait(false);
            }
            if (buildResult.ExitCode != 0)
            {
                throw new PipelineException(PipelineErrorCodes.BuildFailed, $"Build executor returned exit code {buildResult.ExitCode}.");
            }
            await AppendStageFactAsync(context, DerivationStage.Build, 3, "PASS", new
            {
                execution_id = execution.ExecutionId,
                exit_code = buildResult.ExitCode,
                outputs = buildResult.Outputs.Select(output => new { path = output.RelativePath.Value, hash = output.Artifact.Digest.Tagged }).ToArray()
            }, cancellationToken).ConfigureAwait(false);
            await ReportStageArtifactsAsync(
                context,
                DerivationStage.Build,
                "derivation.stage.build.outputs",
                buildResult.Outputs.Select(output => output.Artifact)
                    .Concat(buildResult.StandardOutput is null ? [] : [buildResult.StandardOutput])
                    .Concat(buildResult.StandardError is null ? [] : [buildResult.StandardError])
                    .ToArray(),
                cancellationToken).ConfigureAwait(false);

            context.Current = await AdvanceAsync(context, DerivationStage.Conformance, "derivation.stage.conformance", cancellationToken).ConfigureAwait(false);
            if (await ObserveCancellationAsync(context, execution, cancellationToken).ConfigureAwait(false) is { } cancelAtConformance) return cancelAtConformance;
            var evaluation = await EvaluateConformanceAsync(context.Current.Value.OperationId, envelope.PlanCore, derivation.Target, cancellationToken).ConfigureAwait(false);
            await AppendStageFactAsync(context, DerivationStage.Conformance, 4, evaluation.CanProceed ? "PASS" : "FAIL", new
            {
                report_digest = evaluation.Report.Digest.Tagged,
                results = evaluation.Results.Select(result => new
                {
                    check_id = result.CheckId,
                    check_version = result.CheckVersion,
                    outcome = result.Outcome.ToString().ToLowerInvariant(),
                    reason = result.Reason
                }).ToArray()
            }, cancellationToken).ConfigureAwait(false);
            await ReportStageArtifactsAsync(
                context,
                DerivationStage.Conformance,
                "derivation.stage.conformance.report",
                [new ArtifactRef("artifact-sha256-" + evaluation.Report.Digest.Hex, "application/json", evaluation.Report.Digest)],
                cancellationToken).ConfigureAwait(false);
            if (!evaluation.CanProceed)
            {
                throw new PipelineException(PipelineErrorCodes.ConformanceFailed, "Required Conformance checks did not all pass.");
            }

            context.Current = await AdvanceAsync(context, DerivationStage.Package, "derivation.stage.package", cancellationToken).ConfigureAwait(false);
            if (await ObserveCancellationAsync(context, execution, cancellationToken).ConfigureAwait(false) is { } cancelAtPackage) return cancelAtPackage;
            var packageResult = await PackageAsync(context, derivation, envelope, plan, cancellationToken).ConfigureAwait(false);
            candidate = packageResult.Candidate;
            await AppendStageFactAsync(context, DerivationStage.Package, 5, "PASS", new
            {
                distribution_id = candidate.DistributionId.Value,
                release_channel = "mock",
                payload_manifest_digest = candidate.PayloadManifestDigest.Tagged,
                packaging_profile_id = "mock-directory",
                packaging_profile_version = "1",
                manifest_signature = "mock-sha256-" + Convert.ToHexStringLower(packageResult.Signature.Signature.Span)
            }, cancellationToken).ConfigureAwait(false);
            var payloads = await SelectPayloadsAsync(context.Current.Value.OperationId, cancellationToken).ConfigureAwait(false);
            await _provenance.AppendFactAsync(
                context.Current.Value.BuildRecordId,
                PipelineJson.Fact("pipeline.outputs", "/outputs", payloads.Select(payload => new
                {
                    path = payload.RelativePath.Value,
                    hash = payload.Artifact.Digest.Tagged,
                    source = "managed-staging"
                }).Append(new
                {
                    path = "distribution-manifest.json",
                    hash = packageResult.DistributionManifest.Digest.Tagged,
                    source = "F-PACKAGE"
                }).ToArray()),
                cancellationToken).ConfigureAwait(false);
            await ReportStageArtifactsAsync(
                context,
                DerivationStage.Package,
                "derivation.stage.package.manifests",
                [
                    new ArtifactRef("artifact-sha256-" + packageResult.PayloadManifest.Digest.Hex, "application/json", packageResult.PayloadManifest.Digest),
                    new ArtifactRef("artifact-sha256-" + packageResult.DistributionManifest.Digest.Hex, "application/json", packageResult.DistributionManifest.Digest)
                ],
                cancellationToken).ConfigureAwait(false);

            context.Current = await AdvanceAsync(context, DerivationStage.SealCandidate, "derivation.stage.seal_candidate", cancellationToken).ConfigureAwait(false);
            if (await ObserveCancellationAsync(context, execution, cancellationToken).ConfigureAwait(false) is { } cancelBeforeSeal) return cancelBeforeSeal;
            candidate = await _candidates.SealAsync(candidate, packageResult.DistributionBytes, cancellationToken).ConfigureAwait(false);
            await _provenance.AppendFactAsync(
                context.Current.Value.BuildRecordId,
                PipelineJson.Fact("pipeline.candidate", "/candidate_distribution", CandidateFact(candidate)),
                cancellationToken).ConfigureAwait(false);
            var distributionBytesDigest = Sha256Digest.Compute(packageResult.DistributionBytes.Span);
            await ReportStageArtifactsAsync(
                context,
                DerivationStage.SealCandidate,
                "derivation.stage.seal_candidate.output",
                [new ArtifactRef("artifact-sha256-" + distributionBytesDigest.Hex, "application/vnd.qivision.pep.distribution+json", distributionBytesDigest)],
                cancellationToken).ConfigureAwait(false);

            if (await EnterSuccessCommitAsync(context, candidate, execution, cancellationToken).ConfigureAwait(false) is { } cancelAfterSeal)
            {
                return cancelAfterSeal;
            }
            var finalized = await FinalizeRecordAsync(context.Current.Value.BuildRecordId, "succeeded", candidate, cancellationToken).ConfigureAwait(false);
            context.Current = await TransitionAsync(
                context.Current,
                DerivationState.Succeeded,
                DerivationStage.FinalizeRecord,
                OwnerFence.FromLease(context.Lease),
                "derivation.succeeded",
                null,
                cancellationToken,
                [new ArtifactRef(finalized.BuildRecordId.Value, "application/json", finalized.RecordHash)]).ConfigureAwait(false);
            return new DerivationRunResult(DerivationRunOutcome.Succeeded, context.Current.Value, candidate);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // A state+outbox CAS may have committed before event replay raised.
            // Recovery and failure finalization must continue from the durable
            // Operation version, never from the caller's pre-CAS snapshot.
            context.Current = await RequireOperationAsync(
                context.Current.Value.OperationId,
                CancellationToken.None).ConfigureAwait(false);
            var recovery = await _provenance.ReadRecoverySnapshotAsync(
                context.Current.Value.BuildRecordId,
                CancellationToken.None).ConfigureAwait(false);
            if (recovery?.RecordState == "finalized")
            {
                context.Current = await RequireOperationAsync(context.Current.Value.OperationId, CancellationToken.None).ConfigureAwait(false);
                return await CloseFromFinalizedRecordAsync(context, recovery, CancellationToken.None).ConfigureAwait(false);
            }
            var failure = exception as PipelineException ?? new PipelineException(
                PipelineErrorCodes.StoreConflict,
                $"Pipeline stage '{StageName(context.Current.Value.Stage)}' failed: {exception.Message}",
                exception);
            if (candidate is not null)
            {
                _ = await _candidates.QuarantineAsync(candidate.CandidateId, "pipeline_failed_before_success_record", CancellationToken.None).ConfigureAwait(false);
            }
            return await FinalizeFailedAsync(
                context,
                failure.Code,
                failure.Message,
                planCreated: await HasPlanAsync(context.Current.Value.BuildRecordId, CancellationToken.None).ConfigureAwait(false),
                CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async ValueTask<ConformanceEvaluation> EvaluateConformanceAsync(
        OperationId operationId,
        CanonicalDocument plan,
        string target,
        CancellationToken cancellationToken)
    {
        var staged = await _staging.ListAsync(operationId, cancellationToken).ConfigureAwait(false);
        var inputBytes = CanonicalJson.Serialize(new
        {
            operation_id = operationId.ToString(),
            plan_digest = plan.Digest.Tagged,
            target,
            artifacts = staged.Select(item => new
            {
                path = item.RelativePath.Value,
                media_type = item.Artifact.MediaType,
                digest = item.Artifact.Digest.Tagged
            }).ToArray()
        });
        var inputDigest = Sha256Digest.Compute(inputBytes);
        var schedule = _conformance.CreateSchedule(new ConformanceInput(plan, target, inputDigest));
        var applicable = schedule.Checks.Where(check => check.IsApplicable).Select(check => check.CheckId).Order(StringComparer.Ordinal).ToArray();
        var enumerated = (await _conformanceProvider.EnumerateChecksAsync(
                Encoding.UTF8.GetString(plan.CanonicalBytes.Span),
                cancellationToken).ConfigureAwait(false))
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (!enumerated.SequenceEqual(applicable, StringComparer.Ordinal))
        {
            throw new PipelineException(PipelineErrorCodes.ConformanceFailed, "Conformance Provider check inventory differs from the scheduled applicable set.");
        }
        var inputJson = Encoding.UTF8.GetString(inputBytes);
        var results = new List<ConformanceResult>();
        foreach (var checkId in applicable)
        {
            results.Add(await _conformanceProvider.ExecuteAsync(checkId, inputJson, cancellationToken).ConfigureAwait(false));
        }
        var evaluation = _conformance.Evaluate(schedule, results);
        var reportPath = new CanonicalRelativePath("evidence/conformance-report.json");
        var reportRef = new BuildOutputRef(
            reportPath,
            new ArtifactRef("artifact-sha256-" + evaluation.Report.Digest.Hex, "application/json", evaluation.Report.Digest));
        _ = await _staging.PutImmutableAsync(operationId, reportRef, evaluation.Report.CanonicalBytes, cancellationToken).ConfigureAwait(false);
        return evaluation;
    }

    private async ValueTask<PackageResult> PackageAsync(
        RunContext context,
        DerivationFact derivation,
        ResolvedPlanEnvelope envelope,
        PipelinePlan plan,
        CancellationToken cancellationToken)
    {
        var payloads = await SelectPayloadsAsync(context.Current.Value.OperationId, cancellationToken).ConfigureAwait(false);
        var selections = payloads.Select(payload => new PackagePayloadSelection(
            payload.RelativePath,
            PayloadType(payload.RelativePath.Value))).ToArray();
        return await _packager.PackageAsync(
            new PackageRequest(
                context.Current.Value.OperationId,
                context.Current.Value.BuildRecordId,
                derivation.ProductId,
                derivation.ProductVersion,
                "mock",
                envelope.VariantId,
                plan.PlatformReleaseId,
                derivation.Target,
                "mock-directory",
                "1",
                plan.Capabilities,
                plan.Extensions,
                selections,
                _clock.UtcNow),
            cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<IReadOnlyList<BuildOutputRef>> SelectPayloadsAsync(OperationId operationId, CancellationToken cancellationToken) =>
        (await _staging.ListAsync(operationId, cancellationToken).ConfigureAwait(false))
        .Where(item =>
            !item.RelativePath.Value.StartsWith("logs/", StringComparison.OrdinalIgnoreCase) &&
            !item.RelativePath.Value.StartsWith("evidence/", StringComparison.OrdinalIgnoreCase))
        .OrderBy(item => item.RelativePath.Value, StringComparer.Ordinal)
        .ToArray();

    private async ValueTask<BuildExecutionResult> AwaitBuildResultAsync(
        RunContext context,
        BuildExecutionHandle execution,
        CancellationToken cancellationToken)
    {
        var resultTask = _executor.GetResultAsync(execution, CancellationToken.None).AsTask();
        while (!resultTask.IsCompleted)
        {
            await Task.WhenAny(resultTask, Task.Delay(_options.ExecutionPollInterval, cancellationToken)).ConfigureAwait(false);
            if (resultTask.IsCompleted) break;
            context.Current = await RequireOperationAsync(context.Current.Value.OperationId, cancellationToken).ConfigureAwait(false);
            if (context.Current.Value.State == DerivationState.CancelRequested)
            {
                await _executor.RequestCancelAsync(execution, cancellationToken).ConfigureAwait(false);
                break;
            }
            context.Lease = await RenewAsync(context, cancellationToken).ConfigureAwait(false);
        }
        return await resultTask.ConfigureAwait(false)
            ?? throw new PipelineException(PipelineErrorCodes.BuildFailed, "Build executor exited without a terminal result.");
    }

    private async ValueTask<DerivationRunResult?> ObserveCancellationAsync(
        RunContext context,
        BuildExecutionHandle? execution,
        CancellationToken cancellationToken)
    {
        context.Current = await RequireOperationAsync(context.Current.Value.OperationId, cancellationToken).ConfigureAwait(false);
        return context.Current.Value.State == DerivationState.CancelRequested
            ? await FinalizeCanceledAsync(context, execution, cancellationToken).ConfigureAwait(false)
            : null;
    }

    private async ValueTask<DerivationRunResult> FinalizeCanceledAsync(
        RunContext context,
        BuildExecutionHandle? execution,
        CancellationToken cancellationToken)
    {
        if (execution is not null)
        {
            await _executor.RequestCancelAsync(execution, cancellationToken).ConfigureAwait(false);
            if (!await _executor.ConfirmExitedAsync(execution, cancellationToken).ConfigureAwait(false))
            {
                return new DerivationRunResult(DerivationRunOutcome.AwaitingRecoveryEvidence, context.Current.Value);
            }
        }
        var recovery = await _provenance.ReadRecoverySnapshotAsync(
            context.Current.Value.BuildRecordId,
            cancellationToken).ConfigureAwait(false);
        var candidate = ReadCandidate(recovery);
        if (candidate is not null)
        {
            _ = await _candidates.QuarantineAsync(
                candidate.CandidateId,
                "derivation_canceled_after_candidate_seal",
                cancellationToken).ConfigureAwait(false);
        }
        _ = await _staging.QuarantineAsync(context.Current.Value.OperationId, "derivation_canceled", cancellationToken).ConfigureAwait(false);
        var hasPlan = await HasPlanAsync(context.Current.Value.BuildRecordId, cancellationToken).ConfigureAwait(false);
        await _provenance.AppendFactAsync(
            context.Current.Value.BuildRecordId,
            PipelineJson.Fact("pipeline.cancellation", "/cancellation", new
            {
                code = "user_requested",
                stage = StageName(context.Current.Value.Stage),
                plan_created = hasPlan,
                executor_exit_confirmed = true
            }),
            cancellationToken).ConfigureAwait(false);
        var finalized = await FinalizeRecordAsync(context.Current.Value.BuildRecordId, "canceled", null, cancellationToken).ConfigureAwait(false);
        context.Current = await TransitionAsync(
            context.Current,
            DerivationState.Canceled,
            context.Current.Value.Stage,
            OwnerFence.FromLease(context.Lease),
            "derivation.canceled",
            null,
            cancellationToken,
            [new ArtifactRef(finalized.BuildRecordId.Value, "application/json", finalized.RecordHash)]).ConfigureAwait(false);
        return new DerivationRunResult(DerivationRunOutcome.Canceled, context.Current.Value);
    }

    private async ValueTask<DerivationRunResult> FinalizeFailedAsync(
        RunContext context,
        string code,
        string message,
        bool planCreated,
        CancellationToken cancellationToken,
        bool processLost = false)
    {
        _ = await _staging.QuarantineAsync(context.Current.Value.OperationId, processLost ? "process_lost" : "derivation_failed", cancellationToken).ConfigureAwait(false);
        if (processLost)
        {
            await _provenance.AppendFactAsync(
                context.Current.Value.BuildRecordId,
                PipelineJson.Fact("pipeline.recovery", "/recovery", new
                {
                    owner_lease_expired = true,
                    executor_absence_confirmed = true,
                    staging_disposition = "quarantined"
                }),
                cancellationToken).ConfigureAwait(false);
        }
        await _provenance.AppendFactAsync(
            context.Current.Value.BuildRecordId,
            PipelineJson.Fact("pipeline.failure", "/failure", new
            {
                code = processLost ? "process_lost" : NormalizeFailureCode(code),
                stage = StageName(context.Current.Value.Stage),
                message,
                plan_created = planCreated
            }),
            cancellationToken).ConfigureAwait(false);
        var finalized = await FinalizeRecordAsync(context.Current.Value.BuildRecordId, "failed", null, cancellationToken).ConfigureAwait(false);
        var error = ToPepError(code, message, processLost);
        context.Current = await TransitionAsync(
            context.Current,
            DerivationState.Failed,
            context.Current.Value.Stage,
            OwnerFence.FromLease(context.Lease),
            processLost ? "derivation.process_lost" : "derivation.failed",
            error,
            cancellationToken,
            [new ArtifactRef(finalized.BuildRecordId.Value, "application/json", finalized.RecordHash)]).ConfigureAwait(false);
        return new DerivationRunResult(DerivationRunOutcome.Failed, context.Current.Value);
    }

    private async ValueTask<FinalizedBuildRecord> FinalizeRecordAsync(
        BuildRecordId buildRecordId,
        string outcome,
        CandidateSnapshot? candidate,
        CancellationToken cancellationToken)
    {
        var recovery = await _provenance.ReadRecoverySnapshotAsync(buildRecordId, cancellationToken).ConfigureAwait(false)
            ?? throw new PipelineException(PipelineErrorCodes.StoreConflict, "Build Record draft disappeared before finalization.");
        if (recovery.RecordState == "finalized")
        {
            if (!string.Equals(recovery.Outcome, outcome, StringComparison.Ordinal))
            {
                throw new PipelineException(PipelineErrorCodes.StoreConflict, "Finalized Build Record outcome differs from the requested terminal state.");
            }
            return new FinalizedBuildRecord(
                buildRecordId,
                outcome,
                PepIdentityProjection.ComputeBuildRecordHash(recovery.CanonicalRecordBytes.Span),
                recovery.CanonicalRecordBytes);
        }
        var bytes = PipelineJson.CreateFinalRecord(recovery, outcome, _clock.UtcNow);
        return outcome switch
        {
            "succeeded" => await _provenance.FinalizeSucceededAsync(
                buildRecordId,
                bytes,
                candidate ?? throw new PipelineException(PipelineErrorCodes.StoreConflict, "Succeeded finalization has no Candidate."),
                cancellationToken).ConfigureAwait(false),
            "failed" => await _provenance.FinalizeFailedAsync(buildRecordId, bytes, cancellationToken).ConfigureAwait(false),
            "canceled" => await _provenance.FinalizeCanceledAsync(buildRecordId, bytes, cancellationToken).ConfigureAwait(false),
            _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown Build Record outcome.")
        };
    }

    private async ValueTask<DerivationRunResult> RecoverOneAsync(
        Versioned<DerivationOperationSnapshot> current,
        string ownerIdentity,
        CancellationToken cancellationToken)
    {
        var record = await _provenance.ReadRecoverySnapshotAsync(current.Value.BuildRecordId, cancellationToken).ConfigureAwait(false);
        if (record?.RecordState == "finalized")
        {
            var leaseForFinal = await AcquireForRecoveryAsync(current, ownerIdentity, record, cancellationToken).ConfigureAwait(false);
            if (leaseForFinal is null) return new DerivationRunResult(DerivationRunOutcome.PendingOwner, current.Value);
            var context = new RunContext(await RequireOperationAsync(current.Value.OperationId, cancellationToken).ConfigureAwait(false), leaseForFinal);
            return await CloseFromFinalizedRecordAsync(context, record, cancellationToken).ConfigureAwait(false);
        }

        var owner = await _operations.GetOwnerAsync(current.Value.OperationId, cancellationToken).ConfigureAwait(false);
        if (owner is null)
        {
            return await ExecuteAsync(current.Value.OperationId, ownerIdentity, cancellationToken).ConfigureAwait(false);
        }
        if (owner.ExpiresUtc > _clock.UtcNow)
        {
            return new DerivationRunResult(DerivationRunOutcome.PendingOwner, current.Value);
        }

        RecoveryAttestation attestation;
        if (current.Value.Stage < DerivationStage.Build)
        {
            attestation = new PreBuildNoExecutorAttestation(current.Version);
        }
        else
        {
            var execution = ReadExecution(record);
            if (execution is null)
            {
                return new DerivationRunResult(DerivationRunOutcome.AwaitingRecoveryEvidence, current.Value);
            }
            if (!await _executor.ConfirmExitedAsync(execution, cancellationToken).ConfigureAwait(false))
            {
                return new DerivationRunResult(DerivationRunOutcome.AwaitingRecoveryEvidence, current.Value);
            }
            attestation = new ExecutorConfirmedExitedAttestation(
                current.Version,
                execution,
                _clock.UtcNow,
                "pep://recovery-evidence/executor-exit/" + execution.ExecutionId);
        }
        var lease = await _operations.TryTakeoverExpiredOwnerAsync(
            current.Value.OperationId,
            owner.Epoch,
            ownerIdentity,
            attestation,
            cancellationToken).ConfigureAwait(false);
        if (lease is null)
        {
            return new DerivationRunResult(DerivationRunOutcome.PendingOwner, (await RequireOperationAsync(current.Value.OperationId, cancellationToken).ConfigureAwait(false)).Value);
        }
        var latest = await RequireOperationAsync(current.Value.OperationId, cancellationToken).ConfigureAwait(false);
        var contextLost = new RunContext(latest, lease);
        var candidate = ReadCandidate(record);
        if (candidate is not null)
        {
            _ = await _candidates.QuarantineAsync(candidate.CandidateId, "process_lost_before_success_record", cancellationToken).ConfigureAwait(false);
        }
        return await FinalizeFailedAsync(
            contextLost,
            PipelineErrorCodes.ProcessLost,
            "Coordinator disappeared and executor absence was confirmed.",
            await HasPlanAsync(current.Value.BuildRecordId, cancellationToken).ConfigureAwait(false),
            cancellationToken,
            processLost: true).ConfigureAwait(false);
    }

    private async ValueTask<OwnerLease?> AcquireForRecoveryAsync(
        Versioned<DerivationOperationSnapshot> current,
        string ownerIdentity,
        BuildRecordRecoverySnapshot record,
        CancellationToken cancellationToken)
    {
        var owner = await _operations.GetOwnerAsync(current.Value.OperationId, cancellationToken).ConfigureAwait(false);
        if (owner is null)
        {
            return await _operations.TryAcquireOwnerAsync(current.Value.OperationId, ownerIdentity, cancellationToken).ConfigureAwait(false);
        }
        if (owner.ExpiresUtc > _clock.UtcNow) return null;
        RecoveryAttestation attestation;
        if (current.Value.Stage < DerivationStage.Build)
        {
            attestation = new PreBuildNoExecutorAttestation(current.Version);
        }
        else
        {
            var execution = ReadExecution(record);
            if (execution is null || !await _executor.ConfirmExitedAsync(execution, cancellationToken).ConfigureAwait(false)) return null;
            attestation = new ExecutorConfirmedExitedAttestation(
                current.Version,
                execution,
                _clock.UtcNow,
                "pep://recovery-evidence/executor-exit/" + execution.ExecutionId);
        }
        return await _operations.TryTakeoverExpiredOwnerAsync(
            current.Value.OperationId,
            owner.Epoch,
            ownerIdentity,
            attestation,
            cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<DerivationRunResult> CloseFromFinalizedRecordAsync(
        RunContext context,
        BuildRecordRecoverySnapshot record,
        CancellationToken cancellationToken)
    {
        var target = record.Outcome switch
        {
            "succeeded" => DerivationState.Succeeded,
            "failed" => DerivationState.Failed,
            "canceled" => DerivationState.Canceled,
            _ => throw new PipelineException(PipelineErrorCodes.StoreConflict, "Finalized Build Record has an unknown outcome.")
        };
        CandidateSnapshot? candidate = null;
        if (target == DerivationState.Succeeded)
        {
            candidate = ReadCandidateFromFinalRecord(record.CanonicalRecordBytes.Span)
                ?? throw new PipelineException(PipelineErrorCodes.StoreConflict, "Succeeded Build Record has no Candidate identity.");
            var stored = await _candidates.GetAsync(candidate.CandidateId, cancellationToken).ConfigureAwait(false);
            if (stored != candidate || stored.StorageState != CandidateStorageState.Sealed)
            {
                throw new PipelineException(PipelineErrorCodes.StoreConflict, "Succeeded Build Record Candidate is not sealed and identity-matched.");
            }
        }
        var recordHash = PepIdentityProjection.ComputeBuildRecordHash(record.CanonicalRecordBytes.Span);
        context.Current = await TransitionAsync(
            context.Current,
            target,
            context.Current.Value.Stage,
            OwnerFence.FromLease(context.Lease),
            "derivation.recovered_terminal",
            target == DerivationState.Failed ? ToPepError(PipelineErrorCodes.ProcessLost, "Recovered finalized failed Record.", true) : null,
            cancellationToken,
            [new ArtifactRef(record.BuildRecordId.Value, "application/json", recordHash)]).ConfigureAwait(false);
        return new DerivationRunResult(ToOutcome(target), context.Current.Value, candidate);
    }

    private async ValueTask<DerivationRunResult> RecoverOwnerlessRunningAsync(RunContext context, CancellationToken cancellationToken)
    {
        var record = await _provenance.ReadRecoverySnapshotAsync(context.Current.Value.BuildRecordId, cancellationToken).ConfigureAwait(false)
            ?? throw new PipelineException(PipelineErrorCodes.StoreConflict, "Running derivation has no Build Record.");
        if (record.RecordState == "finalized")
        {
            return await CloseFromFinalizedRecordAsync(context, record, cancellationToken).ConfigureAwait(false);
        }
        if (context.Current.Value.Stage >= DerivationStage.Build)
        {
            var execution = ReadExecution(record);
            if (execution is null || !await _executor.ConfirmExitedAsync(execution, cancellationToken).ConfigureAwait(false))
            {
                return new DerivationRunResult(DerivationRunOutcome.AwaitingRecoveryEvidence, context.Current.Value);
            }
        }
        var candidate = ReadCandidate(record);
        if (candidate is not null)
        {
            _ = await _candidates.QuarantineAsync(
                candidate.CandidateId,
                "process_lost_before_success_record",
                cancellationToken).ConfigureAwait(false);
        }
        return await FinalizeFailedAsync(
            context,
            PipelineErrorCodes.ProcessLost,
            "Running derivation lost its prior Coordinator ownership.",
            await HasPlanAsync(context.Current.Value.BuildRecordId, cancellationToken).ConfigureAwait(false),
            cancellationToken,
            processLost: true).ConfigureAwait(false);
    }

    private async ValueTask<DerivationRunResult?> EnterSuccessCommitAsync(
        RunContext context,
        CandidateSnapshot candidate,
        BuildExecutionHandle execution,
        CancellationToken cancellationToken)
    {
        await EnsureSuccessCommitPrerequisitesAsync(context.Current.Value.BuildRecordId, candidate, cancellationToken).ConfigureAwait(false);
        context.Lease = await RenewAsync(context, cancellationToken).ConfigureAwait(false);
        var current = context.Current;
        var next = current.Value with
        {
            State = DerivationState.Running,
            Stage = DerivationStage.FinalizeRecord,
            NextEventSequence = checked(current.Value.NextEventSequence + 1),
            UpdatedUtc = _clock.UtcNow
        };
        var outbox = new OutboxEvent(new OperationEvent(
            _ids.NewEventId(),
            OperationKind.Derivation,
            current.Value.OperationId.ToString(),
            current.Value.NextEventSequence,
            "derivation.stage.finalize_record",
            _clock.UtcNow,
            DerivationStage.FinalizeRecord,
            "running",
            null,
            null,
            [],
            null));
        if (await _operations.CompareExchangeWithOutboxAsync(
                current.Value.OperationId,
                current.Version,
                next,
                outbox,
                OwnerFence.FromLease(context.Lease),
                cancellationToken).ConfigureAwait(false))
        {
            context.Current = new Versioned<DerivationOperationSnapshot>(next, checked(current.Version + 1));
            await ReplayOutboxAsync(current.Value.OperationId, cancellationToken).ConfigureAwait(false);
            return null;
        }

        context.Current = await RequireOperationAsync(current.Value.OperationId, cancellationToken).ConfigureAwait(false);
        if (context.Current.Value.State != DerivationState.CancelRequested)
        {
            throw new PipelineException(
                PipelineErrorCodes.StoreConflict,
                "Success commit intent lost its CAS or owner fence without an accepted cancellation.");
        }
        return await FinalizeCanceledAsync(context, execution, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask EnsureSuccessCommitPrerequisitesAsync(
        BuildRecordId buildRecordId,
        CandidateSnapshot candidate,
        CancellationToken cancellationToken)
    {
        var stored = await _candidates.GetAsync(candidate.CandidateId, cancellationToken).ConfigureAwait(false);
        var recovery = await _provenance.ReadRecoverySnapshotAsync(buildRecordId, cancellationToken).ConfigureAwait(false);
        if (stored != candidate || stored?.StorageState != CandidateStorageState.Sealed ||
            recovery?.RecordState != "draft" || ReadCandidate(recovery) != candidate ||
            !StagePassed(recovery, 4, "conformance") || !StagePassed(recovery, 5, "package"))
        {
            throw new PipelineException(
                PipelineErrorCodes.StoreConflict,
                "Success commit requires PASS conformance/package facts and an identity-matched sealed Candidate fact.");
        }
    }

    private static bool StagePassed(BuildRecordRecoverySnapshot recovery, int index, string stage)
    {
        var value = PipelineJson.FindFact(recovery, $"/stages/{index}")?.AsObject();
        return value is not null &&
               string.Equals(value["stage"]?.GetValue<string>(), stage, StringComparison.Ordinal) &&
               string.Equals(value["outcome"]?.GetValue<string>(), "PASS", StringComparison.Ordinal);
    }

    private async ValueTask<Versioned<DerivationOperationSnapshot>> AdvanceAsync(
        RunContext context,
        DerivationStage stage,
        string eventType,
        CancellationToken cancellationToken)
    {
        context.Lease = await RenewAsync(context, cancellationToken).ConfigureAwait(false);
        var transitioned = await TransitionAsync(
            context.Current,
            DerivationState.Running,
            stage,
            OwnerFence.FromLease(context.Lease),
            eventType,
            null,
            cancellationToken).ConfigureAwait(false);
        context.Current = transitioned;
        return transitioned;
    }

    private async ValueTask ReportStageArtifactsAsync(
        RunContext context,
        DerivationStage stage,
        string eventType,
        IReadOnlyList<ArtifactRef> artifacts,
        CancellationToken cancellationToken)
    {
        if (artifacts.Count == 0)
        {
            return;
        }
        context.Lease = await RenewAsync(context, cancellationToken).ConfigureAwait(false);
        context.Current = await TransitionAsync(
            context.Current,
            DerivationState.Running,
            stage,
            OwnerFence.FromLease(context.Lease),
            eventType,
            null,
            cancellationToken,
            artifacts).ConfigureAwait(false);
    }

    private async ValueTask<OwnerLease> RenewAsync(RunContext context, CancellationToken cancellationToken)
    {
        var renewed = await _operations.RenewOwnerAsync(
            context.Current.Value.OperationId,
            OwnerFence.FromLease(context.Lease),
            cancellationToken).ConfigureAwait(false);
        return renewed.Outcome == OwnerLeaseChangeOutcome.Succeeded && renewed.Lease is not null
            ? renewed.Lease
            : throw new PipelineException(PipelineErrorCodes.StoreConflict, "Coordinator owner lease could not be renewed.");
    }

    private async ValueTask<Versioned<DerivationOperationSnapshot>> TransitionAsync(
        Versioned<DerivationOperationSnapshot> current,
        DerivationState state,
        DerivationStage stage,
        OwnerFence? ownerFence,
        string eventType,
        PepError? error,
        CancellationToken cancellationToken,
        IReadOnlyList<ArtifactRef>? artifacts = null)
    {
        var next = current.Value with
        {
            State = state,
            Stage = stage,
            CancelRequested = current.Value.CancelRequested || state == DerivationState.CancelRequested,
            NextEventSequence = checked(current.Value.NextEventSequence + 1),
            UpdatedUtc = _clock.UtcNow
        };
        var outbox = new OutboxEvent(new OperationEvent(
            _ids.NewEventId(),
            OperationKind.Derivation,
            current.Value.OperationId.ToString(),
            current.Value.NextEventSequence,
            eventType,
            _clock.UtcNow,
            stage,
            StateName(state),
            null,
            null,
            artifacts ?? [],
            error));
        if (!await _operations.CompareExchangeWithOutboxAsync(
                current.Value.OperationId,
                current.Version,
                next,
                outbox,
                ownerFence,
                cancellationToken).ConfigureAwait(false))
        {
            var latest = await RequireOperationAsync(current.Value.OperationId, cancellationToken).ConfigureAwait(false);
            if (latest.Value.State == DerivationState.CancelRequested) return latest;
            throw new PipelineException(PipelineErrorCodes.StoreConflict, $"Operation transition to {StateName(state)}/{StageName(stage)} lost its CAS or owner fence.");
        }
        await ReplayOutboxAsync(current.Value.OperationId, cancellationToken).ConfigureAwait(false);
        return new Versioned<DerivationOperationSnapshot>(next, checked(current.Version + 1));
    }

    private async ValueTask ReplayOutboxAsync(OperationId operationId, CancellationToken cancellationToken)
    {
        var pending = await _operations.ReadPendingOutboxAsync(operationId, cancellationToken).ConfigureAwait(false);
        foreach (var item in pending.OrderBy(item => item.Sequence))
        {
            _ = await _events.AppendIfAbsentAsync(item.Payload, cancellationToken).ConfigureAwait(false);
            _ = await _operations.AcknowledgeOutboxAsync(operationId, item.EventId, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask AppendStageFactAsync(
        RunContext context,
        DerivationStage stage,
        int index,
        string outcome,
        object facts,
        CancellationToken cancellationToken) =>
        await _provenance.AppendFactAsync(
            context.Current.Value.BuildRecordId,
            PipelineJson.Fact($"pipeline.stage.{index:D2}.{StageName(stage)}", $"/stages/{index}", new
            {
                stage = StageName(stage),
                outcome,
                finished_utc = _clock.UtcNow.UtcDateTime.ToString("O"),
                facts
            }),
            cancellationToken).ConfigureAwait(false);

    private async ValueTask<DerivationFact> ReadDerivationFactAsync(BuildRecordId recordId, CancellationToken cancellationToken)
    {
        var snapshot = await _provenance.ReadRecoverySnapshotAsync(recordId, cancellationToken).ConfigureAwait(false)
            ?? throw new PipelineException(PipelineErrorCodes.StoreConflict, "Build Record does not exist.");
        var node = PipelineJson.FindFact(snapshot, "/derivation")?.AsObject()
            ?? throw new PipelineException(PipelineErrorCodes.StoreConflict, "Build Record lacks the derivation identity fact.");
        BuildExecutionContractBinding? binding = null;
        if (node.TryGetPropertyValue("build_execution_binding", out var bindingNode) && bindingNode is JsonObject bindingObject)
        {
            binding = new BuildExecutionContractBinding(
                new Sha256Digest(RequiredString(bindingObject, "build_input_digest")),
                new Sha256Digest(RequiredString(bindingObject, "build_profile_digest")),
                new Sha256Digest(RequiredString(bindingObject, "expected_adapter_digest")),
                new Sha256Digest(RequiredString(bindingObject, "expected_toolchain_closure_digest")));
        }
        return new DerivationFact(
            RequiredString(node, "product_id"),
            RequiredString(node, "product_version"),
            new Sha256Digest(RequiredString(node, "definition_semantic_digest")),
            new Sha256Digest(RequiredString(node, "definition_source_revision")),
            RequiredString(node, "target"),
            RequiredString(node, "actor"),
            DateTimeOffset.Parse(RequiredString(node, "started_utc"), null, System.Globalization.DateTimeStyles.RoundtripKind),
            binding);
    }

    private BuildExecutionContractBinding? RequireAcceptedBuildBinding(DerivationFact derivation)
    {
        if (derivation.BuildExecutionContract != _options.BuildExecutionContract)
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "The current Host cannot reproduce the Build Input/Profile/Adapter/toolchain binding accepted by this derivation.");
        return derivation.BuildExecutionContract;
    }

    private async ValueTask<bool> HasPlanAsync(BuildRecordId recordId, CancellationToken cancellationToken)
    {
        var snapshot = await _provenance.ReadRecoverySnapshotAsync(recordId, cancellationToken).ConfigureAwait(false);
        if (snapshot is null) return false;
        if (snapshot.RecordState == "finalized")
        {
            using var document = JsonDocument.Parse(snapshot.CanonicalRecordBytes);
            return document.RootElement.TryGetProperty("resolved_product_plan", out _);
        }
        return PipelineJson.FindFact(snapshot, "/resolved_product_plan") is not null;
    }

    private static BuildExecutionHandle? ReadExecution(BuildRecordRecoverySnapshot? snapshot)
    {
        if (snapshot is null) return null;
        JsonObject? node;
        if (snapshot.RecordState == "finalized")
        {
            using var document = JsonDocument.Parse(snapshot.CanonicalRecordBytes);
            if (!document.RootElement.TryGetProperty("execution", out var execution)) return null;
            node = JsonNode.Parse(execution.GetRawText())?.AsObject();
        }
        else
        {
            node = PipelineJson.FindFact(snapshot, "/execution")?.AsObject();
        }
        return node is null ? null : new BuildExecutionHandle(RequiredString(node, "execution_id"), RequiredString(node, "process_identity"));
    }

    private static CandidateSnapshot? ReadCandidate(BuildRecordRecoverySnapshot? snapshot)
    {
        if (snapshot is null || snapshot.RecordState == "finalized") return null;
        var node = PipelineJson.FindFact(snapshot, "/candidate_distribution")?.AsObject();
        return node is null ? null : ParseCandidate(node);
    }

    private static CandidateSnapshot? ReadCandidateFromFinalRecord(ReadOnlySpan<byte> bytes)
    {
        using var document = JsonDocument.Parse(bytes.ToArray());
        if (!document.RootElement.TryGetProperty("candidate_distribution", out var candidate)) return null;
        var node = JsonNode.Parse(candidate.GetRawText())?.AsObject();
        return node is null ? null : ParseCandidate(node);
    }

    private static CandidateSnapshot ParseCandidate(System.Text.Json.Nodes.JsonObject node) =>
        new(
            new CandidateId(RequiredString(node, "candidate_id")),
            new DistributionId(RequiredString(node, "distribution_id")),
            CandidateStorageState.Sealed,
            new BuildRecordId(RequiredString(node, "build_record_id")),
            new Sha256Digest(RequiredString(node, "unsigned_manifest_digest")),
            new Sha256Digest(RequiredString(node, "payload_manifest_digest")),
            DateTimeOffset.Parse(RequiredString(node, "sealed_utc"), null, System.Globalization.DateTimeStyles.RoundtripKind));

    private static object CandidateFact(CandidateSnapshot candidate) => new
    {
        candidate_projection = ProjectionVersions.Candidate,
        candidate_id = candidate.CandidateId.Value,
        candidate_ref = $"pep://candidate-distributions/{ProjectionVersions.Candidate}/sha256/{candidate.CandidateId.Value["candidate-sha256-".Length..]}",
        distribution_id = candidate.DistributionId.Value,
        build_record_id = candidate.BuildRecordId.Value,
        unsigned_manifest_digest = candidate.UnsignedManifestDigest.Tagged,
        payload_manifest_digest = candidate.PayloadManifestDigest.Tagged,
        sealed_utc = candidate.SealedUtc.UtcDateTime.ToString("O")
    };

    private async ValueTask<Versioned<DerivationOperationSnapshot>> RequireOperationAsync(OperationId operationId, CancellationToken cancellationToken) =>
        await _operations.GetAsync(operationId, cancellationToken).ConfigureAwait(false)
        ?? throw new PipelineException(PipelineErrorCodes.StoreConflict, "Derivation Operation does not exist.");

    private static void EnsureOperationIdentity(DerivationOperationSnapshot operation, BuildRecordId recordId, string requestDigest)
    {
        if (operation.BuildRecordId != recordId || !string.Equals(operation.RequestDigest, requestDigest, StringComparison.Ordinal))
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Derivation Operation disagrees with idempotency identity.");
        }
    }

    private static OperationId ParseOperationId(string value)
    {
        const string prefix = "op-";
        if (!value.StartsWith(prefix, StringComparison.Ordinal) || !Guid.TryParseExact(value[prefix.Length..], "D", out var id))
        {
            throw new PipelineException(PipelineErrorCodes.StoreConflict, "Idempotency entry has an invalid derivation Operation identity.");
        }
        return new OperationId(id);
    }

    private static void ValidateStart(CommandEnvelope<StartDerivationCommand> envelope)
    {
        if (envelope is null ||
            envelope.Command is null ||
            string.IsNullOrWhiteSpace(envelope.Command.Identity.ProductId) ||
            string.IsNullOrWhiteSpace(envelope.Command.Identity.ProductVersion) ||
            string.IsNullOrWhiteSpace(envelope.Command.Target) ||
            string.IsNullOrWhiteSpace(envelope.IdempotencyKey) ||
            string.IsNullOrWhiteSpace(envelope.Actor) ||
            envelope.RequestedUtc.Offset != TimeSpan.Zero)
        {
            throw new PipelineException(PipelineErrorCodes.InvalidRequest, "Derivation start command is incomplete or not UTC.");
        }
    }

    private static DerivationRunResult ToRunResult(DerivationOperationSnapshot operation) =>
        new(ToOutcome(operation.State), operation);

    private static DerivationRunOutcome ToOutcome(DerivationState state) => state switch
    {
        DerivationState.Succeeded => DerivationRunOutcome.Succeeded,
        DerivationState.Failed => DerivationRunOutcome.Failed,
        DerivationState.Canceled => DerivationRunOutcome.Canceled,
        _ => DerivationRunOutcome.Running
    };

    private static string StateName(DerivationState state) => state switch
    {
        DerivationState.Initializing => "initializing",
        DerivationState.Queued => "queued",
        DerivationState.Running => "running",
        DerivationState.CancelRequested => "cancel_requested",
        DerivationState.Succeeded => "succeeded",
        DerivationState.Failed => "failed",
        DerivationState.Canceled => "canceled",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown derivation state.")
    };

    private static string StageName(DerivationStage stage) => stage switch
    {
        DerivationStage.Initialize => "initialize",
        DerivationStage.Validate => "validate",
        DerivationStage.Resolve => "resolve",
        DerivationStage.Materialize => "materialize",
        DerivationStage.Build => "build",
        DerivationStage.Conformance => "conformance",
        DerivationStage.Package => "package",
        DerivationStage.SealCandidate => "seal_candidate",
        DerivationStage.FinalizeRecord => "finalize_record",
        _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "Unknown derivation stage.")
    };

    private static string PayloadType(string path) => path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        ? "executable"
        : path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? "descriptor" : "artifact";

    private static string NormalizeFailureCode(string code) => code switch
    {
        PipelineErrorCodes.ValidationFailed => "validation_failed",
        PipelineErrorCodes.ResolutionFailed => "resolution_failed",
        PipelineErrorCodes.MaterializationFailed => "materialization_failed",
        PipelineErrorCodes.BuildFailed => "build_failed",
        PipelineErrorCodes.ConformanceFailed => "conformance_failed",
        PipelineErrorCodes.PackageFailed => "package_failed",
        PipelineErrorCodes.DefinitionChanged => "definition_changed",
        _ => "pipeline_failed"
    };

    private static PepError ToPepError(string code, string message, bool processLost)
    {
        if (processLost)
        {
            return new PepError(
                "PEP.OPERATION.PROCESS_LOST",
                PepErrorCategory.Execution,
                "F-PIPELINE",
                code,
                message,
                PepRetryability.NewOperation,
                []);
        }
        var (registered, category, retry) = code switch
        {
            PipelineErrorCodes.IdempotencyConflict => ("PEP.IDEMPOTENCY.CONFLICT", PepErrorCategory.Conflict, PepRetryability.Never),
            PipelineErrorCodes.DefinitionChanged => ("PEP.DEFINITION.REVISION_CONFLICT", PepErrorCategory.Concurrency, PepRetryability.AfterExternalChange),
            PipelineErrorCodes.ResolutionFailed => ("PEP.RESOLVER.UNSATISFIABLE", PepErrorCategory.Conflict, PepRetryability.AfterExternalChange),
            PipelineErrorCodes.StoreConflict => ("PEP.INTEGRITY.DIGEST_MISMATCH", PepErrorCategory.Integrity, PepRetryability.Never),
            _ => ("PEP.DERIVATION.STAGE_FAILED", PepErrorCategory.Execution, PepRetryability.NewOperation)
        };
        return new PepError(registered, category, "F-PIPELINE", code, message, retry, []);
    }

    private static string RequiredString(System.Text.Json.Nodes.JsonObject node, string property)
    {
        var value = node[property]?.GetValue<string>();
        if (!string.IsNullOrWhiteSpace(value)) return value;
        throw new PipelineException(PipelineErrorCodes.StoreConflict, $"Recovery fact field '{property}' is missing.");
    }

    private sealed class RunContext(Versioned<DerivationOperationSnapshot> current, OwnerLease lease)
    {
        public Versioned<DerivationOperationSnapshot> Current { get; set; } = current;
        public OwnerLease Lease { get; set; } = lease;
    }
}
