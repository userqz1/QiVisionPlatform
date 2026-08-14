using System.Text.Json;
using System.Text.RegularExpressions;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Materializer;

public sealed class CompositionMaterializer
{
    private const string JsonMediaType = "application/json";
    private static readonly Regex DottedIdPattern = new(
        "^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)*$",
        RegexOptions.CultureInvariant);

    private static readonly IReadOnlyDictionary<string, string> ArtifactPaths =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [MaterializedArtifactTypes.CompositionManifest] = MaterializedArtifactPaths.CompositionManifest,
            [MaterializedArtifactTypes.ModuleRegistrations] = MaterializedArtifactPaths.ModuleRegistrations,
            [MaterializedArtifactTypes.BrandIndex] = MaterializedArtifactPaths.BrandIndex,
            [MaterializedArtifactTypes.InstallDescriptor] = MaterializedArtifactPaths.InstallDescriptor,
            [MaterializedArtifactTypes.DefaultWorkspace] = MaterializedArtifactPaths.DefaultWorkspace
        };

    public MaterializedComposition Materialize(MaterializationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan = PlanCoreReader.Read(request.PlanCore);
        var templates = ReadTemplates(plan, request.TemplateAssets);
        var workspace = templates.Single(item => item.PlanBinding.TemplateKind == "workspace");
        var brand = templates.Single(item => item.PlanBinding.TemplateKind == "brand");
        var templateDescriptors = templates
            .Select(CreateTemplateDescriptor)
            .OrderBy(item => item.TemplateId, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ThenBy(item => item.PlanHash, StringComparer.Ordinal)
            .ToArray();
        var product = new ProductDescriptor(
            plan.Definition.ProductId,
            plan.Definition.ProductVersion,
            plan.Definition.DefinitionSemanticDigest);
        var outputDescriptors = ArtifactPaths
            .Select(item => new OutputDescriptor(item.Key, item.Value))
            .OrderBy(item => item.Path, StringComparer.Ordinal)
            .ToArray();

        var artifacts = new List<MaterializedArtifact>
        {
            CreateArtifact(
                MaterializedArtifactTypes.CompositionManifest,
                new CompositionManifestDocument(
                    "pep.composition-manifest/v1",
                    ProjectionVersions.PlanCore,
                    request.PlanCore.Digest.Tagged,
                    product,
                    plan.PlatformReleaseId,
                    plan.ResolvedCapabilities.Select(item => $"{item.CapabilityId}@{item.Version}").Order(StringComparer.Ordinal).ToArray(),
                    plan.Extensions.Select(item => $"{item.ExtensionId}@{item.Version}").Order(StringComparer.Ordinal).ToArray(),
                    templateDescriptors,
                    SortedDictionary(plan.LicenseFeatures),
                    outputDescriptors)),
            CreateArtifact(
                MaterializedArtifactTypes.ModuleRegistrations,
                CreateModuleRegistrations(plan, request.PlanCore.Digest)),
            CreateArtifact(
                MaterializedArtifactTypes.BrandIndex,
                new BrandIndexDocument(
                    "pep.brand-index/v1",
                    request.PlanCore.Digest.Tagged,
                    CreateTemplateDescriptor(brand),
                    brand.Document.Brand!.DisplayName,
                    brand.Document.Brand.Resources
                        .OrderBy(item => item.ResourceId, StringComparer.Ordinal)
                        .ThenBy(item => item.Path, StringComparer.Ordinal)
                        .ToArray())),
            CreateArtifact(
                MaterializedArtifactTypes.InstallDescriptor,
                new InstallDescriptorDocument(
                    "pep.install-descriptor/v1",
                    request.PlanCore.Digest.Tagged,
                    product,
                    CreateInstallItems(plan))),
            CreateArtifact(
                MaterializedArtifactTypes.DefaultWorkspace,
                new DefaultWorkspaceDocument(
                    "pep.default-workspace/v1",
                    request.PlanCore.Digest.Tagged,
                    CreateTemplateDescriptor(workspace),
                    workspace.Document.Workspace!.LayoutId,
                    workspace.Document.Workspace.Panels
                        .OrderBy(item => item.Order)
                        .ThenBy(item => item.PanelId, StringComparer.Ordinal)
                        .ThenBy(item => item.ContributionId, StringComparer.Ordinal)
                        .ToArray()))
        };

        ValidateClosedOutputSet(artifacts);
        return new MaterializedComposition(
            request.PlanCore.Digest,
            artifacts.OrderBy(item => item.Path.Value, StringComparer.Ordinal).ToArray());
    }

    private static IReadOnlyList<InputTemplate> ReadTemplates(
        PlanCoreModel plan,
        IReadOnlyList<VerifiedMaterializationAsset> inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var byIdentity = new Dictionary<string, VerifiedMaterializationAsset>(StringComparer.Ordinal);
        foreach (var input in inputs)
        {
            if (input is null || input.Identity is null)
            {
                throw new MaterializationException(MaterializerErrorCodes.InputIntegrity, "Template input and identity must not be null.");
            }

            var key = TemplateKey(
                input.Identity.TemplateId,
                input.Identity.Version,
                input.Identity.TemplateKind,
                input.Identity.PlanHash);
            if (!byIdentity.TryAdd(key, input))
            {
                throw new MaterializationException(
                    MaterializerErrorCodes.InputIntegrity,
                    $"Template input appears more than once: '{input.Identity.TemplateId}@{input.Identity.Version}'.");
            }
        }

        var result = new List<InputTemplate>();
        foreach (var binding in plan.Templates)
        {
            var key = TemplateKey(binding.TemplateId, binding.Version, binding.TemplateKind, binding.Hash);
            if (!byIdentity.Remove(key, out var input))
            {
                throw new MaterializationException(
                    MaterializerErrorCodes.MissingAsset,
                    $"Plan Template '{binding.TemplateId}@{binding.Version}' has no exactly matching verified input asset.");
            }

            var ownedInput = input with { Bytes = input.Bytes.ToArray() };
            ValidateBytesDigest(ownedInput, binding);
            var document = ReadTemplateDocument(ownedInput);
            ValidateTemplateDocument(document, ownedInput.Identity, binding, plan);
            result.Add(new InputTemplate(binding, ownedInput, document));
        }

        if (byIdentity.Count > 0)
        {
            var extra = byIdentity.Values.OrderBy(item => item.Identity.TemplateId, StringComparer.Ordinal).First();
            throw new MaterializationException(
                MaterializerErrorCodes.InputIntegrity,
                $"Verified Template '{extra.Identity.TemplateId}@{extra.Identity.Version}' is not bound by the Plan.");
        }

        return result;
    }

    private static void ValidateBytesDigest(VerifiedMaterializationAsset input, TemplateBinding binding)
    {
        var actual = Sha256Digest.Compute(input.Bytes.Span);
        if (actual != input.VerifiedBytesDigest)
        {
            throw new MaterializationException(
                MaterializerErrorCodes.InputIntegrity,
                $"Template '{binding.TemplateId}@{binding.Version}' bytes changed after caller verification.");
        }

        if (TryParseSha256(binding.Hash, out var planDigest) && actual != planDigest)
        {
            throw new MaterializationException(
                MaterializerErrorCodes.InputIntegrity,
                $"Template '{binding.TemplateId}@{binding.Version}' bytes do not match the Plan hash.");
        }
    }

    private static MaterializerTemplateDocument ReadTemplateDocument(VerifiedMaterializationAsset input)
    {
        try
        {
            _ = CanonicalJson.Canonicalize(input.Bytes.Span);
            return JsonSerializer.Deserialize<MaterializerTemplateDocument>(input.Bytes.Span, MaterializerJson.Options)
                ?? throw new MaterializationException(MaterializerErrorCodes.InputIntegrity, "Template input is empty.");
        }
        catch (MaterializationException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or PepCanonicalizationException)
        {
            throw new MaterializationException(
                MaterializerErrorCodes.InputIntegrity,
                $"Template '{input.Identity.TemplateId}@{input.Identity.Version}' does not match the strict materializer input shape.",
                exception);
        }
    }

    private static void ValidateTemplateDocument(
        MaterializerTemplateDocument document,
        MaterializationAssetIdentity identity,
        TemplateBinding binding,
        PlanCoreModel plan)
    {
        if (!string.Equals(document.Schema, MaterializerJson.TemplateSchema, StringComparison.Ordinal) ||
            !string.Equals(document.TemplateId, identity.TemplateId, StringComparison.Ordinal) ||
            !string.Equals(document.Version, identity.Version, StringComparison.Ordinal) ||
            !string.Equals(document.TemplateKind, identity.TemplateKind, StringComparison.Ordinal) ||
            !string.Equals(document.TemplateId, binding.TemplateId, StringComparison.Ordinal) ||
            !string.Equals(document.Version, binding.Version, StringComparison.Ordinal) ||
            !string.Equals(document.TemplateKind, binding.TemplateKind, StringComparison.Ordinal))
        {
            throw new MaterializationException(
                MaterializerErrorCodes.InputIntegrity,
                $"Template document identity does not match Plan binding '{binding.TemplateId}@{binding.Version}'.");
        }

        if (!MaterializedArtifactTypes.All.Contains(document.ArtifactType, StringComparer.Ordinal))
        {
            throw new MaterializationException(
                MaterializerErrorCodes.UnsupportedArtifactType,
                $"Template '{document.TemplateId}' requests artifact type '{document.ArtifactType}' outside the closed materialization list.");
        }

        if (document.TemplateKind == "workspace")
        {
            if (document.ArtifactType != MaterializedArtifactTypes.DefaultWorkspace || document.Workspace is null || document.Brand is not null)
            {
                throw new MaterializationException(
                    MaterializerErrorCodes.UnsupportedArtifactType,
                    "Workspace Template must exclusively produce the default_workspace artifact.");
            }

            ValidateWorkspace(document.Workspace, plan);
            return;
        }

        if (document.TemplateKind == "brand")
        {
            if (document.ArtifactType != MaterializedArtifactTypes.BrandIndex || document.Brand is null || document.Workspace is not null)
            {
                throw new MaterializationException(
                    MaterializerErrorCodes.UnsupportedArtifactType,
                    "Brand Template must exclusively produce the brand_index artifact.");
            }

            ValidateBrand(document.Brand);
            return;
        }

        throw new MaterializationException(
            MaterializerErrorCodes.InputIntegrity,
            $"Unknown Template kind '{document.TemplateKind}'.");
    }

    private static void ValidateWorkspace(WorkspaceTemplatePayload workspace, PlanCoreModel plan)
    {
        if (workspace.Panels is null || !IsDottedId(workspace.LayoutId))
        {
            throw new MaterializationException(MaterializerErrorCodes.InputIntegrity, "Workspace layout ID or panel list is invalid.");
        }

        var availableContributions = plan.ResolvedCapabilities
            .SelectMany(item => item.Contributions ?? [])
            .ToHashSet(StringComparer.Ordinal);
        var panelIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var panel in workspace.Panels)
        {
            if (panel is null || !IsDottedId(panel.PanelId) || !panelIds.Add(panel.PanelId) || panel.Order < 0 ||
                panel.Dock is not ("left" or "right" or "top" or "bottom" or "document"))
            {
                throw new MaterializationException(
                    MaterializerErrorCodes.InputIntegrity,
                    "Workspace panels require unique IDs, non-negative order, and a supported dock value.");
            }

            if (!availableContributions.Contains(panel.ContributionId))
            {
                throw new MaterializationException(
                    MaterializerErrorCodes.MissingContribution,
                    $"Workspace panel '{panel.PanelId}' references missing contribution '{panel.ContributionId}'.");
            }
        }
    }

    private static void ValidateBrand(BrandTemplatePayload brand)
    {
        if (string.IsNullOrWhiteSpace(brand.DisplayName) || brand.Resources is null)
        {
            throw new MaterializationException(MaterializerErrorCodes.InputIntegrity, "Brand display name must not be empty.");
        }

        var resourceIds = new HashSet<string>(StringComparer.Ordinal);
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var resource in brand.Resources)
        {
            if (resource is null || !IsDottedId(resource.ResourceId) || !resourceIds.Add(resource.ResourceId) ||
                string.IsNullOrWhiteSpace(resource.MediaType) || string.IsNullOrWhiteSpace(resource.Sha256))
            {
                throw new MaterializationException(MaterializerErrorCodes.InputIntegrity, "Brand resources require unique IDs and media types.");
            }

            try
            {
                _ = new CanonicalRelativePath(resource.Path);
                if (!resource.Sha256.StartsWith("sha256:", StringComparison.Ordinal))
                {
                    throw new ArgumentException("Brand resource digest must use the tagged SHA-256 form.", nameof(resource));
                }
                _ = new Sha256Digest(resource.Sha256);
            }
            catch (ArgumentException exception)
            {
                throw new MaterializationException(
                    MaterializerErrorCodes.InputIntegrity,
                    $"Brand resource '{resource.ResourceId}' has an invalid path or SHA-256.",
                    exception);
            }

            if (!paths.Add(resource.Path))
            {
                throw new MaterializationException(
                    MaterializerErrorCodes.PathConflict,
                    $"Brand resource path appears more than once: '{resource.Path}'.");
            }
        }
    }

    private static ModuleRegistrationsDocument CreateModuleRegistrations(PlanCoreModel plan, Sha256Digest planDigest)
    {
        var modules = plan.ResolvedCapabilities
            .Select(item => new ModuleDescriptor(
                "capability",
                item.CapabilityId,
                item.Version,
                item.Artifacts.OrderBy(artifact => artifact.Path, StringComparer.Ordinal).ToArray()))
            .Concat(plan.Extensions.Select(item => new ModuleDescriptor(
                "extension",
                item.ExtensionId,
                item.Version,
                item.Artifacts.OrderBy(artifact => artifact.Path, StringComparer.Ordinal).ToArray())))
            .OrderBy(item => item.OwnerKind, StringComparer.Ordinal)
            .ThenBy(item => item.OwnerId, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ToArray();
        var registrations = plan.ResolvedCapabilities
            .SelectMany(capability => (capability.Contributions ?? []).Select(contribution => new ContributionRegistration(
                contribution,
                "capability",
                capability.CapabilityId)))
            .OrderBy(item => item.ContributionId, StringComparer.Ordinal)
            .ThenBy(item => item.OwnerId, StringComparer.Ordinal)
            .ToArray();
        var duplicate = registrations
            .GroupBy(item => item.ContributionId, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new MaterializationException(
                MaterializerErrorCodes.InputIntegrity,
                $"Contribution ID '{duplicate.Key}' has multiple owners.");
        }

        return new ModuleRegistrationsDocument(
            "pep.module-registrations/v1",
            planDigest.Tagged,
            modules,
            registrations);
    }

    private static IReadOnlyList<InstallItem> CreateInstallItems(PlanCoreModel plan) =>
        plan.ResolvedCapabilities
            .SelectMany(owner => owner.Artifacts.Select(artifact => new InstallItem(
                artifact.Path,
                artifact.Hash,
                "capability",
                owner.CapabilityId,
                owner.Version)))
            .Concat(plan.Extensions.SelectMany(owner => owner.Artifacts.Select(artifact => new InstallItem(
                artifact.Path,
                artifact.Hash,
                "extension",
                owner.ExtensionId,
                owner.Version))))
            .OrderBy(item => item.Path, StringComparer.Ordinal)
            .ToArray();

    private static MaterializedTemplateDescriptor CreateTemplateDescriptor(InputTemplate template) => new(
        template.PlanBinding.TemplateId,
        template.PlanBinding.Version,
        template.PlanBinding.TemplateKind,
        template.PlanBinding.Hash,
        template.Input.VerifiedBytesDigest.Tagged);

    private static MaterializedArtifact CreateArtifact<T>(string artifactType, T document)
    {
        if (!ArtifactPaths.TryGetValue(artifactType, out var path))
        {
            throw new MaterializationException(
                MaterializerErrorCodes.UnsupportedArtifactType,
                $"Artifact type '{artifactType}' is outside the closed materialization list.");
        }

        var canonicalPath = new CanonicalRelativePath(path);
        var bytes = CanonicalJson.Serialize(document, MaterializerJson.Options);
        return new MaterializedArtifact(
            artifactType,
            canonicalPath,
            JsonMediaType,
            Sha256Digest.Compute(bytes),
            bytes);
    }

    private static void ValidateClosedOutputSet(IReadOnlyList<MaterializedArtifact> artifacts)
    {
        var expectedTypes = MaterializedArtifactTypes.All.Order(StringComparer.Ordinal).ToArray();
        var actualTypes = artifacts.Select(item => item.ArtifactType).Order(StringComparer.Ordinal).ToArray();
        if (!actualTypes.SequenceEqual(expectedTypes, StringComparer.Ordinal))
        {
            throw new MaterializationException(
                MaterializerErrorCodes.UnsupportedArtifactType,
                "Materialization output differs from the five-artifact closed list.");
        }

        if (artifacts.Select(item => item.Path.Value).Distinct(StringComparer.Ordinal).Count() != artifacts.Count)
        {
            throw new MaterializationException(MaterializerErrorCodes.PathConflict, "Materialized output paths are not unique.");
        }
    }

    private static SortedDictionary<string, string> SortedDictionary(IReadOnlyDictionary<string, string> source)
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in source)
        {
            result.Add(key, value);
        }

        return result;
    }

    private static string TemplateKey(string id, string version, string kind, string hash) =>
        $"{id}\0{version}\0{kind}\0{hash}";

    private static bool TryParseSha256(string value, out Sha256Digest digest)
    {
        try
        {
            if (value.StartsWith("sha256:", StringComparison.Ordinal) || value.Length == 64)
            {
                digest = new Sha256Digest(value);
                return true;
            }
        }
        catch (ArgumentException)
        {
            // A malformed digest-shaped plan hash is rejected as an integrity mismatch below.
            digest = default;
            return false;
        }

        digest = default;
        return false;
    }

    private static bool IsDottedId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && DottedIdPattern.IsMatch(value);
}
