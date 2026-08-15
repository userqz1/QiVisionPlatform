using System.Text;
using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Publish;

public sealed class CandidatePublisher
{
    private readonly ICandidateStore _candidates;
    private readonly IRecordStore _records;
    private readonly IReleaseRepository _releases;
    private readonly IPublishOperationStore _operations;
    private readonly IIdempotencyStore _idempotency;
    private readonly IEventStore _events;
    private readonly IUtcClock _clock;
    private readonly PublishIdentifierSource _ids;

    public CandidatePublisher(
        ICandidateStore candidates,
        IRecordStore records,
        IReleaseRepository releases,
        IPublishOperationStore operations,
        IIdempotencyStore idempotency,
        IEventStore events,
        IUtcClock clock,
        PublishIdentifierSource? identifiers = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(releases);
        ArgumentNullException.ThrowIfNull(operations);
        ArgumentNullException.ThrowIfNull(idempotency);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(clock);
        _candidates = candidates;
        _records = records;
        _releases = releases;
        _operations = operations;
        _idempotency = idempotency;
        _events = events;
        _clock = clock;
        _ids = identifiers ?? PublishIdentifierSource.Random;
    }

    public async ValueTask<PublishAttemptResult> ExecuteAsync(
        PublishCandidateRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateRequest(request);
        var requestDigest = ComputeRequestDigest(request);
        var proposedOperationId = _ids.NewOperationId();
        var begin = await _idempotency.BeginAsync(
            new IdempotencyEntry(
                OperationKind.Publish,
                request.IdempotencyKey,
                requestDigest,
                IdempotencyState.Pending,
                proposedOperationId.ToString(),
                null),
            cancellationToken).ConfigureAwait(false);

        if (begin.Status == IdempotencyBeginStatus.Conflict)
        {
            throw new PublishException(
                PublishErrorCodes.IdempotencyConflict,
                "The idempotency key is already bound to a different publish request.");
        }

        var operationId = ParseOperationId(begin.Entry.OperationIdentity);
        var publicationId = DerivePublicationId(operationId, requestDigest);
        var initial = new PublishOperationSnapshot(
            operationId,
            publicationId,
            PublishState.Initializing,
            request.CandidateId,
            request.ReleaseKey,
            requestDigest,
            1,
            _clock.UtcNow);
        _ = await _operations.CreateIfAbsentAsync(initial, cancellationToken).ConfigureAwait(false);

        var current = await RequireOperationAsync(operationId, cancellationToken).ConfigureAwait(false);
        if (current.Value.CandidateId != request.CandidateId ||
            current.Value.ReleaseKey != request.ReleaseKey ||
            current.Value.PublicationId != publicationId ||
            current.Value.RequestDigest != requestDigest)
        {
            throw new PublishException(PublishErrorCodes.StoreConflict, "Persisted Publish Operation does not match its idempotency identity.");
        }

        await ReplayOutboxAsync(operationId, cancellationToken).ConfigureAwait(false);
        if (begin.Entry.State == IdempotencyState.Completed && current.Value.State == PublishState.Failed)
        {
            return ReadCompletedFailure(current.Value, begin.Entry.FinalResponseJson);
        }
        return await ResumeAsync(request, current, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<PublishAttemptResult> ResumeAsync(
        PublishCandidateRequest request,
        Versioned<PublishOperationSnapshot> current,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            switch (current.Value.State)
            {
                case PublishState.Succeeded:
                    return await CompleteSucceededAsync(request, current.Value, cancellationToken).ConfigureAwait(false);
                case PublishState.Failed:
                    return await RecoverFailedAsync(request, current.Value, cancellationToken).ConfigureAwait(false);
                case PublishState.Initializing:
                    current = await TransitionAsync(current, PublishState.Validating, binding: null, error: null, cancellationToken).ConfigureAwait(false);
                    continue;
                case PublishState.Validating:
                    try
                    {
                        await ValidateCandidateAsync(request.CandidateId, cancellationToken).ConfigureAwait(false);
                    }
                    catch (PublishException exception)
                    {
                        return await FailAsync(request, current, exception, cancellationToken).ConfigureAwait(false);
                    }
                    current = await TransitionAsync(current, PublishState.Committing, binding: null, error: null, cancellationToken).ConfigureAwait(false);
                    continue;
                case PublishState.Committing:
                    return await CommitOrRecoverAsync(request, current, cancellationToken).ConfigureAwait(false);
                default:
                    throw new PublishException(PublishErrorCodes.StoreConflict, "Publish Operation has an unknown state.");
            }
        }
    }

    private async ValueTask<PublishAttemptResult> CommitOrRecoverAsync(
        PublishCandidateRequest request,
        Versioned<PublishOperationSnapshot> current,
        CancellationToken cancellationToken)
    {
        var snapshot = current.Value;
        var existing = await _releases.ReadBindingAsync(snapshot.ReleaseKey, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            if (!BindingMatches(existing, snapshot))
            {
                return await FailAsync(
                    request,
                    current,
                    new PublishException(PublishErrorCodes.ReleaseConflict, "Release key is already bound to another publication."),
                    cancellationToken).ConfigureAwait(false);
            }
            return await SucceedAfterBindingAsync(request, current, existing, cancellationToken).ConfigureAwait(false);
        }

        var lease = await AcquireWriterAsync(request.WriterIdentity, cancellationToken).ConfigureAwait(false);
        if (lease is null)
        {
            return new PublishAttemptResult(
                PublishAttemptOutcome.PendingWriter,
                snapshot,
                null,
                PublishErrorCodes.WriterUnavailable,
                "Release writer is currently held; the persistent operation remains resumable.");
        }

        try
        {
            var distributionId = await DistributionIdAsync(snapshot.CandidateId, cancellationToken).ConfigureAwait(false);
            PublicationBinding binding;
            try
            {
                binding = await _releases.CommitBindingAsync(
                    OwnerFence.FromLease(lease),
                    new PublicationBindingRequest(
                        snapshot.ReleaseKey,
                        snapshot.CandidateId,
                        distributionId,
                        snapshot.PublicationId),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException exception)
            {
                var visible = await _releases.ReadBindingAsync(snapshot.ReleaseKey, cancellationToken).ConfigureAwait(false);
                if (visible is not null && BindingMatches(visible, snapshot))
                {
                    binding = visible;
                }
                else if (visible is not null)
                {
                    return await FailAsync(
                        request,
                        current,
                        new PublishException(PublishErrorCodes.ReleaseConflict, exception.Message),
                        cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    return new PublishAttemptResult(
                        PublishAttemptOutcome.PendingWriter,
                        snapshot,
                        null,
                        PublishErrorCodes.WriterUnavailable,
                        "Writer fence was lost before the binding became visible; retry resumes the operation.");
                }
            }

            return await SucceedAfterBindingAsync(request, current, binding, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = await _releases.ReleaseWriterAsync(OwnerFence.FromLease(lease), CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async ValueTask<OwnerLease?> AcquireWriterAsync(string ownerIdentity, CancellationToken cancellationToken)
    {
        var acquired = await _releases.TryAcquireWriterAsync(ownerIdentity, cancellationToken).ConfigureAwait(false);
        if (acquired is not null)
        {
            return acquired;
        }

        var observed = await _releases.GetWriterAsync(cancellationToken).ConfigureAwait(false);
        if (observed is null || observed.ExpiresUtc > _clock.UtcNow)
        {
            return null;
        }

        return await _releases.TryTakeoverExpiredWriterAsync(
            observed.Epoch,
            ownerIdentity,
            cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask ValidateCandidateAsync(CandidateId candidateId, CancellationToken cancellationToken)
    {
        var read = await _candidates.ReadSealedContentAsync(candidateId, cancellationToken).ConfigureAwait(false);
        if (read.Outcome != CandidateContentReadOutcome.Available || read.Content is null)
        {
            throw new PublishException(
                read.Outcome == CandidateContentReadOutcome.IntegrityFailure
                    ? PublishErrorCodes.CandidateIntegrity
                    : PublishErrorCodes.CandidateUnavailable,
                $"Candidate cannot be published: {read.Outcome}.");
        }

        var record = await _records.GetAsync(read.Content.Snapshot.BuildRecordId, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            throw new PublishException(PublishErrorCodes.RecordNotSucceeded, "Candidate Build Record is missing.");
        }
        _ = PublishEligibilityVerifier.Verify(read.Content, record);
    }

    private async ValueTask<DistributionId> DistributionIdAsync(CandidateId candidateId, CancellationToken cancellationToken)
    {
        var candidate = await _candidates.GetAsync(candidateId, cancellationToken).ConfigureAwait(false);
        if (candidate is null || candidate.StorageState != CandidateStorageState.Sealed)
        {
            throw new PublishException(PublishErrorCodes.CandidateUnavailable, "Candidate is no longer sealed at binding commit.");
        }
        return candidate.DistributionId;
    }

    private async ValueTask<PublishAttemptResult> SucceedAfterBindingAsync(
        PublishCandidateRequest request,
        Versioned<PublishOperationSnapshot> current,
        PublicationBinding binding,
        CancellationToken cancellationToken)
    {
        var succeeded = await TransitionAsync(current, PublishState.Succeeded, binding, error: null, cancellationToken).ConfigureAwait(false);
        return await CompleteSucceededAsync(request, succeeded.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<PublishAttemptResult> CompleteSucceededAsync(
        PublishCandidateRequest request,
        PublishOperationSnapshot operation,
        CancellationToken cancellationToken)
    {
        var binding = operation.CommittedBinding
            ?? throw new PublishException(PublishErrorCodes.StoreConflict, "Succeeded Publish Operation is missing its binding.");
        var receipt = PublicationReceipt.FromBinding(binding);
        var response = CanonicalJson.Serialize(receipt);
        if (!await _idempotency.CompleteAsync(
                OperationKind.Publish,
                request.IdempotencyKey,
                operation.RequestDigest,
                Encoding.UTF8.GetString(response),
                cancellationToken).ConfigureAwait(false))
        {
            throw new PublishException(PublishErrorCodes.StoreConflict, "Succeeded publication could not close its idempotency entry.");
        }
        await ReplayOutboxAsync(operation.OperationId, cancellationToken).ConfigureAwait(false);
        return new PublishAttemptResult(PublishAttemptOutcome.Succeeded, operation, receipt, null, null);
    }

    private async ValueTask<PublishAttemptResult> FailAsync(
        PublishCandidateRequest request,
        Versioned<PublishOperationSnapshot> current,
        PublishException failure,
        CancellationToken cancellationToken)
    {
        var visible = await _releases.ReadBindingAsync(current.Value.ReleaseKey, cancellationToken).ConfigureAwait(false);
        if (visible is not null && BindingMatches(visible, current.Value))
        {
            return await SucceedAfterBindingAsync(request, current, visible, cancellationToken).ConfigureAwait(false);
        }

        var failed = await TransitionAsync(current, PublishState.Failed, binding: null, failure, cancellationToken).ConfigureAwait(false);
        var response = CanonicalJson.Serialize(new
        {
            outcome = "failed",
            error_code = failure.Code,
            error_message = failure.Message,
            publish_operation_id = failed.Value.OperationId.ToString()
        });
        if (!await _idempotency.CompleteAsync(
                OperationKind.Publish,
                request.IdempotencyKey,
                failed.Value.RequestDigest,
                Encoding.UTF8.GetString(response),
                cancellationToken).ConfigureAwait(false))
        {
            throw new PublishException(PublishErrorCodes.StoreConflict, "Failed publication could not close its idempotency entry.");
        }
        await ReplayOutboxAsync(failed.Value.OperationId, cancellationToken).ConfigureAwait(false);
        return new PublishAttemptResult(PublishAttemptOutcome.Failed, failed.Value, null, failure.Code, failure.Message);
    }

    private async ValueTask<PublishAttemptResult> RecoverFailedAsync(
        PublishCandidateRequest request,
        PublishOperationSnapshot operation,
        CancellationToken cancellationToken)
    {
        var pending = await _operations.ReadPendingOutboxAsync(operation.OperationId, cancellationToken).ConfigureAwait(false);
        var terminal = pending.Select(item => item.Payload)
            .LastOrDefault(item => item.State == "failed" && item.Error is not null);
        if (terminal is null)
        {
            var page = await _events.ReadAfterAsync(
                OperationKind.Publish,
                operation.OperationId.ToString(),
                0,
                1024,
                cancellationToken).ConfigureAwait(false);
            terminal = page.Items.LastOrDefault(item => item.State == "failed" && item.Error is not null);
        }
        var error = terminal?.Error
            ?? throw new PublishException(PublishErrorCodes.StoreConflict, "Failed Publish Operation has no recoverable terminal error fact.");
        var recoveredCode = error.RuleId.StartsWith("PEP.PUBLISH.", StringComparison.Ordinal)
            ? error.RuleId
            : error.Code;
        var response = CanonicalJson.Serialize(new
        {
            outcome = "failed",
            error_code = recoveredCode,
            error_message = error.Message,
            publish_operation_id = operation.OperationId.ToString()
        });
        if (!await _idempotency.CompleteAsync(
                OperationKind.Publish,
                request.IdempotencyKey,
                operation.RequestDigest,
                Encoding.UTF8.GetString(response),
                cancellationToken).ConfigureAwait(false))
        {
            throw new PublishException(PublishErrorCodes.StoreConflict, "Failed publication recovery could not close its idempotency entry.");
        }
        await ReplayOutboxAsync(operation.OperationId, cancellationToken).ConfigureAwait(false);
        return new PublishAttemptResult(PublishAttemptOutcome.Failed, operation, null, recoveredCode, error.Message);
    }

    private async ValueTask<Versioned<PublishOperationSnapshot>> TransitionAsync(
        Versioned<PublishOperationSnapshot> current,
        PublishState state,
        PublicationBinding? binding,
        PublishException? error,
        CancellationToken cancellationToken)
    {
        var replacement = current.Value with
        {
            State = state,
            NextEventSequence = checked(current.Value.NextEventSequence + 1),
            UpdatedUtc = _clock.UtcNow,
            CommittedBinding = binding
        };
        var operationEvent = new OperationEvent(
            _ids.NewEventId(),
            OperationKind.Publish,
            current.Value.OperationId.ToString(),
            current.Value.NextEventSequence,
            $"publish.{state.ToString().ToLowerInvariant()}",
            _clock.UtcNow,
            null,
            state.ToString().ToLowerInvariant(),
            null,
            null,
            [],
            error is null ? null : ToPepError(error));
        if (!await _operations.CompareExchangeWithOutboxAsync(
                current.Value.OperationId,
                current.Version,
                replacement,
                new OutboxEvent(operationEvent),
                cancellationToken).ConfigureAwait(false))
        {
            var reloaded = await RequireOperationAsync(current.Value.OperationId, cancellationToken).ConfigureAwait(false);
            if (reloaded.Value.State == state && Equals(reloaded.Value.CommittedBinding, binding))
            {
                return reloaded;
            }
            if (error is null && state is PublishState.Validating or PublishState.Committing &&
                StateRank(reloaded.Value.State) >= StateRank(state))
            {
                return reloaded;
            }
            throw new PublishException(PublishErrorCodes.StoreConflict, "Publish Operation CAS lost to an incompatible writer.");
        }
        return await RequireOperationAsync(current.Value.OperationId, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask ReplayOutboxAsync(PublishOperationId operationId, CancellationToken cancellationToken)
    {
        var pending = await _operations.ReadPendingOutboxAsync(operationId, cancellationToken).ConfigureAwait(false);
        foreach (var item in pending.OrderBy(item => item.Sequence))
        {
            try
            {
                _ = await _events.AppendIfAbsentAsync(item.Payload, cancellationToken).ConfigureAwait(false);
                _ = await _operations.AcknowledgeOutboxAsync(operationId, item.EventId, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return;
            }
        }
    }

    private async ValueTask<Versioned<PublishOperationSnapshot>> RequireOperationAsync(
        PublishOperationId operationId,
        CancellationToken cancellationToken) =>
        await _operations.GetAsync(operationId, cancellationToken).ConfigureAwait(false)
            ?? throw new PublishException(PublishErrorCodes.StoreConflict, "Publish Operation is missing after idempotency allocation.");

    private static bool BindingMatches(PublicationBinding binding, PublishOperationSnapshot operation) =>
        binding.ReleaseKey == operation.ReleaseKey &&
        binding.CandidateId == operation.CandidateId &&
        binding.PublicationId == operation.PublicationId;

    private static int StateRank(PublishState state) => state switch
    {
        PublishState.Initializing => 0,
        PublishState.Validating => 1,
        PublishState.Committing => 2,
        PublishState.Succeeded or PublishState.Failed => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown Publish state.")
    };

    private static string ComputeRequestDigest(PublishCandidateRequest request) =>
        Sha256Digest.Compute(CanonicalJson.Serialize(new
        {
            candidate_id = request.CandidateId.Value,
            release_key = request.ReleaseKey
        })).Tagged;

    private static PublicationId DerivePublicationId(PublishOperationId operationId, string requestDigest) =>
        new("publication-sha256-" + Sha256Digest.Compute(CanonicalJson.Serialize(new
        {
            publish_operation_id = operationId.ToString(),
            request_digest = requestDigest
        })).Hex);

    private static PublishOperationId ParseOperationId(string value)
    {
        const string prefix = "pubop-";
        if (!value.StartsWith(prefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(value[prefix.Length..], "D", out var id))
        {
            throw new PublishException(PublishErrorCodes.StoreConflict, "Idempotency entry contains an invalid Publish Operation identity.");
        }
        return new PublishOperationId(id);
    }

    private static PublishAttemptResult ReadCompletedFailure(
        PublishOperationSnapshot operation,
        string? responseJson)
    {
        if (string.IsNullOrWhiteSpace(responseJson))
        {
            throw new PublishException(PublishErrorCodes.StoreConflict, "Completed failed idempotency entry has no response.");
        }
        try
        {
            using var document = JsonDocument.Parse(responseJson);
            var root = document.RootElement;
            if (root.GetProperty("outcome").GetString() != "failed" ||
                root.GetProperty("publish_operation_id").GetString() != operation.OperationId.ToString())
            {
                throw new PublishException(PublishErrorCodes.StoreConflict, "Completed failed response does not match its operation.");
            }
            var code = root.GetProperty("error_code").GetString();
            var message = root.GetProperty("error_message").GetString();
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(message))
            {
                throw new PublishException(PublishErrorCodes.StoreConflict, "Completed failed response is incomplete.");
            }
            return new PublishAttemptResult(PublishAttemptOutcome.Failed, operation, null, code, message);
        }
        catch (PublishException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new PublishException(PublishErrorCodes.StoreConflict, $"Completed failed response is invalid: {exception.Message}");
        }
    }

    private static void ValidateRequest(PublishCandidateRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.CandidateId.Value) ||
            string.IsNullOrWhiteSpace(request.ReleaseKey) ||
            string.IsNullOrWhiteSpace(request.IdempotencyKey) ||
            string.IsNullOrWhiteSpace(request.WriterIdentity) ||
            request.ReleaseKey.Length > 200 ||
            request.ReleaseKey.Any(character => char.IsControl(character) || character is '\\' or '/'))
        {
            throw new PublishException(PublishErrorCodes.InvalidRequest, "Publish request contains an invalid identity or release key.");
        }
    }

    private static PepError ToPepError(PublishException error)
    {
        var (registeredCode, category, retryability) = error.Code switch
        {
            PublishErrorCodes.IdempotencyConflict =>
                ("PEP.IDEMPOTENCY.CONFLICT", PepErrorCategory.Conflict, PepRetryability.Never),
            PublishErrorCodes.ReleaseConflict =>
                ("PEP.PUBLICATION.RELEASE_KEY_CONFLICT", PepErrorCategory.Publication, PepRetryability.Never),
            PublishErrorCodes.CandidateIntegrity or PublishErrorCodes.RecordMismatch =>
                ("PEP.INTEGRITY.DIGEST_MISMATCH", PepErrorCategory.Integrity, PepRetryability.Never),
            _ =>
                ("PEP.OPERATION.INVALID_TRANSITION", PepErrorCategory.Internal, PepRetryability.Never)
        };
        return new PepError(
            registeredCode,
            category,
            "F-PUBLISH",
            error.Code,
            error.Message,
            retryability,
            []);
    }
}
