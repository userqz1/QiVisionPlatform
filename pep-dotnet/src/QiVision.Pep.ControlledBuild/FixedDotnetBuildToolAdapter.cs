using System.Diagnostics;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.ControlledBuild;

public sealed class FixedDotnetBuildToolAdapter : IBuildToolAdapter
{
    public static readonly IReadOnlyList<string> RequiredEnvironment =
    [
        "APPDATA", "COMSPEC", "DOTNET_CLI_HOME", "DOTNET_CLI_TELEMETRY_OPTOUT", "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE",
        "DOTNET_NOLOGO", "DOTNET_ROOT", "DOTNET_SKIP_FIRST_TIME_EXPERIENCE", "LOCALAPPDATA", "MSBUILDENABLEWORKLOADRESOLVER",
        "NUGET_PACKAGES", "NUGET_XMLDOC_MODE", "PATH", "PROGRAMDATA", "PROGRAMFILES", "PROGRAMFILES_X86",
        "PROGRAMW6432", "SYSTEMROOT", "TEMP", "TMP", "USERPROFILE"
    ];

    private readonly string _dotnetPath;
    private readonly string _sdkVersion;
    private readonly ToolchainClosure? _authorizedToolchain;
    private readonly Sha256Digest? _authorizedAdapterDigest;

    public FixedDotnetBuildToolAdapter(string dotnetPath, string? sdkVersion = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dotnetPath);
        _dotnetPath = Path.GetFullPath(dotnetPath);
        if (!File.Exists(_dotnetPath)) throw new FileNotFoundException("Fixed dotnet toolchain was not found.", _dotnetPath);
        _sdkVersion = sdkVersion ?? DiscoverSdkVersion(Path.GetDirectoryName(_dotnetPath)!);
    }

    public FixedDotnetBuildToolAdapter(
        string dotnetPath,
        string sdkVersion,
        ToolchainClosure authorizedToolchain,
        Sha256Digest authorizedAdapterDigest)
        : this(dotnetPath, sdkVersion)
    {
        ArgumentNullException.ThrowIfNull(authorizedToolchain);
        if (authorizedAdapterDigest == default) throw new ArgumentException("Authorized Adapter digest is required.", nameof(authorizedAdapterDigest));
        if (!string.Equals(authorizedToolchain.Version, _sdkVersion, StringComparison.Ordinal))
            throw new ArgumentException("Authorized toolchain version differs from the fixed SDK version.", nameof(authorizedToolchain));
        _authorizedToolchain = authorizedToolchain;
        _authorizedAdapterDigest = authorizedAdapterDigest;
    }

    public async ValueTask<ReadOnlyMemory<byte>> CreateReferenceProfileAsync(CancellationToken cancellationToken = default)
    {
        var identity = await ObserveToolchainAsync(cancellationToken).ConfigureAwait(false);
        var adapterDigest = await ReadAdapterDigestAsync(cancellationToken).ConfigureAwait(false);
        return CanonicalJson.Serialize(new
        {
            schema = "qivision.build-profile/v1",
            profile_id = "qivision.reference-dotnet-fdd",
            profile_version = "1.0.0",
            target = "windows-x64",
            adapter = new { adapter_id = "qivision.controlled-dotnet-publish", adapter_version = "1.0.0", assembly_digest = adapterDigest.Tagged },
            toolchain = new { family = "dotnet-sdk", version = identity.Version, executable_digest = identity.ExecutableDigest.Tagged, closure_digest = identity.Digest.Tagged },
            project_path = "QiVision.ReferenceProduct.csproj",
            network_policy = "disabled",
            environment_allowlist = RequiredEnvironment,
            outputs = ReferenceOutputs.Select(output => new { path = output.Path.Value, media_type = output.MediaType }).ToArray()
        });
    }

    public async ValueTask<BuildAdapterIdentity> ValidateAndDescribeAsync(StoredBuildProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!string.Equals(profile.ProfileId, "qivision.reference-dotnet-fdd", StringComparison.Ordinal) ||
            !string.Equals(profile.ProfileVersion, "1.0.0", StringComparison.Ordinal) ||
            !string.Equals(profile.Target, "windows-x64", StringComparison.Ordinal) ||
            !string.Equals(profile.ProjectPath, "QiVision.ReferenceProduct.csproj", StringComparison.Ordinal) ||
            !profile.EnvironmentAllowlist.SequenceEqual(RequiredEnvironment, StringComparer.Ordinal) ||
            !profile.Outputs.SequenceEqual(ReferenceOutputs))
        {
            throw new ControlledBuildException(ControlledBuildErrorCodes.UnsupportedProfile, "The fixed dotnet adapter only accepts the approved Reference Product profile.");
        }
        var toolchain = _authorizedToolchain ?? await ObserveToolchainAsync(cancellationToken).ConfigureAwait(false);
        var adapterDigest = _authorizedAdapterDigest ?? await ReadAdapterDigestAsync(cancellationToken).ConfigureAwait(false);
        if (profile.ExpectedAdapterDigest != adapterDigest ||
            !string.Equals(profile.ToolchainVersion, toolchain.Version, StringComparison.Ordinal) ||
            profile.ToolchainExecutableDigest != toolchain.ExecutableDigest ||
            profile.ExpectedToolchainClosureDigest != toolchain.Digest)
        {
            throw new ControlledBuildException(ControlledBuildErrorCodes.IntegrityFailure, "Observed Adapter or dotnet toolchain closure differs from the approved Build Profile.");
        }
        return new BuildAdapterIdentity("qivision.reference-builder", "1.0.0", adapterDigest, toolchain.Digest);
    }

    public ValueTask<ToolchainClosure> DescribeToolchainClosureAsync(CancellationToken cancellationToken = default) =>
        _authorizedToolchain is null
            ? ObserveToolchainAsync(cancellationToken)
            : ValueTask.FromResult(_authorizedToolchain);

    public ProcessStartInfo CreateStartInfo(StoredBuildProfile profile, string workspacePath, string publishPath)
    {
        var info = new ProcessStartInfo(_dotnetPath)
        {
            WorkingDirectory = workspacePath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in new[]
        {
            "publish", profile.ProjectPath, "--configuration", "Release", "--self-contained", "false", "--output", publishPath,
            "-p:RestoreConfigFile=" + Path.Combine(workspacePath, "NuGet.Config"), "-p:NuGetAudit=false", "-p:RestoreIgnoreFailedSources=false",
            "-p:MSBuildEnableWorkloadResolver=false", "-p:Deterministic=true", "-p:ContinuousIntegrationBuild=true", "-p:PathMap=" + workspacePath + "=/_/src"
        }) info.ArgumentList.Add(argument);

        info.Environment.Clear();
        var isolated = Path.Combine(workspacePath, ".host");
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["APPDATA"] = Path.Combine(isolated, "profile", "AppData", "Roaming"),
            ["COMSPEC"] = Environment.GetEnvironmentVariable("ComSpec") ?? string.Empty,
            ["DOTNET_CLI_HOME"] = Path.Combine(isolated, "dotnet-home"),
            ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1",
            ["DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE"] = "1",
            ["DOTNET_NOLOGO"] = "1",
            ["DOTNET_ROOT"] = Path.GetDirectoryName(_dotnetPath)!,
            ["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1",
            ["MSBUILDENABLEWORKLOADRESOLVER"] = "false",
            ["LOCALAPPDATA"] = Path.Combine(isolated, "profile", "AppData", "Local"),
            ["NUGET_PACKAGES"] = Path.Combine(isolated, "nuget-packages"),
            ["NUGET_XMLDOC_MODE"] = "skip",
            ["PATH"] = Path.GetDirectoryName(_dotnetPath)! + ";" + (Environment.GetEnvironmentVariable("SystemRoot") ?? "C:\\Windows") + "\\System32",
            ["PROGRAMDATA"] = Environment.GetEnvironmentVariable("ProgramData") ?? string.Empty,
            ["PROGRAMFILES"] = Environment.GetEnvironmentVariable("ProgramFiles") ?? string.Empty,
            ["PROGRAMFILES_X86"] = Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? string.Empty,
            ["PROGRAMW6432"] = Environment.GetEnvironmentVariable("ProgramW6432") ?? string.Empty,
            ["SYSTEMROOT"] = Environment.GetEnvironmentVariable("SystemRoot") ?? string.Empty,
            ["TEMP"] = Path.Combine(isolated, "temp"),
            ["TMP"] = Path.Combine(isolated, "temp"),
            ["USERPROFILE"] = Path.Combine(isolated, "profile")
        };
        foreach (var key in profile.EnvironmentAllowlist)
        {
            if (!values.TryGetValue(key, out var value)) throw new ControlledBuildException(ControlledBuildErrorCodes.UnsupportedProfile, "Build Profile requested an environment name not owned by the fixed adapter.");
            info.Environment[key] = value;
            if (key is "APPDATA" or "DOTNET_CLI_HOME" or "LOCALAPPDATA" or "NUGET_PACKAGES" or "TEMP" or "TMP" or "USERPROFILE") Directory.CreateDirectory(value);
        }
        return info;
    }

    private async ValueTask<ToolchainClosure> ObserveToolchainAsync(CancellationToken cancellationToken)
    {
        // The version is supplied by policy (or selected from the SDK directory for development
        // profile creation).  Never execute an as-yet-unverified dotnet binary to discover the
        // authorization value that will later be used to verify that same binary.
        var version = _sdkVersion;
        var dotnetRoot = Path.GetDirectoryName(_dotnetPath)!;
        var roots = new[]
        {
            Path.Combine(dotnetRoot, "sdk", version),
            Path.Combine(dotnetRoot, "host", "fxr"),
            Path.Combine(dotnetRoot, "shared", "Microsoft.NETCore.App"),
            Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Ref"),
            Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Host.win-x64")
        };
        foreach (var requiredRoot in roots)
            if (!Directory.Exists(requiredRoot))
                throw new ControlledBuildException(ControlledBuildErrorCodes.MissingContract, "A required signed toolchain root is missing: " + requiredRoot);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { _dotnetPath };
        foreach (var root in roots)
        {
            ControlledBuildPathSafety.RejectAttributes(File.GetAttributes(root));
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                ControlledBuildPathSafety.RejectAttributes(File.GetAttributes(file));
                _ = paths.Add(Path.GetFullPath(file));
            }
        }

        var files = new List<ToolchainClosureFile>(paths.Count);
        foreach (var path in paths.Order(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            var relative = Path.GetRelativePath(dotnetRoot, path).Replace('\\', '/');
            files.Add(new ToolchainClosureFile(new CanonicalRelativePath(relative), Sha256Digest.Compute(bytes), bytes.LongLength));
        }
        files.Sort((left, right) => string.CompareOrdinal(left.Path.Value, right.Path.Value));
        var executable = files.Single(item => string.Equals(item.Path.Value, Path.GetFileName(_dotnetPath), StringComparison.OrdinalIgnoreCase)).Digest;
        var canonical = CanonicalJson.Serialize(new
        {
            schema = "qivision.dotnet-toolchain-closure/v1",
            version,
            executable_path = Path.GetFileName(_dotnetPath),
            files = files.Select(file => new { path = file.Path.Value, digest = file.Digest.Tagged, size_bytes = file.SizeBytes }).ToArray()
        });
        return new ToolchainClosure(Sha256Digest.Compute(canonical), canonical, version, executable, files);
    }

    private static async ValueTask<Sha256Digest> ReadAdapterDigestAsync(CancellationToken cancellationToken) =>
        Sha256Digest.Compute(await File.ReadAllBytesAsync(typeof(FixedDotnetBuildToolAdapter).Assembly.Location, cancellationToken).ConfigureAwait(false));

    private static string DiscoverSdkVersion(string dotnetRoot)
    {
        var sdkRoot = Path.Combine(dotnetRoot, "sdk");
        if (!Directory.Exists(sdkRoot))
            throw new ControlledBuildException(ControlledBuildErrorCodes.MissingContract, "The dotnet SDK root is missing.");
        var versions = Directory.EnumerateDirectories(sdkRoot)
            .Select(Path.GetFileName)
            .Where(value => value is not null && Version.TryParse(value.Split('-')[0], out _))
            .OrderByDescending(value => Version.Parse(value!.Split('-')[0]))
            .ThenByDescending(value => value, StringComparer.Ordinal)
            .ToArray();
        if (versions.Length == 0)
            throw new ControlledBuildException(ControlledBuildErrorCodes.MissingContract, "No SDK version is installed under the fixed dotnet root.");
        return versions[0]!;
    }

    private static readonly IReadOnlyList<BuildProfileOutput> ReferenceOutputs =
    [
        new(new CanonicalRelativePath("bin/QiVision.ReferenceProduct.deps.json"), "application/json"),
        new(new CanonicalRelativePath("bin/QiVision.ReferenceProduct.dll"), "application/vnd.microsoft.portable-executable"),
        new(new CanonicalRelativePath("bin/QiVision.ReferenceProduct.exe"), "application/vnd.microsoft.portable-executable"),
        new(new CanonicalRelativePath("bin/QiVision.ReferenceProduct.pdb"), "application/octet-stream"),
        new(new CanonicalRelativePath("bin/QiVision.ReferenceProduct.runtimeconfig.json"), "application/json")
    ];
}
