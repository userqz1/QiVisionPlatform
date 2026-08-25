using System.Diagnostics;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.ControlledBuild;

public sealed record BuildInputFile(
    CanonicalRelativePath Path,
    Sha256Digest Digest,
    long SizeBytes,
    string MediaType);

public sealed record StoredBuildInput(
    Sha256Digest Digest,
    ReadOnlyMemory<byte> CanonicalManifest,
    string SourceId,
    string SourceRevision,
    IReadOnlyList<BuildInputFile> Files);

public sealed record BuildProfileOutput(CanonicalRelativePath Path, string MediaType);

public sealed record StoredBuildProfile(
    Sha256Digest Digest,
    ReadOnlyMemory<byte> CanonicalDocument,
    string ProfileId,
    string ProfileVersion,
    string Target,
    string ProjectPath,
    Sha256Digest ExpectedAdapterDigest,
    string ToolchainVersion,
    Sha256Digest ToolchainExecutableDigest,
    Sha256Digest ExpectedToolchainClosureDigest,
    IReadOnlyList<string> EnvironmentAllowlist,
    IReadOnlyList<BuildProfileOutput> Outputs);

public sealed record ControlledBuildRequest(
    OperationId OperationId,
    string BuildRecordId,
    Sha256Digest PlanDigest,
    string Target,
    Sha256Digest BuildInputDigest,
    Sha256Digest BuildProfileDigest,
    Sha256Digest RequestDigest);

public sealed record BuildAdapterIdentity(
    string BuilderId,
    string BuilderVersion,
    Sha256Digest AdapterDigest,
    Sha256Digest ToolchainDigest);

public sealed record ToolchainClosureFile(
    CanonicalRelativePath Path,
    Sha256Digest Digest,
    long SizeBytes);

public sealed record ToolchainClosure(
    Sha256Digest Digest,
    ReadOnlyMemory<byte> CanonicalDocument,
    string Version,
    Sha256Digest ExecutableDigest,
    IReadOnlyList<ToolchainClosureFile> Files);

public interface IBuildToolAdapter
{
    ValueTask<BuildAdapterIdentity> ValidateAndDescribeAsync(
        StoredBuildProfile profile,
        CancellationToken cancellationToken);

    ProcessStartInfo CreateStartInfo(
        StoredBuildProfile profile,
        string workspacePath,
        string publishPath);
}

public sealed record ControlledBuildHostConfiguration
{
    public ControlledBuildHostConfiguration(
        FileBuildContractStore contractStore,
        IBuildToolAdapter adapter,
        Sha256Digest buildInputDigest,
        Sha256Digest buildProfileDigest,
        string workspaceRoot)
    {
        ContractStore = contractStore ?? throw new ArgumentNullException(nameof(contractStore));
        Adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
        if (buildInputDigest == default || buildProfileDigest == default) throw new ArgumentException("Controlled build identities must be non-default SHA-256 values.");
        ArgumentException.ThrowIfNullOrWhiteSpace(workspaceRoot);
        BuildInputDigest = buildInputDigest;
        BuildProfileDigest = buildProfileDigest;
        var profile = ContractStore.ReadProfile(buildProfileDigest);
        ExpectedAdapterDigest = profile.ExpectedAdapterDigest;
        ExpectedToolchainClosureDigest = profile.ExpectedToolchainClosureDigest;
        WorkspaceRoot = Path.GetFullPath(workspaceRoot);
    }

    public FileBuildContractStore ContractStore { get; }
    public IBuildToolAdapter Adapter { get; }
    public Sha256Digest BuildInputDigest { get; }
    public Sha256Digest BuildProfileDigest { get; }
    public Sha256Digest ExpectedAdapterDigest { get; }
    public Sha256Digest ExpectedToolchainClosureDigest { get; }
    public string WorkspaceRoot { get; }
}

public static class ControlledBuildErrorCodes
{
    public const string InvalidRequest = "PEP.CONTROLLED_BUILD.INVALID_REQUEST";
    public const string MissingContract = "PEP.CONTROLLED_BUILD.MISSING_CONTRACT";
    public const string IntegrityFailure = "PEP.CONTROLLED_BUILD.INTEGRITY_FAILURE";
    public const string UnsupportedProfile = "PEP.CONTROLLED_BUILD.UNSUPPORTED_PROFILE";
    public const string OperationConflict = "PEP.CONTROLLED_BUILD.OPERATION_CONFLICT";
    public const string UnknownExecution = "PEP.CONTROLLED_BUILD.UNKNOWN_EXECUTION";
    public const string BuildFailed = "PEP.CONTROLLED_BUILD.BUILD_FAILED";
}

public sealed class ControlledBuildException : Exception
{
    public ControlledBuildException(string code, string message) : base(message) => Code = code;
    public ControlledBuildException(string code, string message, Exception inner) : base(message, inner) => Code = code;
    public string Code { get; }
}
