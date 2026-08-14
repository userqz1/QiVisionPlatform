namespace QiVision.Pep.Contracts.Errors;

public enum PepErrorCategory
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

public enum PepRetryability
{
    Never,
    SameRequest,
    NewOperation,
    AfterExternalChange
}

public sealed record PepError(
    string Code,
    PepErrorCategory Category,
    string OwnerModule,
    string RuleId,
    string Message,
    PepRetryability Retryability,
    string? Location = null,
    IReadOnlyList<string>? EvidenceRefs = null);
