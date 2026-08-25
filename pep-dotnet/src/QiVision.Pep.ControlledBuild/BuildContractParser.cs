using System.Text;
using System.Text.Json;
using System.Diagnostics.CodeAnalysis;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.ControlledBuild;

internal static class BuildContractParser
{
    private static readonly string[] InputProperties = ["schema", "source_id", "source_revision", "files"];
    private static readonly string[] InputFileProperties = ["path", "digest", "size_bytes", "media_type"];
    private static readonly string[] ProfileProperties = ["schema", "profile_id", "profile_version", "target", "adapter", "toolchain", "project_path", "network_policy", "environment_allowlist", "outputs"];
    private static readonly string[] AdapterProperties = ["adapter_id", "adapter_version", "assembly_digest"];
    private static readonly string[] ToolchainProperties = ["family", "version", "executable_digest", "closure_digest"];
    private static readonly string[] OutputProperties = ["path", "media_type"];
    private static readonly string[] RequestProperties = ["schema", "operation_id", "build_record_id", "plan_ref", "target", "staging_scope_id", "build_input_ref", "build_profile_ref"];
    private static readonly string[] RefProperties = ["uri", "projection", "digest"];

    public static StoredBuildInput ParseInput(ReadOnlyMemory<byte> bytes)
    {
        var canonical = RequireCanonical(bytes, "Build Input");
        using var document = JsonDocument.Parse(canonical);
        var root = document.RootElement;
        Exact(root, InputProperties, "build input");
        Require(root, "schema", "qivision.build-input/v1");
        var sourceId = Machine(Require(root, "source_id"), "source_id");
        var revision = Machine(Require(root, "source_revision"), "source_revision");
        var files = root.GetProperty("files");
        if (files.ValueKind != JsonValueKind.Array || files.GetArrayLength() == 0) Fail("files must be a non-empty array.");
        var result = new List<BuildInputFile>();
        var ordinal = new HashSet<string>(StringComparer.Ordinal);
        var folded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in files.EnumerateArray())
        {
            Exact(item, InputFileProperties, "build input file");
            var path = PathValue(Require(item, "path"));
            if (!ordinal.Add(path.Value) || !folded.Add(path.Value)) Fail("Build Input paths are duplicated or collide on Windows.");
            var digest = Digest(Require(item, "digest"));
            long sizeBytes = 0;
            if (!item.TryGetProperty("size_bytes", out var size) || !size.TryGetInt64(out sizeBytes) || sizeBytes < 0) Fail("size_bytes is invalid.");
            var mediaType = MediaType(Require(item, "media_type"));
            result.Add(new BuildInputFile(path, digest, sizeBytes, mediaType));
        }
        if (!result.Select(file => file.Path.Value).SequenceEqual(result.Select(file => file.Path.Value).Order(StringComparer.Ordinal)))
        {
            Fail("Build Input files must be sorted by canonical path.");
        }
        return new StoredBuildInput(Sha256Digest.Compute(canonical), canonical, sourceId, revision, result);
    }

    public static StoredBuildProfile ParseProfile(ReadOnlyMemory<byte> bytes)
    {
        var canonical = RequireCanonical(bytes, "Build Profile");
        using var document = JsonDocument.Parse(canonical);
        var root = document.RootElement;
        Exact(root, ProfileProperties, "build profile");
        Require(root, "schema", "qivision.build-profile/v1");
        var profileId = Machine(Require(root, "profile_id"), "profile_id");
        var profileVersion = Version(Require(root, "profile_version"));
        var target = Require(root, "target", "windows-x64");
        Exact(root.GetProperty("adapter"), AdapterProperties, "adapter");
        Require(root.GetProperty("adapter"), "adapter_id", "qivision.controlled-dotnet-publish");
        Require(root.GetProperty("adapter"), "adapter_version", "1.0.0");
        var adapterDigest = Digest(Require(root.GetProperty("adapter"), "assembly_digest"));
        var toolchain = root.GetProperty("toolchain");
        Exact(toolchain, ToolchainProperties, "toolchain");
        Require(toolchain, "family", "dotnet-sdk");
        var toolchainVersion = Version(Require(toolchain, "version"));
        var executableDigest = Digest(Require(toolchain, "executable_digest"));
        var closureDigest = Digest(Require(toolchain, "closure_digest"));
        var project = PathValue(Require(root, "project_path")).Value;
        Require(root, "network_policy", "disabled");
        var environment = root.GetProperty("environment_allowlist");
        if (environment.ValueKind != JsonValueKind.Array) Fail("environment_allowlist must be an array.");
        var allowlist = environment.EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToArray();
        if (allowlist.Any(value => value.Length == 0 || value.Any(character => !(character is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_'))) ||
            allowlist.Distinct(StringComparer.Ordinal).Count() != allowlist.Length ||
            !allowlist.SequenceEqual(allowlist.Order(StringComparer.Ordinal)))
        {
            Fail("environment_allowlist is not a sorted unique machine-name list.");
        }
        var outputsElement = root.GetProperty("outputs");
        if (outputsElement.ValueKind != JsonValueKind.Array || outputsElement.GetArrayLength() == 0) Fail("outputs must be non-empty.");
        var outputs = new List<BuildProfileOutput>();
        var folded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var output in outputsElement.EnumerateArray())
        {
            Exact(output, OutputProperties, "profile output");
            var path = PathValue(Require(output, "path"));
            if (!folded.Add(path.Value)) Fail("Profile outputs collide on Windows.");
            outputs.Add(new BuildProfileOutput(path, MediaType(Require(output, "media_type"))));
        }
        if (!outputs.Select(value => value.Path.Value).SequenceEqual(outputs.Select(value => value.Path.Value).Order(StringComparer.Ordinal)))
        {
            Fail("Profile outputs must be sorted by canonical path.");
        }
        return new StoredBuildProfile(Sha256Digest.Compute(canonical), canonical, profileId, profileVersion, target, project, adapterDigest, toolchainVersion, executableDigest, closureDigest, allowlist, outputs);
    }

    public static ControlledBuildRequest ParseRequest(string json)
    {
        try
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            var canonical = RequireCanonical(bytes, "Build Execution Request");
            using var document = JsonDocument.Parse(canonical);
            var root = document.RootElement;
            Exact(root, RequestProperties, "build request");
            Require(root, "schema", "qivision.build-execution-request/v2");
            var operationText = Require(root, "operation_id");
            var scope = Require(root, "staging_scope_id");
            var id = Guid.Empty;
            if (!operationText.StartsWith("op-", StringComparison.Ordinal) ||
                !Guid.TryParseExact(operationText[3..], "D", out id) ||
                !string.Equals(operationText, scope, StringComparison.Ordinal)) Fail("Operation and staging scope identities must match.");
            var record = Require(root, "build_record_id");
            if (string.IsNullOrWhiteSpace(record)) Fail("build_record_id is required.");
            var target = Require(root, "target", "windows-x64");
            var plan = ParseRef(root.GetProperty("plan_ref"), "pep.plan-core/v1", "pep://plans/");
            var input = ParseRef(root.GetProperty("build_input_ref"), "qivision.build-input/v1", "pep://build-inputs/");
            var profile = ParseRef(root.GetProperty("build_profile_ref"), "qivision.build-profile/v1", "pep://build-profiles/");
            return new ControlledBuildRequest(new OperationId(id), record, plan, target, input, profile, Sha256Digest.Compute(canonical));
        }
        catch (ControlledBuildException) { throw; }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or PepCanonicalizationException)
        {
            throw new ControlledBuildException(ControlledBuildErrorCodes.InvalidRequest, "Build Execution Request v2 is invalid.", exception);
        }
    }

    private static Sha256Digest ParseRef(JsonElement value, string projection, string uriPrefix)
    {
        Exact(value, RefProperties, "contract reference");
        Require(value, "projection", projection);
        var digest = Digest(Require(value, "digest"));
        Require(value, "uri", uriPrefix + digest.Tagged);
        return digest;
    }

    private static byte[] RequireCanonical(ReadOnlyMemory<byte> bytes, string name)
    {
        var canonical = CanonicalJson.Canonicalize(bytes.Span);
        if (!canonical.AsSpan().SequenceEqual(bytes.Span)) Fail($"{name} must be canonical JCS bytes.");
        return canonical;
    }

    private static void Exact(JsonElement value, IReadOnlyCollection<string> expected, string name)
    {
        if (value.ValueKind != JsonValueKind.Object) Fail($"{name} must be an object.");
        var names = value.EnumerateObject().Select(property => property.Name).ToArray();
        if (names.Distinct(StringComparer.Ordinal).Count() != names.Length || names.Length != expected.Count || names.Any(nameValue => !expected.Contains(nameValue, StringComparer.Ordinal)))
        {
            Fail($"{name} has missing, duplicate or unknown fields.");
        }
    }

    private static string Require(JsonElement value, string property, string? exact = null)
    {
        if (!value.TryGetProperty(property, out var item) || item.ValueKind != JsonValueKind.String) Fail($"{property} must be a string.");
        var text = item.GetString() ?? string.Empty;
        if (exact is not null && !string.Equals(text, exact, StringComparison.Ordinal)) Fail($"{property} has an unsupported value.");
        return text;
    }

    private static string Machine(string value, string name)
    {
        if (value.Length == 0 || value.Any(character => !(character is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-'))) Fail($"{name} is not machine-safe.");
        return value;
    }

    private static string Version(string value)
    {
        var parts = value.Split('.');
        if (parts.Length != 3 || parts.Any(part => !int.TryParse(part, out _))) Fail("Version must be numeric major.minor.patch.");
        return value;
    }

    private static Sha256Digest Digest(string value)
    {
        try { return new Sha256Digest(value); }
        catch (ArgumentException exception) { throw new ControlledBuildException(ControlledBuildErrorCodes.InvalidRequest, "Digest is invalid.", exception); }
    }

    private static CanonicalRelativePath PathValue(string value)
    {
        try { return new CanonicalRelativePath(value); }
        catch (ArgumentException exception) { throw new ControlledBuildException(ControlledBuildErrorCodes.InvalidRequest, "Path is not canonical.", exception); }
    }

    private static string MediaType(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.Contains('/', StringComparison.Ordinal) || value.Contains(';', StringComparison.Ordinal)) Fail("media_type is invalid.");
        return value;
    }

    [DoesNotReturn]
    private static void Fail(string message) => throw new ControlledBuildException(ControlledBuildErrorCodes.InvalidRequest, message);
}

public static class ControlledBuildContractValidator
{
    public static bool ValidateInput(ReadOnlyMemory<byte> json) => Validate(() =>
    {
        var canonical = CanonicalJson.Canonicalize(json.Span);
        _ = BuildContractParser.ParseInput(canonical);
    });

    public static bool ValidateProfile(ReadOnlyMemory<byte> json) => Validate(() =>
    {
        var canonical = CanonicalJson.Canonicalize(json.Span);
        _ = BuildContractParser.ParseProfile(canonical);
    });

    public static bool ValidateRequest(ReadOnlyMemory<byte> json) => Validate(() =>
    {
        var canonical = CanonicalJson.Canonicalize(json.Span);
        _ = BuildContractParser.ParseRequest(Encoding.UTF8.GetString(canonical));
    });

    private static bool Validate(Action action)
    {
        try { action(); return true; }
        catch (Exception exception) when (exception is ControlledBuildException or JsonException or PepCanonicalizationException) { return false; }
    }
}
