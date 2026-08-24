using System.Text.Json;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Contracts.Application;

public enum DevelopmentRunConfigurationScope
{
    Team,
    User
}

public enum ProductRunOwnershipMode
{
    LaunchOwned
}

public enum ProductRunDesiredState
{
    Running,
    Stopped
}

public enum ProductRunObservedState
{
    Planned,
    Preparing,
    Starting,
    Started,
    Ready,
    NotReady,
    Degraded,
    Unresponsive,
    StopRequested,
    Exited,
    Failed,
    Cleaned
}

public enum ProductRunCleanupState
{
    Pending,
    Completed,
    Failed
}

public enum ProductRunStartupState
{
    Pending,
    Complete
}

public enum ProductRunReadinessState
{
    Unknown,
    Accepting,
    NotAccepting
}

public enum ProductRunLivenessState
{
    Unknown,
    Progressing,
    Unresponsive
}

public sealed record ProductRunObservation<TState>
    where TState : struct, Enum
{
    public ProductRunObservation(TState state, IReadOnlyList<string> reasonIds)
    {
        if (!Enum.IsDefined(state)) throw new ArgumentOutOfRangeException(nameof(state));
        ArgumentNullException.ThrowIfNull(reasonIds);
        var copied = reasonIds.ToArray();
        if (copied.Any(string.IsNullOrWhiteSpace) ||
            copied.Distinct(StringComparer.Ordinal).Count() != copied.Length)
        {
            throw new ArgumentException("Observation reason IDs must be non-empty and unique.", nameof(reasonIds));
        }

        State = state;
        ReasonIds = copied;
    }

    public TState State { get; }
    public IReadOnlyList<string> ReasonIds { get; }
}

public sealed record ProductRunStopRequestSnapshot
{
    public ProductRunStopRequestSnapshot(
        string requestId,
        string reasonId,
        DateTimeOffset requestedUtc,
        DateTimeOffset? deadlineHintUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonId);
        if (requestedUtc.Offset != TimeSpan.Zero) throw new ArgumentException("Stop request time must be UTC.", nameof(requestedUtc));
        if (deadlineHintUtc.HasValue && deadlineHintUtc.Value.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Stop deadline hint must be UTC.", nameof(deadlineHintUtc));
        }
        RequestId = requestId;
        ReasonId = reasonId;
        RequestedUtc = requestedUtc;
        DeadlineHintUtc = deadlineHintUtc;
    }

    public string RequestId { get; }
    public string ReasonId { get; }
    public DateTimeOffset RequestedUtc { get; }
    public DateTimeOffset? DeadlineHintUtc { get; }
}

public sealed record ScopedDevelopmentRunConfiguration
{
    public ScopedDevelopmentRunConfiguration(DevelopmentRunConfigurationScope scope, CanonicalDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Projection != ProjectionVersions.DevelopmentRunConfiguration)
        {
            throw new ArgumentException("Development Run Configuration uses the wrong projection.", nameof(document));
        }

        Scope = scope;
        Document = document;
    }

    public DevelopmentRunConfigurationScope Scope { get; }
    public CanonicalDocument Document { get; }
}

public sealed record ProductRunResolutionRequest
{
    public ProductRunResolutionRequest(
        CandidateId candidateId,
        DistributionId distributionId,
        CanonicalDocument productLaunch,
        CanonicalDocument engineeringKit,
        IReadOnlyList<ScopedDevelopmentRunConfiguration> configurations)
    {
        ArgumentNullException.ThrowIfNull(productLaunch);
        ArgumentNullException.ThrowIfNull(engineeringKit);
        ArgumentNullException.ThrowIfNull(configurations);
        if (productLaunch.Projection != ProjectionVersions.ProductLaunch)
        {
            throw new ArgumentException("Product Launch Descriptor uses the wrong projection.", nameof(productLaunch));
        }
        if (engineeringKit.Projection != ProjectionVersions.EngineeringKit)
        {
            throw new ArgumentException("Engineering Kit uses the wrong projection.", nameof(engineeringKit));
        }

        var copied = configurations.ToArray();
        if (copied.Select(item => item.Scope).Distinct().Count() != copied.Length)
        {
            throw new ArgumentException("Development Run Configuration scopes must be unique.", nameof(configurations));
        }
        if (!copied.Select(item => item.Scope).SequenceEqual(copied.Select(item => item.Scope).OrderBy(item => item)))
        {
            throw new ArgumentException("Development Run Configurations must be ordered team before user.", nameof(configurations));
        }

        CandidateId = candidateId;
        DistributionId = distributionId;
        ProductLaunch = productLaunch;
        EngineeringKit = engineeringKit;
        Configurations = copied;
    }

    public CandidateId CandidateId { get; }
    public DistributionId DistributionId { get; }
    public CanonicalDocument ProductLaunch { get; }
    public CanonicalDocument EngineeringKit { get; }
    public IReadOnlyList<ScopedDevelopmentRunConfiguration> Configurations { get; }
}

public sealed record ResolvedProductRunPlan
{
    public ResolvedProductRunPlan(string planId, CanonicalDocument document)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(planId);
        ArgumentNullException.ThrowIfNull(document);
        if (document.Projection != ProjectionVersions.ResolvedRunPlan ||
            planId != $"run-plan-sha256-{document.Digest.Hex}")
        {
            throw new ArgumentException("Resolved Run Plan identity and canonical document do not agree.", nameof(document));
        }

        PlanId = planId;
        Document = document;
    }

    public string PlanId { get; }
    public CanonicalDocument Document { get; }
}

public sealed record ProductRunProcessIdentity
{
    public ProductRunProcessIdentity(int processId, DateTimeOffset processStartedUtc, string nonce, string jobIdentity)
    {
        if (processId <= 0) throw new ArgumentOutOfRangeException(nameof(processId));
        if (processStartedUtc.Offset != TimeSpan.Zero) throw new ArgumentException("Process start time must be UTC.", nameof(processStartedUtc));
        ArgumentException.ThrowIfNullOrWhiteSpace(nonce);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobIdentity);
        ProcessId = processId;
        ProcessStartedUtc = processStartedUtc;
        Nonce = nonce;
        JobIdentity = jobIdentity;
    }

    public int ProcessId { get; }
    public DateTimeOffset ProcessStartedUtc { get; }
    public string Nonce { get; }
    public string JobIdentity { get; }
}

public sealed record ProductRunSessionSnapshot
{
    public ProductRunSessionSnapshot(
        string sessionId,
        CandidateId candidateId,
        DistributionId distributionId,
        Sha256Digest requestDigest,
        Sha256Digest planDigest,
        ProductRunDesiredState desiredState,
        ProductRunObservedState observedState,
        long generation,
        long nextEventSequence,
        DateTimeOffset updatedUtc,
        ProductRunStartupState startupState,
        ProductRunObservation<ProductRunReadinessState> readiness,
        ProductRunObservation<ProductRunLivenessState> liveness,
        ProductRunProcessIdentity? process,
        ProductRunStopRequestSnapshot? stopRequest,
        int? exitCode,
        ProductRunObservation<ProductRunCleanupState> cleanup,
        IReadOnlyList<string> diagnosticRefs)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        if (!sessionId.StartsWith("run-", StringComparison.Ordinal) ||
            !Guid.TryParse(sessionId["run-".Length..], out _))
        {
            throw new ArgumentException("Run Session ID must use run-<uuid>.", nameof(sessionId));
        }
        if (!Enum.IsDefined(desiredState)) throw new ArgumentOutOfRangeException(nameof(desiredState));
        if (!Enum.IsDefined(observedState)) throw new ArgumentOutOfRangeException(nameof(observedState));
        if (!Enum.IsDefined(startupState)) throw new ArgumentOutOfRangeException(nameof(startupState));
        ArgumentNullException.ThrowIfNull(readiness);
        ArgumentNullException.ThrowIfNull(liveness);
        ArgumentNullException.ThrowIfNull(cleanup);
        ArgumentNullException.ThrowIfNull(diagnosticRefs);
        if (generation < 0) throw new ArgumentOutOfRangeException(nameof(generation));
        if (nextEventSequence < 1) throw new ArgumentOutOfRangeException(nameof(nextEventSequence));
        if (updatedUtc.Offset != TimeSpan.Zero) throw new ArgumentException("Session update time must be UTC.", nameof(updatedUtc));
        if (observedState == ProductRunObservedState.Cleaned && cleanup.State == ProductRunCleanupState.Pending)
        {
            throw new ArgumentException("A cleaned Session requires a completed or failed cleanup result.", nameof(cleanup));
        }
        if (observedState is ProductRunObservedState.Planned or ProductRunObservedState.Preparing && process is not null)
        {
            throw new ArgumentException("Pre-start Session states forbid a process identity.", nameof(process));
        }
        if (exitCode is not null && observedState is not (ProductRunObservedState.Exited or ProductRunObservedState.Failed or ProductRunObservedState.Cleaned))
        {
            throw new ArgumentException("Only exited, failed or cleaned Sessions can carry an exit code.", nameof(exitCode));
        }
        var diagnostics = diagnosticRefs.ToArray();
        if (diagnostics.Length > 64 || diagnostics.Any(string.IsNullOrWhiteSpace) ||
            diagnostics.Distinct(StringComparer.Ordinal).Count() != diagnostics.Length)
        {
            throw new ArgumentException("Diagnostic references must be bounded, non-empty and unique.", nameof(diagnosticRefs));
        }

        SessionId = sessionId;
        CandidateId = candidateId;
        DistributionId = distributionId;
        RequestDigest = requestDigest;
        PlanDigest = planDigest;
        DesiredState = desiredState;
        ObservedState = observedState;
        Generation = generation;
        NextEventSequence = nextEventSequence;
        UpdatedUtc = updatedUtc;
        StartupState = startupState;
        Readiness = readiness;
        Liveness = liveness;
        Process = process;
        StopRequest = stopRequest;
        ExitCode = exitCode;
        Cleanup = cleanup;
        DiagnosticRefs = diagnostics;
    }

    public string SessionId { get; }
    public CandidateId CandidateId { get; }
    public DistributionId DistributionId { get; }
    public Sha256Digest RequestDigest { get; }
    public Sha256Digest PlanDigest { get; }
    public ProductRunDesiredState DesiredState { get; }
    public ProductRunObservedState ObservedState { get; }
    public long Generation { get; }
    public long NextEventSequence { get; }
    public DateTimeOffset UpdatedUtc { get; }
    public ProductRunStartupState StartupState { get; }
    public ProductRunObservation<ProductRunReadinessState> Readiness { get; }
    public ProductRunObservation<ProductRunLivenessState> Liveness { get; }
    public ProductRunProcessIdentity? Process { get; }
    public ProductRunStopRequestSnapshot? StopRequest { get; }
    public int? ExitCode { get; }
    public ProductRunObservation<ProductRunCleanupState> Cleanup { get; }
    public IReadOnlyList<string> DiagnosticRefs { get; }
}

public sealed record ProductRunSessionEvent
{
    public ProductRunSessionEvent(string eventId, string sessionId, long sequence, string eventType, DateTimeOffset occurredUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        if (sequence < 1) throw new ArgumentOutOfRangeException(nameof(sequence));
        if (occurredUtc.Offset != TimeSpan.Zero) throw new ArgumentException("Event time must be UTC.", nameof(occurredUtc));
        EventId = eventId;
        SessionId = sessionId;
        Sequence = sequence;
        EventType = eventType;
        OccurredUtc = occurredUtc;
    }

    public string EventId { get; }
    public string SessionId { get; }
    public long Sequence { get; }
    public string EventType { get; }
    public DateTimeOffset OccurredUtc { get; }
}

public enum ProductRunSessionCreateOutcome
{
    Created,
    ExistingSameRequest,
    IdempotencyConflict
}

public sealed record ProductRunSessionCreateResult
{
    public ProductRunSessionCreateResult(ProductRunSessionCreateOutcome outcome, ProductRunSessionSnapshot? session)
    {
        if (!Enum.IsDefined(outcome)) throw new ArgumentOutOfRangeException(nameof(outcome));
        if ((outcome == ProductRunSessionCreateOutcome.IdempotencyConflict) != (session is null))
        {
            throw new ArgumentException("Only an idempotency conflict forbids a Session payload.", nameof(session));
        }
        Outcome = outcome;
        Session = session;
    }

    public ProductRunSessionCreateOutcome Outcome { get; }
    public ProductRunSessionSnapshot? Session { get; }
}

public enum ProductRunSessionMutationOutcome
{
    Succeeded,
    NotFound,
    VersionMismatch,
    NoOwner,
    FenceMismatch,
    LeaseExpired,
    InvalidTransition
}

public sealed record ProductRunSessionMutationResult
{
    public ProductRunSessionMutationResult(ProductRunSessionMutationOutcome outcome, ProductRunSessionSnapshot? session = null)
    {
        if (!Enum.IsDefined(outcome)) throw new ArgumentOutOfRangeException(nameof(outcome));
        if ((outcome == ProductRunSessionMutationOutcome.NotFound) != (session is null))
        {
            throw new ArgumentException("Only NotFound forbids a Session payload.", nameof(session));
        }
        Outcome = outcome;
        Session = session;
    }

    public ProductRunSessionMutationOutcome Outcome { get; }
    public ProductRunSessionSnapshot? Session { get; }
}

public enum ProductRunStopRequestOutcome
{
    Requested,
    AlreadyRequested,
    AlreadyTerminal,
    NotFound
}

public sealed record ProductRunStopRequestResult
{
    public ProductRunStopRequestResult(ProductRunStopRequestOutcome outcome, ProductRunSessionSnapshot? session)
    {
        if (!Enum.IsDefined(outcome)) throw new ArgumentOutOfRangeException(nameof(outcome));
        if ((outcome == ProductRunStopRequestOutcome.NotFound) != (session is null))
        {
            throw new ArgumentException("Only NotFound forbids a Session payload.", nameof(session));
        }
        Outcome = outcome;
        Session = session;
    }

    public ProductRunStopRequestOutcome Outcome { get; }
    public ProductRunSessionSnapshot? Session { get; }
}

public sealed record ProductRunAbsenceAttestation
{
    public ProductRunAbsenceAttestation(
        long observedVersion,
        long observedOwnerEpoch,
        ProductRunProcessIdentity process,
        DateTimeOffset confirmedUtc,
        string evidenceRef)
    {
        if (observedVersion < 0) throw new ArgumentOutOfRangeException(nameof(observedVersion));
        if (observedOwnerEpoch < 1) throw new ArgumentOutOfRangeException(nameof(observedOwnerEpoch));
        ArgumentNullException.ThrowIfNull(process);
        if (confirmedUtc.Offset != TimeSpan.Zero) throw new ArgumentException("Confirmation time must be UTC.", nameof(confirmedUtc));
        ArgumentException.ThrowIfNullOrWhiteSpace(evidenceRef);
        ObservedVersion = observedVersion;
        ObservedOwnerEpoch = observedOwnerEpoch;
        Process = process;
        ConfirmedUtc = confirmedUtc;
        EvidenceRef = evidenceRef;
    }

    public long ObservedVersion { get; }
    public long ObservedOwnerEpoch { get; }
    public ProductRunProcessIdentity Process { get; }
    public DateTimeOffset ConfirmedUtc { get; }
    public string EvidenceRef { get; }
}

public static class LocalSupervisionFrameCodec
{
    public const int MaximumFrameBytes = 262_144;
    public const int HeaderBytes = sizeof(uint);

    public static byte[] Encode(ReadOnlySpan<byte> canonicalJson)
    {
        if (canonicalJson.Length is 0 or > MaximumFrameBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(canonicalJson), "Local Supervision payload length is outside the v1 bound.");
        }
        byte[] canonical;
        try
        {
            canonical = CanonicalJson.Canonicalize(canonicalJson);
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("Local Supervision payload must be valid canonical JSON.", nameof(canonicalJson), exception);
        }
        if (!canonical.AsSpan().SequenceEqual(canonicalJson))
        {
            throw new ArgumentException("Local Supervision payload must already be canonical JCS.", nameof(canonicalJson));
        }

        var frame = new byte[HeaderBytes + canonical.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(frame, checked((uint)canonical.Length));
        canonical.CopyTo(frame.AsSpan(HeaderBytes));
        return frame;
    }

    public static byte[] Decode(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < HeaderBytes) throw new ArgumentException("Local Supervision frame is truncated.", nameof(frame));
        var length = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(frame);
        if (length is 0 or > MaximumFrameBytes || frame.Length != HeaderBytes + length)
        {
            throw new ArgumentException("Local Supervision frame length is invalid.", nameof(frame));
        }
        var payload = frame[HeaderBytes..].ToArray();
        byte[] canonical;
        try
        {
            canonical = CanonicalJson.Canonicalize(payload);
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("Local Supervision frame payload is not valid JSON.", nameof(frame), exception);
        }
        if (!canonical.AsSpan().SequenceEqual(payload))
        {
            throw new ArgumentException("Local Supervision frame payload is not canonical JCS.", nameof(frame));
        }
        return payload;
    }
}
