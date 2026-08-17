using System.Text;
using System.Text.Json.Serialization;
using QiVision.Pep.Catalog;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Package;
using QiVision.Pep.Pipeline;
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
    private readonly IRecordStore _records;
    private readonly ICandidateStore _candidates;
    private readonly CandidatePublisher _publisher;
    private readonly IPublishOperationStore _publishOperations;
    private readonly IReleaseRepository _releases;

    public ForgeApplication(
        IDefinitionRepository definitions,
        IAssetRepository assets,
        ProductDefinitionValidator validator,
        ProductResolver resolver,
        DerivationCoordinator derivations,
        Func<OperationId, bool> signalDerivation,
        IOperationStore operations,
        IEventStore events,
        IRecordStore records,
        ICandidateStore candidates,
        CandidatePublisher publisher,
        IPublishOperationStore publishOperations,
        IReleaseRepository releases)
    {
        _definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
        _assets = assets ?? throw new ArgumentNullException(nameof(assets));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
        _derivations = derivations ?? throw new ArgumentNullException(nameof(derivations));
        _signalDerivation = signalDerivation ?? throw new ArgumentNullException(nameof(signalDerivation));
        _operations = operations ?? throw new ArgumentNullException(nameof(operations));
        _events = events ?? throw new ArgumentNullException(nameof(events));
        _records = records ?? throw new ArgumentNullException(nameof(records));
        _candidates = candidates ?? throw new ArgumentNullException(nameof(candidates));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _publishOperations = publishOperations ?? throw new ArgumentNullException(nameof(publishOperations));
        _releases = releases ?? throw new ArgumentNullException(nameof(releases));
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
                (await _resolver.ResolveAsync(query.Definition, cancellationToken).ConfigureAwait(false)).ToContractResult());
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

    public ValueTask<ResponseEnvelope<string>> GetBuildRecordAsync(
        GetBuildRecordQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () =>
        {
            var value = await _records.GetAsync(query.BuildRecordId, cancellationToken).ConfigureAwait(false);
            return value is null
                ? ResponseEnvelope<string>.Rejected(NotFound("Build Record", query.BuildRecordId.Value))
                : ResponseEnvelope<string>.Completed(value);
        });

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

    public ValueTask<ResponseEnvelope<Page<PublicationBinding>>> ListDistributionsAsync(
        ListDistributionsQuery query,
        CancellationToken cancellationToken) =>
        GuardAsync(async () => ResponseEnvelope<Page<PublicationBinding>>.Completed(
            await _releases.ListAsync(query.Filter, query.Cursor, cancellationToken).ConfigureAwait(false)));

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
            CatalogException catalog => (catalog.Code, catalog.Code),
            PipelineException pipeline => (MapPipelineCode(pipeline.Code), pipeline.Code),
            PublishException publish => (MapPublishCode(publish.Code), publish.Code),
            PackageException package => (MapPackageCode(package.Code), package.Code),
            ArgumentException => ("PEP.SCHEMA.INVALID", "application_invalid_argument"),
            InvalidDataException => ("PEP.INTEGRITY.DIGEST_MISMATCH", "application_integrity_failure"),
            IOException => ("PEP.OPERATION.INVALID_TRANSITION", "storage_io_failure"),
            _ => ("PEP.OPERATION.INVALID_TRANSITION", exception.GetType().Name)
        };
        var (category, owner, retryability) = ErrorMetadata(code);
        return new PepError(code, category, owner, ruleId, exception.Message, retryability, []);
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
}

public static class ApplicationErrorCodes
{
    public const string ResourceNotFound = "PEP.RESOURCE.NOT_FOUND";
}
