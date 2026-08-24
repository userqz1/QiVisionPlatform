using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.ControlledBuild;
using QiVision.Pep.Deployment;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Application;

/// <summary>
/// Explicit configuration for the sole production Forge Host (DR-PEP-009 / PEP4-A).
///
/// Every operational value — root path, owner identity, concurrency, execution polling, recovery
/// paging, signal queue capacity, lease durations and shutdown grace — is supplied and validated
/// here by the hosting process. None of these values is frozen into a public contract: this type
/// deliberately has no parameterless construction and no baked-in defaults.
/// </summary>
public sealed record ForgeHostOptions
{
    public ForgeHostOptions(
        string rootPath,
        string ownerIdentity,
        int maxConcurrency,
        int signalQueueCapacity,
        TimeSpan executionPollInterval,
        int recoveryPageSize,
        TimeSpan ownerLeaseDuration,
        TimeSpan releaseWriterLeaseDuration,
        TimeSpan cooperativeCancelWindow,
        TimeSpan shutdownGracePeriod)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerIdentity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxConcurrency);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(signalQueueCapacity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(recoveryPageSize);
        ThrowIfNotPositive(executionPollInterval, nameof(executionPollInterval));
        ThrowIfNotPositive(ownerLeaseDuration, nameof(ownerLeaseDuration));
        ThrowIfNotPositive(releaseWriterLeaseDuration, nameof(releaseWriterLeaseDuration));
        ThrowIfNotPositive(cooperativeCancelWindow, nameof(cooperativeCancelWindow));
        ThrowIfNotPositive(shutdownGracePeriod, nameof(shutdownGracePeriod));
        RootPath = rootPath;
        OwnerIdentity = ownerIdentity;
        MaxConcurrency = maxConcurrency;
        SignalQueueCapacity = signalQueueCapacity;
        ExecutionPollInterval = executionPollInterval;
        RecoveryPageSize = recoveryPageSize;
        OwnerLeaseDuration = ownerLeaseDuration;
        ReleaseWriterLeaseDuration = releaseWriterLeaseDuration;
        CooperativeCancelWindow = cooperativeCancelWindow;
        ShutdownGracePeriod = shutdownGracePeriod;
    }

    public string RootPath { get; }
    public string OwnerIdentity { get; }
    public int MaxConcurrency { get; }
    public int SignalQueueCapacity { get; }
    public TimeSpan ExecutionPollInterval { get; }
    public int RecoveryPageSize { get; }
    public TimeSpan OwnerLeaseDuration { get; }
    public TimeSpan ReleaseWriterLeaseDuration { get; }
    public TimeSpan CooperativeCancelWindow { get; }
    public TimeSpan ShutdownGracePeriod { get; }

    /// <summary>Optional clock override for deterministic hosting/tests; null uses system UTC.</summary>
    public IUtcClock? Clock { get; init; }

    /// <summary>Optional diagnostics sink for per-operation background failures.</summary>
    public Action<OperationId, Exception>? DerivationFailureObserver { get; init; }

    /// <summary>Optional diagnostics sink for startup/on-demand recovery scan failures.</summary>
    public Action<Exception>? RecoveryFailureObserver { get; init; }

    /// <summary>
    /// Optional acceptance-only Distribution envelope provider. Null preserves the internal-pilot
    /// export profile. The provider may call external signers but must not make trust decisions.
    /// </summary>
    public IDistributionSignatureEnvelopeProvider? DistributionSignatureEnvelopeProvider { get; init; }

    /// <summary>
    /// Optional approved Build Input/Profile binding and fixed Adapter. Null preserves the
    /// internal-pilot fixture executor; a value selects qivision.build-execution-request/v2.
    /// Definition, CLI and Workbench never receive an executable, argument or host path.
    /// </summary>
    public ControlledBuildHostConfiguration? ControlledBuild { get; init; }

    private static void ThrowIfNotPositive(TimeSpan value, string name)
    {
        if (value <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(name, value, "Host durations must be positive.");
        }
    }
}
