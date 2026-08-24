using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Contracts.Application;

public sealed record LocalTrustState(
    string TrustDomain,
    long RootGeneration,
    Sha256Digest RootDigest,
    DateTimeOffset ValidFromUtc,
    DateTimeOffset ExpiresUtc);

public sealed record TrustVerificationResult(
    CanonicalDocument VerificationReport);

public sealed record TrustUpdateResult(
    CanonicalDocument VerificationReport,
    LocalTrustState CurrentState);
