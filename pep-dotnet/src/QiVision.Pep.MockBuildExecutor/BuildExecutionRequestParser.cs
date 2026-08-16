using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.MockBuildExecutor;

internal sealed record ParsedBuildExecutionRequest(
    OperationId OperationId,
    string BuildRecordId,
    string PlanUri,
    string PlanDigest,
    string Target,
    string ExecutorProfileId,
    string ExecutorProfileVersion,
    Sha256Digest RequestDigest);

internal static partial class BuildExecutionRequestParser
{
    private static readonly string[] RootProperties =
    [
        "schema", "operation_id", "build_record_id", "plan_ref", "target",
        "staging_scope_id", "executor_profile_id", "executor_profile_version"
    ];

    private static readonly string[] PlanProperties = ["uri", "projection", "digest"];

    public static ParsedBuildExecutionRequest Parse(string requestJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestJson);

        try
        {
            using var document = JsonDocument.Parse(requestJson, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 8
            });

            var root = document.RootElement;
            RequireExactObject(root, RootProperties, "request");
            RequireString(root, "schema", "pep.build-execution-request/v1");

            var operationText = RequireString(root, "operation_id");
            var scopeText = RequireString(root, "staging_scope_id");
            if (!OperationIdPattern().IsMatch(operationText) || !string.Equals(operationText, scopeText, StringComparison.Ordinal))
            {
                throw Invalid("operation_id and staging_scope_id must be the same canonical operation identity.");
            }

            var operationId = new OperationId(Guid.Parse(operationText["op-".Length..]));
            var buildRecordId = RequireString(root, "build_record_id");
            if (string.IsNullOrWhiteSpace(buildRecordId))
            {
                throw Invalid("build_record_id is required.");
            }

            var plan = root.GetProperty("plan_ref");
            RequireExactObject(plan, PlanProperties, "plan_ref");
            var planUri = RequireString(plan, "uri");
            var planProjection = RequireString(plan, "projection");
            var planDigest = RequireString(plan, "digest");
            if (!string.Equals(planProjection, "pep.plan-core/v1", StringComparison.Ordinal) ||
                !DigestPattern().IsMatch(planDigest) ||
                !string.Equals(planUri, $"pep://plans/{planDigest}", StringComparison.Ordinal))
            {
                throw Invalid("plan_ref must bind the canonical plan projection, URI and digest.");
            }

            var target = RequireString(root, "target");
            if (!TargetPattern().IsMatch(target))
            {
                throw Invalid("target is not canonical.");
            }

            var profileId = RequireString(root, "executor_profile_id");
            var profileVersion = RequireString(root, "executor_profile_version");
            if (!string.Equals(profileId, "mock.fixed-fixture", StringComparison.Ordinal) ||
                !string.Equals(profileVersion, "1", StringComparison.Ordinal) ||
                !string.Equals(target, "windows-x64", StringComparison.Ordinal))
            {
                throw new MockBuildExecutorException(
                    MockBuildExecutorErrorCodes.UnsupportedProfile,
                    "Only mock.fixed-fixture@1 for windows-x64 is supported by this executor.");
            }

            var canonicalBytes = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(requestJson));
            return new ParsedBuildExecutionRequest(
                operationId,
                buildRecordId,
                planUri,
                planDigest,
                target,
                profileId,
                profileVersion,
                Sha256Digest.Compute(canonicalBytes));
        }
        catch (MockBuildExecutorException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or PepCanonicalizationException)
        {
            throw Invalid("Build execution request is not a valid pep.build-execution-request/v1 document.", exception);
        }
    }

    private static void RequireExactObject(JsonElement element, IReadOnlyCollection<string> expected, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw Invalid($"{name} must be an object.");
        }

        var observed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!observed.Add(property.Name) || !expected.Contains(property.Name, StringComparer.Ordinal))
            {
                throw Invalid($"{name} contains a duplicate or unknown property.");
            }
        }

        if (observed.Count != expected.Count || expected.Any(property => !observed.Contains(property)))
        {
            throw Invalid($"{name} is missing a required property.");
        }
    }

    private static string RequireString(JsonElement element, string propertyName, string? exact = null)
    {
        var property = element.GetProperty(propertyName);
        if (property.ValueKind != JsonValueKind.String)
        {
            throw Invalid($"{propertyName} must be a string.");
        }

        var value = property.GetString() ?? string.Empty;
        if (exact is not null && !string.Equals(value, exact, StringComparison.Ordinal))
        {
            throw Invalid($"{propertyName} has an unsupported value.");
        }

        return value;
    }

    private static MockBuildExecutorException Invalid(string message, Exception? inner = null) =>
        inner is null
            ? new MockBuildExecutorException(MockBuildExecutorErrorCodes.InvalidRequest, message)
            : new MockBuildExecutorException(MockBuildExecutorErrorCodes.InvalidRequest, $"{message} {inner.Message}");

    [GeneratedRegex("^op-[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", RegexOptions.CultureInvariant)]
    private static partial Regex OperationIdPattern();

    [GeneratedRegex("^sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex DigestPattern();

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)+$", RegexOptions.CultureInvariant)]
    private static partial Regex TargetPattern();
}
