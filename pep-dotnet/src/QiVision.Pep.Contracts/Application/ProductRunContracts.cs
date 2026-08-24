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

public enum ProductRunAbsenceEvidenceKind
{
    WindowsJobEmptyAndProcessIdentityAbsent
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
        ProductRunContractGuards.RequireVerifiedDocument(
            document,
            ProjectionVersions.DevelopmentRunConfiguration,
            ProductRunIdentityProjection.ComputeDevelopmentRunConfigurationDigest);
        using var parsed = JsonDocument.Parse(document.CanonicalBytes);
        var machineScope = parsed.RootElement.GetProperty("scope").GetString();
        var expectedScope = scope == DevelopmentRunConfigurationScope.Team ? "team" : "user";
        if (!string.Equals(machineScope, expectedScope, StringComparison.Ordinal))
        {
            throw new ArgumentException("Configuration scope wrapper and canonical document disagree.", nameof(scope));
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
        ProductRunContractGuards.RequireVerifiedDocument(
            productLaunch,
            ProjectionVersions.ProductLaunch,
            ProductRunIdentityProjection.ComputeProductLaunchDigest);
        ProductRunContractGuards.RequireVerifiedDocument(
            engineeringKit,
            ProjectionVersions.EngineeringKit,
            ProductRunIdentityProjection.ComputeEngineeringKitSnapshotDigest);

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
        ProductRunContractGuards.RequireVerifiedDocument(
            document,
            ProjectionVersions.ResolvedRunPlan,
            ProductRunIdentityProjection.ComputeResolvedRunPlanDigest);
        if (planId != $"run-plan-sha256-{document.Digest.Hex}")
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
        if (nonce.Length is < 16 or > 256) throw new ArgumentException("Process nonce length is outside the v1 bound.", nameof(nonce));
        if (jobIdentity.Length > 256) throw new ArgumentException("Job identity length is outside the v1 bound.", nameof(jobIdentity));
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
            !Guid.TryParseExact(sessionId["run-".Length..], "D", out var sessionGuid) ||
            !string.Equals(sessionGuid.ToString("D"), sessionId["run-".Length..], StringComparison.Ordinal))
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
        ProductRunContractGuards.RequireTaggedIdentity(candidateId.Value, "candidate-sha256-");
        ProductRunContractGuards.RequireTaggedIdentity(distributionId.Value, "distribution-sha256-");
        ProductRunContractGuards.RequireDigest(requestDigest, nameof(requestDigest));
        ProductRunContractGuards.RequireDigest(planDigest, nameof(planDigest));
        if (observedState == ProductRunObservedState.Cleaned && cleanup.State == ProductRunCleanupState.Pending)
        {
            throw new ArgumentException("A cleaned Session requires a completed or failed cleanup result.", nameof(cleanup));
        }
        if (observedState is ProductRunObservedState.Planned or ProductRunObservedState.Preparing && process is not null)
        {
            throw new ArgumentException("Pre-start Session states forbid a process identity.", nameof(process));
        }
        if (observedState is ProductRunObservedState.Started or ProductRunObservedState.Ready or
            ProductRunObservedState.NotReady or ProductRunObservedState.Degraded or
            ProductRunObservedState.Unresponsive or ProductRunObservedState.StopRequested or
            ProductRunObservedState.Exited or ProductRunObservedState.Cleaned && process is null)
        {
            throw new ArgumentException("A post-start Session state requires the exact process identity.", nameof(process));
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
    public ProductRunSessionEvent(string eventId, string sessionId, long generation, long sequence, string eventType, DateTimeOffset occurredUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        if (generation < 0) throw new ArgumentOutOfRangeException(nameof(generation));
        if (sequence < 1) throw new ArgumentOutOfRangeException(nameof(sequence));
        if (occurredUtc.Offset != TimeSpan.Zero) throw new ArgumentException("Event time must be UTC.", nameof(occurredUtc));
        EventId = eventId;
        SessionId = sessionId;
        Generation = generation;
        Sequence = sequence;
        EventType = eventType;
        OccurredUtc = occurredUtc;
    }

    public string EventId { get; }
    public string SessionId { get; }
    public long Generation { get; }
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
        ProductRunAbsenceEvidenceKind evidenceKind,
        DateTimeOffset confirmedUtc,
        string evidenceRef)
    {
        if (observedVersion < 0) throw new ArgumentOutOfRangeException(nameof(observedVersion));
        if (observedOwnerEpoch < 1) throw new ArgumentOutOfRangeException(nameof(observedOwnerEpoch));
        ArgumentNullException.ThrowIfNull(process);
        if (!Enum.IsDefined(evidenceKind)) throw new ArgumentOutOfRangeException(nameof(evidenceKind));
        if (confirmedUtc.Offset != TimeSpan.Zero) throw new ArgumentException("Confirmation time must be UTC.", nameof(confirmedUtc));
        ArgumentException.ThrowIfNullOrWhiteSpace(evidenceRef);
        ObservedVersion = observedVersion;
        ObservedOwnerEpoch = observedOwnerEpoch;
        Process = process;
        EvidenceKind = evidenceKind;
        ConfirmedUtc = confirmedUtc;
        EvidenceRef = evidenceRef;
    }

    public long ObservedVersion { get; }
    public long ObservedOwnerEpoch { get; }
    public ProductRunProcessIdentity Process { get; }
    public ProductRunAbsenceEvidenceKind EvidenceKind { get; }
    public DateTimeOffset ConfirmedUtc { get; }
    public string EvidenceRef { get; }
}

internal delegate Sha256Digest ProductRunDigestComputer(ReadOnlySpan<byte> bytes);

internal static class ProductRunContractGuards
{
    public static void RequireVerifiedDocument(
        CanonicalDocument document,
        string projection,
        ProductRunDigestComputer computeDigest)
    {
        if (!string.Equals(document.Projection, projection, StringComparison.Ordinal))
        {
            throw new ArgumentException($"Document projection must be {projection}.", nameof(document));
        }
        var computed = computeDigest(document.CanonicalBytes.Span);
        if (computed != document.Digest)
        {
            throw new ArgumentException("Canonical document digest does not match its bytes.", nameof(document));
        }
    }

    public static void RequireTaggedIdentity(string value, string prefix)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.StartsWith(prefix, StringComparison.Ordinal) ||
            value.Length != prefix.Length + 64 ||
            value[prefix.Length..].Any(character => character is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
        {
            throw new ArgumentException($"Identity must use {prefix}<lowercase-sha256>.", nameof(value));
        }
    }

    public static void RequireDigest(Sha256Digest digest, string parameterName)
    {
        if (digest.Hex is null || digest.Hex.Length != 64)
        {
            throw new ArgumentException("A non-default SHA-256 digest is required.", parameterName);
        }
    }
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
