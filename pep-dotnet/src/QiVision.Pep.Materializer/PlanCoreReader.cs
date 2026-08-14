using System.Text.Json;
using System.Text.RegularExpressions;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Materializer;

internal static partial class PlanCoreReader
{
    public static PlanCoreModel Read(CanonicalDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!string.Equals(document.Projection, ProjectionVersions.PlanCore, StringComparison.Ordinal))
        {
            throw InvalidPlan($"Expected projection '{ProjectionVersions.PlanCore}', got '{document.Projection}'.");
        }

        var suppliedBytes = document.CanonicalBytes.ToArray();
        byte[] canonical;
        try
        {
            canonical = CanonicalJson.Canonicalize(suppliedBytes);
        }
        catch (Exception exception) when (exception is JsonException or PepCanonicalizationException)
        {
            throw InvalidPlan("Plan Core is not valid canonical JSON.", exception);
        }

        if (!canonical.AsSpan().SequenceEqual(suppliedBytes))
        {
            throw InvalidPlan("Plan Core bytes are not the canonical pep.plan-core/v1 representation.");
        }

        if (Sha256Digest.Compute(canonical) != document.Digest)
        {
            throw InvalidPlan("Plan Core bytes do not match the declared digest.");
        }

        PlanCoreModel plan;
        try
        {
            plan = JsonSerializer.Deserialize<PlanCoreModel>(canonical, MaterializerJson.Options)
                ?? throw InvalidPlan("Plan Core is empty.");
        }
        catch (JsonException exception)
        {
            throw InvalidPlan("Plan Core does not match the strict v1 shape.", exception);
        }

        Validate(plan);
        return plan;
    }

    private static void Validate(PlanCoreModel plan)
    {
        if (plan.Definition is null || plan.Extensions is null || plan.LicenseFeatures is null ||
            plan.ResolvedCapabilities is null || plan.Templates is null ||
            plan.ConstraintModelVersion < 0 ||
            string.IsNullOrWhiteSpace(plan.PlatformReleaseId) ||
            string.IsNullOrWhiteSpace(plan.Definition.ProductId) ||
            string.IsNullOrWhiteSpace(plan.Definition.ProductVersion))
        {
            throw InvalidPlan("Plan Core contains an empty identity or invalid Constraint Model version.");
        }

        ValidateIdentifier(plan.Definition.ProductId, "Product ID");
        ValidateVersion(plan.Definition.ProductVersion, "Product version");

        try
        {
            _ = new Sha256Digest(plan.Definition.DefinitionSemanticDigest);
        }
        catch (ArgumentException exception)
        {
            throw InvalidPlan("Definition semantic digest is invalid.", exception);
        }

        if (plan.ResolvedCapabilities.Count == 0)
        {
            throw InvalidPlan("Resolved Capability closure must not be empty.");
        }

        EnsureSortedUnique(
            plan.ResolvedCapabilities,
            item => $"{item.CapabilityId}\0{item.Version}",
            "resolved Capability");
        EnsureSortedUnique(
            plan.Extensions,
            item => $"{item.ExtensionId}\0{item.Version}",
            "Extension");
        EnsureSortedUnique(
            plan.Templates,
            item => $"{item.TemplateId}\0{item.Version}\0{item.Hash}",
            "Template");

        var allArtifactPaths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var capability in plan.ResolvedCapabilities)
        {
            if (capability is null || capability.Artifacts is null)
            {
                throw InvalidPlan("Resolved Capability binding is incomplete.");
            }

            ValidateIdentifier(capability.CapabilityId, "Capability ID");
            ValidateVersion(capability.Version, $"Capability '{capability.CapabilityId}' version");
            ValidateArtifacts(capability.Artifacts, allArtifactPaths, capability.CapabilityId);
            if (capability.Contributions is { } contributions)
            {
                EnsureSortedUnique(contributions, item => item, $"Capability '{capability.CapabilityId}' contribution");
                foreach (var contribution in contributions)
                {
                    ValidateIdentifier(contribution, "Contribution ID");
                }
            }
        }

        foreach (var extension in plan.Extensions)
        {
            if (extension is null || extension.Artifacts is null)
            {
                throw InvalidPlan("Extension binding is incomplete.");
            }

            ValidateIdentifier(extension.ExtensionId, "Extension ID");
            ValidateVersion(extension.Version, $"Extension '{extension.ExtensionId}' version");
            ValidateArtifacts(extension.Artifacts, allArtifactPaths, extension.ExtensionId);
        }

        foreach (var template in plan.Templates)
        {
            if (template is null)
            {
                throw InvalidPlan("Template binding is incomplete.");
            }

            ValidateIdentifier(template.TemplateId, "Template ID");
            ValidateVersion(template.Version, $"Template '{template.TemplateId}' version");
            if (template.TemplateKind is not ("brand" or "workspace") || string.IsNullOrWhiteSpace(template.Hash))
            {
                throw InvalidPlan($"Template '{template.TemplateId}' has an invalid kind or hash.");
            }


            if (template.Hash.StartsWith("sha256:", StringComparison.Ordinal) || template.Hash.Length == 64)
            {
                try
                {
                    _ = new Sha256Digest(template.Hash);
                }
                catch (ArgumentException exception)
                {
                    throw InvalidPlan($"Template '{template.TemplateId}' has a malformed SHA-256 hash.", exception);
                }
            }
        }

        if (plan.Templates.Count(item => item.TemplateKind == "workspace") != 1 ||
            plan.Templates.Count(item => item.TemplateKind == "brand") != 1)
        {
            throw InvalidPlan("Materialization requires exactly one workspace Template and one Brand Template.");
        }

        foreach (var (owner, feature) in plan.LicenseFeatures)
        {
            ValidateIdentifier(owner, "License feature owner");
            ValidateIdentifier(feature, "License feature ID");
        }
    }

    private static void ValidateArtifacts(
        IReadOnlyList<PlanArtifact> artifacts,
        ISet<string> allPaths,
        string owner)
    {
        EnsureSortedUnique(artifacts, item => item.Path, $"'{owner}' artifact");
        foreach (var artifact in artifacts)
        {
            if (artifact is null)
            {
                throw InvalidPlan($"'{owner}' has an incomplete artifact binding.");
            }

            try
            {
                _ = new CanonicalRelativePath(artifact.Path);
            }
            catch (ArgumentException exception)
            {
                throw InvalidPlan($"'{owner}' has a non-canonical artifact path '{artifact.Path}'.", exception);
            }

            if (string.IsNullOrWhiteSpace(artifact.Hash))
            {
                throw InvalidPlan($"'{owner}' has an empty artifact hash.");
            }

            if (!allPaths.Add(artifact.Path))
            {
                throw new MaterializationException(
                    MaterializerErrorCodes.PathConflict,
                    $"Plan artifact path appears more than once: '{artifact.Path}'.");
            }
        }
    }

    private static void EnsureSortedUnique<T>(
        IReadOnlyList<T> values,
        Func<T, string> key,
        string subject)
    {
        string? previous = null;
        foreach (var value in values)
        {
            if (value is null)
            {
                throw InvalidPlan($"{subject} set contains an incomplete item.");
            }

            var current = key(value);
            if (previous is not null && string.Compare(previous, current, StringComparison.Ordinal) >= 0)
            {
                throw InvalidPlan($"{subject} set is not strictly sorted or contains a duplicate key.");
            }

            previous = current;
        }
    }

    private static void ValidateIdentifier(string value, string subject)
    {
        if (string.IsNullOrWhiteSpace(value) || !DottedIdPattern().IsMatch(value))
        {
            throw InvalidPlan($"{subject} '{value}' is invalid.");
        }
    }

    private static void ValidateVersion(string value, string subject)
    {
        if (string.IsNullOrWhiteSpace(value) || !SemVerPattern().IsMatch(value))
        {
            throw InvalidPlan($"{subject} '{value}' is invalid.");
        }
    }

    private static MaterializationException InvalidPlan(string message, Exception? innerException = null) =>
        innerException is null
            ? new MaterializationException(MaterializerErrorCodes.InvalidPlan, message)
            : new MaterializationException(MaterializerErrorCodes.InvalidPlan, message, innerException);

    [GeneratedRegex("^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex DottedIdPattern();

    [GeneratedRegex("^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z.-]+)?(?:\\+[0-9A-Za-z.-]+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex SemVerPattern();
}
