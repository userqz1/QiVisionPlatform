namespace QiVision.Pep.WorkbenchUi.Core.Contracts;

// ---------------------------------------------------------------------------------------------
// SPIKE ISOLATION NOTICE
//
// The types in this file MIRROR the shape of the approved PEP Application Contract projection in
// pep-dotnet/src/QiVision.Pep.Contracts. They are re-declared here, not referenced, because this
// spike must not join the product build graph or take a ProjectReference on PEP-0/PEP-2 code
// (WI-PEP-WORKBENCH-UI-SPIKE-001 scope rule 7).
//
// They are intentionally a NARROW mirror:
//   * only the fields a UI surface can legitimately consume;
//   * digests are opaque strings — the UI never recomputes or compares them semantically;
//   * no mutable domain state, no behaviour, no business rules.
//
// The real Workbench replaces this file with a ProjectReference to QiVision.Pep.Contracts plus an
// adapter. Everything downstream of IForgeGateway is written against these read-only shapes, so
// that substitution is mechanical. Where the real contract and the UI's needs diverge, the
// divergence is recorded as an architecture gap in the component-system document, NOT patched
// here by inventing fields.
// ---------------------------------------------------------------------------------------------

/// <summary>Mirror of <c>PepErrorCategory</c>. Values and spelling are contract-stable.</summary>
public enum ForgeErrorCategory
{
    Validation,
    Conflict,
    Concurrency,
    NotFound,
    Integrity,
    Execution,
    Canceled,
    Publication,
    Internal
}

/// <summary>Mirror of <c>PepRetryability</c>.</summary>
public enum ForgeRetryability
{
    Never,
    SameRequest,
    NewOperation,
    AfterExternalChange
}

/// <summary>Mirror of <c>PepError</c> (Application Contract §3.3).</summary>
public sealed record ForgeError(
    string Code,
    ForgeErrorCategory Category,
    string OwnerModule,
    string RuleId,
    string Message,
    ForgeRetryability Retryability,
    IReadOnlyList<string> EvidenceRefs,
    string? Location = null);

/// <summary>Mirror of <c>ResponseDisposition</c> (Application Contract §3.2).</summary>
public enum ForgeDisposition
{
    Accepted,
    Completed,
    Rejected
}

/// <summary>Mirror of <c>ResponseEnvelope&lt;T&gt;</c>.</summary>
public sealed record ForgeResponse<T>(ForgeDisposition Disposition, T? Value, ForgeError? Error)
{
    public static ForgeResponse<T> Accepted(T value) => new(ForgeDisposition.Accepted, value, null);

    public static ForgeResponse<T> Completed(T value) => new(ForgeDisposition.Completed, value, null);

    public static ForgeResponse<T> Rejected(ForgeError error) => new(ForgeDisposition.Rejected, default, error);

    public bool IsRejected => Disposition == ForgeDisposition.Rejected;
}

/// <summary>Mirror of <c>Page&lt;T&gt;</c>. Cursor paging is opaque to the UI.</summary>
public sealed record ForgePage<T>(IReadOnlyList<T> Items, string? NextCursor);

/// <summary>Mirror of <c>DerivationState</c> (Application Contract §5.1).</summary>
public enum DerivationState
{
    Initializing,
    Queued,
    Running,
    CancelRequested,
    Succeeded,
    Failed,
    Canceled
}

/// <summary>
/// Mirror of <c>DerivationStage</c> (Application Contract §5.2). NINE stages.
/// The Workbench wireframe in QiVision_PEP_产品功能与Workbench设计_v0.1 §5 shows SEVEN rows.
/// The spike keeps all nine and applies an explicit, approvable display grouping — see
/// <c>PipelineStageMap</c>. It does not silently drop contract stages.
/// </summary>
public enum DerivationStage
{
    Initialize,
    Validate,
    Resolve,
    Materialize,
    Build,
    Conformance,
    Package,
    SealCandidate,
    FinalizeRecord
}

/// <summary>Mirror of <c>CandidateStorageState</c> (Application Contract §5.3).</summary>
public enum CandidateStorageState
{
    Staging,
    Sealed,
    Quarantined
}

/// <summary>Mirror of <c>PublishState</c> (Application Contract §5.4).</summary>
public enum PublishState
{
    Initializing,
    Validating,
    Committing,
    Succeeded,
    Failed
}

/// <summary>Mirror of <c>ConformanceOutcome</c>.</summary>
public enum ConformanceOutcome
{
    Pass,
    Fail,
    Skipped,
    NotApplicable
}

/// <summary>Mirror of <c>OperationEvent</c> (Application Contract §6).</summary>
public sealed record ForgeOperationEvent(
    string EventId,
    string OperationId,
    long Sequence,
    string EventType,
    DateTimeOffset OccurredUtc,
    DerivationStage? Stage,
    string? State,
    int? Progress,
    string? Message,
    IReadOnlyList<ForgeArtifactRef> ArtifactRefs,
    ForgeError? Error);

/// <summary>Mirror of <c>ArtifactRef</c>. A managed reference — never a bare temp path.</summary>
public sealed record ForgeArtifactRef(string ArtifactId, string MediaType, string Digest);

/// <summary>Mirror of <c>DerivationOperationSnapshot</c>.</summary>
public sealed record ForgeDerivationSnapshot(
    string OperationId,
    string BuildRecordId,
    DerivationState State,
    DerivationStage Stage,
    string RequestDigest,
    bool CancelRequested,
    long NextEventSequence,
    DateTimeOffset UpdatedUtc);

/// <summary>Mirror of <c>DefinitionSummary</c>.</summary>
public sealed record ForgeDefinitionSummary(
    string ProductId,
    string ProductVersion,
    string DisplayName,
    string SemanticDigest,
    string SourceRevision);

/// <summary>Mirror of <c>ValidationFinding</c>. NOTE: the contract DTO carries no severity field.</summary>
public sealed record ForgeValidationFinding(string RuleId, string Location, string Message);

/// <summary>Mirror of <c>PublicationBinding</c>.</summary>
public sealed record ForgePublicationBinding(
    string ReleaseKey,
    string CandidateId,
    string DistributionId,
    string PublicationId,
    DateTimeOffset PublishedUtc,
    long BindingVersion);

/// <summary>Mirror of <c>CandidateSnapshot</c>.</summary>
public sealed record ForgeCandidateSnapshot(
    string CandidateId,
    string DistributionId,
    CandidateStorageState StorageState,
    string BuildRecordId,
    string UnsignedManifestDigest,
    string PayloadManifestDigest,
    DateTimeOffset SealedUtc);
