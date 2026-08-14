using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Contracts.Application;

public enum OperationKind
{
    Derivation,
    Publish
}

public sealed record OperationEvent(
    EventId EventId,
    OperationKind OperationKind,
    string OperationId,
    long Sequence,
    string EventType,
    DateTimeOffset OccurredUtc,
    DerivationStage? Stage,
    string? State,
    int? Progress,
    string? Message,
    IReadOnlyList<ArtifactRef> ArtifactRefs,
    PepError? Error);

public sealed record OutboxEvent(OperationEvent Payload)
{
    public EventId EventId => Payload.EventId;
    public OperationKind OperationKind => Payload.OperationKind;
    public string OperationId => Payload.OperationId;
    public long Sequence => Payload.Sequence;
}

public sealed record DerivationOperationSnapshot(
    OperationId OperationId,
    BuildRecordId BuildRecordId,
    DerivationState State,
    DerivationStage Stage,
    string RequestDigest,
    bool CancelRequested,
    long NextEventSequence,
    DateTimeOffset UpdatedUtc);

public sealed record PublishOperationSnapshot(
    PublishOperationId OperationId,
    PublicationId PublicationId,
    PublishState State,
    CandidateId CandidateId,
    string ReleaseKey,
    string RequestDigest,
    long NextEventSequence,
    DateTimeOffset UpdatedUtc,
    PublicationBinding? CommittedBinding = null);

public sealed record CandidateSnapshot(
    CandidateId CandidateId,
    DistributionId DistributionId,
    CandidateStorageState StorageState,
    BuildRecordId BuildRecordId,
    Sha256Digest UnsignedManifestDigest,
    Sha256Digest PayloadManifestDigest,
    DateTimeOffset SealedUtc);

public sealed record PublicationBinding(
    string ReleaseKey,
    CandidateId CandidateId,
    DistributionId DistributionId,
    PublicationId PublicationId,
    DateTimeOffset PublishedUtc,
    long BindingVersion);

public sealed record PublicationBindingRequest(
    string ReleaseKey,
    CandidateId CandidateId,
    DistributionId DistributionId,
    PublicationId PublicationId);

public sealed record PublicationReceipt(
    string ReleaseKey,
    CandidateId CandidateId,
    DistributionId DistributionId,
    PublicationId PublicationId,
    DateTimeOffset PublishedUtc,
    long BindingVersion)
{
    public static PublicationReceipt FromBinding(PublicationBinding binding) =>
        new(
            binding.ReleaseKey,
            binding.CandidateId,
            binding.DistributionId,
            binding.PublicationId,
            binding.PublishedUtc,
            binding.BindingVersion);
}

public sealed record OwnerLease(
    string OwnerIdentity,
    string LeaseToken,
    DateTimeOffset ExpiresUtc,
    long Epoch);

public sealed record OwnerFence(string LeaseToken, long Epoch)
{
    public static OwnerFence FromLease(OwnerLease lease) => new(lease.LeaseToken, lease.Epoch);
}

public sealed record OwnerLeaseObservation(
    string OwnerIdentity,
    DateTimeOffset ExpiresUtc,
    long Epoch);

public enum OwnerLeaseChangeOutcome
{
    Succeeded,
    OperationNotFound,
    NoOwner,
    FenceMismatch,
    LeaseExpired
}

public sealed record OwnerLeaseChangeResult(
    OwnerLeaseChangeOutcome Outcome,
    OwnerLease? Lease = null);

public abstract record RecoveryAttestation
{
    protected RecoveryAttestation(long observedOperationVersion)
    {
        if (observedOperationVersion < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(observedOperationVersion));
        }

        ObservedOperationVersion = observedOperationVersion;
    }

    public long ObservedOperationVersion { get; }
}

public sealed record PreBuildNoExecutorAttestation : RecoveryAttestation
{
    public PreBuildNoExecutorAttestation(long observedOperationVersion)
        : base(observedOperationVersion)
    {
    }
}

public sealed record ExecutorConfirmedExitedAttestation : RecoveryAttestation
{
    public ExecutorConfirmedExitedAttestation(
        long observedOperationVersion,
        BuildExecutionHandle execution,
        DateTimeOffset confirmedUtc,
        string evidenceRef)
        : base(observedOperationVersion)
    {
        ArgumentNullException.ThrowIfNull(execution);
        ArgumentException.ThrowIfNullOrWhiteSpace(execution.ExecutionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(execution.ProcessIdentity);
        ArgumentException.ThrowIfNullOrWhiteSpace(evidenceRef);

        Execution = execution;
        ConfirmedUtc = confirmedUtc;
        EvidenceRef = evidenceRef;
    }

    public BuildExecutionHandle Execution { get; }
    public DateTimeOffset ConfirmedUtc { get; }
    public string EvidenceRef { get; }
}

public sealed record BuildExecutionHandle(string ExecutionId, string ProcessIdentity);

public sealed record BuildExecutionResult(
    int ExitCode,
    ArtifactRef? StandardOutput,
    ArtifactRef? StandardError,
    IReadOnlyList<ArtifactRef> Outputs);

public enum ConformanceOutcome
{
    Pass,
    Fail,
    Skipped,
    NotApplicable
}

public sealed record ConformanceResult(
    string CheckId,
    string CheckVersion,
    ConformanceOutcome Outcome,
    string? Reason,
    IReadOnlyList<ArtifactRef> Evidence);

public sealed record SignatureResult(
    string Algorithm,
    string SignerKeyId,
    ReadOnlyMemory<byte> Signature,
    Sha256Digest InputDigest,
    bool IsTrusted,
    bool IsProduction);
