namespace QiVision.ProductLifecycle;

public static class LifecycleErrorCodes
{
    public const string InvalidRequest = "PRODUCT.LIFECYCLE.INVALID_REQUEST";
    public const string IntegrityFailure = "PRODUCT.LIFECYCLE.INTEGRITY_FAILURE";
    public const string VersionConflict = "PRODUCT.LIFECYCLE.VERSION_CONFLICT";
    public const string NotFound = "PRODUCT.LIFECYCLE.NOT_FOUND";
    public const string IoFailure = "PRODUCT.LIFECYCLE.IO_FAILURE";
}

public sealed class LifecycleException : Exception
{
    public LifecycleException(string code, string message, Exception? innerException = null)
        : base(message, innerException) => Code = code;

    public string Code { get; }
}

public sealed record PublicationBindingSidecar(
    string Schema,
    string ReleaseKey,
    string CandidateId,
    string DistributionId,
    string PublicationId,
    DateTimeOffset PublishedUtc,
    long BindingVersion,
    string DistributionManifestDigest);

public sealed record VerifiedExport(
    string ProductId,
    string ProductVersion,
    string CandidateId,
    string DistributionId,
    string ReleaseKey,
    string PublicationId,
    string ManifestDigest,
    string TreeDigest,
    IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Files);

public enum InstallOperationState
{
    Started,
    Completed
}

public sealed record InstallOperation(
    string Schema,
    string OperationId,
    string ProductId,
    string DistributionId,
    string SourceTreeDigest,
    InstallOperationState State,
    DateTimeOffset StartedUtc,
    DateTimeOffset? CompletedUtc);

public sealed record InstalledVersion(
    string ProductId,
    string ProductVersion,
    string DistributionId,
    string CandidateId,
    string ReleaseKey,
    string PublicationId,
    string TreeDigest,
    string VersionDirectory);

public sealed record InstallResult(
    string OperationId,
    InstalledVersion Version,
    bool Replayed);

public enum InstallCrashPoint
{
    None,
    BeforeVersionVisible,
    AfterVersionVisible
}
