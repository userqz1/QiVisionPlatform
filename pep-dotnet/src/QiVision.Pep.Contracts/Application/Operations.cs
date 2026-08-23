using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Contracts.Application;

public enum OperationKind
{
    Derivation,
    Publish,
    Export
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

public enum DerivationCancelRequestOutcome
{
    Requested,
    AlreadyRequested,
    SuccessCommitStarted,
    OperationNotFound,
    AlreadyTerminal
}

public sealed record DerivationCancelRequestResult
{
    public DerivationCancelRequestResult(
        DerivationCancelRequestOutcome outcome,
        Versioned<DerivationOperationSnapshot>? operation)
    {
        if (!Enum.IsDefined(outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown derivation cancellation outcome.");
        }

        if ((outcome == DerivationCancelRequestOutcome.OperationNotFound) != (operation is null))
        {
            throw new ArgumentException("Only OperationNotFound forbids an Operation snapshot.", nameof(operation));
        }

        Outcome = outcome;
        Operation = operation;
    }

    public DerivationCancelRequestOutcome Outcome { get; }
    public Versioned<DerivationOperationSnapshot>? Operation { get; }
}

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

public enum CandidateContentReadOutcome
{
    Available,
    NotFound,
    NotSealed,
    IntegrityFailure
}

public sealed record SealedCandidateContent
{
    public SealedCandidateContent(CandidateSnapshot snapshot, ReadOnlyMemory<byte> distributionBytes)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.StorageState != CandidateStorageState.Sealed)
        {
            throw new ArgumentException("Sealed Candidate content requires a sealed snapshot.", nameof(snapshot));
        }

        Snapshot = snapshot;
        DistributionBytes = distributionBytes.ToArray();
    }

    public CandidateSnapshot Snapshot { get; }
    public ReadOnlyMemory<byte> DistributionBytes { get; }
}

public sealed record CandidateContentReadResult
{
    public CandidateContentReadResult(
        CandidateContentReadOutcome outcome,
        SealedCandidateContent? content)
    {
        if (!Enum.IsDefined(outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown Candidate content outcome.");
        }

        if ((outcome == CandidateContentReadOutcome.Available) != (content is not null))
        {
            throw new ArgumentException("Available requires content; all failure outcomes forbid content.", nameof(content));
        }

        Outcome = outcome;
        Content = content;
    }

    public CandidateContentReadOutcome Outcome { get; }
    public SealedCandidateContent? Content { get; }
}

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

public enum ReleaseWriterLeaseChangeOutcome
{
    Succeeded,
    NoWriter,
    FenceMismatch,
    LeaseExpired
}

public sealed record ReleaseWriterLeaseChangeResult
{
    public ReleaseWriterLeaseChangeResult(
        ReleaseWriterLeaseChangeOutcome outcome,
        OwnerLease? lease = null)
    {
        if (!Enum.IsDefined(outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown Release writer lease outcome.");
        }

        if (outcome != ReleaseWriterLeaseChangeOutcome.Succeeded && lease is not null)
        {
            throw new ArgumentException("Failure outcomes forbid a lease.", nameof(lease));
        }

        Outcome = outcome;
        Lease = lease;
    }

    public ReleaseWriterLeaseChangeOutcome Outcome { get; }
    public OwnerLease? Lease { get; }
}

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

public sealed record BuildOutputRef
{
    public BuildOutputRef(CanonicalRelativePath relativePath, ArtifactRef artifact)
    {
        ArgumentNullException.ThrowIfNull(artifact);
        if (string.IsNullOrWhiteSpace(artifact.ArtifactId))
        {
            throw new ArgumentException("Build output artifact identity is required.", nameof(artifact));
        }
        if (string.IsNullOrWhiteSpace(artifact.MediaType))
        {
            throw new ArgumentException("Build output media type is required.", nameof(artifact));
        }

        RelativePath = relativePath;
        Artifact = artifact;
    }

    public CanonicalRelativePath RelativePath { get; }
    public ArtifactRef Artifact { get; }
}

public sealed record StagedArtifactContent
{
    public StagedArtifactContent(BuildOutputRef reference, ReadOnlyMemory<byte> bytes)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (reference.Artifact.Digest != Sha256Digest.Compute(bytes.Span))
        {
            throw new ArgumentException("Staged artifact bytes do not match the declared digest.", nameof(bytes));
        }

        Reference = reference;
        Bytes = bytes.ToArray();
    }

    public BuildOutputRef Reference { get; }
    public ReadOnlyMemory<byte> Bytes { get; }
}

public sealed record BuildExecutionResult(
    int ExitCode,
    ArtifactRef? StandardOutput,
    ArtifactRef? StandardError,
    IReadOnlyList<BuildOutputRef> Outputs);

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
