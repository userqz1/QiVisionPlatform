namespace QiVision.Pep.Testing;

public enum PepCrashPoint
{
    StartAfterRecordDraft,
    AttachPlanAfterBlobPut,
    SealAfterCandidateSeal,
    FinalizeAfterRecordFinalize,
    PublishAfterBindingCommit
}

public interface IPepCrashInjector
{
    ValueTask HitAsync(PepCrashPoint point, string operationIdentity, CancellationToken cancellationToken);
}

public sealed class NoOpPepCrashInjector : IPepCrashInjector
{
    public ValueTask HitAsync(PepCrashPoint point, string operationIdentity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.CompletedTask;
    }
}

public sealed class SelectedPointCrashInjector(PepCrashPoint selectedPoint) : IPepCrashInjector
{
    public ValueTask HitAsync(PepCrashPoint point, string operationIdentity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (point == selectedPoint)
        {
            throw new PepInjectedCrashException(point, operationIdentity);
        }

        return ValueTask.CompletedTask;
    }
}

public sealed class PepInjectedCrashException(PepCrashPoint point, string operationIdentity)
    : Exception($"Injected crash at {point} for {operationIdentity}.")
{
    public PepCrashPoint Point { get; } = point;
    public string OperationIdentity { get; } = operationIdentity;
}
