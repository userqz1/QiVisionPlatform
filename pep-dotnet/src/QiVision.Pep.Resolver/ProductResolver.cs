using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Resolver;

public sealed class ProductResolver(IAssetRepository assets, TimeProvider? timeProvider = null)
{
    private readonly IAssetRepository _assets = assets ?? throw new ArgumentNullException(nameof(assets));
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async ValueTask<ResolverOutcome> ResolveAsync(
        OpenedDefinition openedDefinition,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(openedDefinition.SemanticProjection.Projection, ProjectionVersions.DefinitionSemantic, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Opened Definition carries an unexpected semantic projection version.");
        }

        var definition = ProductDefinitionParser.Parse(openedDefinition.SemanticProjection.CanonicalBytes.Span);
        var actualDigest = ProductDefinitionParser.ComputeSemanticDigest(definition);
        if (actualDigest != openedDefinition.Summary.SemanticDigest ||
            actualDigest != openedDefinition.SemanticProjection.Digest ||
            !string.Equals(definition.Identity.ProductId, openedDefinition.Summary.ProductId, StringComparison.Ordinal) ||
            !string.Equals(definition.Identity.ProductVersion, openedDefinition.Summary.ProductVersion, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Opened Definition semantic bytes do not match their declared identity or digest.");
        }

        return await ResolveAsync(definition, actualDigest, cancellationToken);
    }

    public async ValueTask<ResolverOutcome> ResolveAsync(
        ProductDefinition definition,
        Sha256Digest definitionSemanticDigest,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var releaseCandidates = await LoadAssetsAsync<PlatformReleaseAsset>(
            ResolverAssetKinds.PlatformRelease,
            definition.PlatformRelease.CompatibilityRange,
            cancellationToken);
        var releaseRange = ParseRange(definition.PlatformRelease.CompatibilityRange, "platform release");
        var eligibleReleases = releaseCandidates
            .Where(candidate => releaseRange.Contains(candidate.Version))
            .Where(candidate => string.Equals(candidate.Value.PlatformReleaseId, candidate.Identity.Id, StringComparison.Ordinal))
            .ToArray();
        var selectedRelease = SelectBest(eligibleReleases);
        if (selectedRelease is null)
        {
            return Conflict(
                [$"platform-release:range:{definition.PlatformRelease.CompatibilityRange}"],
                $"No Platform Release satisfies '{definition.PlatformRelease.CompatibilityRange}'.");
        }

        var capabilityCandidates = BuildCapabilityCandidates(selectedRelease.Value.Capabilities);
        var closure = ResolveCapabilityClosure(definition.Capabilities, capabilityCandidates);
        if (closure.Conflict is not null)
        {
            return new ResolverOutcome(null, closure.Conflict);
        }

        var selectedCapabilities = closure.Selected!;
        var unmappedLicenseOwners = definition.Licensing.FeatureMap.Keys
            .Where(capabilityId => !selectedCapabilities.ContainsKey(capabilityId))
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (unmappedLicenseOwners.Length > 0)
        {
            return Conflict(
                [$"license-feature:owner:{unmappedLicenseOwners[0]}"],
                $"License feature mapping refers to Capability '{unmappedLicenseOwners[0]}' outside the resolved closure.");
        }

        var extensionOutcome = await ResolveExtensionsAsync(
            definition,
            selectedRelease,
            selectedCapabilities,
            cancellationToken);
        if (extensionOutcome.Conflict is not null)
        {
            return new ResolverOutcome(null, extensionOutcome.Conflict);
        }

        var templateOutcome = await ResolveTemplatesAsync(definition, cancellationToken);
        if (templateOutcome.Conflict is not null)
        {
            return new ResolverOutcome(null, templateOutcome.Conflict);
        }

        if (templateOutcome.Selected!
            .GroupBy(candidate => candidate.Value.TemplateId, StringComparer.Ordinal)
            .Any(group => group.Count() > 1))
        {
            return Conflict(
                [$"template:identity-conflict:{definition.Template}"],
                "Workspace Template and Brand must resolve to distinct Template identities.");
        }

        var capabilityBindings = selectedCapabilities.Values
            .Select(candidate => new
            {
                Candidate = candidate,
                Digest = DigestValue(candidate.Value)
            })
            .OrderBy(item => item.Candidate.Value.CapabilityId, StringComparer.Ordinal)
            .ThenBy(item => item.Candidate.Value.Version, StringComparer.Ordinal)
            .ThenBy(item => item.Digest, StringComparer.Ordinal)
            .Select(item => new CapabilityBinding(
                SortArtifacts(item.Candidate.Value.Artifacts),
                item.Candidate.Value.CapabilityId,
                item.Candidate.Value.Version,
                item.Candidate.Value.Contributions.Count == 0
                    ? null
                    : item.Candidate.Value.Contributions.Order(StringComparer.Ordinal).ToArray()))
            .ToArray();

        var extensionBindings = extensionOutcome.Selected!
            .Select(candidate => new ExtensionBinding(
                SortArtifacts(candidate.Value.Artifacts),
                candidate.Value.ExtensionId,
                candidate.Value.Version))
            .OrderBy(item => item.ExtensionId, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ThenBy(item => DigestValue(item), StringComparer.Ordinal)
            .ToArray();

        var templateBindings = templateOutcome.Selected!
            .Select(candidate => new TemplateBinding(
                candidate.Value.Hash,
                candidate.Value.TemplateId,
                candidate.Value.TemplateKind,
                candidate.Value.Version))
            .OrderBy(item => item.TemplateId, StringComparer.Ordinal)
            .ThenBy(item => item.Version, StringComparer.Ordinal)
            .ThenBy(item => item.Hash, StringComparer.Ordinal)
            .ToArray();

        var licenseFeatures = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (capabilityId, featureId) in definition.Licensing.FeatureMap)
        {
            licenseFeatures.Add(capabilityId, featureId);
        }

        var planCore = new PlanCoreModel(
            selectedRelease.Value.ConstraintModelVersion,
            new DefinitionBinding(
                definitionSemanticDigest.Tagged,
                definition.Identity.ProductId,
                definition.Identity.ProductVersion),
            extensionBindings,
            licenseFeatures,
            selectedRelease.Value.PlatformReleaseId,
            capabilityBindings,
            templateBindings);
        var canonicalCore = CanonicalJson.Serialize(planCore, ResolverJson.Options);
        var digest = Sha256Digest.Compute(canonicalCore);
        var document = new CanonicalDocument(ProjectionVersions.PlanCore, digest, canonicalCore);
        var envelope = new ResolvedPlanEnvelope(
            ProjectionVersions.PlanCore,
            $"variant-sha256-{digest.Hex}",
            digest,
            document,
            _timeProvider.GetUtcNow(),
            definition.PlatformRelease.CompatibilityRange);
        return new ResolverOutcome(envelope, null);
    }

    private async ValueTask<SelectionOutcome<IReadOnlyList<AssetCandidate<ExtensionAsset>>>> ResolveExtensionsAsync(
        ProductDefinition definition,
        AssetCandidate<PlatformReleaseAsset> release,
        IReadOnlyDictionary<string, CapabilityCandidate> capabilities,
        CancellationToken cancellationToken)
    {
        var allCandidates = await LoadAssetsAsync<ExtensionAsset>(ResolverAssetKinds.Extension, null, cancellationToken);
        var selected = new List<AssetCandidate<ExtensionAsset>>();
        foreach (var requirements in definition.Extensions
                     .GroupBy(item => item.ExtensionId, StringComparer.Ordinal)
                     .OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var ranges = requirements.Select(item => ParseRange(item.VersionRange, $"extension {requirements.Key}")).ToArray();
            var eligible = allCandidates
                .Where(candidate => string.Equals(candidate.Identity.Id, requirements.Key, StringComparison.Ordinal))
                .Where(candidate => string.Equals(candidate.Value.ExtensionId, candidate.Identity.Id, StringComparison.Ordinal))
                .Where(candidate => string.Equals(candidate.Value.Version, candidate.Identity.Version, StringComparison.Ordinal))
                .Where(candidate => ranges.All(range => range.Contains(candidate.Version)))
                .Where(candidate => candidate.Value.CompatibleProducts.Contains(definition.Identity.ProductId, StringComparer.Ordinal))
                .Where(candidate => ParseRange(candidate.Value.PlatformReleaseRange, $"extension {requirements.Key} Platform Release").Contains(release.Version))
                .Where(candidate => candidate.Value.RequiresCapabilities.All(capabilities.ContainsKey))
                .ToArray();
            var winner = SelectBest(eligible);
            if (winner is null)
            {
                var requestedRanges = string.Join(", ", requirements.Select(item => item.VersionRange).Order(StringComparer.Ordinal));
                return new SelectionOutcome<IReadOnlyList<AssetCandidate<ExtensionAsset>>>(
                    null,
                    new ResolutionConflict(
                        [$"extension:resolution:{requirements.Key}"],
                        $"Extension '{requirements.Key}' has no version satisfying range(s) [{requestedRanges}], product '{definition.Identity.ProductId}', Release '{release.Value.PlatformReleaseId}', and the resolved Capability closure."));
            }

            selected.Add(winner);
        }

        return new SelectionOutcome<IReadOnlyList<AssetCandidate<ExtensionAsset>>>(selected, null);
    }

    private async ValueTask<SelectionOutcome<IReadOnlyList<AssetCandidate<TemplateAsset>>>> ResolveTemplatesAsync(
        ProductDefinition definition,
        CancellationToken cancellationToken)
    {
        var allCandidates = await LoadAssetsAsync<TemplateAsset>(ResolverAssetKinds.Template, null, cancellationToken);
        var selected = new List<AssetCandidate<TemplateAsset>>();
        foreach (var requirement in new[]
                 {
                     (Id: definition.Template, ExpectedKind: "brand", MustEqualKind: false),
                     (Id: definition.Brand, ExpectedKind: "brand", MustEqualKind: true)
                 })
        {
            var eligible = allCandidates
                .Where(candidate => string.Equals(candidate.Identity.Id, requirement.Id, StringComparison.Ordinal))
                .Where(candidate => string.Equals(candidate.Value.TemplateId, candidate.Identity.Id, StringComparison.Ordinal))
                .Where(candidate => string.Equals(candidate.Value.Version, candidate.Identity.Version, StringComparison.Ordinal))
                .Where(candidate => !requirement.MustEqualKind || string.Equals(candidate.Value.TemplateKind, requirement.ExpectedKind, StringComparison.Ordinal))
                .ToArray();
            var winner = SelectBest(eligible);
            if (winner is null)
            {
                return new SelectionOutcome<IReadOnlyList<AssetCandidate<TemplateAsset>>>(
                    null,
                    new ResolutionConflict(
                        [$"template:required:{requirement.Id}"],
                        $"Required Template asset '{requirement.Id}' is unavailable or has the wrong subtype."));
            }

            selected.Add(winner);
        }

        return new SelectionOutcome<IReadOnlyList<AssetCandidate<TemplateAsset>>>(selected, null);
    }

    private static ClosureOutcome ResolveCapabilityClosure(
        IReadOnlyList<string> roots,
        IReadOnlyDictionary<string, IReadOnlyList<CapabilityCandidate>> candidates)
    {
        var selected = new Dictionary<string, CapabilityCandidate>(StringComparer.Ordinal);
        var paths = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var queue = new Queue<string>();
        var conflicts = new List<ResolutionConflict>();

        foreach (var root in roots.Order(StringComparer.Ordinal))
        {
            if (!candidates.TryGetValue(root, out var versions))
            {
                conflicts.Add(new ResolutionConflict([$"capability:root:{root}"], $"Root Capability '{root}' does not exist in the selected Release."));
                continue;
            }

            selected[root] = SelectBest(versions)!;
            paths[root] = [$"capability:root:{root}"];
            queue.Enqueue(root);
        }

        while (queue.Count > 0)
        {
            var capabilityId = queue.Dequeue();
            var capability = selected[capabilityId].Value;
            foreach (var requiredId in capability.Requires.Order(StringComparer.Ordinal))
            {
                var proposedPath = paths[capabilityId]
                    .Append($"capability:requires:{capabilityId}->{requiredId}")
                    .ToArray();
                if (!candidates.TryGetValue(requiredId, out var versions))
                {
                    conflicts.Add(new ResolutionConflict(
                        proposedPath.Order(StringComparer.Ordinal).ToArray(),
                        $"Capability '{capabilityId}' requires missing Capability '{requiredId}'."));
                    continue;
                }

                if (!selected.ContainsKey(requiredId))
                {
                    selected[requiredId] = SelectBest(versions)!;
                    paths[requiredId] = proposedPath;
                    queue.Enqueue(requiredId);
                }
                else if (IsBetterPath(proposedPath, paths[requiredId]))
                {
                    paths[requiredId] = proposedPath;
                }
            }
        }

        foreach (var capability in selected.Values.OrderBy(item => item.Value.CapabilityId, StringComparer.Ordinal))
        {
            foreach (var excludedId in capability.Value.Excludes.Order(StringComparer.Ordinal))
            {
                if (!selected.ContainsKey(excludedId))
                {
                    continue;
                }

                var constraintIds = paths[capability.Value.CapabilityId]
                    .Concat(paths[excludedId])
                    .Append($"capability:excludes:{capability.Value.CapabilityId}->{excludedId}")
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToArray();
                conflicts.Add(new ResolutionConflict(
                    constraintIds,
                    $"Capability '{capability.Value.CapabilityId}' excludes selected Capability '{excludedId}'."));
            }
        }

        if (conflicts.Count > 0)
        {
            var winner = conflicts.OrderBy(ConflictSortKey, StringComparer.Ordinal).First();
            return new ClosureOutcome(null, winner);
        }

        return new ClosureOutcome(selected, null);
    }

    private async ValueTask<IReadOnlyList<AssetCandidate<T>>> LoadAssetsAsync<T>(
        string kind,
        string? range,
        CancellationToken cancellationToken)
    {
        var identities = new List<AssetIdentity>();
        var seenCursors = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = await _assets.EnumerateAsync(kind, range, cursor, cancellationToken);
            identities.AddRange(page.Items);
            cursor = page.NextCursor;
            if (cursor is not null && !seenCursors.Add(cursor))
            {
                throw new InvalidDataException($"Asset Repository repeated cursor '{cursor}'.");
            }
        } while (cursor is not null);

        var candidates = new List<AssetCandidate<T>>();
        foreach (var identity in identities)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(identity.Kind, kind, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"Asset Repository returned kind '{identity.Kind}' while enumerating '{kind}'.");
            }

            if (!await _assets.VerifyAsync(identity, cancellationToken))
            {
                throw new InvalidDataException($"Asset '{identity.Id}@{identity.Version}' failed repository integrity verification.");
            }

            var snapshot = await _assets.GetAsync(identity, cancellationToken)
                ?? throw new InvalidDataException($"Enumerated asset '{identity.Id}@{identity.Version}' could not be read exactly.");
            if (snapshot.Identity != identity || Sha256Digest.Compute(snapshot.Bytes.Span) != identity.Digest)
            {
                throw new InvalidDataException($"Asset '{identity.Id}@{identity.Version}' identity or digest changed between enumerate and get.");
            }

            _ = CanonicalJson.Canonicalize(snapshot.Bytes.Span);
            T value;
            try
            {
                value = JsonSerializer.Deserialize<T>(snapshot.Bytes.Span, ResolverJson.Options)
                    ?? throw new InvalidDataException($"Asset '{identity.Id}@{identity.Version}' is empty.");
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"Asset '{identity.Id}@{identity.Version}' has an invalid Resolver projection.", exception);
            }

            ValidateAssetValue(value, identity);

            candidates.Add(new AssetCandidate<T>(identity, SemanticVersion.Parse(identity.Version), value));
        }

        return candidates;
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<CapabilityCandidate>> BuildCapabilityCandidates(
        IReadOnlyList<CapabilityAsset> capabilities)
    {
        return capabilities
            .Select(value => new CapabilityCandidate(
                SemanticVersion.Parse(value.Version),
                DigestValue(value),
                value))
            .GroupBy(candidate => candidate.Value.CapabilityId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<CapabilityCandidate>)group.ToArray(),
                StringComparer.Ordinal);
    }

    private static TCandidate? SelectBest<TCandidate>(IEnumerable<TCandidate> candidates)
        where TCandidate : class, IVersionedCandidate =>
        candidates
            .OrderByDescending(candidate => candidate.Version, SemanticVersionComparer.Instance)
            .ThenBy(candidate => candidate.FullVersion, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.AssetDigest, StringComparer.Ordinal)
            .FirstOrDefault();

    private static SemanticVersionRange ParseRange(string range, string subject)
    {
        try
        {
            return SemanticVersionRange.Parse(range);
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException($"Invalid {subject} version range '{range}'.", exception);
        }
    }

    private static ResolverOutcome Conflict(IReadOnlyList<string> ids, string explanation) =>
        new(null, new ResolutionConflict(ids.Order(StringComparer.Ordinal).ToArray(), explanation));

    private static string DigestValue<T>(T value) =>
        Sha256Digest.Compute(CanonicalJson.Serialize(value, ResolverJson.Options)).Hex;

    private static IReadOnlyList<ResolverArtifact> SortArtifacts(IReadOnlyList<ResolverArtifact> artifacts) =>
        artifacts.OrderBy(item => item.Path, StringComparer.Ordinal).ToArray();

    private static void ValidateAssetValue<T>(T value, AssetIdentity identity)
    {
        switch (value)
        {
            case PlatformReleaseAsset release:
                if (release.ConstraintModelVersion < 0)
                {
                    throw new InvalidDataException($"Platform Release '{identity.Id}' has an unsafe Constraint Model version.");
                }

                foreach (var capability in release.Capabilities)
                {
                    _ = SemanticVersion.Parse(capability.Version);
                    ValidateArtifacts(capability.Artifacts, $"Capability '{capability.CapabilityId}'");
                    RejectDuplicateSet(capability.Requires, $"Capability '{capability.CapabilityId}' requires");
                    RejectDuplicateSet(capability.Excludes, $"Capability '{capability.CapabilityId}' excludes");
                    RejectDuplicateSet(capability.Contributions, $"Capability '{capability.CapabilityId}' contributions");
                }
                break;
            case ExtensionAsset extension:
                ValidateArtifacts(extension.Artifacts, $"Extension '{extension.ExtensionId}'");
                RejectDuplicateSet(extension.CompatibleProducts, $"Extension '{extension.ExtensionId}' compatible products");
                RejectDuplicateSet(extension.RequiresCapabilities, $"Extension '{extension.ExtensionId}' required Capabilities");
                break;
            case TemplateAsset template:
                if (template.TemplateKind is not ("brand" or "workspace") || string.IsNullOrWhiteSpace(template.Hash))
                {
                    throw new InvalidDataException($"Template '{identity.Id}' has an invalid subtype or hash.");
                }
                break;
        }
    }

    private static void ValidateArtifacts(IReadOnlyList<ResolverArtifact> artifacts, string owner)
    {
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var artifact in artifacts)
        {
            try
            {
                _ = new CanonicalRelativePath(artifact.Path);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidDataException($"{owner} contains a non-canonical artifact path '{artifact.Path}'.", exception);
            }

            if (!paths.Add(artifact.Path) || string.IsNullOrWhiteSpace(artifact.Hash))
            {
                throw new InvalidDataException($"{owner} contains a duplicate artifact path or empty artifact hash.");
            }
        }
    }

    private static void RejectDuplicateSet(IReadOnlyList<string> values, string name)
    {
        if (values.Any(string.IsNullOrWhiteSpace) || values.Distinct(StringComparer.Ordinal).Count() != values.Count)
        {
            throw new InvalidDataException($"{name} is not a non-empty, duplicate-free set.");
        }
    }

    private static bool IsBetterPath(IReadOnlyList<string> candidate, IReadOnlyList<string> existing)
    {
        if (candidate.Count != existing.Count)
        {
            return candidate.Count < existing.Count;
        }

        return string.Compare(string.Join('\0', candidate), string.Join('\0', existing), StringComparison.Ordinal) < 0;
    }

    private static string ConflictSortKey(ResolutionConflict conflict) => string.Join('\0', conflict.ConstraintIds);

    private interface IVersionedCandidate
    {
        SemanticVersion Version { get; }
        string FullVersion { get; }
        string AssetDigest { get; }
    }

    private sealed record AssetCandidate<T>(AssetIdentity Identity, SemanticVersion Version, T Value) : IVersionedCandidate
    {
        public string FullVersion => Identity.Version;
        public string AssetDigest => Identity.Digest.Hex;
    }

    private sealed record CapabilityCandidate(SemanticVersion Version, string AssetDigest, CapabilityAsset Value) : IVersionedCandidate
    {
        public string FullVersion => Value.Version;
    }

    private sealed class SemanticVersionComparer : IComparer<SemanticVersion>
    {
        public static SemanticVersionComparer Instance { get; } = new();
        public int Compare(SemanticVersion? left, SemanticVersion? right) =>
            left is null ? (right is null ? 0 : -1) : left.CompareTo(right);
    }

    private sealed record ClosureOutcome(
        IReadOnlyDictionary<string, CapabilityCandidate>? Selected,
        ResolutionConflict? Conflict);

    private sealed record SelectionOutcome<T>(T? Selected, ResolutionConflict? Conflict)
        where T : class;
}
