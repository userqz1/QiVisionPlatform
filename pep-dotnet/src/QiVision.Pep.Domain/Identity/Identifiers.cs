namespace QiVision.Pep.Domain.Identity;

public readonly record struct OperationId(Guid Value)
{
    public static OperationId New() => new(Guid.NewGuid());
    public override string ToString() => $"op-{Value:D}";
}

public readonly record struct PublishOperationId(Guid Value)
{
    public static PublishOperationId New() => new(Guid.NewGuid());
    public override string ToString() => $"pubop-{Value:D}";
}

public readonly record struct BuildRecordId(string Value)
{
    public override string ToString() => Value;
}

public readonly record struct CandidateId(string Value)
{
    public override string ToString() => Value;
}

public readonly record struct DistributionId(string Value)
{
    public override string ToString() => Value;
}

public readonly record struct PublicationId(string Value)
{
    public override string ToString() => Value;
}

public readonly record struct EventId(Guid Value)
{
    public static EventId New() => new(Guid.NewGuid());
    public override string ToString() => $"event-{Value:D}";
}
