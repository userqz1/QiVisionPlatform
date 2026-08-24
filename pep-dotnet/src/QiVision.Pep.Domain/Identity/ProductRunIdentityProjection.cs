using System.Text.Json;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Errors;

namespace QiVision.Pep.Domain.Identity;

/// <summary>
/// Additive identity projections for immutable Product Run inputs. Mutable Run Session records and
/// Local Supervision messages deliberately have no content-addressed identity projection.
/// </summary>
public static class ProductRunIdentityProjection
{
    public static Sha256Digest ComputeProductLaunchDigest(ReadOnlySpan<byte> canonicalJson) =>
        ComputeExactSchemaDigest(canonicalJson, ProjectionVersions.ProductLaunch);

    public static Sha256Digest ComputeEngineeringKitSnapshotDigest(ReadOnlySpan<byte> canonicalJson) =>
        ComputeExactSchemaDigest(canonicalJson, ProjectionVersions.EngineeringKit);

    public static Sha256Digest ComputeDevelopmentRunConfigurationDigest(ReadOnlySpan<byte> canonicalJson) =>
        ComputeExactSchemaDigest(canonicalJson, ProjectionVersions.DevelopmentRunConfiguration);

    public static Sha256Digest ComputeResolvedRunPlanDigest(ReadOnlySpan<byte> canonicalJson) =>
        ComputeExactSchemaDigest(canonicalJson, ProjectionVersions.ResolvedRunPlan);

    public static string ComputeResolvedRunPlanId(ReadOnlySpan<byte> canonicalJson) =>
        $"run-plan-sha256-{ComputeResolvedRunPlanDigest(canonicalJson).Hex}";

    private static Sha256Digest ComputeExactSchemaDigest(ReadOnlySpan<byte> json, string expectedSchema)
    {
        var canonical = CanonicalJson.Canonicalize(json);
        if (!canonical.AsSpan().SequenceEqual(json))
        {
            throw new PepCanonicalizationException(
                PepDomainErrorCodes.SchemaInvalid,
                $"{expectedSchema} identity bytes must already be canonical JCS.");
        }

        using var document = JsonDocument.Parse(canonical);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("schema", out var schema) ||
            !string.Equals(schema.GetString(), expectedSchema, StringComparison.Ordinal))
        {
            throw new PepCanonicalizationException(
                PepDomainErrorCodes.SchemaVersion,
                $"Identity input must declare schema '{expectedSchema}'.");
        }

        return Sha256Digest.Compute(canonical);
    }
}
