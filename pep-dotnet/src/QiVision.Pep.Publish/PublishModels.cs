using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Publish;

public sealed record PublishCandidateRequest(
    CandidateId CandidateId,
    string ReleaseKey,
    string IdempotencyKey,
    string WriterIdentity);

public enum PublishAttemptOutcome
{
    Succeeded,
    Failed,
    PendingWriter
}

public sealed record PublishAttemptResult(
    PublishAttemptOutcome Outcome,
    PublishOperationSnapshot Operation,
    PublicationReceipt? Receipt,
    string? ErrorCode,
    string? ErrorMessage);

public static class PublishErrorCodes
{
    public const string InvalidRequest = "PEP.PUBLISH.INVALID_REQUEST";
    public const string IdempotencyConflict = "PEP.PUBLISH.IDEMPOTENCY_CONFLICT";
    public const string CandidateUnavailable = "PEP.PUBLISH.CANDIDATE_UNAVAILABLE";
    public const string CandidateIntegrity = "PEP.PUBLISH.CANDIDATE_INTEGRITY";
    public const string RecordNotSucceeded = "PEP.PUBLISH.RECORD_NOT_SUCCEEDED";
    public const string RecordMismatch = "PEP.PUBLISH.RECORD_MISMATCH";
    public const string ReleaseConflict = "PEP.PUBLISH.RELEASE_CONFLICT";
    public const string WriterUnavailable = "PEP.PUBLISH.WRITER_UNAVAILABLE";
    public const string StoreConflict = "PEP.PUBLISH.STORE_CONFLICT";
}

public sealed class PublishException : InvalidOperationException
{
    public PublishException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}

public sealed record PublishIdentifierSource(
    Func<PublishOperationId> NewOperationId,
    Func<EventId> NewEventId)
{
    public static PublishIdentifierSource Random { get; } = new(
        PublishOperationId.New,
        EventId.New);
}
