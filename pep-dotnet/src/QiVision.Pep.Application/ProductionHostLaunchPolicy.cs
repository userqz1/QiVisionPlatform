using System.Security;
using System.Text.Json;

namespace QiVision.Pep.Application;

/// <summary>
/// Selects exactly one Host trust mode for an executable entry point.  A missing signed profile
/// never means "use fixtures".  Internal-pilot mode is an explicit development action and a
/// production package can disable it with a policy file outside the application binaries.
/// </summary>
public static class ProductionHostLaunchPolicy
{
    public const string FileName = "production-launch-policy.json";

    public static ForgeHostOptions Apply(
        ForgeHostOptions options,
        string? profilePath,
        string? signerThumbprint,
        bool internalPilot,
        string executableDirectory)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(executableDirectory);
        if ((profilePath is null) != (signerThumbprint is null))
            throw new ArgumentException("--host-profile and --host-profile-signer must be supplied together.");
        if (profilePath is not null && internalPilot)
            throw new ArgumentException("A signed Host Profile and --internal-pilot are mutually exclusive.");

#if QIVISION_PRODUCTION_CANDIDATE
        if (internalPilot)
            throw new SecurityException("This production-candidate executable was built without internal-pilot support.");
#endif

        var policy = ReadPackagePolicy(executableDirectory);
        if (profilePath is null)
        {
            if (!internalPilot)
                throw new SecurityException("A signed Host Profile is required. Development fixtures require explicit --internal-pilot.");
            if (policy is { AllowInternalPilot: false })
                throw new SecurityException("This production package disables internal-pilot mode.");
            return options;
        }

        return ProductionCandidateHostProfile.Apply(options, profilePath, signerThumbprint!);
    }

    private static PackagePolicy? ReadPackagePolicy(string executableDirectory)
    {
        var directory = Path.GetFullPath(executableDirectory);
        var candidates = new[]
        {
            Path.Combine(directory, FileName),
            Path.Combine(Directory.GetParent(directory)?.FullName ?? directory, FileName)
        }.Distinct(StringComparer.OrdinalIgnoreCase);
        var present = candidates.Where(File.Exists).ToArray();
        if (present.Length == 0) return null;
        if (present.Length != 1) throw new InvalidDataException("Multiple production launch policies are visible.");

        using var document = JsonDocument.Parse(File.ReadAllBytes(present[0]));
        var root = document.RootElement;
        var names = root.EnumerateObject().Select(property => property.Name).ToArray();
        var expected = new[] { "schema", "require_signed_host_profile", "allow_internal_pilot" };
        if (root.ValueKind != JsonValueKind.Object || names.Length != expected.Length ||
            names.Distinct(StringComparer.Ordinal).Count() != names.Length ||
            names.Any(name => !expected.Contains(name, StringComparer.Ordinal)) ||
            root.GetProperty("schema").GetString() != "qivision.production-host-launch-policy/v1" ||
            root.GetProperty("require_signed_host_profile").ValueKind != JsonValueKind.True ||
            root.GetProperty("allow_internal_pilot").ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new InvalidDataException("Production launch policy is invalid or does not require a signed Host Profile.");
        }
        return new PackagePolicy(root.GetProperty("allow_internal_pilot").GetBoolean());
    }

    private sealed record PackagePolicy(bool AllowInternalPilot);
}
