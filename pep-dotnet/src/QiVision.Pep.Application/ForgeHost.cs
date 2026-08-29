using System.Diagnostics;
using QiVision.Pep.Catalog;
using QiVision.Pep.Conformance;
using QiVision.Pep.ComponentCatalog;
using QiVision.Pep.CompositionResolver;
using QiVision.Pep.CompositionValidator;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.ControlledBuild;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Deployment;
using QiVision.Pep.Materializer;
using QiVision.Pep.MockBuildExecutor;
using QiVision.Pep.Package;
using QiVision.Pep.Pipeline;
using QiVision.Pep.Provenance;
using QiVision.Pep.Publish;
using QiVision.Pep.Resolver;
using QiVision.Pep.Storage;
using QiVision.Pep.Validator;

namespace QiVision.Pep.Application;

/// <summary>
/// The sole production Forge Host / composition root (DR-PEP-009 / PEP4-A).
///
/// It assembles the approved file-backed repositories and stores, the approved modules
/// (Validator, Resolver, Materializer, Provenance, Mock Build Executor, F-CONFORMANCE,
/// F-PACKAGE with the Mock Signer, F-PIPELINE, F-PUBLISH) and the single
/// <see cref="ForgeApplication"/> from one explicit <see cref="ForgeHostOptions"/>.
///
/// CLI and Workbench frontends compose exactly this Host. They never re-assemble modules, never
/// copy the PEP-3 integration harness, and only consume <see cref="Application"/>: the Host's
/// public surface deliberately exposes no Store, no F-* module and no staging layout.
///
/// Lifecycle: <see cref="StartAsync"/> launches the background processor, whose startup sequence
/// completes the durable non-terminal recovery scan before opening signal workers.
/// <see cref="StopAsync"/> requests cancellation and waits for the processor's bounded, persisted
/// shutdown. <see cref="DisposeAsync"/> is repeatable and additionally tears down Mock Executor
/// child process trees.
/// </summary>
public sealed class ForgeHost : IAsyncDisposable
{
    private readonly ForgeHostOptions _options;
    private readonly IBuildExecutor _executor;
    private readonly IAsyncDisposable _executorLifetime;
    private readonly DerivationCoordinator _coordinator;
    private readonly ForgeApplication _application;
    private readonly ForgeHealthReader _health;
    private readonly ForgeLocalRunManager _localRuns;
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    // The processor of the CURRENT started lifecycle (RV-PEP4A-P1-01). A processor's signal
    // channel completes permanently on shutdown, so every StartAsync creates a fresh instance and
    // the application's signal entry always targets this field. While the host is stopped it is
    // null: TrySignal reports false and the durable store stays the sole authority — the next
    // start's recovery scan picks up anything accepted in between.
    private volatile DerivationBackgroundProcessor? _processor;
    private CancellationTokenSource? _shutdown;
    private Task? _run;
    private bool _disposed;
    private int _lifecycleState;

    public ForgeHost(ForgeHostOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        var clock = options.Clock ?? SystemUtcClock.Instance;
        Func<DateTimeOffset> utcNow = () => clock.UtcNow;

        var definitions = new FileDefinitionRepository(Sub("definitions"));
        var assets = new FileAssetRepository(Sub("assets"));
        var operations = new FileOperationStore(Sub("operations"), utcNow, options.OwnerLeaseDuration);
        var plans = new FilePlanBlobStore(Sub("plans"));
        var planViews = new FileResolvedPlanViewMetadataStore(Sub("plan-views"));
        var staging = new FileStagingArtifactStore(Sub("staging"));
        var records = new FileRecordStore(Sub("records"));
        var candidates = new FileCandidateStore(Sub("candidates"));
        var idempotency = new FileIdempotencyStore(Sub("idempotency"));
        var events = new FileEventStore(Sub("events"));
        var publishOperations = new FilePublishOperationStore(Sub("publish-operations"));
        var releases = new FileReleaseRepository(Sub("releases"), utcNow, options.ReleaseWriterLeaseDuration);
        var productAssemblies = new FileProductAssemblyRepository(Sub("product-assemblies"));
        var productCatalog = new ProductComponentCatalog(assets);
        var productAssemblyValidator = new ProductAssemblyValidator(productCatalog);
        var productAssemblyResolver = new ProductAssemblyResolver(productCatalog, productAssemblyValidator);

        _health = new ForgeHealthReader(
            operations,
            publishOperations,
            new FileStorageHealthProbe(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["assets"] = Sub("assets"),
                ["candidates"] = Sub("candidates"),
                ["definitions"] = Sub("definitions"),
                ["events"] = Sub("events"),
                ["idempotency"] = Sub("idempotency"),
                ["operations"] = Sub("operations"),
                ["plan_views"] = Sub("plan-views"),
                ["plans"] = Sub("plans"),
                ["product_assemblies"] = Sub("product-assemblies"),
                ["publish_operations"] = Sub("publish-operations"),
                ["records"] = Sub("records"),
                ["releases"] = Sub("releases"),
                ["staging"] = Sub("staging")
            }),
            clock);
        _localRuns = new ForgeLocalRunManager(candidates, Sub("local-runs"));

        BuildExecutionContractBinding? buildBinding = null;
        if (options.ControlledBuild is { } controlled)
        {
            var executor = new ControlledBuildExecutor(
                controlled.ContractStore,
                controlled.Adapter,
                staging,
                controlled.WorkspaceRoot,
                options.CooperativeCancelWindow);
            _executor = executor;
            _executorLifetime = executor;
            buildBinding = new BuildExecutionContractBinding(
                controlled.BuildInputDigest,
                controlled.BuildProfileDigest,
                controlled.ExpectedAdapterDigest,
                controlled.ExpectedToolchainClosureDigest);
        }
        else
        {
            var executor = new FixedFixtureBuildExecutor(
                staging,
                new MockBuildExecutorOptions(options.CooperativeCancelWindow));
            _executor = executor;
            _executorLifetime = executor;
        }
        var provenance = new BuildRecordProvenance(records);
        _coordinator = new DerivationCoordinator(
            definitions,
            new ProductDefinitionValidator(assets),
            new ProductResolver(assets, new ClockTimeProvider(clock)),
            new CompositionMaterializer(),
            new CatalogMaterializationInputAdapter(assets),
            _executor,
            CreateFirstPhaseEvaluator(),
            new MockConformanceProvider(),
            new DistributionPackager(staging, new MockSha256Signer()),
            provenance,
            operations,
            plans,
            planViews,
            staging,
            candidates,
            idempotency,
            events,
            clock,
            new DerivationPipelineOptions(options.ExecutionPollInterval, options.RecoveryPageSize, buildBinding));
        var publisher = new CandidatePublisher(
            candidates,
            records,
            releases,
            publishOperations,
            idempotency,
            events,
            clock);
        _application = new ForgeApplication(
            definitions,
            assets,
            new ProductDefinitionValidator(assets),
            new ProductResolver(assets, new ClockTimeProvider(clock)),
            _coordinator,
            SignalCurrentProcessor,
            operations,
            events,
            provenance,
            plans,
            planViews,
            candidates,
            publisher,
            publishOperations,
            releases,
            idempotency,
            new FileDistributionExporter(options.DistributionSignatureEnvelopeProvider),
            productCatalog,
            productAssemblies,
            productAssemblyValidator,
            productAssemblyResolver);
    }

    /// <summary>The single public application entry point for every frontend.</summary>
    public IForgeApplication Application => _application;

    public async ValueTask StartAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_run is not null)
            {
                return;
            }
            // A processor's bounded signal channel completes permanently at shutdown, so each
            // started lifecycle gets a fresh processor (RV-PEP4A-P1-01). Its startup sequence
            // rescans the durable stores before opening workers, which also adopts any operation
            // accepted while the host was stopped.
            var processor = new DerivationBackgroundProcessor(
                _coordinator,
                _options.OwnerIdentity,
                new DerivationBackgroundOptions(
                    _options.SignalQueueCapacity,
                    _options.MaxConcurrency,
                    _options.ShutdownGracePeriod),
                _options.DerivationFailureObserver,
                _options.RecoveryFailureObserver);
            _shutdown = new CancellationTokenSource();
            _processor = processor;
            _run = processor.RunAsync(_shutdown.Token);
            Volatile.Write(ref _lifecycleState, 1);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async ValueTask StopAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_run is null)
            {
                return;
            }
            _processor = null;
            _shutdown!.Cancel();
            await _run.WaitAsync(cancellationToken).ConfigureAwait(false);
            _shutdown.Dispose();
            _shutdown = null;
            _run = null;
            Volatile.Write(ref _lifecycleState, _disposed ? 2 : 0);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    /// <summary>
    /// Runs one durable non-terminal recovery scan on the host's cadence. The module never invents
    /// a polling interval; when and how often to call this stays a hosting decision. Works whether
    /// or not the background processor is currently started.
    /// </summary>
    public async ValueTask RecoverNowAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _ = await _coordinator.RecoverNonTerminalAsync(_options.OwnerIdentity, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns a side-effect-free Host and durable-storage observation. This is deliberately a
    /// Host operation rather than a business operation on <see cref="IForgeApplication"/>:
    /// lifecycle state belongs to the composition root, not to Product derivation semantics.
    /// </summary>
    public ValueTask<ForgeHealthSnapshot> GetForgeHealthAsync(CancellationToken cancellationToken = default)
    {
        var lifecycle = Volatile.Read(ref _lifecycleState) switch
        {
            1 => ForgeHostLifecycle.Running,
            2 => ForgeHostLifecycle.Disposed,
            _ => ForgeHostLifecycle.Stopped
        };
        return _health.ReadAsync(lifecycle, cancellationToken);
    }

    /// <summary>
    /// Explicitly installs the versioned non-production Catalog used by the Workbench Alpha
    /// walkthrough. This never runs at startup, never overwrites an existing identity and does not
    /// create, derive or publish a Product Definition.
    /// </summary>
    public ValueTask<ForgeBundledSampleCatalogResult> InstallBundledSampleCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return ForgeBundledSampleCatalog.InstallAsync(
            new FileAssetRepository(Sub("assets")),
            cancellationToken);
    }

    /// <summary>
    /// Starts the approved first-phase child-product profile from an exact sealed Candidate.
    /// This Host administration surface does not publish, export, install or activate anything.
    /// </summary>
    public ValueTask<LocalRunSessionSnapshot> StartLocalRunAsync(
        CandidateId candidateId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _localRuns.StartAsync(candidateId, cancellationToken);
    }

    public ValueTask<LocalRunSessionSnapshot?> GetLocalRunAsync(
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _localRuns.GetAsync(sessionId, cancellationToken);
    }

    public ValueTask<LocalRunSessionSnapshot?> StopLocalRunAsync(
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _localRuns.StopAsync(sessionId, cancellationToken);
    }

    private bool SignalCurrentProcessor(OperationId operationId) =>
        _processor?.TrySignal(operationId) ?? false;

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        Volatile.Write(ref _lifecycleState, 2);
        try
        {
            await StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Disposal must complete even when the processor's shutdown wait faults; the durable
            // stores stay authoritative and the next start recovers any non-terminal work.
        }
        Volatile.Write(ref _lifecycleState, 2);
        await _localRuns.DisposeAsync().ConfigureAwait(false);
        await _executorLifetime.DisposeAsync().ConfigureAwait(false);
        _shutdown?.Dispose();
        _lifecycle.Dispose();
    }

    private string Sub(string name) => Path.Combine(_options.RootPath, name);

    // The first-phase check matrix is the approved PEP-3 conformance vocabulary; the provider
    // executing it is explicitly the Mock provider until a real product toolchain is approved.
    private static ConformanceEvaluator CreateFirstPhaseEvaluator() => new([
        new(MockConformanceProvider.ContractVectors, "1", ConformanceLayer.ContractVectors),
        new(MockConformanceProvider.ExtensionEnvelope, "1", ConformanceLayer.ExtensionEnvelope, requiresExtension: true),
        new(MockConformanceProvider.PayloadOwner, "1", ConformanceLayer.PayloadOwner),
        new(MockConformanceProvider.ProductSmoke, "1", ConformanceLayer.ProductSmoke)
    ]);

    private sealed class SystemUtcClock : IUtcClock
    {
        public static SystemUtcClock Instance { get; } = new();
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
        public long MonotonicTimestamp => Stopwatch.GetTimestamp();
    }

    private sealed class ClockTimeProvider(IUtcClock clock) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => clock.UtcNow;
    }
}
