using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using QiVision.Pep.Catalog;
using QiVision.Pep.ComponentCatalog;
using QiVision.Pep.CompositionResolver;
using QiVision.Pep.CompositionValidator;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Contracts.Serialization;
using QiVision.Pep.Deployment;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Package;
using QiVision.Pep.Pipeline;
using QiVision.Pep.Provenance;
using QiVision.Pep.Publish;
using QiVision.Pep.Resolver;
using QiVision.Pep.Validator;

namespace QiVision.Pep.Application;

public sealed class ForgeApplication : IForgeApplication
{
    private const int ArtifactPageSize = 64;
    private const int EventReadPageSize = 256;

    private readonly IDefinitionRepository _definitions;
    private readonly IAssetRepository _assets;
    private readonly ProductDefinitionValidator _validator;
    private readonly ProductResolver _resolver;
    private readonly DerivationCoordinator _derivations;
    private readonly Func<OperationId, bool> _signalDerivation;
    private readonly IOperationStore _operations;
    private readonly IEventStore _events;
    private readonly BuildRecordProvenance _provenance;
    private readonly IPlanBlobStore _plans;
    private readonly IResolvedPlanViewMetadataStore _planViews;
    private readonly ICandidateStore _candidates;
    private readonly CandidatePublisher _publisher;
    private readonly IPublishOperationStore _publishOperations;
    private readonly IReleaseRepository _releases;
    private readonly IIdempotencyStore _idempotency;
    private readonly IDistributionExporter _distributionExporter;
    private readonly ProductComponentCatalog _productCatalog;
    private readonly IProductAssemblyRepository _productAssemblies;
    private readonly ProductAssemblyValidator _productAssemblyValidator;
    private readonly ProductAssemblyResolver _productAssemblyResolver;

    public ForgeApplication(
        IDefinitionRepository definitions,
        IAssetRepository assets,
        ProductDefinitionValidator validator,
        ProductResolver resolver,
        DerivationCoordinator derivations,
        Func<OperationId, bool> signalDerivation,
        IOperationStore operations,
        IEventStore events,
        BuildRecordProvenance provenance,
        IPlanBlobStore plans,
        IResolvedPlanViewMetadataStore planViews,
        ICandidateStore candidates,
        CandidatePublisher publisher,
        IPublishOperationStore publishOperations,
        IReleaseRepository releases,
        IIdempotencyStore idempotency,
        IDistributionExporter distributionExporter,
        ProductComponentCatalog productCatalog,
        IProductAssemblyRepository productAssemblies,
        ProductAssemblyValidator productAssemblyValidator,
        ProductAssemblyResolver productAssemblyResolver)
    {
        _definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
        _assets = assets ?? throw new ArgumentNullException(nameof(assets));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
        _derivations = derivations ?? throw new ArgumentNullException(nameof(derivations));
        _signalDerivation = signalDerivation ?? throw new ArgumentNullException(nameof(signalDerivation));
        _operations = operations ?? throw new ArgumentNullException(nameof(operations));
        _events = events ?? throw new ArgumentNullException(nameof(events));
        _provenance = provenance ?? throw new ArgumentNullException(nameof(provenance));
        _plans = plans ?? throw new ArgumentNullException(nameof(plans));
        _planViews = planViews ?? throw new ArgumentNullException(nameof(planViews));
        _candidates = candidates ?? throw new ArgumentNullException(nameof(candidates));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _publishOperations = publishOperations ?? throw new ArgumentNullException(nameof(publishOperations));
        _releases = releases ?? throw new ArgumentNullException(nameof(releases));
        _idempotency = idempotency ?? throw new ArgumentNullException(nameof(idempotency));
        _distributionExporter = distributionExporter ?? throw new ArgumentNullException(nameof(distributionExporter));
        _productCatalog = productCatalog ?? throw new ArgumentNullException(nameof(productCatalog));
        _productAssemblies = productAssemblies ?? throw new ArgumentNullException(nameof(productAssemblies));
        _productAssemblyValidator = productAssemblyValidator ?? throw new ArgumentNullException(nameof(productAssemblyValidator));
        _productAssemblyResolver = productAssemblyResolver ?? throw new ArgumentNullException(nameof(productAssemblyResolver));
    }

    public ValueTask<ResponseEnvelope<CatalogSnapshot>> GetProductCatalogSnapshotAsync(
        GetProductCatalogSnapshotQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () => ResponseEnvelope<CatalogSnapshot>.Completed(
            await _productCatalog.GetSnapshotAsync(cancellationToken).ConfigureAwait(false)));

    public ValueTask<ResponseEnvelope<ProductComponentPage>> ListProductComponentsAsync(
        ListProductComponentsQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () => ResponseEnvelope<ProductComponentPage>.Completed(
            await _productCatalog.ListAsync(
                query.CatalogSnapshotId, query.Filter, query.Cursor, cancellationToken).ConfigureAwait(false)));

    public ValueTask<ResponseEnvelope<OpenedProductAssembly>> OpenProductAssemblyAsync(
        OpenProductAssemblyQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var opened = await _productAssemblies.OpenAsync(query.Identity, cancellationToken).ConfigureAwait(false);
            return opened is null
                ? ResponseEnvelope<OpenedProductAssembly>.Rejected(
                    NotFound("Product Assembly", query.Identity.ProductId + "@" + query.Identity.ProductVersion))
                : ResponseEnvelope<OpenedProductAssembly>.Completed(opened);
        });

    public ValueTask<ResponseEnvelope<ProductAssemblyValidationResult>> ValidateProductAssemblyAsync(
        ValidateProductAssemblyQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () => ResponseEnvelope<ProductAssemblyValidationResult>.Completed(
            await _productAssemblyValidator.ValidateAsync(
                query.Assembly, query.CatalogSnapshotId, cancellationToken).ConfigureAwait(false)));

    public ValueTask<ResponseEnvelope<ProductAssemblyResolutionResult>> ResolveProductAssemblyAsync(
        ResolveProductAssemblyQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () => ResponseEnvelope<ProductAssemblyResolutionResult>.Completed(
            await _productAssemblyResolver.ResolveAsync(
                query.Assembly, query.CatalogSnapshotId, cancellationToken).ConfigureAwait(false)));

    public ValueTask<ResponseEnvelope<ProductAssemblySaveResult>> SaveProductAssemblyAsync(
        CommandEnvelope<SaveProductAssemblyCommand> command,
        CancellationToken cancellationToken) =>
        GuardAsync(() => SaveProductAssemblyCoreAsync(command, cancellationToken));

    private async ValueTask<ResponseEnvelope<ProductAssemblySaveResult>> SaveProductAssemblyCoreAsync(
        CommandEnvelope<SaveProductAssemblyCommand> command,
        CancellationToken cancellationToken)
    {
        RequireCommand(command);
        if (string.IsNullOrWhiteSpace(command.IdempotencyKey))
        {
            return ResponseEnvelope<ProductAssemblySaveResult>.Rejected(SchemaInvalid(
                "product_assembly_idempotency_required",
                "Product Assembly save requires an explicit idempotency key."));
        }
        if (!string.Equals(command.Actor, command.Command.Bundle.Actor, StringComparison.Ordinal))
        {
            return ResponseEnvelope<ProductAssemblySaveResult>.Rejected(SchemaInvalid(
                "product_assembly_actor_mismatch",
                "Command actor must match the Product Assembly Revision Bundle audit actor."));
        }
        if (!string.Equals(command.Command.Identity.ProductId,
                command.Command.Bundle.Definition.Summary.ProductId, StringComparison.Ordinal) ||
            !string.Equals(command.Command.Identity.ProductVersion,
                command.Command.Bundle.Definition.Summary.ProductVersion, StringComparison.Ordinal))
        {
            return ResponseEnvelope<ProductAssemblySaveResult>.Rejected(SchemaInvalid(
                "product_assembly_identity_mismatch",
                "Command Product Assembly identity must match the Revision Bundle definition identity."));
        }

        var requestDigest = Sha256Digest.Compute(
            CanonicalJson.Serialize(command.Command, PepContractJson.Options)).Tagged;
        var operationIdentity = "assembly-save-" + Sha256Digest.Compute(
            Encoding.UTF8.GetBytes(command.IdempotencyKey + "\n" + requestDigest)).Hex;
        var begin = await _idempotency.BeginAsync(
            new IdempotencyEntry(
                OperationKind.ProductAssemblySave,
                command.IdempotencyKey,
                requestDigest,
                IdempotencyState.Pending,
                operationIdentity,
                null),
            cancellationToken).ConfigureAwait(false);
        if (begin.Status == IdempotencyBeginStatus.Conflict)
        {
            return ResponseEnvelope<ProductAssemblySaveResult>.Rejected(new PepError(
                "PEP.IDEMPOTENCY.CONFLICT",
                PepErrorCategory.Conflict,
                "PEP8-B",
                "product_assembly_idempotency_conflict",
                "The idempotency key is already bound to a different Product Assembly save request.",
                PepRetryability.Never,
                []));
        }
        if (begin.Entry.State == IdempotencyState.Completed)
        {
            return ReadCompletedProductAssemblySaveResponse(begin.Entry.FinalResponseJson);
        }

        ResponseEnvelope<ProductAssemblySaveResult> response;
        try
        {
            var current = await _productAssemblies.OpenAsync(command.Command.Identity, cancellationToken).ConfigureAwait(false);
            if (current is null)
            {
                if (await _productAssemblies.CreateIfAbsentAsync(
                        command.Command.Bundle, cancellationToken).ConfigureAwait(false))
                {
                    response = ResponseEnvelope<ProductAssemblySaveResult>.Completed(
                        ProductAssemblySaveResult.From(ProductAssemblyRevisionIdentity.Open(command.Command.Bundle)));
                }
                else
                {
                    var winner = await _productAssemblies.OpenAsync(
                        command.Command.Identity, cancellationToken).ConfigureAwait(false)
                        ?? throw new InvalidDataException("Product Assembly create winner cannot be read.");
                    var requested = ProductAssemblyRevisionIdentity.Open(command.Command.Bundle);
                    var winnerBytes = CanonicalJson.Serialize(winner, PepContractJson.Options);
                    var requestedBytes = CanonicalJson.Serialize(requested, PepContractJson.Options);
                    if (winner.AssemblyRevision == requested.AssemblyRevision &&
                        winnerBytes.AsSpan().SequenceEqual(requestedBytes))
                    {
                        response = ResponseEnvelope<ProductAssemblySaveResult>.Completed(
                            ProductAssemblySaveResult.From(winner));
                    }
                    else if (winner.AssemblyRevision == requested.AssemblyRevision)
                    {
                        throw new InvalidDataException(
                            "Product Assembly revision is already bound to different canonical audit bytes.");
                    }
                    else
                    {
                        response = ProductAssemblyRevisionConflict();
                    }
                }
            }
            else
            {
                var result = await _productAssemblies.ConditionalSaveAsync(
                    command.Command.Identity,
                    command.Command.ExpectedAssemblyRevision,
                    command.Command.Bundle,
                    cancellationToken).ConfigureAwait(false);
                response = result.Outcome switch
                {
                    ProductAssemblySaveOutcome.Saved => ResponseEnvelope<ProductAssemblySaveResult>.Completed(result.Saved!),
                    ProductAssemblySaveOutcome.NotFound => ResponseEnvelope<ProductAssemblySaveResult>.Rejected(
                        NotFound("Product Assembly", command.Command.Identity.ProductId + "@" + command.Command.Identity.ProductVersion)),
                    ProductAssemblySaveOutcome.RevisionConflict => ProductAssemblyRevisionConflict(),
                    _ => throw new InvalidDataException("Unknown Product Assembly save outcome.")
                };
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            response = ResponseEnvelope<ProductAssemblySaveResult>.Rejected(MapException(exception));
        }

        var canonicalResponse = CanonicalJson.Serialize(response, PepContractJson.Options);
        if (!await _idempotency.CompleteAsync(
                OperationKind.ProductAssemblySave,
                command.IdempotencyKey,
                requestDigest,
                Encoding.UTF8.GetString(canonicalResponse),
                cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidDataException("Product Assembly save could not close its idempotency entry.");
        }
        return response;
    }

    private static ResponseEnvelope<ProductAssemblySaveResult> ProductAssemblyRevisionConflict() =>
        ResponseEnvelope<ProductAssemblySaveResult>.Rejected(new PepError(
            "PEP.DEFINITION.REVISION_CONFLICT",
            PepErrorCategory.Concurrency,
            "PEP8-B",
            "product_assembly_revision_conflict",
            "Product Assembly expected revision does not match the stored revision.",
            PepRetryability.AfterExternalChange,
            []));

    private static ResponseEnvelope<ProductAssemblySaveResult> ReadCompletedProductAssemblySaveResponse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException("Completed Product Assembly save idempotency entry has no response.");
        }
        var bytes = Encoding.UTF8.GetBytes(json);
        var canonical = CanonicalJson.Canonicalize(bytes);
        if (!canonical.AsSpan().SequenceEqual(bytes))
        {
            throw new InvalidDataException("Completed Product Assembly save response is not canonical JSON.");
        }
        return JsonSerializer.Deserialize<ResponseEnvelope<ProductAssemblySaveResult>>(bytes, PepContractJson.Options)
            ?? throw new InvalidDataException("Completed Product Assembly save response is empty.");
    }

    public ValueTask<ResponseEnvelope<Page<DefinitionSummary>>> ListDefinitionsAsync(
        ListDefinitionsQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () => ResponseEnvelope<Page<DefinitionSummary>>.Completed(
            await _definitions.ListAsync(query.Filter, query.Cursor, cancellationToken).ConfigureAwait(false)));

    public ValueTask<ResponseEnvelope<OpenedDefinition>> OpenDefinitionAsync(
        OpenDefinitionQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var value = await _definitions.OpenAsync(
                query.Identity.ProductId,
                query.Identity.ProductVersion,
                cancellationToken).ConfigureAwait(false);
            return value is null
                ? ResponseEnvelope<OpenedDefinition>.Rejected(NotFound("Product Definition", query.Identity.ProductId + "@" + query.Identity.ProductVersion))
                : ResponseEnvelope<OpenedDefinition>.Completed(value);
        });

    public ValueTask<ResponseEnvelope<DefinitionSaveResult>> CreateDefinitionAsync(
        CommandEnvelope<CreateDefinitionCommand> command,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            RequireCommand(command);
            var opened = DefinitionCatalog.CreateSnapshot(command.Command.SourceBytes);
            if (!await _definitions.CreateIfAbsentAsync(opened, cancellationToken).ConfigureAwait(false))
            {
                return ResponseEnvelope<DefinitionSaveResult>.Rejected(new PepError(
                    "PEP.CATALOG.ASSET_IMMUTABLE_CONFLICT",
                    PepErrorCategory.Conflict,
                    "F-CATALOG",
                    "definition_already_exists",
                    "Product Definition already exists and was not overwritten.",
                    PepRetryability.Never,
                    []));
            }
            return ResponseEnvelope<DefinitionSaveResult>.Completed(new DefinitionSaveResult(
                opened.Summary.SemanticDigest,
                opened.Summary.SourceRevision));
        });

    public ValueTask<ResponseEnvelope<DefinitionSaveResult>> SaveDefinitionAsync(
        CommandEnvelope<SaveDefinitionCommand> command,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            RequireCommand(command);
            var result = await _definitions.ConditionalSaveAsync(
                command.Command.Identity.ProductId,
                command.Command.Identity.ProductVersion,
                command.Command.ExpectedSourceRevision,
                command.Command.SourceBytes,
                cancellationToken).ConfigureAwait(false);
            return result.Outcome switch
            {
                DefinitionSaveOutcome.Saved => ResponseEnvelope<DefinitionSaveResult>.Completed(result.Saved!),
                DefinitionSaveOutcome.NotFound => ResponseEnvelope<DefinitionSaveResult>.Rejected(
                    NotFound("Product Definition", command.Command.Identity.ProductId + "@" + command.Command.Identity.ProductVersion)),
                DefinitionSaveOutcome.RevisionConflict => ResponseEnvelope<DefinitionSaveResult>.Rejected(new PepError(
                    "PEP.DEFINITION.REVISION_CONFLICT",
                    PepErrorCategory.Concurrency,
                    "F-CATALOG",
                    "source_revision_mismatch",
                    "Product Definition source revision changed before save.",
                    PepRetryability.AfterExternalChange,
                    [])),
                _ => throw new InvalidOperationException("Unknown Definition save outcome.")
            };
        });

    public ValueTask<ResponseEnvelope<Page<AssetIdentity>>> ListAssetsAsync(
        ListAssetsQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () => ResponseEnvelope<Page<AssetIdentity>>.Completed(
            await _assets.EnumerateAsync(query.Kind, query.VersionRange, query.Cursor, cancellationToken).ConfigureAwait(false)));

    public ValueTask<ResponseEnvelope<AssetSnapshot>> GetAssetAsync(
        GetAssetQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var value = await _assets.GetAsync(query.Identity, cancellationToken).ConfigureAwait(false);
            return value is null
                ? ResponseEnvelope<AssetSnapshot>.Rejected(NotFound("Catalog asset", FormatAsset(query.Identity)))
                : ResponseEnvelope<AssetSnapshot>.Completed(value);
        });

    public ValueTask<ResponseEnvelope<CatalogSnapshot>> GetCatalogSnapshotAsync(
        GetCatalogSnapshotQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () => ResponseEnvelope<CatalogSnapshot>.Completed(
            await ComputeCatalogSnapshotAsync(cancellationToken).ConfigureAwait(false)));

    public ValueTask<ResponseEnvelope<ValidationResult>> ValidateDefinitionAsync(
        ValidateDefinitionQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () => ResponseEnvelope<ValidationResult>.Completed(
            await _validator.ValidateAsync(query.Definition, cancellationToken).ConfigureAwait(false)));

    public ValueTask<ResponseEnvelope<ResolutionResult>> ResolveDefinitionAsync(
        ResolveDefinitionQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var snapshot = await ComputeCatalogSnapshotAsync(cancellationToken).ConfigureAwait(false);
            if (!string.Equals(snapshot.SnapshotId, query.CatalogSnapshotId, StringComparison.Ordinal))
            {
                return ResponseEnvelope<ResolutionResult>.Rejected(new PepError(
                    "PEP.RESOLVER.INPUT_INTEGRITY",
                    PepErrorCategory.Integrity,
                    "F-RESOLVER",
                    "catalog_snapshot_mismatch",
                    "Resolve request does not bind the current Catalog snapshot.",
                    PepRetryability.AfterExternalChange,
                    []));
            }
            return ResponseEnvelope<ResolutionResult>.Completed(
                (await _resolver.ResolveAsync(query.Definition, cancellationToken).ConfigureAwait(false))
                .ToContractResult(query.Definition.Summary.SemanticDigest));
        });

    public ValueTask<ResponseEnvelope<DerivationAccepted>> StartDerivationAsync(
        CommandEnvelope<StartDerivationCommand> command,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var accepted = await _derivations.StartAsync(command, cancellationToken).ConfigureAwait(false);
            _ = _signalDerivation(accepted.OperationId);
            return ResponseEnvelope<DerivationAccepted>.Accepted(accepted);
        });

    public ValueTask<ResponseEnvelope<DerivationOperationSnapshot>> CancelDerivationAsync(
        CommandEnvelope<CancelDerivationCommand> command,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var result = await _derivations.RequestCancellationAsync(command, cancellationToken).ConfigureAwait(false);
            var operation = result.Operation?.Value
                ?? throw new InvalidOperationException("Cancellation completed without its required Operation snapshot.");
            _ = _signalDerivation(operation.OperationId);
            return result.Outcome is DerivationCancelRequestOutcome.Requested or DerivationCancelRequestOutcome.AlreadyRequested
                ? ResponseEnvelope<DerivationOperationSnapshot>.Accepted(operation)
                : ResponseEnvelope<DerivationOperationSnapshot>.Completed(operation);
        });

    public ValueTask<ResponseEnvelope<DerivationOperationSnapshot>> GetOperationAsync(
        GetOperationQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var value = await _operations.GetAsync(query.OperationId, cancellationToken).ConfigureAwait(false);
            return value is null
                ? ResponseEnvelope<DerivationOperationSnapshot>.Rejected(NotFound("Derivation Operation", query.OperationId.ToString()))
                : ResponseEnvelope<DerivationOperationSnapshot>.Completed(value.Value);
        });

    public ValueTask<ResponseEnvelope<Page<DerivationOperationView>>> ListDerivationOperationsAsync(
        ListDerivationOperationsQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            ValidatePageSize(query.PageSize);
            var after = DecodeOperationalCursor(query.Cursor, "Derivation Operation");
            var operations = await ReadAllDerivationOperationsAsync(cancellationToken).ConfigureAwait(false);
            var projected = new List<DerivationOperationView>();
            foreach (var operation in operations
                         .Where(item => query.State is null || item.State == query.State)
                         .Where(item => after is null || string.CompareOrdinal(item.OperationId.ToString(), after) > 0)
                         .OrderBy(item => item.OperationId.ToString(), StringComparer.Ordinal))
            {
                var recovery = await _provenance.ReadRecoverySnapshotAsync(operation.BuildRecordId, cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidDataException($"Derivation Operation '{operation.OperationId}' references a missing Build Record.");
                var record = BuildRecordViewProjection.Project(recovery);
                var derivation = record.Derivation
                    ?? throw new InvalidDataException($"Build Record '{record.BuildRecordId}' has no derivation identity.");
                projected.Add(new DerivationOperationView(
                    operation.OperationId,
                    operation.BuildRecordId,
                    new DefinitionIdentity(derivation.ProductId, derivation.ProductVersion),
                    derivation.DefinitionSemanticDigest,
                    operation.State,
                    operation.Stage,
                    derivation.Target,
                    operation.UpdatedUtc));
            }
            return ResponseEnvelope<Page<DerivationOperationView>>.Completed(
                PageByIdentity(projected, query.PageSize, item => item.OperationId.ToString()));
        });

    public ValueTask<ResponseEnvelope<Page<OperationEvent>>> GetOperationEventsAsync(
        GetOperationEventsQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () => ResponseEnvelope<Page<OperationEvent>>.Completed(
            await _events.ReadAfterAsync(
                query.OperationKind,
                query.OperationId,
                query.AfterSequence,
                query.PageSize,
                cancellationToken).ConfigureAwait(false)));

    public ValueTask<ResponseEnvelope<BuildRecordView>> GetBuildRecordAsync(
        GetBuildRecordQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var snapshot = await _provenance.ReadRecoverySnapshotAsync(query.BuildRecordId, cancellationToken).ConfigureAwait(false);
            return snapshot is null
                ? ResponseEnvelope<BuildRecordView>.Rejected(NotFound("Build Record", query.BuildRecordId.Value))
                : ResponseEnvelope<BuildRecordView>.Completed(BuildRecordViewProjection.Project(snapshot));
        });

    public ValueTask<ResponseEnvelope<ProvenanceLookupResult>> LookupProvenanceAsync(
        LookupProvenanceQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(() => LookupProvenanceCoreAsync(query, cancellationToken));

    public ValueTask<ResponseEnvelope<Page<ArtifactRef>>> ListOperationArtifactsAsync(
        ListOperationArtifactsQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var operation = await _operations.GetAsync(query.OperationId, cancellationToken).ConfigureAwait(false);
            if (operation is null)
            {
                return ResponseEnvelope<Page<ArtifactRef>>.Rejected(NotFound("Derivation Operation", query.OperationId.ToString()));
            }
            var artifacts = await ReadOperationArtifactsAsync(query, cancellationToken).ConfigureAwait(false);
            return ResponseEnvelope<Page<ArtifactRef>>.Completed(PageArtifacts(artifacts, query.Cursor));
        });

    public ValueTask<ResponseEnvelope<CandidateSnapshot>> GetCandidateAsync(
        GetCandidateQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var value = await _candidates.GetAsync(query.CandidateId, cancellationToken).ConfigureAwait(false);
            return value is null
                ? ResponseEnvelope<CandidateSnapshot>.Rejected(NotFound("Candidate", query.CandidateId.Value))
                : ResponseEnvelope<CandidateSnapshot>.Completed(value);
        });

    public ValueTask<ResponseEnvelope<string>> PreviewManifestAsync(
        PreviewManifestQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var read = await _candidates.ReadSealedContentAsync(query.CandidateId, cancellationToken).ConfigureAwait(false);
            if (read.Outcome == CandidateContentReadOutcome.NotFound)
            {
                return ResponseEnvelope<string>.Rejected(NotFound("Candidate", query.CandidateId.Value));
            }
            if (read.Outcome != CandidateContentReadOutcome.Available || read.Content is null)
            {
                return ResponseEnvelope<string>.Rejected(Integrity(
                    "candidate_manifest_unavailable",
                    "Candidate is not a readable sealed distribution."));
            }
            var verified = PackagedDistributionCodec.ReadVerified(read.Content.DistributionBytes.Span);
            if (verified.CandidateId != query.CandidateId || verified.CandidateId != read.Content.Snapshot.CandidateId)
            {
                return ResponseEnvelope<string>.Rejected(Integrity(
                    "candidate_manifest_identity_mismatch",
                    "Candidate Manifest identity does not match the requested sealed Candidate."));
            }
            return ResponseEnvelope<string>.Completed(Encoding.UTF8.GetString(verified.DistributionManifest.CanonicalBytes.Span));
        });

    public ValueTask<ResponseEnvelope<PublishAccepted>> PublishCandidateAsync(
        CommandEnvelope<PublishCandidateCommand> command,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            RequireCommand(command);
            var result = await _publisher.ExecuteAsync(new PublishCandidateRequest(
                command.Command.CandidateId,
                command.Command.ReleaseKey,
                command.IdempotencyKey!,
                command.Actor), cancellationToken).ConfigureAwait(false);
            var accepted = new PublishAccepted(result.Operation.OperationId, result.Operation.PublicationId);
            return result.Outcome switch
            {
                PublishAttemptOutcome.Succeeded => ResponseEnvelope<PublishAccepted>.Completed(accepted),
                PublishAttemptOutcome.PendingWriter => ResponseEnvelope<PublishAccepted>.Accepted(accepted),
                PublishAttemptOutcome.Failed => ResponseEnvelope<PublishAccepted>.Rejected(MapPublishFailure(result)),
                _ => throw new InvalidOperationException("Unknown Publish attempt outcome.")
            };
        });

    public ValueTask<ResponseEnvelope<PublishOperationSnapshot>> GetPublishOperationAsync(
        GetPublishOperationQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var value = await _publishOperations.GetAsync(query.OperationId, cancellationToken).ConfigureAwait(false);
            return value is null
                ? ResponseEnvelope<PublishOperationSnapshot>.Rejected(NotFound("Publish Operation", query.OperationId.ToString()))
                : ResponseEnvelope<PublishOperationSnapshot>.Completed(value.Value);
        });

    public ValueTask<ResponseEnvelope<Page<PublishOperationSnapshot>>> ListPublishOperationsAsync(
        ListPublishOperationsQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            ValidatePageSize(query.PageSize);
            var after = DecodeOperationalCursor(query.Cursor, "Publish Operation");
            var values = (await ReadAllPublishOperationsAsync(cancellationToken).ConfigureAwait(false))
                .Where(item => query.PublicationId is null || item.PublicationId == query.PublicationId)
                .Where(item => query.CandidateId is null || item.CandidateId == query.CandidateId)
                .Where(item => query.ReleaseKey is null || string.Equals(item.ReleaseKey, query.ReleaseKey, StringComparison.Ordinal))
                .Where(item => query.State is null || item.State == query.State)
                .Where(item => after is null || string.CompareOrdinal(item.OperationId.ToString(), after) > 0)
                .OrderBy(item => item.OperationId.ToString(), StringComparer.Ordinal)
                .ToArray();
            if (query.PublicationId is not null && values.Length > 1)
            {
                throw new InvalidDataException("A Publication identity is bound to more than one Publish Operation.");
            }
            return ResponseEnvelope<Page<PublishOperationSnapshot>>.Completed(
                PageByIdentity(values, query.PageSize, item => item.OperationId.ToString()));
        });

    public ValueTask<ResponseEnvelope<ResolvedPlanView>> GetResolvedPlanViewAsync(
        GetResolvedPlanViewQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var recovery = await _provenance.ReadRecoverySnapshotAsync(query.BuildRecordId, cancellationToken).ConfigureAwait(false);
            if (recovery is null)
            {
                return ResponseEnvelope<ResolvedPlanView>.Rejected(NotFound("Build Record", query.BuildRecordId.Value));
            }
            var record = BuildRecordViewProjection.Project(recovery);
            var planView = record.Plan
                ?? throw new InvalidDataException($"Build Record '{record.BuildRecordId}' has no resolved Plan reference.");
            var reference = ParsePlanReference(planView);
            var plan = await _plans.GetAsync(reference, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException($"Build Record '{record.BuildRecordId}' references a missing Plan Blob.");
            var metadata = await _planViews.GetAsync(plan.Digest, cancellationToken).ConfigureAwait(false);
            if (metadata is null)
            {
                metadata = await RecoverLegacyPlanViewMetadataAsync(record, plan.Digest, cancellationToken).ConfigureAwait(false);
            }
            var view = ResolvedPlanViewProjection.Project(plan, metadata);
            var derivation = record.Derivation
                ?? throw new InvalidDataException($"Build Record '{record.BuildRecordId}' has no derivation identity.");
            if (!string.Equals(view.Definition.ProductId, derivation.ProductId, StringComparison.Ordinal) ||
                !string.Equals(view.Definition.ProductVersion, derivation.ProductVersion, StringComparison.Ordinal) ||
                view.DefinitionSemanticDigest != derivation.DefinitionSemanticDigest)
            {
                throw new InvalidDataException("Resolved Plan identity disagrees with its Build Record derivation identity.");
            }
            return ResponseEnvelope<ResolvedPlanView>.Completed(view);
        });

    public ValueTask<ResponseEnvelope<ReleaseCapabilityIndexView>> GetReleaseCapabilityIndexAsync(
        GetReleaseCapabilityIndexQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            if (!string.Equals(query.PlatformRelease.Kind, ValidatorAssetKinds.PlatformRelease, StringComparison.Ordinal))
            {
                return ResponseEnvelope<ReleaseCapabilityIndexView>.Rejected(SchemaInvalid(
                    "release_capability_index_kind",
                    "Release capability index requires an exact platform-release Asset identity."));
            }
            var current = await ComputeCatalogSnapshotAsync(cancellationToken).ConfigureAwait(false);
            if (!string.Equals(current.SnapshotId, query.CatalogSnapshotId, StringComparison.Ordinal))
            {
                return ResponseEnvelope<ReleaseCapabilityIndexView>.Rejected(new PepError(
                    "PEP.RESOLVER.INPUT_INTEGRITY",
                    PepErrorCategory.Integrity,
                    "F-CATALOG",
                    "catalog_snapshot_mismatch",
                    "Release capability index request does not bind the current Catalog snapshot.",
                    PepRetryability.AfterExternalChange,
                    []));
            }
            var release = await _assets.GetAsync(query.PlatformRelease, cancellationToken).ConfigureAwait(false);
            return release is null
                ? ResponseEnvelope<ReleaseCapabilityIndexView>.Rejected(NotFound("Platform Release", FormatAsset(query.PlatformRelease)))
                : ResponseEnvelope<ReleaseCapabilityIndexView>.Completed(
                    ReleaseCapabilityIndexProjection.Project(current.SnapshotId, release));
        });

    public ValueTask<ResponseEnvelope<Page<PublicationBinding>>> ListDistributionsAsync(
        ListDistributionsQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () => ResponseEnvelope<Page<PublicationBinding>>.Completed(
            await _releases.ListAsync(query.Filter, query.Cursor, cancellationToken).ConfigureAwait(false)));

    public ValueTask<ResponseEnvelope<DistributionExportResult>> ExportDistributionAsync(
        CommandEnvelope<ExportDistributionCommand> command,
        CancellationToken cancellationToken) =>
        GuardAsync(() => ExportDistributionCoreAsync(command, cancellationToken));

    private async ValueTask<ResponseEnvelope<DistributionExportResult>> ExportDistributionCoreAsync(
        CommandEnvelope<ExportDistributionCommand> command,
        CancellationToken cancellationToken)
    {
        RequireCommand(command);
        if (string.IsNullOrWhiteSpace(command.IdempotencyKey))
        {
            return ResponseEnvelope<DistributionExportResult>.Rejected(SchemaInvalid(
                "export_idempotency_required",
                "Distribution export requires an explicit idempotency key."));
        }
        if (string.IsNullOrWhiteSpace(command.Command.ReleaseKey) ||
            string.IsNullOrWhiteSpace(command.Command.DestinationDirectory))
        {
            return ResponseEnvelope<DistributionExportResult>.Rejected(SchemaInvalid(
                "export_command_incomplete",
                "Distribution export requires release_key, expected_candidate_id, and destination_directory."));
        }

        var requestDigest = ComputeExportRequestDigest(command.Command);
        var operationIdentity = "export-" + Sha256Digest.Compute(
            Encoding.UTF8.GetBytes(command.IdempotencyKey + "\n" + requestDigest)).Hex;
        var begin = await _idempotency.BeginAsync(
            new IdempotencyEntry(
                OperationKind.Export,
                command.IdempotencyKey,
                requestDigest,
                IdempotencyState.Pending,
                operationIdentity,
                null),
            cancellationToken).ConfigureAwait(false);
        if (begin.Status == IdempotencyBeginStatus.Conflict)
        {
            return ResponseEnvelope<DistributionExportResult>.Rejected(new PepError(
                "PEP.IDEMPOTENCY.CONFLICT",
                PepErrorCategory.Conflict,
                "PEP5-APP",
                "export_idempotency_conflict",
                "The idempotency key is already bound to a different Distribution export request.",
                PepRetryability.Never,
                []));
        }
        if (begin.Entry.State == IdempotencyState.Completed)
        {
            return ReadCompletedExportResponse(begin.Entry.FinalResponseJson);
        }

        ResponseEnvelope<DistributionExportResult> response;
        try
        {
            var binding = await _releases.ReadBindingAsync(
                command.Command.ReleaseKey,
                cancellationToken).ConfigureAwait(false);
            if (binding is null)
            {
                response = ResponseEnvelope<DistributionExportResult>.Rejected(
                    NotFound("Published Release binding", command.Command.ReleaseKey));
            }
            else if (binding.CandidateId != command.Command.ExpectedCandidateId)
            {
                response = ResponseEnvelope<DistributionExportResult>.Rejected(Integrity(
                    "export_binding_candidate_mismatch",
                    "The public Release binding does not match expected_candidate_id."));
            }
            else
            {
                var candidate = await _candidates.ReadSealedContentAsync(
                    binding.CandidateId,
                    cancellationToken).ConfigureAwait(false);
                if (candidate.Outcome == CandidateContentReadOutcome.NotFound)
                {
                    response = ResponseEnvelope<DistributionExportResult>.Rejected(
                        NotFound("Candidate", binding.CandidateId.Value));
                }
                else if (candidate.Outcome != CandidateContentReadOutcome.Available || candidate.Content is null)
                {
                    response = ResponseEnvelope<DistributionExportResult>.Rejected(Integrity(
                        "export_candidate_unavailable",
                        "The public binding does not resolve to readable sealed Candidate bytes."));
                }
                else
                {
                    var result = await _distributionExporter.ExportAsync(
                        new DistributionExportRequest(
                            binding,
                            candidate.Content,
                            command.Command.DestinationDirectory),
                        cancellationToken).ConfigureAwait(false);
                    response = ResponseEnvelope<DistributionExportResult>.Completed(result);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            response = ResponseEnvelope<DistributionExportResult>.Rejected(MapException(exception));
        }

        var canonicalResponse = CanonicalJson.Serialize(response, PepContractJson.Options);
        if (!await _idempotency.CompleteAsync(
                OperationKind.Export,
                command.IdempotencyKey,
                requestDigest,
                Encoding.UTF8.GetString(canonicalResponse),
                cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidDataException("Distribution export could not close its idempotency entry.");
        }
        return response;
    }

    private static string ComputeExportRequestDigest(ExportDistributionCommand command) =>
        Sha256Digest.Compute(CanonicalJson.Serialize(
            new ExportRequestProjection(
                command.ReleaseKey,
                command.ExpectedCandidateId.Value,
                command.DestinationDirectory),
            PepContractJson.Options)).Tagged;

    private static ResponseEnvelope<DistributionExportResult> ReadCompletedExportResponse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException("Completed Distribution export idempotency entry has no response.");
        }
        var bytes = Encoding.UTF8.GetBytes(json);
        var canonical = CanonicalJson.Canonicalize(bytes);
        if (!canonical.AsSpan().SequenceEqual(bytes))
        {
            throw new InvalidDataException("Completed Distribution export response is not canonical JSON.");
        }
        var response = JsonSerializer.Deserialize<ResponseEnvelope<DistributionExportResult>>(
            canonical,
            PepContractJson.Options)
            ?? throw new InvalidDataException("Completed Distribution export response is empty.");
        var valid = response.Disposition switch
        {
            ResponseDisposition.Completed => response.Value is not null && response.Error is null,
            ResponseDisposition.Rejected => response.Value is null && response.Error is not null,
            _ => false
        };
        if (!valid)
        {
            throw new InvalidDataException("Completed Distribution export response has an invalid disposition/payload combination.");
        }
        return response;
    }

    private async ValueTask<ResponseEnvelope<ProvenanceLookupResult>> LookupProvenanceCoreAsync(
        LookupProvenanceQuery query,
        CancellationToken cancellationToken)
    {
        const string recordLocatorPrefix = "pep://build-records/";
        var locator = query.Locator;
        if (string.IsNullOrWhiteSpace(locator))
        {
            return ResponseEnvelope<ProvenanceLookupResult>.Rejected(SchemaInvalid(
                "locator_empty", "Provenance locator must be a non-empty field value."));
        }

        string kind;
        BuildRecordId recordId;
        CandidateId? candidateId = null;
        DistributionId? distributionId = null;
        PublicationId? publicationId = null;
        var chained = false;
        if (locator.StartsWith(recordLocatorPrefix, StringComparison.Ordinal))
        {
            var remainder = locator[recordLocatorPrefix.Length..];
            if (remainder.Length == 0 || remainder.Contains('/', StringComparison.Ordinal))
            {
                return ResponseEnvelope<ProvenanceLookupResult>.Rejected(SchemaInvalid(
                    "locator_malformed", $"Build Record locator '{locator}' is not a single-segment pep:// reference."));
            }
            kind = "build_record_locator";
            recordId = new BuildRecordId(remainder);
        }
        else if (locator.StartsWith("br-", StringComparison.Ordinal))
        {
            kind = "build_record_id";
            recordId = new BuildRecordId(locator);
        }
        else if (locator.StartsWith("candidate-sha256-", StringComparison.Ordinal))
        {
            kind = "candidate_id";
            var candidate = await _candidates.GetAsync(new CandidateId(locator), cancellationToken).ConfigureAwait(false);
            if (candidate is null)
            {
                return ResponseEnvelope<ProvenanceLookupResult>.Rejected(NotFound("Candidate", locator));
            }
            candidateId = candidate.CandidateId;
            distributionId = candidate.DistributionId;
            recordId = candidate.BuildRecordId;
            chained = true;
        }
        else if (locator.StartsWith("distribution-sha256-", StringComparison.Ordinal))
        {
            kind = "distribution_id";
            var bindings = await ListAllBindingsAsync(cancellationToken).ConfigureAwait(false);
            var matches = bindings.Where(binding => string.Equals(binding.DistributionId.Value, locator, StringComparison.Ordinal)).ToArray();
            if (matches.Length == 0)
            {
                return ResponseEnvelope<ProvenanceLookupResult>.Rejected(NotFound("Published distribution", locator));
            }
            if (matches.Select(binding => binding.CandidateId).Distinct().Count() > 1)
            {
                return ResponseEnvelope<ProvenanceLookupResult>.Rejected(Integrity(
                    "distribution_binding_ambiguous",
                    $"Distribution '{locator}' is bound to more than one Candidate identity."));
            }
            var chainedCandidate = await RequireBindingCandidateAsync(matches[0], cancellationToken).ConfigureAwait(false);
            if (chainedCandidate.Error is not null)
            {
                return ResponseEnvelope<ProvenanceLookupResult>.Rejected(chainedCandidate.Error);
            }
            candidateId = chainedCandidate.Candidate!.CandidateId;
            distributionId = chainedCandidate.Candidate.DistributionId;
            recordId = chainedCandidate.Candidate.BuildRecordId;
            chained = true;
        }
        else if (locator.StartsWith("publication-sha256-", StringComparison.Ordinal))
        {
            kind = "publication_id";
            var bindings = await ListAllBindingsAsync(cancellationToken).ConfigureAwait(false);
            var matches = bindings.Where(binding => string.Equals(binding.PublicationId.Value, locator, StringComparison.Ordinal)).ToArray();
            if (matches.Length == 0)
            {
                return ResponseEnvelope<ProvenanceLookupResult>.Rejected(NotFound("Publication", locator));
            }
            if (matches.Length > 1)
            {
                return ResponseEnvelope<ProvenanceLookupResult>.Rejected(Integrity(
                    "publication_binding_ambiguous",
                    $"Publication '{locator}' appears in more than one Release binding."));
            }
            var chainedCandidate = await RequireBindingCandidateAsync(matches[0], cancellationToken).ConfigureAwait(false);
            if (chainedCandidate.Error is not null)
            {
                return ResponseEnvelope<ProvenanceLookupResult>.Rejected(chainedCandidate.Error);
            }
            candidateId = chainedCandidate.Candidate!.CandidateId;
            distributionId = chainedCandidate.Candidate.DistributionId;
            publicationId = matches[0].PublicationId;
            recordId = chainedCandidate.Candidate.BuildRecordId;
            chained = true;
        }
        else
        {
            return ResponseEnvelope<ProvenanceLookupResult>.Rejected(SchemaInvalid(
                "locator_unrecognized",
                "Locator matches none of the first-phase grammars: build_record_id, pep://build-records/..., candidate_id, distribution_id, publication_id."));
        }

        var snapshot = await _provenance.ReadRecoverySnapshotAsync(recordId, cancellationToken).ConfigureAwait(false);
        if (snapshot is null)
        {
            return chained
                ? ResponseEnvelope<ProvenanceLookupResult>.Rejected(Integrity(
                    "provenance_chain_broken",
                    $"Authoritative chain references Build Record '{recordId.Value}', which does not exist."))
                : ResponseEnvelope<ProvenanceLookupResult>.Rejected(NotFound("Build Record", recordId.Value));
        }

        var record = BuildRecordViewProjection.Project(snapshot);
        if (candidateId is not null &&
            (record.Candidate is null ||
             record.Candidate.CandidateId != candidateId ||
             (distributionId is not null && record.Candidate.DistributionId != distributionId)))
        {
            return ResponseEnvelope<ProvenanceLookupResult>.Rejected(Integrity(
                "provenance_identity_mismatch",
                $"Build Record '{recordId.Value}' does not confirm the queried Candidate/Distribution identity."));
        }

        return ResponseEnvelope<ProvenanceLookupResult>.Completed(new ProvenanceLookupResult(
            kind,
            recordId,
            candidateId,
            distributionId,
            publicationId,
            record));
    }

    private async ValueTask<(CandidateSnapshot? Candidate, PepError? Error)> RequireBindingCandidateAsync(
        PublicationBinding binding,
        CancellationToken cancellationToken)
    {
        var candidate = await _candidates.GetAsync(binding.CandidateId, cancellationToken).ConfigureAwait(false);
        if (candidate is null)
        {
            return (null, Integrity(
                "provenance_chain_broken",
                $"Release binding references Candidate '{binding.CandidateId.Value}', which does not exist."));
        }
        if (candidate.DistributionId != binding.DistributionId)
        {
            return (null, Integrity(
                "provenance_identity_mismatch",
                $"Release binding distribution '{binding.DistributionId.Value}' does not match Candidate '{candidate.CandidateId.Value}'."));
        }
        return (candidate, null);
    }

    private async ValueTask<IReadOnlyList<PublicationBinding>> ListAllBindingsAsync(CancellationToken cancellationToken)
    {
        var bindings = new List<PublicationBinding>();
        var observedCursors = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            var page = await _releases.ListAsync(null, cursor, cancellationToken).ConfigureAwait(false);
            bindings.AddRange(page.Items);
            cursor = page.NextCursor;
            if (cursor is not null && !observedCursors.Add(cursor))
            {
                throw new InvalidDataException("Release repository repeated a cursor while listing bindings.");
            }
        } while (cursor is not null);
        return bindings;
    }

    private async ValueTask<IReadOnlyList<DerivationOperationSnapshot>> ReadAllDerivationOperationsAsync(
        CancellationToken cancellationToken)
    {
        var values = new List<DerivationOperationSnapshot>();
        var cursors = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            var page = await _operations.ListAsync(cursor, 256, cancellationToken).ConfigureAwait(false);
            values.AddRange(page.Items.Select(item => item.Value));
            cursor = page.NextCursor;
            if (cursor is not null && !cursors.Add(cursor))
            {
                throw new InvalidDataException("Operation Store repeated a cursor while listing derivations.");
            }
        } while (cursor is not null);
        if (values.Select(item => item.OperationId).Distinct().Count() != values.Count)
        {
            throw new InvalidDataException("Operation Store listed a duplicate Derivation identity.");
        }
        return values;
    }

    private async ValueTask<IReadOnlyList<PublishOperationSnapshot>> ReadAllPublishOperationsAsync(
        CancellationToken cancellationToken)
    {
        var values = new List<PublishOperationSnapshot>();
        var cursors = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            var page = await _publishOperations.ListAsync(cursor, 256, cancellationToken).ConfigureAwait(false);
            values.AddRange(page.Items.Select(item => item.Value));
            cursor = page.NextCursor;
            if (cursor is not null && !cursors.Add(cursor))
            {
                throw new InvalidDataException("Publish Operation Store repeated a cursor.");
            }
        } while (cursor is not null);
        if (values.Select(item => item.OperationId).Distinct().Count() != values.Count)
        {
            throw new InvalidDataException("Publish Operation Store listed a duplicate identity.");
        }
        return values;
    }

    private async ValueTask<ResolvedPlanViewMetadata> RecoverLegacyPlanViewMetadataAsync(
        BuildRecordView record,
        Sha256Digest planDigest,
        CancellationToken cancellationToken)
    {
        var derivation = record.Derivation
            ?? throw new InvalidDataException($"Build Record '{record.BuildRecordId}' has no derivation identity.");
        var opened = await _definitions.OpenAsync(derivation.ProductId, derivation.ProductVersion, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("Legacy Plan view metadata is absent and the exact Product Definition is unavailable.");
        if (opened.Summary.SemanticDigest != derivation.DefinitionSemanticDigest ||
            opened.Summary.SourceRevision != derivation.DefinitionSourceRevision)
        {
            throw new InvalidDataException("Legacy Plan view metadata is absent and the Product Definition has changed.");
        }
        var definition = ProductDefinitionParser.Parse(opened.SourceBytes.Span);
        return new ResolvedPlanViewMetadata(
            planDigest,
            opened.Summary.SemanticDigest,
            definition.Capabilities.Order(StringComparer.Ordinal).ToArray());
    }

    private static PlanBlobRef ParsePlanReference(BuildRecordPlanView plan)
    {
        var expected = $"pep://plan-blobs/{ProjectionVersions.PlanCore}/sha256/{plan.PlanDigest.Hex}";
        if (!string.Equals(plan.PlanProjection, ProjectionVersions.PlanCore, StringComparison.Ordinal) ||
            !string.Equals(plan.VariantId, "variant-sha256-" + plan.PlanDigest.Hex, StringComparison.Ordinal) ||
            !string.Equals(plan.PlanBlobRef, expected, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Build Record Plan reference is not canonical or identity-consistent.");
        }
        return new PlanBlobRef(expected, ProjectionVersions.PlanCore, plan.PlanDigest);
    }

    private static Page<T> PageByIdentity<T>(
        IReadOnlyList<T> sorted,
        int pageSize,
        Func<T, string> identity)
    {
        var page = sorted.Take(pageSize).ToArray();
        var next = sorted.Count > pageSize && page.Length > 0
            ? EncodeCursor(identity(page[^1]))
            : null;
        return new Page<T>(page, next);
    }

    private static void ValidatePageSize(int value)
    {
        if (value is < 1 or > 256)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Page size must be between 1 and 256.");
        }
    }

    private static string? DecodeOperationalCursor(string? cursor, string name)
    {
        try
        {
            return DecodeCursor(cursor);
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException($"{name} cursor is malformed.", nameof(cursor), exception);
        }
    }

    private async ValueTask<CatalogSnapshot> ComputeCatalogSnapshotAsync(CancellationToken cancellationToken)
    {
        var identities = new List<AssetIdentity>();
        foreach (var kind in new[]
                 {
                     ValidatorAssetKinds.PlatformRelease,
                     ValidatorAssetKinds.Capability,
                     ValidatorAssetKinds.Extension,
                     ValidatorAssetKinds.Template,
                     ValidatorAssetKinds.Feature
                 })
        {
            string? cursor = null;
            var observed = new HashSet<string>(StringComparer.Ordinal);
            do
            {
                var page = await _assets.EnumerateAsync(kind, null, cursor, cancellationToken).ConfigureAwait(false);
                identities.AddRange(page.Items);
                cursor = page.NextCursor;
                if (cursor is not null && !observed.Add(cursor))
                {
                    throw new InvalidDataException("Catalog repeated a cursor while computing its snapshot identity.");
                }
            } while (cursor is not null);
        }
        var sorted = identities
            .OrderBy(item => item.Kind, StringComparer.Ordinal)
            .ThenBy(item => item.Id, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ThenBy(item => item.Digest.Hex, StringComparer.Ordinal)
            .Select(item => new CatalogIdentityProjection(item.Kind, item.Id, item.Version, item.Digest.Tagged))
            .ToArray();
        if (sorted.Select(item => (item.Kind, item.Id, item.Version)).Distinct().Count() != sorted.Length)
        {
            throw new InvalidDataException("Catalog contains a duplicate exact asset identity.");
        }
        var bytes = CanonicalJson.Serialize(new CatalogSnapshotProjection(ProjectionVersions.CatalogSnapshot, sorted));
        var digest = Sha256Digest.Compute(bytes);
        return new CatalogSnapshot(
            "catalog-sha256-" + digest.Hex,
            new CanonicalDocument(ProjectionVersions.CatalogSnapshot, digest, bytes));
    }

    private async ValueTask<IReadOnlyList<ArtifactRef>> ReadOperationArtifactsAsync(
        ListOperationArtifactsQuery query,
        CancellationToken cancellationToken)
    {
        var items = new Dictionary<string, ArtifactRef>(StringComparer.Ordinal);
        long after = 0;
        while (true)
        {
            var page = await _events.ReadAfterAsync(
                OperationKind.Derivation,
                query.OperationId.ToString(),
                after,
                EventReadPageSize,
                cancellationToken).ConfigureAwait(false);
            foreach (var operationEvent in page.Items)
            {
                after = Math.Max(after, operationEvent.Sequence);
                if (query.Stage is not null && operationEvent.Stage != query.Stage)
                {
                    continue;
                }
                foreach (var artifact in operationEvent.ArtifactRefs)
                {
                    var key = artifact.ArtifactId + "\u001f" + artifact.Digest.Tagged;
                    items.TryAdd(key, artifact);
                }
            }
            if (page.NextCursor is null || page.Items.Count == 0)
            {
                break;
            }
        }
        return items.Values
            .OrderBy(item => item.ArtifactId, StringComparer.Ordinal)
            .ThenBy(item => item.Digest.Hex, StringComparer.Ordinal)
            .ToArray();
    }

    private static Page<ArtifactRef> PageArtifacts(IReadOnlyList<ArtifactRef> sorted, string? cursor)
    {
        var after = DecodeCursor(cursor);
        var remaining = after is null
            ? sorted
            : sorted.Where(item => StringComparer.Ordinal.Compare(ArtifactKey(item), after) > 0).ToArray();
        var page = remaining.Take(ArtifactPageSize).ToArray();
        var next = remaining.Count > ArtifactPageSize && page.Length > 0
            ? EncodeCursor(ArtifactKey(page[^1]))
            : null;
        return new Page<ArtifactRef>(page, next);
    }

    private static string ArtifactKey(ArtifactRef value) => value.ArtifactId + "\u001f" + value.Digest.Tagged;

    private static string EncodeCursor(string value) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(value)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string? DecodeCursor(string? value)
    {
        if (value is null) return null;
        if (value.Length == 0 || value.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
        {
            throw new ArgumentException("Artifact cursor is malformed.", nameof(value));
        }
        try
        {
            var base64 = value.Replace('-', '+').Replace('_', '/');
            return new UTF8Encoding(false, true).GetString(Convert.FromBase64String(base64.PadRight((base64.Length + 3) / 4 * 4, '=')));
        }
        catch (Exception exception) when (exception is FormatException or DecoderFallbackException)
        {
            throw new ArgumentException("Artifact cursor is malformed.", nameof(value), exception);
        }
    }

    private static void RequireCommand<T>(CommandEnvelope<T> command)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Command);
        if (string.IsNullOrWhiteSpace(command.RequestId) || string.IsNullOrWhiteSpace(command.Actor) || command.RequestedUtc.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Command envelope is incomplete or not UTC.", nameof(command));
        }
    }

    private static async ValueTask<ResponseEnvelope<T>> GuardAsync<T>(Func<ValueTask<ResponseEnvelope<T>>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return ResponseEnvelope<T>.Rejected(MapException(exception));
        }
    }

    private static PepError MapException(Exception exception)
    {
        var (code, ruleId) = exception switch
        {
            ProductCatalogSnapshotMismatchException => ("PEP.RESOLVER.INPUT_INTEGRITY", "product_catalog_snapshot_mismatch"),
            CatalogException catalog => (catalog.Code, catalog.Code),
            PipelineException pipeline => (MapPipelineCode(pipeline.Code), pipeline.Code),
            PublishException publish => (MapPublishCode(publish.Code), publish.Code),
            PackageException package => (MapPackageCode(package.Code), package.Code),
            DistributionExportException export => (MapExportCode(export.Code), export.Code),
            ProvenanceException provenance => ("PEP.INTEGRITY.DIGEST_MISMATCH", "provenance_" + provenance.Failure.ToString().ToLowerInvariant()),
            ArgumentException => ("PEP.SCHEMA.INVALID", "application_invalid_argument"),
            InvalidDataException => ("PEP.INTEGRITY.DIGEST_MISMATCH", "application_integrity_failure"),
            IOException => (ApplicationErrorCodes.StorageIoFailure, "storage_io_failure"),
            _ => ("PEP.OPERATION.INVALID_TRANSITION", exception.GetType().Name)
        };
        var (category, owner, retryability) = ErrorMetadata(code);
        var message = exception is IOException
            ? "Forge storage is unavailable; correct the external storage condition and retry."
            : exception.Message;
        return new PepError(code, category, owner, ruleId, message, retryability, []);
    }

    private static PepError MapPublishFailure(PublishAttemptResult result)
    {
        var code = MapPublishCode(result.ErrorCode ?? PublishErrorCodes.StoreConflict);
        var (category, owner, retryability) = ErrorMetadata(code);
        return new PepError(
            code,
            category,
            owner,
            result.ErrorCode ?? "publish_failed",
            result.ErrorMessage ?? "Publish operation failed.",
            retryability,
            []);
    }

    private static string MapPipelineCode(string code) => code switch
    {
        PipelineErrorCodes.IdempotencyConflict => "PEP.IDEMPOTENCY.CONFLICT",
        PipelineErrorCodes.DefinitionChanged => "PEP.DEFINITION.REVISION_CONFLICT",
        PipelineErrorCodes.ResolutionFailed => "PEP.RESOLVER.UNSATISFIABLE",
        PipelineErrorCodes.StoreConflict => "PEP.INTEGRITY.DIGEST_MISMATCH",
        PipelineErrorCodes.InvalidRequest => "PEP.SCHEMA.INVALID",
        PipelineErrorCodes.ProcessLost => "PEP.OPERATION.PROCESS_LOST",
        _ => "PEP.DERIVATION.STAGE_FAILED"
    };

    private static string MapPublishCode(string code) => code switch
    {
        PublishErrorCodes.IdempotencyConflict => "PEP.IDEMPOTENCY.CONFLICT",
        PublishErrorCodes.ReleaseConflict => "PEP.PUBLICATION.RELEASE_KEY_CONFLICT",
        PublishErrorCodes.CandidateIntegrity or PublishErrorCodes.RecordMismatch => "PEP.INTEGRITY.DIGEST_MISMATCH",
        PublishErrorCodes.InvalidRequest => "PEP.SCHEMA.INVALID",
        _ => "PEP.OPERATION.INVALID_TRANSITION"
    };

    private static string MapPackageCode(string code) => code switch
    {
        PackageErrorCodes.InvalidRequest or PackageErrorCodes.SensitivePath => "PEP.SCHEMA.INVALID",
        _ => "PEP.INTEGRITY.DIGEST_MISMATCH"
    };

    private static string MapExportCode(string code) => code switch
    {
        DistributionExportErrorCodes.InvalidRequest => "PEP.SCHEMA.INVALID",
        DistributionExportErrorCodes.DestinationConflict => "PEP.EXPORT.DESTINATION_CONFLICT",
        DistributionExportErrorCodes.IntegrityFailure => "PEP.INTEGRITY.DIGEST_MISMATCH",
        DistributionExportErrorCodes.IoFailure => "PEP.EXPORT.IO_FAILURE",
        _ => "PEP.OPERATION.INVALID_TRANSITION"
    };

    private static (PepErrorCategory Category, string Owner, PepRetryability Retryability) ErrorMetadata(string code) => code switch
    {
        "PEP.DEFINITION.NOT_FOUND" => (PepErrorCategory.NotFound, "F-CATALOG", PepRetryability.AfterExternalChange),
        ApplicationErrorCodes.ResourceNotFound => (PepErrorCategory.NotFound, "PEP3-APP", PepRetryability.AfterExternalChange),
        "PEP.CATALOG.ASSET_IMMUTABLE_CONFLICT" => (PepErrorCategory.Conflict, "F-CATALOG", PepRetryability.Never),
        "PEP.CATALOG.DEFINITION_IDENTITY_MISMATCH" => (PepErrorCategory.Conflict, "F-CATALOG", PepRetryability.Never),
        "PEP.DEFINITION.REVISION_CONFLICT" => (PepErrorCategory.Concurrency, "F-CATALOG", PepRetryability.AfterExternalChange),
        "PEP.CATALOG.INVALID_CURSOR" or "PEP.CATALOG.INVALID_PATH" or "PEP.CATALOG.INVALID_VERSION_RANGE" => (PepErrorCategory.Validation, "F-CATALOG", PepRetryability.Never),
        "PEP.CATALOG.ASSET_DIGEST_MISMATCH" or "PEP.CATALOG.DEFINITION_INTEGRITY" => (PepErrorCategory.Integrity, "F-CATALOG", PepRetryability.Never),
        "PEP.CATALOG.STORAGE_CORRUPT" => (PepErrorCategory.Integrity, "F-CATALOG", PepRetryability.AfterExternalChange),
        "PEP.IDEMPOTENCY.CONFLICT" => (PepErrorCategory.Conflict, "F-PIPELINE/F-PUBLISH", PepRetryability.Never),
        "PEP.RESOLVER.UNSATISFIABLE" => (PepErrorCategory.Conflict, "F-RESOLVER", PepRetryability.AfterExternalChange),
        "PEP.RESOLVER.INPUT_INTEGRITY" => (PepErrorCategory.Integrity, "F-RESOLVER", PepRetryability.AfterExternalChange),
        "PEP.PUBLICATION.RELEASE_KEY_CONFLICT" => (PepErrorCategory.Publication, "F-PUBLISH", PepRetryability.Never),
        "PEP.EXPORT.DESTINATION_CONFLICT" => (PepErrorCategory.Conflict, "PEP5-EXPORT", PepRetryability.Never),
        "PEP.EXPORT.IO_FAILURE" => (PepErrorCategory.Execution, "PEP5-EXPORT", PepRetryability.AfterExternalChange),
        ApplicationErrorCodes.StorageIoFailure => (PepErrorCategory.Execution, "PEP6-HOST", PepRetryability.AfterExternalChange),
        "PEP.DERIVATION.STAGE_FAILED" or "PEP.OPERATION.PROCESS_LOST" => (PepErrorCategory.Execution, "F-PIPELINE", PepRetryability.NewOperation),
        "PEP.OPERATION.INVALID_TRANSITION" => (PepErrorCategory.Internal, "F-PIPELINE/F-PUBLISH", PepRetryability.Never),
        "PEP.SCHEMA.INVALID" => (PepErrorCategory.Validation, "F-MODEL", PepRetryability.Never),
        var value when value.Contains("INTEGRITY", StringComparison.Ordinal) || value.Contains("DIGEST", StringComparison.Ordinal) => (PepErrorCategory.Integrity, "F-MODEL", PepRetryability.Never),
        _ => (PepErrorCategory.Internal, "PEP3-APP", PepRetryability.Never)
    };

    private static PepError NotFound(string kind, string identity) => new(
        ApplicationErrorCodes.ResourceNotFound,
        PepErrorCategory.NotFound,
        "PEP3-APP",
        "resource_not_found",
        $"{kind} '{identity}' does not exist.",
        PepRetryability.AfterExternalChange,
        []);

    private static PepError Integrity(string ruleId, string message) => new(
        "PEP.INTEGRITY.DIGEST_MISMATCH",
        PepErrorCategory.Integrity,
        "PEP3-APP",
        ruleId,
        message,
        PepRetryability.Never,
        []);

    private static PepError SchemaInvalid(string ruleId, string message) => new(
        "PEP.SCHEMA.INVALID",
        PepErrorCategory.Validation,
        "PEP3-APP",
        ruleId,
        message,
        PepRetryability.Never,
        []);

    private static string FormatAsset(AssetIdentity identity) =>
        $"{identity.Kind}:{identity.Id}@{identity.Version}#{identity.Digest.Tagged}";

    private sealed record CatalogSnapshotProjection(
        [property: JsonPropertyName("projection")] string Projection,
        [property: JsonPropertyName("assets")] IReadOnlyList<CatalogIdentityProjection> Assets);

    private sealed record CatalogIdentityProjection(
        [property: JsonPropertyName("kind")] string Kind,
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("version")] string Version,
        [property: JsonPropertyName("digest")] string Digest);

    private sealed record ExportRequestProjection(
        [property: JsonPropertyName("release_key")] string ReleaseKey,
        [property: JsonPropertyName("expected_candidate_id")] string ExpectedCandidateId,
        [property: JsonPropertyName("destination_directory")] string DestinationDirectory);
}

public static class ApplicationErrorCodes
{
    public const string ResourceNotFound = "PEP.RESOURCE.NOT_FOUND";
    public const string StorageIoFailure = "PEP.STORAGE.IO_FAILURE";
}
