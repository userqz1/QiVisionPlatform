using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Contracts.Application;

/// <summary>
/// Typed read-only projection of a Build Record (DR-PEP-009). Parsing responsibility belongs to
/// F-PROVENANCE / the Application adapter: frontends never see the Record Store envelope and never
/// parse private JSON. A corrupted draft or a finalized Record whose hash does not verify fails
/// closed — no partial facts are returned.
/// </summary>
public enum BuildRecordViewState
{
    Draft,
    Finalized
}

public sealed record BuildRecordDerivationView(
    string ProductId,
    string ProductVersion,
    Sha256Digest DefinitionSemanticDigest,
    Sha256Digest DefinitionSourceRevision,
    string Target,
    string Actor,
    DateTimeOffset StartedUtc);

public sealed record BuildRecordPlanView(
    string PlanProjection,
    string VariantId,
    Sha256Digest PlanDigest,
    string PlanBlobRef);

public sealed record BuildRecordExecutionView(string ExecutionId, string ProcessIdentity);

public sealed record BuildRecordStageView(string Stage, string Outcome, string FinishedUtc);

public sealed record BuildRecordOutputView(string Path, Sha256Digest Hash, string Source);

public sealed record BuildRecordCandidateView(
    CandidateId CandidateId,
    DistributionId DistributionId,
    Sha256Digest UnsignedManifestDigest,
    Sha256Digest PayloadManifestDigest,
    DateTimeOffset SealedUtc);

public sealed record BuildRecordFailureView(string Code, string Stage, string Message, bool PlanCreated);

public sealed record BuildRecordCancellationView(string Code, string Stage, bool PlanCreated, bool ExecutorExitConfirmed);

public sealed record BuildRecordView(
    BuildRecordId BuildRecordId,
    BuildRecordViewState State,
    string? Outcome,
    Sha256Digest? RecordHash,
    DateTimeOffset? FinalizedUtc,
    BuildRecordDerivationView? Derivation,
    BuildRecordPlanView? Plan,
    BuildRecordExecutionView? Execution,
    IReadOnlyList<BuildRecordStageView> Stages,
    IReadOnlyList<BuildRecordOutputView> Outputs,
    BuildRecordCandidateView? Candidate,
    BuildRecordFailureView? Failure,
    BuildRecordCancellationView? Cancellation);
