using QiVision.Pep.Application;

namespace QiVision.Pep.Cli;

public sealed record CliInvocation(
    string RootPath,
    string OwnerIdentity,
    bool Json,
    bool ShowHelp,
    bool InternalPilot,
    string? HostProfilePath,
    string? HostProfileSignerThumbprint,
    IReadOnlyList<string> CommandArguments)
{
    public const string Usage = """
        QiVision PEP CLI

        Global:
          qivision-pep --root <directory> [--owner <identity>] (--host-profile <signed.json> --host-profile-signer <thumbprint> | --internal-pilot) [--json] <command>

        Definition:
          definition list [--filter <text>] [--cursor <cursor>]
          definition open <product-id> <version>
          definition create <definition-json> --actor <actor> --idempotency <key>
          definition save <product-id> <version> <definition-json> --expected <sha256:...> --actor <actor> --idempotency <key>
        Catalog and analysis:
          catalog list <kind> [--range <semver-range>] [--cursor <cursor>]
          catalog get <kind> <id> <version> <sha256:...>
          catalog snapshot
          analyze validate <product-id> <version>
          analyze resolve <product-id> <version> --catalog-snapshot <catalog-sha256-...>
        Derivation and evidence:
          derive start <product-id> <version> --expected <sha256:...> --target <target> --actor <actor> --idempotency <key>
          derive cancel <op-id> --actor <actor> --idempotency <key>
          derive status <op-id>
          operation events <derivation|publish|export> <operation-id> [--after <sequence>] [--page-size <count>]
          record get <build-record-id>
          provenance lookup <locator>
          artifact list <op-id> [--stage <stage>] [--cursor <cursor>]
          candidate get <candidate-id>
          manifest preview <candidate-id>
        Publication:
          publish start <candidate-id> <release-key> --actor <actor> --idempotency <key>
          publish status <pubop-id>
          distribution list [--filter <text>] [--cursor <cursor>]
          distribution export <release-key> --candidate <candidate-id> --destination <absolute-directory> --actor <actor> --idempotency <key>

        --json changes representation only. It never changes the API request or result.
        """;

    public static CliInvocation Parse(IReadOnlyList<string> arguments)
    {
        var values = arguments.ToList();
        var help = RemoveFlag(values, "--help") || RemoveFlag(values, "-h");
        var json = RemoveFlag(values, "--json");
        var internalPilot = RemoveFlag(values, "--internal-pilot");
        var root = RemoveOption(values, "--root");
        var owner = RemoveOption(values, "--owner") ?? $"pep-cli-{Environment.ProcessId}";
        var hostProfile = RemoveOption(values, "--host-profile");
        var hostProfileSigner = RemoveOption(values, "--host-profile-signer");
        if ((hostProfile is null) != (hostProfileSigner is null))
            throw new CliUsageException("--host-profile and --host-profile-signer must be supplied together.");
        if (!help && string.IsNullOrWhiteSpace(root))
        {
            throw new CliUsageException("Global option --root is required.");
        }
        if (internalPilot && hostProfile is not null)
            throw new CliUsageException("--internal-pilot cannot be combined with a signed Host Profile.");
        return new CliInvocation(root ?? string.Empty, owner, json, help, internalPilot, hostProfile, hostProfileSigner, values);
    }

    public ForgeHostOptions CreateHostOptions()
    {
        var options = new ForgeHostOptions(
        RootPath,
        OwnerIdentity,
        maxConcurrency: 2,
        signalQueueCapacity: 64,
        executionPollInterval: TimeSpan.FromMilliseconds(100),
        recoveryPageSize: 128,
        ownerLeaseDuration: TimeSpan.FromSeconds(30),
        releaseWriterLeaseDuration: TimeSpan.FromSeconds(30),
        cooperativeCancelWindow: TimeSpan.FromSeconds(5),
        shutdownGracePeriod: TimeSpan.FromSeconds(10));
        return ProductionHostLaunchPolicy.Apply(
            options,
            HostProfilePath,
            HostProfileSignerThumbprint,
            InternalPilot,
            AppContext.BaseDirectory);
    }

    private static bool RemoveFlag(List<string> values, string name)
    {
        var found = false;
        for (var index = values.Count - 1; index >= 0; index--)
        {
            if (!string.Equals(values[index], name, StringComparison.Ordinal)) continue;
            values.RemoveAt(index);
            found = true;
        }
        return found;
    }

    private static string? RemoveOption(List<string> values, string name)
    {
        var index = values.FindIndex(value => string.Equals(value, name, StringComparison.Ordinal));
        if (index < 0) return null;
        if (index + 1 >= values.Count || values[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new CliUsageException($"Option {name} requires a value.");
        }
        var result = values[index + 1];
        values.RemoveRange(index, 2);
        if (values.Contains(name, StringComparer.Ordinal))
        {
            throw new CliUsageException($"Option {name} may be supplied only once.");
        }
        return result;
    }
}
