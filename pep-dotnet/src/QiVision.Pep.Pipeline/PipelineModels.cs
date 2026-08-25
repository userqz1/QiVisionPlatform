using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Materializer;

namespace QiVision.Pep.Pipeline;

public enum DerivationRunOutcome
{
    Running,
    PendingOwner,
    AwaitingRecoveryEvidence,
    Succeeded,
    Failed,
    Canceled
}

public sealed record DerivationRunResult(
    DerivationRunOutcome Outcome,
    DerivationOperationSnapshot Operation,
    CandidateSnapshot? Candidate = null);

public sealed record DerivationPipelineOptions
{
    public DerivationPipelineOptions(
        TimeSpan executionPollInterval,
        int recoveryPageSize,
        BuildExecutionContractBinding? buildExecutionContract = null)
    {
        if (executionPollInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(executionPollInterval));
        }
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(recoveryPageSize);
        ExecutionPollInterval = executionPollInterval;
        RecoveryPageSize = recoveryPageSize;
        BuildExecutionContract = buildExecutionContract;
    }

    public TimeSpan ExecutionPollInterval { get; }
    public int RecoveryPageSize { get; }
    public BuildExecutionContractBinding? BuildExecutionContract { get; }
}

public sealed record BuildExecutionContractBinding
{
    public BuildExecutionContractBinding(
        Sha256Digest buildInputDigest,
        Sha256Digest buildProfileDigest,
        Sha256Digest expectedAdapterDigest,
        Sha256Digest expectedToolchainClosureDigest)
    {
        if (buildInputDigest == default || buildProfileDigest == default || expectedAdapterDigest == default || expectedToolchainClosureDigest == default)
        {
            throw new ArgumentException("Build Execution v2 binding requires non-default input, profile, Adapter and toolchain closure digests.");
        }
        BuildInputDigest = buildInputDigest;
        BuildProfileDigest = buildProfileDigest;
        ExpectedAdapterDigest = expectedAdapterDigest;
        ExpectedToolchainClosureDigest = expectedToolchainClosureDigest;
    }
    public Sha256Digest BuildInputDigest { get; }
    public Sha256Digest BuildProfileDigest { get; }
    public Sha256Digest ExpectedAdapterDigest { get; }
    public Sha256Digest ExpectedToolchainClosureDigest { get; }
}

public sealed record DerivationBackgroundOptions
{
    public DerivationBackgroundOptions(int capacity, int maxConcurrency, TimeSpan shutdownGracePeriod)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxConcurrency);
        if (shutdownGracePeriod <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(shutdownGracePeriod));
        }
        Capacity = capacity;
        MaxConcurrency = maxConcurrency;
        ShutdownGracePeriod = shutdownGracePeriod;
    }

    public int Capacity { get; }
    public int MaxConcurrency { get; }
    public TimeSpan ShutdownGracePeriod { get; }
}

public sealed record DerivationIdentifierSource(
    Func<OperationId> NewOperationId,
    Func<EventId> NewEventId)
{
    public static DerivationIdentifierSource Random { get; } = new(OperationId.New, EventId.New);
}

public interface IMaterializationInputAdapter
{
    ValueTask<IReadOnlyList<VerifiedMaterializationAsset>> LoadAsync(
        CanonicalDocument planCore,
        CancellationToken cancellationToken);
}

public static class PipelineErrorCodes
{
    public const string InvalidRequest = "PEP.PIPELINE.INVALID_REQUEST";
    public const string IdempotencyConflict = "PEP.PIPELINE.IDEMPOTENCY_CONFLICT";
    public const string DefinitionChanged = "PEP.PIPELINE.DEFINITION_CHANGED";
    public const string ValidationFailed = "PEP.PIPELINE.VALIDATION_FAILED";
    public const string ResolutionFailed = "PEP.PIPELINE.RESOLUTION_FAILED";
    public const string MaterializationFailed = "PEP.PIPELINE.MATERIALIZATION_FAILED";
    public const string BuildFailed = "PEP.PIPELINE.BUILD_FAILED";
    public const string ConformanceFailed = "PEP.PIPELINE.CONFORMANCE_FAILED";
    public const string PackageFailed = "PEP.PIPELINE.PACKAGE_FAILED";
    public const string StoreConflict = "PEP.PIPELINE.STORE_CONFLICT";
    public const string ProcessLost = "PEP.PIPELINE.PROCESS_LOST";
}

public sealed class PipelineException : InvalidOperationException
{
    public PipelineException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public PipelineException(string code, string message, Exception innerException)
        : base(message, innerException)
    {
        Code = code;
    }

    public string Code { get; }
}

internal sealed record PipelinePlan(
    string ProductId,
    string ProductVersion,
    string PlatformReleaseId,
    IReadOnlyList<string> Capabilities,
    IReadOnlyList<string> Extensions);

internal sealed record DerivationFact(
    string ProductId,
    string ProductVersion,
    Sha256Digest DefinitionSemanticDigest,
    Sha256Digest DefinitionSourceRevision,
    string Target,
    string Actor,
    DateTimeOffset StartedUtc,
    BuildExecutionContractBinding? BuildExecutionContract);
