using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Workbench.Gateway;

/// <summary>
/// The single production adapter over <see cref="IForgeApplication"/>.
///
/// Each public member calls exactly its one counterpart Application operation (the conformance
/// suite proves this with a recording decorator), wraps the command envelope, and projects the
/// response envelope into a <see cref="GatewayResult{T}"/>. Nothing here inspects a store, walks
/// a directory, re-computes an identity, or branches on message text.
///
/// Offline handling: before every call the gateway consults <see cref="IHostAvailability"/>; when
/// the host is unavailable it answers <see cref="GatewayOutcome.Offline"/> without touching the
/// application. A disposal race that still reaches a disposed host surfaces as
/// <see cref="ObjectDisposedException"/> and is mapped to Offline as well — mechanically, not by
/// reading exception text. A caller-requested cancellation propagates unchanged.
/// </summary>
public sealed class WorkbenchForgeGateway : IWorkbenchGateway
{
    private readonly IForgeApplication _application;
    private readonly IHostAvailability _availability;
    private readonly string _actor;

    public WorkbenchForgeGateway(IForgeApplication application, IHostAvailability availability, string actor)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _availability = availability ?? throw new ArgumentNullException(nameof(availability));
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        _actor = actor;
    }

    public ValueTask<GatewayResult<CatalogSnapshot>> GetProductCatalogSnapshotAsync(CancellationToken cancellationToken) =>
        CallAsync(ct => _application.GetProductCatalogSnapshotAsync(new GetProductCatalogSnapshotQuery(), ct), cancellationToken);

    public ValueTask<GatewayResult<ProductComponentPage>> ListProductComponentsAsync(string catalogSnapshotId, string? filter, string? cursor, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.ListProductComponentsAsync(new ListProductComponentsQuery(catalogSnapshotId, filter, cursor), ct), cancellationToken);

    public ValueTask<GatewayResult<OpenedProductAssembly>> OpenProductAssemblyAsync(ProductAssemblyIdentity identity, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.OpenProductAssemblyAsync(new OpenProductAssemblyQuery(identity), ct), cancellationToken);

    public ValueTask<GatewayResult<ProductAssemblyValidationResult>> ValidateProductAssemblyAsync(OpenedProductAssembly assembly, string catalogSnapshotId, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.ValidateProductAssemblyAsync(new ValidateProductAssemblyQuery(assembly, catalogSnapshotId), ct), cancellationToken);

    public ValueTask<GatewayResult<ProductAssemblyResolutionResult>> ResolveProductAssemblyAsync(OpenedProductAssembly assembly, string catalogSnapshotId, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.ResolveProductAssemblyAsync(new ResolveProductAssemblyQuery(assembly, catalogSnapshotId), ct), cancellationToken);

    public ValueTask<GatewayResult<ProductAssemblySaveResult>> SaveProductAssemblyAsync(ProductAssemblyIdentity identity, ProductAssemblyRevisionBundle bundle, Sha256Digest expectedAssemblyRevision, string idempotencyKey, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.SaveProductAssemblyAsync(
            Envelope(new SaveProductAssemblyCommand(identity, bundle, expectedAssemblyRevision), idempotencyKey), ct), cancellationToken);

    public ValueTask<GatewayResult<Page<DefinitionSummary>>> ListDefinitionsAsync(string? filter, string? cursor, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.ListDefinitionsAsync(new ListDefinitionsQuery(filter, cursor), ct), cancellationToken);

    public ValueTask<GatewayResult<OpenedDefinition>> OpenDefinitionAsync(string productId, string productVersion, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.OpenDefinitionAsync(new OpenDefinitionQuery(new DefinitionIdentity(productId, productVersion)), ct), cancellationToken);

    public ValueTask<GatewayResult<DefinitionSaveResult>> CreateDefinitionAsync(ReadOnlyMemory<byte> sourceBytes, string idempotencyKey, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.CreateDefinitionAsync(Envelope(new CreateDefinitionCommand(sourceBytes), idempotencyKey), ct), cancellationToken);

    public ValueTask<GatewayResult<DefinitionSaveResult>> SaveDefinitionAsync(DefinitionIdentity identity, ReadOnlyMemory<byte> sourceBytes, Sha256Digest expectedSourceRevision, string idempotencyKey, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.SaveDefinitionAsync(Envelope(new SaveDefinitionCommand(identity, sourceBytes, expectedSourceRevision), idempotencyKey), ct), cancellationToken);

    public ValueTask<GatewayResult<Page<AssetIdentity>>> ListAssetsAsync(string kind, string? versionRange, string? cursor, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.ListAssetsAsync(new ListAssetsQuery(kind, versionRange, cursor), ct), cancellationToken);

    public ValueTask<GatewayResult<AssetSnapshot>> GetAssetAsync(AssetIdentity identity, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.GetAssetAsync(new GetAssetQuery(identity), ct), cancellationToken);

    public ValueTask<GatewayResult<CatalogSnapshot>> GetCatalogSnapshotAsync(CancellationToken cancellationToken) =>
        CallAsync(ct => _application.GetCatalogSnapshotAsync(new GetCatalogSnapshotQuery(), ct), cancellationToken);

    public ValueTask<GatewayResult<ValidationResult>> ValidateDefinitionAsync(OpenedDefinition definition, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.ValidateDefinitionAsync(new ValidateDefinitionQuery(definition), ct), cancellationToken);

    public ValueTask<GatewayResult<ResolutionResult>> ResolveDefinitionAsync(OpenedDefinition definition, string catalogSnapshotId, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.ResolveDefinitionAsync(new ResolveDefinitionQuery(definition, catalogSnapshotId), ct), cancellationToken);

    public ValueTask<GatewayResult<DerivationAccepted>> StartDerivationAsync(DefinitionIdentity identity, Sha256Digest expectedSourceRevision, string target, string idempotencyKey, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.StartDerivationAsync(Envelope(new StartDerivationCommand(identity, expectedSourceRevision, target), idempotencyKey), ct), cancellationToken);

    public ValueTask<GatewayResult<DerivationOperationSnapshot>> CancelDerivationAsync(OperationId operationId, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.CancelDerivationAsync(
            Envelope(
                new CancelDerivationCommand(operationId),
                idempotencyKey: "wb-cancel-" + operationId.Value.ToString("N")),
            ct), cancellationToken);

    public ValueTask<GatewayResult<DerivationOperationSnapshot>> GetOperationAsync(OperationId operationId, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.GetOperationAsync(new GetOperationQuery(operationId), ct), cancellationToken);

    public ValueTask<GatewayResult<Page<DerivationOperationView>>> ListDerivationOperationsAsync(DerivationState? state, string? cursor, int pageSize, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.ListDerivationOperationsAsync(new ListDerivationOperationsQuery(state, cursor, pageSize), ct), cancellationToken);

    public ValueTask<GatewayResult<Page<OperationEvent>>> GetOperationEventsAsync(OperationKind operationKind, string operationId, long afterSequence, int pageSize, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.GetOperationEventsAsync(new GetOperationEventsQuery(operationKind, operationId, afterSequence, pageSize), ct), cancellationToken);

    public ValueTask<GatewayResult<BuildRecordView>> GetBuildRecordAsync(BuildRecordId buildRecordId, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.GetBuildRecordAsync(new GetBuildRecordQuery(buildRecordId), ct), cancellationToken);

    public ValueTask<GatewayResult<ProvenanceLookupResult>> LookupProvenanceAsync(string locator, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.LookupProvenanceAsync(new LookupProvenanceQuery(locator), ct), cancellationToken);

    public ValueTask<GatewayResult<Page<ArtifactRef>>> ListOperationArtifactsAsync(OperationId operationId, DerivationStage? stage, string? cursor, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.ListOperationArtifactsAsync(new ListOperationArtifactsQuery(operationId, stage, cursor), ct), cancellationToken);

    public ValueTask<GatewayResult<CandidateSnapshot>> GetCandidateAsync(CandidateId candidateId, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.GetCandidateAsync(new GetCandidateQuery(candidateId), ct), cancellationToken);

    public ValueTask<GatewayResult<string>> PreviewManifestAsync(CandidateId candidateId, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.PreviewManifestAsync(new PreviewManifestQuery(candidateId), ct), cancellationToken);

    public ValueTask<GatewayResult<PublishAccepted>> PublishCandidateAsync(CandidateId candidateId, string releaseKey, string idempotencyKey, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.PublishCandidateAsync(Envelope(new PublishCandidateCommand(candidateId, releaseKey), idempotencyKey), ct), cancellationToken);

    public ValueTask<GatewayResult<PublishOperationSnapshot>> GetPublishOperationAsync(PublishOperationId operationId, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.GetPublishOperationAsync(new GetPublishOperationQuery(operationId), ct), cancellationToken);

    public ValueTask<GatewayResult<Page<PublishOperationSnapshot>>> ListPublishOperationsAsync(PublicationId? publicationId, CandidateId? candidateId, string? releaseKey, PublishState? state, string? cursor, int pageSize, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.ListPublishOperationsAsync(new ListPublishOperationsQuery(publicationId, candidateId, releaseKey, state, cursor, pageSize), ct), cancellationToken);

    public ValueTask<GatewayResult<ResolvedPlanView>> GetResolvedPlanViewAsync(BuildRecordId buildRecordId, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.GetResolvedPlanViewAsync(new GetResolvedPlanViewQuery(buildRecordId), ct), cancellationToken);

    public ValueTask<GatewayResult<ReleaseCapabilityIndexView>> GetReleaseCapabilityIndexAsync(string catalogSnapshotId, AssetIdentity platformRelease, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.GetReleaseCapabilityIndexAsync(new GetReleaseCapabilityIndexQuery(catalogSnapshotId, platformRelease), ct), cancellationToken);

    public ValueTask<GatewayResult<Page<PublicationBinding>>> ListDistributionsAsync(string? filter, string? cursor, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.ListDistributionsAsync(new ListDistributionsQuery(filter, cursor), ct), cancellationToken);

    public ValueTask<GatewayResult<DistributionExportResult>> ExportDistributionAsync(string releaseKey, CandidateId expectedCandidateId, string destinationDirectory, string idempotencyKey, CancellationToken cancellationToken) =>
        CallAsync(ct => _application.ExportDistributionAsync(
            Envelope(new ExportDistributionCommand(releaseKey, expectedCandidateId, destinationDirectory), idempotencyKey), ct), cancellationToken);

    private CommandEnvelope<TCommand> Envelope<TCommand>(TCommand command, string? idempotencyKey) => new(
        RequestId: "wb-" + Guid.NewGuid().ToString("N"),
        Actor: _actor,
        RequestedUtc: DateTimeOffset.UtcNow,
        Command: command,
        IdempotencyKey: idempotencyKey);

    private async ValueTask<GatewayResult<T>> CallAsync<T>(
        Func<CancellationToken, ValueTask<ResponseEnvelope<T>>> call,
        CancellationToken cancellationToken)
    {
        if (!_availability.IsAvailable)
        {
            return new GatewayResult<T>(GatewayOutcome.Offline, default, null);
        }

        try
        {
            var response = await call(cancellationToken).ConfigureAwait(false);
            return response.Disposition switch
            {
                ResponseDisposition.Completed => new GatewayResult<T>(GatewayOutcome.Completed, response.Value, null),
                ResponseDisposition.Accepted => new GatewayResult<T>(GatewayOutcome.Accepted, response.Value, null),
                ResponseDisposition.Rejected => new GatewayResult<T>(
                    GatewayOutcome.Rejected,
                    default,
                    response.Error ?? UnknownRejection()),
                _ => new GatewayResult<T>(GatewayOutcome.Rejected, default, UnknownRejection())
            };
        }
        catch (OperationCanceledException)
        {
            // The caller's token (or a superseding load) requested this; ownership rules upstream
            // decide what, if anything, repaints.
            throw;
        }
        catch (ObjectDisposedException)
        {
            // Disposal race: availability flipped between the check and the call. Offline, not a crash.
            return new GatewayResult<T>(GatewayOutcome.Offline, default, null);
        }
    }

    /// <summary>
    /// A rejection whose envelope carried no error is a protocol violation; degrade conservatively
    /// with a stable synthetic code instead of crashing or guessing.
    /// </summary>
    private static PepError UnknownRejection() => new(
        "PEP.WORKBENCH.ENVELOPE_WITHOUT_ERROR",
        PepErrorCategory.Internal,
        "PEP4-WORKBENCH",
        "rejection_without_error",
        "The Application rejected the request without a structured error.",
        PepRetryability.Never,
        []);
}
