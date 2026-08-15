using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Package;

public sealed record PackagePayloadSelection
{
    public PackagePayloadSelection(CanonicalRelativePath relativePath, string payloadType)
    {
        if (string.IsNullOrWhiteSpace(relativePath.Value))
        {
            throw new ArgumentException("Payload relative path is required.", nameof(relativePath));
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(payloadType);
        RelativePath = relativePath;
        PayloadType = payloadType;
    }

    public CanonicalRelativePath RelativePath { get; }
    public string PayloadType { get; }
}

public sealed record PackageRequest(
    OperationId OperationId,
    BuildRecordId BuildRecordId,
    string ProductId,
    string ProductVersion,
    string ReleaseChannel,
    string VariantId,
    string PlatformReleaseId,
    string Target,
    string PackagingProfileId,
    string PackagingProfileVersion,
    IReadOnlyList<string> Capabilities,
    IReadOnlyList<string> Extensions,
    IReadOnlyList<PackagePayloadSelection> Payloads,
    DateTimeOffset CreatedUtc);

public sealed record PackageResult(
    CandidateSnapshot Candidate,
    CanonicalDocument PayloadManifest,
    CanonicalDocument DistributionManifest,
    Sha256Digest UnsignedManifestDigest,
    SignatureResult Signature,
    ReadOnlyMemory<byte> DistributionBytes);

public sealed record PackagedPayload(
    CanonicalRelativePath RelativePath,
    string PayloadType,
    string MediaType,
    Sha256Digest Digest,
    ReadOnlyMemory<byte> Bytes);

public sealed record VerifiedPackagedDistribution(
    CandidateId CandidateId,
    DistributionId DistributionId,
    CanonicalDocument PayloadManifest,
    CanonicalDocument DistributionManifest,
    Sha256Digest UnsignedManifestDigest,
    IReadOnlyList<PackagedPayload> Payloads);

public static class PackageErrorCodes
{
    public const string InvalidRequest = "PEP.PACKAGE.INVALID_REQUEST";
    public const string MissingPayload = "PEP.PACKAGE.MISSING_PAYLOAD";
    public const string PayloadConflict = "PEP.PACKAGE.PAYLOAD_CONFLICT";
    public const string SensitivePath = "PEP.PACKAGE.SENSITIVE_PATH";
    public const string SignerRejected = "PEP.PACKAGE.SIGNER_REJECTED";
    public const string IntegrityFailure = "PEP.PACKAGE.INTEGRITY_FAILURE";
}

public sealed class PackageException : Exception
{
    public PackageException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
