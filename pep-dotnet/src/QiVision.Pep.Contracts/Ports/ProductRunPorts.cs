using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Contracts.Ports;

public interface IProductRunPlanner
{
    ValueTask<ResolvedProductRunPlan> ResolveAsync(ProductRunResolutionRequest request, CancellationToken cancellationToken);
}

public interface IProductRunConfigurationProvider
{
    ValueTask<CanonicalDocument?> GetEngineeringKitAsync(string kitId, string version, CancellationToken cancellationToken);
    ValueTask<CanonicalDocument?> GetDevelopmentRunConfigurationAsync(
        string configurationId,
        DevelopmentRunConfigurationScope scope,
        CancellationToken cancellationToken);
}

public interface IProductRunSessionStore
{
    ValueTask<ProductRunSessionCreateResult> CreateIfAbsentAsync(
        string idempotencyKey,
        ProductRunSessionSnapshot initial,
        CancellationToken cancellationToken);
    ValueTask<Versioned<ProductRunSessionSnapshot>?> GetAsync(string sessionId, CancellationToken cancellationToken);
    ValueTask<OwnerLease?> TryAcquireOwnerAsync(string sessionId, string ownerIdentity, CancellationToken cancellationToken);
    ValueTask<OwnerLeaseObservation?> GetOwnerAsync(string sessionId, CancellationToken cancellationToken);
    ValueTask<OwnerLease?> TryTakeoverExpiredOwnerAsync(
        string sessionId,
        string newOwnerIdentity,
        ProductRunAbsenceAttestation attestation,
        CancellationToken cancellationToken);
    ValueTask<OwnerLeaseChangeResult> RenewOwnerAsync(string sessionId, OwnerFence fence, CancellationToken cancellationToken);
    ValueTask<OwnerLeaseChangeResult> ReleaseOwnerAsync(string sessionId, OwnerFence fence, CancellationToken cancellationToken);
    ValueTask<ProductRunStopRequestResult> RequestStopAsync(
        string sessionId,
        string requestId,
        string reasonId,
        DateTimeOffset requestedUtc,
        DateTimeOffset? deadlineHintUtc,
        CancellationToken cancellationToken);
    ValueTask<ProductRunSessionMutationResult> CompareExchangeWithOutboxAsync(
        string sessionId,
        long expectedVersion,
        OwnerFence fence,
        ProductRunSessionSnapshot replacement,
        ProductRunSessionEvent outboxEvent,
        CancellationToken cancellationToken);
    ValueTask<Page<ProductRunSessionSnapshot>> ListNonTerminalAsync(string? cursor, CancellationToken cancellationToken);
}
