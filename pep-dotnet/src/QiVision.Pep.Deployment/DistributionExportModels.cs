namespace QiVision.Pep.Deployment;

public static class DistributionExportErrorCodes
{
    public const string InvalidRequest = "PEP.EXPORT.INVALID_REQUEST";
    public const string DestinationConflict = "PEP.EXPORT.DESTINATION_CONFLICT";
    public const string IntegrityFailure = "PEP.EXPORT.INTEGRITY_FAILURE";
    public const string IoFailure = "PEP.EXPORT.IO_FAILURE";
}

public sealed class DistributionExportException : Exception
{
    public DistributionExportException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
