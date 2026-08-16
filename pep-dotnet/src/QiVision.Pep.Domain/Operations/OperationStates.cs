namespace QiVision.Pep.Domain.Operations;

public enum DerivationState
{
    Initializing,
    Queued,
    Running,
    CancelRequested,
    Succeeded,
    Failed,
    Canceled
}

public enum DerivationStage
{
    Initialize,
    Validate,
    Resolve,
    Materialize,
    Build,
    Conformance,
    Package,
    SealCandidate,
    FinalizeRecord
}

public enum PublishState
{
    Initializing,
    Validating,
    Committing,
    Succeeded,
    Failed
}

public enum CandidateStorageState
{
    Staging,
    Sealed,
    Quarantined
}

public static class OperationStateMachine
{
    public static bool IsTerminal(this DerivationState state) =>
        state is DerivationState.Succeeded or DerivationState.Failed or DerivationState.Canceled;

    public static bool IsTerminal(this PublishState state) =>
        state is PublishState.Succeeded or PublishState.Failed;

    public static bool CanTransition(DerivationState from, DerivationState to) => (from, to) switch
    {
        (DerivationState.Initializing, DerivationState.Queued or DerivationState.Failed) => true,
        (DerivationState.Queued, DerivationState.Running or DerivationState.CancelRequested or DerivationState.Failed) => true,
        (DerivationState.Running, DerivationState.Running or DerivationState.CancelRequested or DerivationState.Succeeded or DerivationState.Failed) => true,
        (DerivationState.CancelRequested, DerivationState.Canceled or DerivationState.Failed) => true,
        _ => false
    };

    public static bool CanTransition(PublishState from, PublishState to, bool bindingVisible) => (from, to, bindingVisible) switch
    {
        (PublishState.Initializing, PublishState.Validating or PublishState.Failed, false) => true,
        (PublishState.Validating, PublishState.Committing or PublishState.Failed, false) => true,
        (PublishState.Committing, PublishState.Failed, false) => true,
        (PublishState.Committing, PublishState.Succeeded, true) => true,
        _ => false
    };

    public static bool CanTransition(CandidateStorageState from, CandidateStorageState to) => (from, to) switch
    {
        (CandidateStorageState.Staging, CandidateStorageState.Sealed or CandidateStorageState.Quarantined) => true,
        (CandidateStorageState.Sealed, CandidateStorageState.Quarantined) => true,
        _ => false
    };
}
