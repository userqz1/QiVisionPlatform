namespace QiVision.Pep.Contracts.Application;

public enum IdempotencyState
{
    Pending,
    Completed
}

public sealed record IdempotencyEntry(
    OperationKind OperationKind,
    string Key,
    string RequestDigest,
    IdempotencyState State,
    string OperationIdentity,
    string? FinalResponseJson);

public enum IdempotencyBeginStatus
{
    Created,
    ExistingSameRequest,
    Conflict
}

public sealed record IdempotencyBeginResult(
    IdempotencyBeginStatus Status,
    IdempotencyEntry Entry);
