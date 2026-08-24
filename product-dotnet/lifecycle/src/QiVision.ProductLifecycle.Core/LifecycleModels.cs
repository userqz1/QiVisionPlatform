namespace QiVision.ProductLifecycle;

public static class LifecycleErrorCodes
{
    public const string InvalidRequest = "PRODUCT.LIFECYCLE.INVALID_REQUEST";
    public const string IntegrityFailure = "PRODUCT.LIFECYCLE.INTEGRITY_FAILURE";
    public const string VersionConflict = "PRODUCT.LIFECYCLE.VERSION_CONFLICT";
    public const string NotFound = "PRODUCT.LIFECYCLE.NOT_FOUND";
    public const string IoFailure = "PRODUCT.LIFECYCLE.IO_FAILURE";
    public const string TrustFailure = "PRODUCT.LIFECYCLE.TRUST_FAILURE";
}

public sealed record LocalArtifactTrustState(
    string TrustDomain,
    long RootGeneration,
    string RootDigest,
    DateTimeOffset ValidFromUtc,
    DateTimeOffset ExpiresUtc);

public sealed record ArtifactTrustVerification(
    bool Accepted,
    string Decision,
    IReadOnlyList<string> Reasons,
    long LocalRootGeneration,
    ReadOnlyMemory<byte> VerificationReport);

public sealed record ArtifactTrustUpdateResult(
    bool Accepted,
    IReadOnlyList<string> Reasons,
    LocalArtifactTrustState CurrentState,
    ReadOnlyMemory<byte> VerificationReport);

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
    IReadOnlyList<string> ExecutablePaths,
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
    IReadOnlyList<string> ExecutablePaths,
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

public enum ActivationState
{
    Inactive,
    Active,
    Degraded
}

public sealed record ActiveProductVersion(
    string ProductId,
    string DistributionId,
    string CandidateId,
    string TreeDigest,
    long Generation,
    string OperationId,
    DateTimeOffset ActivatedUtc,
    InstalledVersion Version);

public sealed record ProductActivationStatus(
    string Schema,
    string ProductId,
    ActivationState State,
    ActiveProductVersion? Active,
    string? Warning);

public sealed record ActivationResult(
    string OperationId,
    ActiveProductVersion Active,
    bool Replayed);

public enum ActivationCrashPoint
{
    None,
    BeforePointerVisible,
    AfterPointerVisible
}
