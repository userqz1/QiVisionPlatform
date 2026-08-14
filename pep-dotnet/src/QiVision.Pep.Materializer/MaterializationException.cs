namespace QiVision.Pep.Materializer;

public static class MaterializerErrorCodes
{
    public const string InvalidPlan = "PEP.MATERIALIZER.INVALID_PLAN";
    public const string InputIntegrity = "PEP.MATERIALIZER.INPUT_INTEGRITY";
    public const string MissingAsset = "PEP.MATERIALIZER.MISSING_ASSET";
    public const string UnsupportedArtifactType = "PEP.MATERIALIZER.UNSUPPORTED_ARTIFACT_TYPE";
    public const string PathConflict = "PEP.MATERIALIZER.PATH_CONFLICT";
    public const string MissingContribution = "PEP.MATERIALIZER.MISSING_CONTRIBUTION";
}

public sealed class MaterializationException : Exception
{
    public MaterializationException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public MaterializationException(string code, string message, Exception innerException)
        : base(message, innerException)
    {
        Code = code;
    }

    public string Code { get; }
}
