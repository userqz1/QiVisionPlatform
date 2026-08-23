using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;

namespace QiVision.Pep.Application;

internal sealed class ForgeHealthReader(
    IOperationStore derivations,
    IPublishOperationStore publications,
    IStorageHealthProbe storage,
    IUtcClock clock)
{
    private const int PageSize = 256;

    public async ValueTask<ForgeHealthSnapshot> ReadAsync(
        ForgeHostLifecycle lifecycle,
        CancellationToken cancellationToken)
    {
        var checks = (await storage.ProbeAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(item => item.CheckId, StringComparer.Ordinal);
        var warnings = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var check in checks.Values.Where(item => item.Status != StorageHealthStatus.Healthy))
        {
            warnings.Add("storage_" + check.Status.ToString().ToLowerInvariant() + ":" + check.CheckId);
        }

        long? derivationCount = null;
        long? publicationCount = null;
        long? pendingOutbox = null;
        try
        {
            var result = await ReadDerivationsAsync(cancellationToken).ConfigureAwait(false);
            derivationCount = result.Count;
            pendingOutbox = result.PendingOutbox;
        }
        catch (Exception exception) when (IsStorageObservationFailure(exception))
        {
            MarkFailure(checks, warnings, "operations", exception);
        }

        try
        {
            var result = await ReadPublicationsAsync(cancellationToken).ConfigureAwait(false);
            publicationCount = result.Count;
            pendingOutbox = pendingOutbox is null ? null : checked(pendingOutbox.Value + result.PendingOutbox);
        }
        catch (Exception exception) when (IsStorageObservationFailure(exception))
        {
            MarkFailure(checks, warnings, "publish_operations", exception);
            pendingOutbox = null;
        }

        return new ForgeHealthSnapshot(
            "pep.forge-health/v1",
            lifecycle,
            checks.Values.OrderBy(item => item.CheckId, StringComparer.Ordinal).ToArray(),
            new ForgeOperationCounts(derivationCount, publicationCount),
            pendingOutbox,
            warnings.ToArray(),
            clock.UtcNow);
    }

    private async ValueTask<(long Count, long PendingOutbox)> ReadDerivationsAsync(
        CancellationToken cancellationToken)
    {
        long count = 0;
        long pending = 0;
        string? cursor = null;
        var cursors = new HashSet<string>(StringComparer.Ordinal);
        do
        {
            var page = await derivations.ListNonTerminalAsync(cursor, PageSize, cancellationToken).ConfigureAwait(false);
            foreach (var operation in page.Items)
            {
                count = checked(count + 1);
                pending = checked(pending + (await derivations.ReadPendingOutboxAsync(
                    operation.Value.OperationId,
                    cancellationToken).ConfigureAwait(false)).Count);
            }
            cursor = page.NextCursor;
            if (cursor is not null && !cursors.Add(cursor))
            {
                throw new InvalidDataException("Derivation health enumeration repeated a cursor.");
            }
        } while (cursor is not null);
        return (count, pending);
    }

    private async ValueTask<(long Count, long PendingOutbox)> ReadPublicationsAsync(
        CancellationToken cancellationToken)
    {
        long count = 0;
        long pending = 0;
        string? cursor = null;
        var cursors = new HashSet<string>(StringComparer.Ordinal);
        do
        {
            var page = await publications.ListNonTerminalAsync(cursor, PageSize, cancellationToken).ConfigureAwait(false);
            foreach (var operation in page.Items)
            {
                count = checked(count + 1);
                pending = checked(pending + (await publications.ReadPendingOutboxAsync(
                    operation.Value.OperationId,
                    cancellationToken).ConfigureAwait(false)).Count);
            }
            cursor = page.NextCursor;
            if (cursor is not null && !cursors.Add(cursor))
            {
                throw new InvalidDataException("Publication health enumeration repeated a cursor.");
            }
        } while (cursor is not null);
        return (count, pending);
    }

    private static bool IsStorageObservationFailure(Exception exception) =>
        exception is InvalidDataException or IOException or UnauthorizedAccessException;

    private static void MarkFailure(
        IDictionary<string, StorageHealthCheck> checks,
        ISet<string> warnings,
        string checkId,
        Exception exception)
    {
        var status = exception is InvalidDataException ? StorageHealthStatus.Corrupt : StorageHealthStatus.Unavailable;
        checks[checkId] = new StorageHealthCheck(checkId, status);
        warnings.Add("storage_" + status.ToString().ToLowerInvariant() + ":" + checkId);
    }
}
