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

    public FixedDotnetBuildToolAdapter(string dotnetPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dotnetPath);
        _dotnetPath = Path.GetFullPath(dotnetPath);
        if (!File.Exists(_dotnetPath)) throw new FileNotFoundException("Fixed dotnet toolchain was not found.", _dotnetPath);
    }

    public async ValueTask<ReadOnlyMemory<byte>> CreateReferenceProfileAsync(CancellationToken cancellationToken = default)
    {
        var identity = await ObserveToolchainAsync(cancellationToken).ConfigureAwait(false);
        return CanonicalJson.Serialize(new
        {
            schema = "qivision.build-profile/v1",
            profile_id = "qivision.reference-dotnet-fdd",
            profile_version = "1.0.0",
            target = "windows-x64",
            adapter = new { adapter_id = "qivision.controlled-dotnet-publish", adapter_version = "1.0.0" },
            toolchain = new { family = "dotnet-sdk", version = identity.Version, executable_digest = identity.ExecutableDigest.Tagged },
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
        var toolchain = await ObserveToolchainAsync(cancellationToken).ConfigureAwait(false);
        if (!string.Equals(profile.ToolchainVersion, toolchain.Version, StringComparison.Ordinal) || profile.ToolchainExecutableDigest != toolchain.ExecutableDigest)
        {
            throw new ControlledBuildException(ControlledBuildErrorCodes.IntegrityFailure, "Observed dotnet toolchain identity differs from the approved Build Profile.");
        }
        var adapterBytes = await File.ReadAllBytesAsync(typeof(FixedDotnetBuildToolAdapter).Assembly.Location, cancellationToken).ConfigureAwait(false);
        var toolchainBytes = CanonicalJson.Serialize(new { family = "dotnet-sdk", version = toolchain.Version, executable_digest = toolchain.ExecutableDigest.Tagged });
        return new BuildAdapterIdentity("qivision.reference-builder", "1.0.0", Sha256Digest.Compute(adapterBytes), Sha256Digest.Compute(toolchainBytes));
    }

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

    private async ValueTask<(string Version, Sha256Digest ExecutableDigest)> ObserveToolchainAsync(CancellationToken cancellationToken)
    {
        var info = new ProcessStartInfo(_dotnetPath, "--version") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        using var process = Process.Start(info) ?? throw new ControlledBuildException(ControlledBuildErrorCodes.BuildFailed, "Could not query fixed dotnet toolchain.");
        var output = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        if (process.ExitCode != 0) throw new ControlledBuildException(ControlledBuildErrorCodes.BuildFailed, "Fixed dotnet toolchain version query failed.");
        var bytes = await File.ReadAllBytesAsync(_dotnetPath, cancellationToken).ConfigureAwait(false);
        return (output.Trim(), Sha256Digest.Compute(bytes));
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
