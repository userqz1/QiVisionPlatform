using System.Text.RegularExpressions;
using QiVision.Pep.ComponentCatalog;
using QiVision.Pep.CompositionValidator;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.ProductComposition;

namespace QiVision.Pep.CompositionResolver;

public sealed class ProductAssemblyResolver
{
    private readonly ProductComponentCatalog _catalog;
    private readonly ProductAssemblyValidator _validator;

    public ProductAssemblyResolver(ProductComponentCatalog catalog, ProductAssemblyValidator validator)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
    }

    public async ValueTask<ProductAssemblyResolutionResult> ResolveAsync(
        OpenedProductAssembly assembly,
        string catalogSnapshotId,
        CancellationToken cancellationToken)
    {
        var validation = await _validator.ValidateAsync(assembly, catalogSnapshotId, cancellationToken).ConfigureAwait(false);
        if (validation.Findings.Any(item => item.Severity == ValidationSeverity.Error))
        {
            return Conflict(assembly, catalogSnapshotId, validation.Findings
                .Select(item => $"validation:{item.RuleId}:{item.Path}"));
        }

        var bundle = assembly.Bundle;
        var definition = ProductCompositionContractParser.ParseProductDefinitionV02(bundle.Definition.SourceBytes.Span);
        var composition = ProductCompositionContractParser.ParseComposition(bundle.Composition.Bytes.Span);
        var ui = ProductCompositionContractParser.ParseUiComposition(bundle.UiComposition.Bytes.Span);
        var selected = new List<SelectedComponent>();
        foreach (var instance in composition.Instances)
        {
            selected.Add(await ReadSelectedAsync(instance, cancellationToken).ConfigureAwait(false));
        }

        var conflicts = new SortedSet<string>(StringComparer.Ordinal);
        var queue = new Queue<SelectedComponent>(selected.OrderBy(item => item.Instance.InstanceId, StringComparer.Ordinal));
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var requirement in current.Manifest.Dependencies)
            {
                if (selected.Any(item => item.Manifest.ComponentId == requirement.ComponentId &&
                    VersionRange.Parse(requirement.VersionRange).Contains(SemanticVersion.Parse(item.Manifest.Version))))
                {
                    continue;
                }
                var added = await SelectDependencyAsync(requirement, selected, cancellationToken).ConfigureAwait(false);
                if (added is null)
                {
                    conflicts.Add($"missing:{requirement.ComponentId}:{requirement.VersionRange}");
                }
                else
                {
                    selected.Add(added);
                    queue.Enqueue(added);
                }
            }
        }

        foreach (var component in selected)
        {
            foreach (var conflict in component.Manifest.Conflicts)
            {
                foreach (var other in selected.Where(item => item.Manifest.ComponentId == conflict.ComponentId))
                {
                    if (VersionRange.Parse(conflict.VersionRange).Contains(SemanticVersion.Parse(other.Manifest.Version)))
                    {
                        conflicts.Add($"conflict:{component.Manifest.ComponentId}:{other.Manifest.ComponentId}:{conflict.VersionRange}");
                    }
                }
            }
        }
        if (conflicts.Count > 0)
        {
            await _catalog.RequireSnapshotAsync(catalogSnapshotId, cancellationToken).ConfigureAwait(false);
            return Conflict(assembly, catalogSnapshotId, conflicts);
        }

        var resolved = selected
            .OrderBy(item => item.Instance.InstanceId, StringComparer.Ordinal)
            .Select(item => new ResolvedProductComponent
            {
                InstanceId = item.Instance.InstanceId,
                ComponentId = item.Manifest.ComponentId,
                Version = item.Manifest.Version,
                ManifestDigest = item.ManifestIdentity.Digest.Tagged,
                ParameterSchemaDigest = item.SchemaIdentity.Digest.Tagged,
                Parameters = ExpandParameters(item.Instance, item.Schema)
            }).ToArray();
        var resolution = new ResolvedProductComposition
        {
            Projection = ProductCompositionContractParser.ResolutionProjection,
            DefinitionSemanticDigest = definition is null
                ? throw new InvalidDataException("Product Definition v0.2 is unavailable.")
                : Pep8IdentityProjection.ComputeProductDefinitionV02SemanticDigest(definition).Tagged,
            CompositionDigest = Pep8IdentityProjection.ComputeCompositionDigest(composition).Tagged,
            UiCompositionDigest = Pep8IdentityProjection.ComputeUiCompositionDigest(ui).Tagged,
            Components = resolved
        };
        var schemas = selected
            .GroupBy(item => item.SchemaIdentity.Digest.Tagged, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Schema, StringComparer.Ordinal);
        var verified = ProductCompositionContractParser.VerifyResolution(resolution, schemas);
        var bytes = Pep8IdentityProjection.CreateResolutionProjection(verified);
        var digest = Sha256Digest.Compute(bytes);
        await _catalog.RequireSnapshotAsync(catalogSnapshotId, cancellationToken).ConfigureAwait(false);
        return new ProductAssemblyResolutionResult(
            assembly.AssemblyRevision,
            catalogSnapshotId,
            new CanonicalDocument(ProductCompositionContractParser.ResolutionProjection, digest, bytes),
            []);
    }

    private async ValueTask<SelectedComponent> ReadSelectedAsync(
        ProductComponentInstance instance,
        CancellationToken cancellationToken)
    {
        var manifestIdentity = new AssetIdentity(
            ProductCatalogAssetKinds.ProductComponentManifest,
            instance.ComponentId,
            instance.Version,
            new Sha256Digest(instance.ManifestDigest));
        var bundle = await _catalog.ReadBundleAsync(manifestIdentity, cancellationToken).ConfigureAwait(false);
        return new SelectedComponent(
            instance,
            manifestIdentity,
            ProductCompositionContractParser.ParseComponentManifest(bundle.Manifest.Bytes.Span),
            bundle.ParameterSchema.Identity,
            ProductCompositionContractParser.ParseParameterSchema(bundle.ParameterSchema.Bytes.Span));
    }

    private async ValueTask<SelectedComponent?> SelectDependencyAsync(
        ComponentVersionRequirement requirement,
        IReadOnlyList<SelectedComponent> selected,
        CancellationToken cancellationToken)
    {
        var candidates = new List<AssetIdentity>();
        var seenCursors = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            var page = await _catalog.EnumerateAsync(
                ProductCatalogAssetKinds.ProductComponentManifest,
                requirement.VersionRange,
                cursor,
                cancellationToken).ConfigureAwait(false);
            candidates.AddRange(page.Items.Where(item => item.Id == requirement.ComponentId));
            cursor = page.NextCursor;
            if (cursor is not null && !seenCursors.Add(cursor))
            {
                throw new InvalidDataException("Catalog dependency paging repeated a cursor.");
            }
        } while (cursor is not null);
        var identity = candidates
            .OrderByDescending(item => SemanticVersion.Parse(item.Version), SemanticVersionComparer.Instance)
            .ThenBy(item => item.Digest.Hex, StringComparer.Ordinal)
            .FirstOrDefault();
        if (identity is null) return null;
        var bundle = await _catalog.ReadBundleAsync(identity, cancellationToken).ConfigureAwait(false);
        var manifest = ProductCompositionContractParser.ParseComponentManifest(bundle.Manifest.Bytes.Span);
        var schema = ProductCompositionContractParser.ParseParameterSchema(bundle.ParameterSchema.Bytes.Span);
        var baseId = "auto." + manifest.ComponentId;
        var instanceId = baseId;
        var suffix = 2;
        while (selected.Any(item => item.Instance.InstanceId == instanceId)) instanceId = baseId + "." + suffix++;
        var instance = new ProductComponentInstance
        {
            InstanceId = instanceId,
            ComponentId = manifest.ComponentId,
            Version = manifest.Version,
            ManifestDigest = identity.Digest.Tagged,
            ParameterSchemaDigest = bundle.ParameterSchema.Identity.Digest.Tagged,
            ParameterValues = []
        };
        return new SelectedComponent(instance, identity, manifest, bundle.ParameterSchema.Identity, schema);
    }

    private static IReadOnlyList<ProductParameterAssignment> ExpandParameters(
        ProductComponentInstance instance,
        ProductParameterSchema schema)
    {
        var overrides = instance.ParameterValues.ToDictionary(item => item.ParameterId, item => item.Value, StringComparer.Ordinal);
        return schema.Parameters.Select(parameter => new ProductParameterAssignment
        {
            ParameterId = parameter.ParameterId,
            Value = overrides.TryGetValue(parameter.ParameterId, out var value)
                ? value
                : parameter.DefaultValue ?? throw new InvalidDataException($"Parameter {parameter.ParameterId} has no deterministic default.")
        }).ToArray();
    }

    private static ProductAssemblyResolutionResult Conflict(
        OpenedProductAssembly assembly,
        string snapshot,
        IEnumerable<string> conflicts) =>
        new(assembly.AssemblyRevision, snapshot, null,
            conflicts.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());

    private sealed record SelectedComponent(
        ProductComponentInstance Instance,
        AssetIdentity ManifestIdentity,
        ProductComponentManifest Manifest,
        AssetIdentity SchemaIdentity,
        ProductParameterSchema Schema);
}

internal sealed class SemanticVersionComparer : IComparer<SemanticVersion>
{
    public static SemanticVersionComparer Instance { get; } = new();
    public int Compare(SemanticVersion? x, SemanticVersion? y) => x?.CompareTo(y) ?? (y is null ? 0 : -1);
}

internal sealed class SemanticVersion : IComparable<SemanticVersion>
{
    private static readonly Regex Pattern = new(
        "^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)(?:-([0-9A-Za-z.-]+))?(?:\\+([0-9A-Za-z.-]+))?$",
        RegexOptions.CultureInvariant);
    private SemanticVersion(string major, string minor, string patch, string? prerelease)
    { Major = major; Minor = minor; Patch = patch; Prerelease = prerelease; }
    private string Major { get; }
    private string Minor { get; }
    private string Patch { get; }
    private string? Prerelease { get; }
    public static SemanticVersion Parse(string value)
    {
        var match = Pattern.Match(value);
        if (!match.Success) throw new FormatException($"Invalid semantic version '{value}'.");
        return new(match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value,
            match.Groups[4].Success ? match.Groups[4].Value : null);
    }
    public int CompareTo(SemanticVersion? other)
    {
        if (other is null) return 1;
        var result = CompareNumber(Major, other.Major); if (result != 0) return result;
        result = CompareNumber(Minor, other.Minor); if (result != 0) return result;
        result = CompareNumber(Patch, other.Patch); if (result != 0) return result;
        if (Prerelease is null) return other.Prerelease is null ? 0 : 1;
        if (other.Prerelease is null) return -1;
        var left = Prerelease.Split('.'); var right = other.Prerelease.Split('.');
        for (var i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            var leftNumeric = left[i].All(char.IsAsciiDigit); var rightNumeric = right[i].All(char.IsAsciiDigit);
            result = leftNumeric && rightNumeric ? CompareNumber(left[i], right[i])
                : leftNumeric ? -1 : rightNumeric ? 1 : string.CompareOrdinal(left[i], right[i]);
            if (result != 0) return result;
        }
        return left.Length.CompareTo(right.Length);
    }
    private static int CompareNumber(string left, string right) =>
        left.Length != right.Length ? left.Length.CompareTo(right.Length) : string.CompareOrdinal(left, right);
}

internal sealed class VersionRange
{
    private readonly IReadOnlyList<Func<SemanticVersion, bool>> _comparators;
    private VersionRange(IReadOnlyList<Func<SemanticVersion, bool>> comparators) => _comparators = comparators;
    public static VersionRange Parse(string value)
    {
        var tokens = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0 || value.Contains("||", StringComparison.Ordinal) || value.Contains(','))
            throw new FormatException($"Unsupported version range '{value}'.");
        return new(tokens.Select(ParseComparator).ToArray());
    }
    public bool Contains(SemanticVersion version) => _comparators.All(item => item(version));
    private static Func<SemanticVersion, bool> ParseComparator(string token)
    {
        var op = token.StartsWith(">=", StringComparison.Ordinal) || token.StartsWith("<=", StringComparison.Ordinal)
            ? token[..2] : token.StartsWith('>') || token.StartsWith('<') || token.StartsWith('=') ? token[..1] : "=";
        var text = op == "=" && !token.StartsWith('=') ? token : token[op.Length..];
        var expected = SemanticVersion.Parse(text);
        return op switch
        {
            ">=" => actual => actual.CompareTo(expected) >= 0,
            "<=" => actual => actual.CompareTo(expected) <= 0,
            ">" => actual => actual.CompareTo(expected) > 0,
            "<" => actual => actual.CompareTo(expected) < 0,
            _ => actual => actual.CompareTo(expected) == 0
        };
    }
}
