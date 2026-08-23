using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Cli;

/// <summary>
/// Zero-business-logic command adapter over the one approved IForgeApplication surface.
/// It parses command syntax, constructs public DTOs, and returns the API response unchanged inside
/// one CliResponse. It never reads a Store, computes a Catalog snapshot, resolves dependencies,
/// infers error meaning from messages, or publishes implicitly.
/// </summary>
public sealed class ForgeCli(IForgeApplication application)
{
    private readonly IForgeApplication _application = application ?? throw new ArgumentNullException(nameof(application));

    public async ValueTask<CliExecution> ExecuteAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        var args = new CommandArguments(arguments);
        var area = args.Take("command group");
        var command = args.Take("command");
        return (area, command) switch
        {
            ("definition", "list") => CliExecution.From(await _application.ListDefinitionsAsync(
                new(args.Option("--filter"), args.Option("--cursor", finish: true)), cancellationToken).ConfigureAwait(false)),
            ("definition", "open") => await OpenAsync(args, cancellationToken).ConfigureAwait(false),
            ("definition", "create") => await CreateAsync(args, cancellationToken).ConfigureAwait(false),
            ("definition", "save") => await SaveAsync(args, cancellationToken).ConfigureAwait(false),
            ("catalog", "list") => await ListAssetsAsync(args, cancellationToken).ConfigureAwait(false),
            ("catalog", "get") => await GetAssetAsync(args, cancellationToken).ConfigureAwait(false),
            ("catalog", "snapshot") => await CatalogSnapshotAsync(args, cancellationToken).ConfigureAwait(false),
            ("analyze", "validate") => await ValidateAsync(args, cancellationToken).ConfigureAwait(false),
            ("analyze", "resolve") => await ResolveAsync(args, cancellationToken).ConfigureAwait(false),
            ("derive", "start") => await StartDerivationAsync(args, cancellationToken).ConfigureAwait(false),
            ("derive", "cancel") => await CancelDerivationAsync(args, cancellationToken).ConfigureAwait(false),
            ("derive", "status") => await GetDerivationAsync(args, cancellationToken).ConfigureAwait(false),
            ("derive", "list") => await ListDerivationsAsync(args, cancellationToken).ConfigureAwait(false),
            ("operation", "events") => await GetEventsAsync(args, cancellationToken).ConfigureAwait(false),
            ("record", "get") => await GetRecordAsync(args, cancellationToken).ConfigureAwait(false),
            ("plan", "get") => await GetPlanViewAsync(args, cancellationToken).ConfigureAwait(false),
            ("provenance", "lookup") => await LookupProvenanceAsync(args, cancellationToken).ConfigureAwait(false),
            ("artifact", "list") => await ListArtifactsAsync(args, cancellationToken).ConfigureAwait(false),
            ("candidate", "get") => await GetCandidateAsync(args, cancellationToken).ConfigureAwait(false),
            ("manifest", "preview") => await PreviewManifestAsync(args, cancellationToken).ConfigureAwait(false),
            ("publish", "start") => await PublishAsync(args, cancellationToken).ConfigureAwait(false),
            ("publish", "status") => await GetPublishAsync(args, cancellationToken).ConfigureAwait(false),
            ("publish", "list") => await ListPublishesAsync(args, cancellationToken).ConfigureAwait(false),
            ("release", "capabilities") => await GetReleaseCapabilitiesAsync(args, cancellationToken).ConfigureAwait(false),
            ("distribution", "list") => CliExecution.From(await _application.ListDistributionsAsync(
                new(args.Option("--filter"), args.Option("--cursor", finish: true)), cancellationToken).ConfigureAwait(false)),
            ("distribution", "export") => await ExportDistributionAsync(args, cancellationToken).ConfigureAwait(false),
            _ => throw new CliUsageException($"Unknown command '{area} {command}'.")
        };
    }

    private async ValueTask<CliExecution> OpenAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var identity = args.DefinitionIdentity();
        args.Finish();
        return CliExecution.From(await _application.OpenDefinitionAsync(new(identity), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> CreateAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var path = args.Take("definition file");
        var actor = args.RequiredOption("--actor");
        var key = args.RequiredOption("--idempotency");
        args.Finish();
        var bytes = await ReadFileAsync(path, cancellationToken).ConfigureAwait(false);
        return CliExecution.From(await _application.CreateDefinitionAsync(
            Command(new CreateDefinitionCommand(bytes), actor, key), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> SaveAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var identity = args.DefinitionIdentity();
        var path = args.Take("definition file");
        var expected = ParseDigest(args.RequiredOption("--expected"));
        var actor = args.RequiredOption("--actor");
        var key = args.RequiredOption("--idempotency");
        args.Finish();
        var bytes = await ReadFileAsync(path, cancellationToken).ConfigureAwait(false);
        return CliExecution.From(await _application.SaveDefinitionAsync(
            Command(new SaveDefinitionCommand(identity, bytes, expected), actor, key), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> ListAssetsAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var kind = args.Take("asset kind");
        var range = args.Option("--range");
        var cursor = args.Option("--cursor");
        args.Finish();
        return CliExecution.From(await _application.ListAssetsAsync(new(kind, range, cursor), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> GetAssetAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var identity = new AssetIdentity(
            args.Take("asset kind"), args.Take("asset id"), args.Take("asset version"), ParseDigest(args.Take("asset digest")));
        args.Finish();
        return CliExecution.From(await _application.GetAssetAsync(new(identity), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> CatalogSnapshotAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        args.Finish();
        return CliExecution.From(await _application.GetCatalogSnapshotAsync(new(), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> ValidateAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var identity = args.DefinitionIdentity();
        args.Finish();
        var opened = await _application.OpenDefinitionAsync(new(identity), cancellationToken).ConfigureAwait(false);
        if (opened.Value is null) return CliExecution.From(opened);
        return CliExecution.From(await _application.ValidateDefinitionAsync(new(opened.Value), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> ResolveAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var identity = args.DefinitionIdentity();
        var snapshotId = args.RequiredOption("--catalog-snapshot");
        args.Finish();
        var opened = await _application.OpenDefinitionAsync(new(identity), cancellationToken).ConfigureAwait(false);
        if (opened.Value is null) return CliExecution.From(opened);
        return CliExecution.From(await _application.ResolveDefinitionAsync(
            new(opened.Value, snapshotId), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> StartDerivationAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var identity = args.DefinitionIdentity();
        var expected = ParseDigest(args.RequiredOption("--expected"));
        var target = args.RequiredOption("--target");
        var actor = args.RequiredOption("--actor");
        var key = args.RequiredOption("--idempotency");
        args.Finish();
        var accepted = await _application.StartDerivationAsync(
            Command(new StartDerivationCommand(identity, expected, target), actor, key), cancellationToken).ConfigureAwait(false);
        if (accepted.Value is null)
        {
            return CliExecution.From(accepted);
        }

        // The first-phase CLI embeds the formal Host. Exiting immediately after an Accepted
        // response would stop that Host, which deliberately persists a cancellation request for
        // active work. Keep this process as the owner until the durable Operation reaches a
        // terminal state; a separate CLI or Workbench can still observe the same Operation ID.
        while (true)
        {
            var operation = await _application.GetOperationAsync(
                new(accepted.Value.OperationId), cancellationToken).ConfigureAwait(false);
            if (operation.Value is null || operation.Value.State is
                DerivationState.Succeeded or DerivationState.Failed or DerivationState.Canceled)
            {
                return CliExecution.From(operation);
            }
            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<CliExecution> CancelDerivationAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var operationId = ParseOperationId(args.Take("operation id"));
        var actor = args.RequiredOption("--actor");
        var key = args.RequiredOption("--idempotency");
        args.Finish();
        return CliExecution.From(await _application.CancelDerivationAsync(
            Command(new CancelDerivationCommand(operationId), actor, key), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> GetDerivationAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var id = ParseOperationId(args.Take("operation id"));
        args.Finish();
        return CliExecution.From(await _application.GetOperationAsync(new(id), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> ListDerivationsAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var stateText = args.Option("--state");
        var cursor = args.Option("--cursor");
        var pageSize = args.IntOption("--page-size", 64);
        args.Finish();
        if (pageSize <= 0) throw new CliUsageException("Page size must be positive.");
        DerivationState? state = stateText is null ? null : ParseDerivationState(stateText);
        return CliExecution.From(await _application.ListDerivationOperationsAsync(
            new(state, cursor, pageSize), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> GetEventsAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var kind = args.Take("operation kind") switch
        {
            "derivation" => OperationKind.Derivation,
            "publish" => OperationKind.Publish,
            "export" => OperationKind.Export,
            var value => throw new CliUsageException($"Unknown operation kind '{value}'.")
        };
        var id = args.Take("operation id");
        var after = args.LongOption("--after", 0);
        var pageSize = args.IntOption("--page-size", 100);
        args.Finish();
        if (after < 0 || pageSize <= 0) throw new CliUsageException("Event paging values are out of range.");
        return CliExecution.From(await _application.GetOperationEventsAsync(
            new(kind, id, after, pageSize), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> GetRecordAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var id = new BuildRecordId(args.Take("build record id"));
        args.Finish();
        return CliExecution.From(await _application.GetBuildRecordAsync(new(id), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> GetPlanViewAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var id = new BuildRecordId(args.Take("build record id"));
        args.Finish();
        return CliExecution.From(await _application.GetResolvedPlanViewAsync(new(id), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> LookupProvenanceAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var locator = args.Take("provenance locator");
        args.Finish();
        return CliExecution.From(await _application.LookupProvenanceAsync(new(locator), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> ListArtifactsAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var operationId = ParseOperationId(args.Take("operation id"));
        var stageText = args.Option("--stage");
        var cursor = args.Option("--cursor");
        args.Finish();
        DerivationStage? stage = stageText is null ? null : ParseStage(stageText);
        return CliExecution.From(await _application.ListOperationArtifactsAsync(
            new(operationId, stage, cursor), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> GetCandidateAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var id = new CandidateId(args.Take("candidate id"));
        args.Finish();
        return CliExecution.From(await _application.GetCandidateAsync(new(id), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> PreviewManifestAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var id = new CandidateId(args.Take("candidate id"));
        args.Finish();
        return CliExecution.From(await _application.PreviewManifestAsync(new(id), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> PublishAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var id = new CandidateId(args.Take("candidate id"));
        var releaseKey = args.Take("release key");
        var actor = args.RequiredOption("--actor");
        var key = args.RequiredOption("--idempotency");
        args.Finish();
        return CliExecution.From(await _application.PublishCandidateAsync(
            Command(new PublishCandidateCommand(id, releaseKey), actor, key), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> GetPublishAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var id = ParsePublishOperationId(args.Take("publish operation id"));
        args.Finish();
        return CliExecution.From(await _application.GetPublishOperationAsync(new(id), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> ListPublishesAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var publication = args.Option("--publication");
        var candidate = args.Option("--candidate");
        var release = args.Option("--release");
        var stateText = args.Option("--state");
        var cursor = args.Option("--cursor");
        var pageSize = args.IntOption("--page-size", 64);
        args.Finish();
        if (pageSize <= 0) throw new CliUsageException("Page size must be positive.");
        return CliExecution.From(await _application.ListPublishOperationsAsync(new(
            publication is null ? null : new PublicationId(publication),
            candidate is null ? null : new CandidateId(candidate),
            release,
            stateText is null ? null : ParsePublishState(stateText),
            cursor,
            pageSize), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> GetReleaseCapabilitiesAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var snapshot = args.RequiredOption("--catalog-snapshot");
        var identity = new AssetIdentity(
            "platform-release",
            args.Take("release id"),
            args.Take("release version"),
            ParseDigest(args.Take("release digest")));
        args.Finish();
        return CliExecution.From(await _application.GetReleaseCapabilityIndexAsync(
            new(snapshot, identity), cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<CliExecution> ExportDistributionAsync(CommandArguments args, CancellationToken cancellationToken)
    {
        var releaseKey = args.Take("release key");
        var expectedCandidateId = new CandidateId(args.RequiredOption("--candidate"));
        var destination = args.RequiredOption("--destination");
        var actor = args.RequiredOption("--actor");
        var key = args.RequiredOption("--idempotency");
        args.Finish();
        return CliExecution.From(await _application.ExportDistributionAsync(
            Command(new ExportDistributionCommand(releaseKey, expectedCandidateId, destination), actor, key),
            cancellationToken).ConfigureAwait(false));
    }

    private static CommandEnvelope<T> Command<T>(T command, string actor, string idempotencyKey) => new(
        "cli-request-" + Guid.NewGuid().ToString("N"), actor, DateTimeOffset.UtcNow, command, IdempotencyKey: idempotencyKey);

    private static DerivationState ParseDerivationState(string value) => value switch
    {
        "initializing" => DerivationState.Initializing,
        "queued" => DerivationState.Queued,
        "running" => DerivationState.Running,
        "cancel_requested" => DerivationState.CancelRequested,
        "succeeded" => DerivationState.Succeeded,
        "failed" => DerivationState.Failed,
        "canceled" => DerivationState.Canceled,
        _ => throw new CliUsageException($"Unknown derivation state '{value}'.")
    };

    private static PublishState ParsePublishState(string value) => value switch
    {
        "initializing" => PublishState.Initializing,
        "validating" => PublishState.Validating,
        "committing" => PublishState.Committing,
        "succeeded" => PublishState.Succeeded,
        "failed" => PublishState.Failed,
        _ => throw new CliUsageException($"Unknown publish state '{value}'.")
    };

    private static async ValueTask<ReadOnlyMemory<byte>> ReadFileAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new CliUsageException($"Cannot read input file '{path}': {exception.Message}");
        }
    }

    private static Sha256Digest ParseDigest(string value)
    {
        if (!value.StartsWith("sha256:", StringComparison.Ordinal))
        {
            throw new CliUsageException("Digest values must use the sha256: prefix.");
        }
        try { return new Sha256Digest(value); }
        catch (ArgumentException exception) { throw new CliUsageException(exception.Message); }
    }

    private static OperationId ParseOperationId(string value)
    {
        if (!value.StartsWith("op-", StringComparison.Ordinal) || !Guid.TryParse(value[3..], out var id))
            throw new CliUsageException($"'{value}' is not an op- identifier.");
        return new OperationId(id);
    }

    private static PublishOperationId ParsePublishOperationId(string value)
    {
        if (!value.StartsWith("pubop-", StringComparison.Ordinal) || !Guid.TryParse(value[6..], out var id))
            throw new CliUsageException($"'{value}' is not a pubop- identifier.");
        return new PublishOperationId(id);
    }

    private static DerivationStage ParseStage(string value) => value switch
    {
        "initialize" => DerivationStage.Initialize,
        "validate" => DerivationStage.Validate,
        "resolve" => DerivationStage.Resolve,
        "materialize" => DerivationStage.Materialize,
        "build" => DerivationStage.Build,
        "conformance" => DerivationStage.Conformance,
        "package" => DerivationStage.Package,
        "seal_candidate" => DerivationStage.SealCandidate,
        "finalize_record" => DerivationStage.FinalizeRecord,
        _ => throw new CliUsageException($"Unknown derivation stage '{value}'.")
    };
}

internal sealed class CommandArguments(IReadOnlyList<string> values)
{
    private readonly List<string> _values = [.. values];

    public string Take(string description)
    {
        if (_values.Count == 0 || _values[0].StartsWith("--", StringComparison.Ordinal))
            throw new CliUsageException($"Missing {description}.");
        var value = _values[0];
        _values.RemoveAt(0);
        return value;
    }

    public DefinitionIdentity DefinitionIdentity() => new(Take("product id"), Take("product version"));

    public string RequiredOption(string name) => Option(name) ?? throw new CliUsageException($"Option {name} is required.");

    public string? Option(string name, bool finish = false)
    {
        var matches = _values.Select((value, index) => (value, index))
            .Where(item => string.Equals(item.value, name, StringComparison.Ordinal)).ToArray();
        if (matches.Length > 1) throw new CliUsageException($"Option {name} may be supplied only once.");
        if (matches.Length == 0)
        {
            if (finish) Finish();
            return null;
        }
        var index = matches[0].index;
        if (index + 1 >= _values.Count || _values[index + 1].StartsWith("--", StringComparison.Ordinal))
            throw new CliUsageException($"Option {name} requires a value.");
        var value = _values[index + 1];
        _values.RemoveRange(index, 2);
        if (finish) Finish();
        return value;
    }

    public int IntOption(string name, int fallback)
    {
        var text = Option(name);
        return text is null ? fallback : int.TryParse(text, out var value)
            ? value : throw new CliUsageException($"Option {name} must be an integer.");
    }

    public long LongOption(string name, long fallback)
    {
        var text = Option(name);
        return text is null ? fallback : long.TryParse(text, out var value)
            ? value : throw new CliUsageException($"Option {name} must be an integer.");
    }

    public void Finish()
    {
        if (_values.Count > 0) throw new CliUsageException("Unexpected argument(s): " + string.Join(' ', _values));
    }
}
