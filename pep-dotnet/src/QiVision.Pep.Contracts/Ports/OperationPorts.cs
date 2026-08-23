using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Contracts.Ports;

public interface IOperationStore
{
    ValueTask<bool> CreateIfAbsentAsync(DerivationOperationSnapshot operation, CancellationToken cancellationToken);
    ValueTask<Versioned<DerivationOperationSnapshot>?> GetAsync(OperationId operationId, CancellationToken cancellationToken);
    ValueTask<Page<Versioned<DerivationOperationSnapshot>>> ListAsync(
        string? cursor,
        int pageSize,
        CancellationToken cancellationToken);
    ValueTask<Page<Versioned<DerivationOperationSnapshot>>> ListNonTerminalAsync(
        string? cursor,
        int pageSize,
        CancellationToken cancellationToken);
    ValueTask<DerivationCancelRequestResult> RequestCancellationAsync(
        OperationId operationId,
        EventId eventId,
        DateTimeOffset requestedUtc,
        CancellationToken cancellationToken);
    ValueTask<bool> CompareExchangeWithOutboxAsync(
        OperationId operationId,
        long expectedVersion,
        DerivationOperationSnapshot replacement,
        OutboxEvent outboxEvent,
        OwnerFence? ownerFence,
        CancellationToken cancellationToken);
    ValueTask<OwnerLeaseObservation?> GetOwnerAsync(OperationId operationId, CancellationToken cancellationToken);
    ValueTask<OwnerLease?> TryAcquireOwnerAsync(OperationId operationId, string ownerIdentity, CancellationToken cancellationToken);
    ValueTask<OwnerLease?> TryTakeoverExpiredOwnerAsync(
        OperationId operationId,
        long expectedOwnerEpoch,
        string newOwnerIdentity,
        RecoveryAttestation attestation,
        CancellationToken cancellationToken);
    ValueTask<OwnerLeaseChangeResult> RenewOwnerAsync(OperationId operationId, OwnerFence ownerFence, CancellationToken cancellationToken);
    ValueTask<OwnerLeaseChangeResult> ReleaseOwnerAsync(OperationId operationId, OwnerFence ownerFence, CancellationToken cancellationToken);
    ValueTask<IReadOnlyList<OutboxEvent>> ReadPendingOutboxAsync(OperationId operationId, CancellationToken cancellationToken);
    ValueTask<bool> AcknowledgeOutboxAsync(OperationId operationId, EventId eventId, CancellationToken cancellationToken);
}

public interface IPublishOperationStore
{
    ValueTask<bool> CreateIfAbsentAsync(PublishOperationSnapshot operation, CancellationToken cancellationToken);
    ValueTask<Versioned<PublishOperationSnapshot>?> GetAsync(PublishOperationId operationId, CancellationToken cancellationToken);
    ValueTask<Page<Versioned<PublishOperationSnapshot>>> ListAsync(
        string? cursor,
        int pageSize,
        CancellationToken cancellationToken);
    ValueTask<Page<Versioned<PublishOperationSnapshot>>> ListNonTerminalAsync(
        string? cursor,
        int pageSize,
        CancellationToken cancellationToken);
    ValueTask<bool> CompareExchangeWithOutboxAsync(
        PublishOperationId operationId,
        long expectedVersion,
        PublishOperationSnapshot replacement,
        OutboxEvent outboxEvent,
        CancellationToken cancellationToken);
    ValueTask<IReadOnlyList<OutboxEvent>> ReadPendingOutboxAsync(PublishOperationId operationId, CancellationToken cancellationToken);
    ValueTask<bool> AcknowledgeOutboxAsync(PublishOperationId operationId, EventId eventId, CancellationToken cancellationToken);
}

public interface IIdempotencyStore
{
    ValueTask<IdempotencyBeginResult> BeginAsync(IdempotencyEntry pendingEntry, CancellationToken cancellationToken);
    ValueTask<IdempotencyEntry?> GetAsync(OperationKind operationKind, string key, CancellationToken cancellationToken);
    ValueTask<bool> CompleteAsync(OperationKind operationKind, string key, string requestDigest, string finalResponseJson, CancellationToken cancellationToken);
}

public interface IEventStore
{
    ValueTask<bool> AppendIfAbsentAsync(OperationEvent operationEvent, CancellationToken cancellationToken);
    ValueTask<Page<OperationEvent>> ReadAfterAsync(
        OperationKind operationKind,
        string operationId,
        long afterSequence,
        int pageSize,
        CancellationToken cancellationToken);
}
