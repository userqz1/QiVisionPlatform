namespace QiVision.Pep.Domain.Canonicalization;

public sealed class PepCanonicalizationException : Exception
{
    public PepCanonicalizationException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
