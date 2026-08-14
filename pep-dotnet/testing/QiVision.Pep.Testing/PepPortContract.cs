using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;

namespace QiVision.Pep.Testing;

public static class PepPortContract
{
    public static async Task VerifyIdempotencyStoreAsync(IIdempotencyStore store, CancellationToken cancellationToken = default)
    {
        var entry = new IdempotencyEntry(OperationKind.Derivation, "contract-key", "digest-a", IdempotencyState.Pending, "op-original", null);
        var created = await store.BeginAsync(entry, cancellationToken);
        var replay = await store.BeginAsync(entry with { OperationIdentity = "op-replacement" }, cancellationToken);
        var conflict = await store.BeginAsync(entry with { RequestDigest = "digest-b" }, cancellationToken);
        if (created.Status != IdempotencyBeginStatus.Created ||
            replay.Status != IdempotencyBeginStatus.ExistingSameRequest ||
            replay.Entry.OperationIdentity != "op-original" ||
            conflict.Status != IdempotencyBeginStatus.Conflict)
        {
            throw new InvalidOperationException("IdempotencyStore violates begin/replay/conflict semantics.");
        }
    }

    public static async Task VerifyEventStoreAsync(IEventStore store, OperationEvent first, OperationEvent second, CancellationToken cancellationToken = default)
    {
        if (!await store.AppendIfAbsentAsync(first, cancellationToken) ||
            await store.AppendIfAbsentAsync(first, cancellationToken) ||
            !await store.AppendIfAbsentAsync(second, cancellationToken))
        {
            throw new InvalidOperationException("EventStore violates append-if-absent semantics.");
        }

        var page = await store.ReadAfterAsync(first.OperationKind, first.OperationId, first.Sequence, 10, cancellationToken);
        if (page.Items.Count != 1 || page.Items[0].EventId != second.EventId)
        {
            throw new InvalidOperationException("EventStore violates read-after sequence semantics.");
        }
    }
}
