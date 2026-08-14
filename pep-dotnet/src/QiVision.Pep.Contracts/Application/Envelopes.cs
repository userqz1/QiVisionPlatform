using QiVision.Pep.Contracts.Errors;

namespace QiVision.Pep.Contracts.Application;

public sealed record CommandEnvelope<TCommand>(
    string RequestId,
    string Actor,
    DateTimeOffset RequestedUtc,
    TCommand Command,
    string? ExpectedRevision = null,
    string? IdempotencyKey = null);

public enum ResponseDisposition
{
    Accepted,
    Completed,
    Rejected
}

public sealed record ResponseEnvelope<T>(
    ResponseDisposition Disposition,
    T? Value,
    PepError? Error)
{
    public static ResponseEnvelope<T> Accepted(T value) =>
        new(ResponseDisposition.Accepted, value, null);

    public static ResponseEnvelope<T> Completed(T value) =>
        new(ResponseDisposition.Completed, value, null);

    public static ResponseEnvelope<T> Rejected(PepError error) =>
        new(ResponseDisposition.Rejected, default, error);
}

public sealed record Page<T>(IReadOnlyList<T> Items, string? NextCursor);

public sealed record Versioned<T>(T Value, long Version);
