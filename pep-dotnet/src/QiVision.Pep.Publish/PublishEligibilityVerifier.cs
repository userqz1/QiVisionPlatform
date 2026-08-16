using System.Globalization;
using System.Text;
using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Package;

namespace QiVision.Pep.Publish;

internal static class PublishEligibilityVerifier
{
    public static VerifiedPackagedDistribution Verify(
        SealedCandidateContent content,
        string buildRecordJson)
    {
        var candidate = content.Snapshot;
        VerifiedPackagedDistribution packaged;
        try
        {
            packaged = PackagedDistributionCodec.ReadVerified(content.DistributionBytes.Span);
        }
        catch (Exception exception) when (exception is PackageException or ArgumentException)
        {
            throw new PublishException(
                PublishErrorCodes.CandidateIntegrity,
                $"Candidate Distribution failed package verification: {exception.Message}");
        }

        if (packaged.CandidateId != candidate.CandidateId ||
            packaged.DistributionId != candidate.DistributionId ||
            packaged.UnsignedManifestDigest != candidate.UnsignedManifestDigest ||
            packaged.PayloadManifest.Digest != candidate.PayloadManifestDigest)
        {
            throw new PublishException(
                PublishErrorCodes.CandidateIntegrity,
                "Candidate Store identity does not match the verified packaged Distribution.");
        }

        byte[] canonicalRecord;
        try
        {
            canonicalRecord = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(buildRecordJson));
        }
        catch (Exception exception) when (exception is JsonException or PepCanonicalizationException)
        {
            throw new PublishException(PublishErrorCodes.RecordMismatch, $"Build Record is malformed: {exception.Message}");
        }

        using var document = JsonDocument.Parse(canonicalRecord);
        var root = document.RootElement;
        if (String(root, "record_projection") != ProjectionVersions.BuildRecord ||
            String(root, "build_record_id") != candidate.BuildRecordId.Value ||
            String(root, "record_state") != "finalized" ||
            String(root, "outcome") != "succeeded")
        {
            throw new PublishException(
                PublishErrorCodes.RecordNotSucceeded,
                "Only a finalized succeeded Build Record bound to the Candidate can be published.");
        }

        Sha256Digest declaredRecordHash;
        try
        {
            declaredRecordHash = new Sha256Digest(String(root, "record_hash"));
        }
        catch (ArgumentException exception)
        {
            throw new PublishException(PublishErrorCodes.RecordMismatch, $"Build Record hash is invalid: {exception.Message}");
        }
        if (PepIdentityProjection.ComputeBuildRecordHash(canonicalRecord) != declaredRecordHash)
        {
            throw new PublishException(PublishErrorCodes.RecordMismatch, "Build Record hash does not match its frozen projection.");
        }

        var recordCandidate = Object(root, "candidate_distribution");
        if (String(recordCandidate, "candidate_projection") != ProjectionVersions.Candidate ||
            String(recordCandidate, "candidate_id") != candidate.CandidateId.Value ||
            String(recordCandidate, "distribution_id") != candidate.DistributionId.Value ||
            String(recordCandidate, "unsigned_manifest_digest") != candidate.UnsignedManifestDigest.Tagged ||
            String(recordCandidate, "payload_manifest_digest") != candidate.PayloadManifestDigest.Tagged ||
            String(recordCandidate, "candidate_ref") != CandidateReference(candidate.CandidateId) ||
            !TryUtc(String(recordCandidate, "sealed_utc"), out var sealedUtc) ||
            sealedUtc != candidate.SealedUtc.ToUniversalTime())
        {
            throw new PublishException(
                PublishErrorCodes.RecordMismatch,
                "Succeeded Build Record does not bind the exact sealed Candidate identity.");
        }

        using var manifest = JsonDocument.Parse(packaged.DistributionManifest.CanonicalBytes);
        var manifestRoot = manifest.RootElement;
        if (String(manifestRoot, "build_record_locator") != $"pep://build-records/{candidate.BuildRecordId}")
        {
            throw new PublishException(
                PublishErrorCodes.CandidateIntegrity,
                "Distribution Manifest does not locate the Candidate's succeeded Build Record.");
        }

        ValidatePackageFacts(root, candidate, packaged, String(manifestRoot, "signature"));

        return packaged;
    }

    private static void ValidatePackageFacts(
        JsonElement record,
        CandidateSnapshot candidate,
        VerifiedPackagedDistribution packaged,
        string signature)
    {
        if (!record.TryGetProperty("stages", out var stages) || stages.ValueKind != JsonValueKind.Array)
        {
            throw new PublishException(PublishErrorCodes.RecordMismatch, "Succeeded Build Record requires package stage facts.");
        }
        var packageStages = stages.EnumerateArray()
            .Where(stage =>
                stage.ValueKind == JsonValueKind.Object &&
                stage.TryGetProperty("stage", out var name) &&
                name.ValueKind == JsonValueKind.String &&
                name.GetString() == "package")
            .ToArray();
        if (packageStages.Length != 1 || String(packageStages[0], "outcome") != "PASS")
        {
            throw new PublishException(PublishErrorCodes.RecordMismatch, "Succeeded Build Record requires exactly one passing package stage.");
        }
        var facts = Object(packageStages[0], "facts");
        if (String(facts, "distribution_id") != candidate.DistributionId.Value ||
            String(facts, "payload_manifest_digest") != candidate.PayloadManifestDigest.Tagged ||
            String(facts, "manifest_signature") != signature)
        {
            throw new PublishException(PublishErrorCodes.RecordMismatch, "Package stage facts do not match the verified Distribution.");
        }

        if (!record.TryGetProperty("outputs", out var outputs) ||
            outputs.ValueKind != JsonValueKind.Array ||
            !outputs.EnumerateArray().Any(output =>
                output.ValueKind == JsonValueKind.Object &&
                output.TryGetProperty("path", out var path) &&
                path.GetString() == "distribution-manifest.json" &&
                output.TryGetProperty("hash", out var hash) &&
                hash.GetString() == packaged.DistributionManifest.Digest.Tagged))
        {
            throw new PublishException(PublishErrorCodes.RecordMismatch, "Build Record does not bind the exact signed Distribution Manifest output.");
        }
    }

    private static string CandidateReference(CandidateId candidateId)
    {
        const string prefix = "candidate-sha256-";
        if (!candidateId.Value.StartsWith(prefix, StringComparison.Ordinal) ||
            candidateId.Value.Length != prefix.Length + 64)
        {
            throw new PublishException(PublishErrorCodes.RecordMismatch, "Candidate ID is not a frozen SHA-256 identity.");
        }
        return $"pep://candidate-distributions/{ProjectionVersions.Candidate}/sha256/{candidateId.Value[prefix.Length..]}";
    }

    private static JsonElement Object(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Object)
        {
            throw new PublishException(PublishErrorCodes.RecordMismatch, $"Build Record requires object '{name}'.");
        }
        return value;
    }

    private static string String(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value) ||
            value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw new PublishException(PublishErrorCodes.RecordMismatch, $"Required string '{name}' is missing.");
        }
        return value.GetString()!;
    }

    private static bool TryUtc(string text, out DateTimeOffset value)
    {
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) &&
            parsed.Offset == TimeSpan.Zero)
        {
            value = parsed.ToUniversalTime();
            return true;
        }
        value = default;
        return false;
    }
}
