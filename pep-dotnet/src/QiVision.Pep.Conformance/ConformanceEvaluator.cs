using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Conformance;

public sealed class ConformanceEvaluator
{
    private static readonly Regex CheckIdPattern = new(
        "^[A-Z0-9]+(?:[._-][A-Z0-9]+)*$",
        RegexOptions.CultureInvariant);
    private static readonly Regex MediaTypePattern = new(
        "^[a-z0-9!#$&^_.+-]+/[a-z0-9!#$&^_.+-]+$",
        RegexOptions.CultureInvariant);

    private readonly IReadOnlyList<ConformanceCheckDefinition> _definitions;

    public ConformanceEvaluator(IReadOnlyList<ConformanceCheckDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        if (definitions.Count == 0 || definitions.Any(definition => definition is null))
        {
            throw new ConformanceException(ConformanceErrorCodes.InvalidMatrix, "Conformance matrix must contain at least one complete check definition.");
        }

        var duplicates = definitions
            .GroupBy(definition => definition.CheckId, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicates is not null)
        {
            throw new ConformanceException(ConformanceErrorCodes.InvalidMatrix, $"Check ID '{duplicates.Key}' appears more than once.");
        }

        var missingLayers = Enum.GetValues<ConformanceLayer>()
            .Where(layer => definitions.All(definition => definition.Layer != layer))
            .ToArray();
        if (missingLayers.Length > 0)
        {
            throw new ConformanceException(ConformanceErrorCodes.InvalidMatrix, $"Conformance matrix has no '{missingLayers[0]}' check.");
        }

        if (definitions.Any(definition =>
                definition.Layer == ConformanceLayer.ContractVectors &&
                (definition.RequiredCapabilities.Count > 0 || definition.ApplicableTargets.Count > 0 || definition.RequiresExtension)))
        {
            throw new ConformanceException(ConformanceErrorCodes.InvalidMatrix, "Contract-vector checks are unconditional in the first-stage matrix.");
        }

        if (definitions.Any(definition =>
                definition.Layer == ConformanceLayer.ExtensionEnvelope && !definition.RequiresExtension))
        {
            throw new ConformanceException(ConformanceErrorCodes.InvalidMatrix, "Extension-envelope checks must be conditioned on an Extension selection.");
        }

        _definitions = definitions
            .OrderBy(definition => definition.CheckId, StringComparer.Ordinal)
            .ToArray();
    }

    public ConformanceSchedule CreateSchedule(ConformanceInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(input.Target);
        var selection = ReadPlan(input.PlanCore);
        var checks = _definitions.Select(definition => Schedule(definition, selection, input)).ToArray();
        return new ConformanceSchedule(input.PlanCore.Digest, input.Target, checks);
    }

    public ConformanceEvaluation Evaluate(
        ConformanceSchedule schedule,
        IReadOnlyList<ConformanceResult> executedResults)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(executedResults);
        ValidateSchedule(schedule);

        var byId = new Dictionary<string, ConformanceResult>(StringComparer.Ordinal);
        foreach (var result in executedResults)
        {
            ValidateResult(result);
            if (!byId.TryAdd(result.CheckId, result))
            {
                throw new ConformanceException(ConformanceErrorCodes.InvalidResult, $"Check result '{result.CheckId}' appears more than once.");
            }
        }

        var results = new List<ConformanceResult>(schedule.Checks.Count);
        foreach (var scheduled in schedule.Checks)
        {
            if (!scheduled.IsApplicable)
            {
                if (byId.ContainsKey(scheduled.CheckId))
                {
                    throw new ConformanceException(
                        ConformanceErrorCodes.InvalidResult,
                        $"Non-applicable check '{scheduled.CheckId}' must not be executed by the provider.");
                }

                results.Add(new ConformanceResult(
                    scheduled.CheckId,
                    scheduled.CheckVersion,
                    ConformanceOutcome.NotApplicable,
                    scheduled.NotApplicableReason,
                    []));
                continue;
            }

            if (!byId.Remove(scheduled.CheckId, out var result))
            {
                results.Add(new ConformanceResult(
                    scheduled.CheckId,
                    scheduled.CheckVersion,
                    ConformanceOutcome.Skipped,
                    "required_result_missing",
                    []));
                continue;
            }

            if (!string.Equals(result.CheckVersion, scheduled.CheckVersion, StringComparison.Ordinal))
            {
                throw new ConformanceException(
                    ConformanceErrorCodes.InvalidResult,
                    $"Check '{result.CheckId}' returned version '{result.CheckVersion}' instead of scheduled version '{scheduled.CheckVersion}'.");
            }

            if (result.Outcome == ConformanceOutcome.NotApplicable)
            {
                throw new ConformanceException(
                    ConformanceErrorCodes.InvalidResult,
                    $"Applicable check '{result.CheckId}' cannot downgrade itself to not_applicable.");
            }

            results.Add(CopyResult(result));
        }

        if (byId.Count > 0)
        {
            throw new ConformanceException(
                ConformanceErrorCodes.InvalidResult,
                $"Provider returned unscheduled check '{byId.Keys.Order(StringComparer.Ordinal).First()}'.");
        }

        var ordered = results.OrderBy(result => result.CheckId, StringComparer.Ordinal).ToArray();
        var reportBytes = ConformanceReportJson.Serialize(schedule, ordered);
        var reportDigest = Sha256Digest.Compute(reportBytes);
        var report = new CanonicalDocument("pep.conformance-report/v1", reportDigest, reportBytes);
        var canProceed = ordered
            .Where(result => result.Outcome != ConformanceOutcome.NotApplicable)
            .All(result => result.Outcome == ConformanceOutcome.Pass);
        return new ConformanceEvaluation(report, ordered, canProceed);
    }

    private static ScheduledConformanceCheck Schedule(
        ConformanceCheckDefinition definition,
        PlanSelection selection,
        ConformanceInput input)
    {
        string? reason = null;
        if (definition.ApplicableTargets.Count > 0 &&
            !definition.ApplicableTargets.Contains(input.Target, StringComparer.Ordinal))
        {
            reason = "target_not_selected";
        }
        else
        {
            var missing = definition.RequiredCapabilities
                .Where(capability => !selection.Capabilities.Contains(capability))
                .ToArray();
            if (missing.Length > 0)
            {
                reason = "required_capability_not_selected:" + string.Join(',', missing);
            }
            else if (definition.RequiresExtension && !selection.HasExtensions)
            {
                reason = "no_extension_selected";
            }
        }

        return new ScheduledConformanceCheck(
            definition.CheckId,
            definition.CheckVersion,
            definition.Layer,
            input.InputDigest,
            reason is null,
            reason);
    }

    private static PlanSelection ReadPlan(CanonicalDocument plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!string.Equals(plan.Projection, ProjectionVersions.PlanCore, StringComparison.Ordinal))
        {
            throw new ConformanceException(ConformanceErrorCodes.InvalidPlan, "Conformance input must use the frozen Plan Core projection.");
        }

        try
        {
            var canonical = CanonicalJson.Canonicalize(plan.CanonicalBytes.Span);
            if (!canonical.AsSpan().SequenceEqual(plan.CanonicalBytes.Span) ||
                Sha256Digest.Compute(canonical) != plan.Digest)
            {
                throw new ConformanceException(ConformanceErrorCodes.InvalidPlan, "Plan Core bytes are non-canonical or do not match their digest.");
            }

            using var document = JsonDocument.Parse(canonical);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("resolved_capabilities", out var capabilities) ||
                capabilities.ValueKind != JsonValueKind.Array ||
                !root.TryGetProperty("extensions", out var extensions) ||
                extensions.ValueKind != JsonValueKind.Array)
            {
                throw new ConformanceException(ConformanceErrorCodes.InvalidPlan, "Plan Core lacks capability or extension selections.");
            }

            var capabilityIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var capability in capabilities.EnumerateArray())
            {
                var id = capability.GetProperty("capability_id").GetString();
                if (string.IsNullOrWhiteSpace(id) || !capabilityIds.Add(id))
                {
                    throw new ConformanceException(ConformanceErrorCodes.InvalidPlan, "Plan Core contains a missing or duplicate capability identity.");
                }
            }

            if (capabilityIds.Count == 0)
            {
                throw new ConformanceException(ConformanceErrorCodes.InvalidPlan, "Plan Core must select at least one capability.");
            }

            var extensionIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var extension in extensions.EnumerateArray())
            {
                var id = extension.GetProperty("extension_id").GetString();
                if (string.IsNullOrWhiteSpace(id) || !extensionIds.Add(id))
                {
                    throw new ConformanceException(ConformanceErrorCodes.InvalidPlan, "Plan Core contains a missing or duplicate extension identity.");
                }
            }

            return new PlanSelection(capabilityIds, extensionIds.Count > 0);
        }
        catch (ConformanceException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
        {
            throw new ConformanceException(ConformanceErrorCodes.InvalidPlan, "Plan Core could not be read for Conformance scheduling.", exception);
        }
    }

    private static void ValidateSchedule(ConformanceSchedule schedule)
    {
        if (string.IsNullOrWhiteSpace(schedule.Target) ||
            string.IsNullOrWhiteSpace(schedule.PlanDigest.Hex) ||
            schedule.Checks is null ||
            schedule.Checks.Count == 0 ||
            schedule.Checks.Any(check => check is null) ||
            schedule.Checks.GroupBy(check => check.CheckId, StringComparer.Ordinal).Any(group => group.Count() > 1) ||
            schedule.Checks.Any(check =>
                string.IsNullOrWhiteSpace(check.CheckId) ||
                !CheckIdPattern.IsMatch(check.CheckId) ||
                string.IsNullOrWhiteSpace(check.CheckVersion) ||
                string.IsNullOrWhiteSpace(check.InputDigest.Hex) ||
                !Enum.IsDefined(check.Layer) ||
                (check.IsApplicable && check.NotApplicableReason is not null) ||
                (!check.IsApplicable && string.IsNullOrWhiteSpace(check.NotApplicableReason))))
        {
            throw new ConformanceException(ConformanceErrorCodes.InvalidMatrix, "Conformance schedule is incomplete or internally inconsistent.");
        }
    }

    private static void ValidateResult(ConformanceResult result)
    {
        if (result is null ||
            string.IsNullOrWhiteSpace(result.CheckId) ||
            !CheckIdPattern.IsMatch(result.CheckId) ||
            string.IsNullOrWhiteSpace(result.CheckVersion) ||
            !Enum.IsDefined(result.Outcome) ||
            result.Evidence is null ||
            (result.Outcome is ConformanceOutcome.Skipped or ConformanceOutcome.NotApplicable && string.IsNullOrWhiteSpace(result.Reason)) ||
            result.Evidence.Any(evidence =>
                evidence is null ||
                string.IsNullOrWhiteSpace(evidence.ArtifactId) ||
                string.IsNullOrWhiteSpace(evidence.MediaType) ||
                !MediaTypePattern.IsMatch(evidence.MediaType) ||
                string.IsNullOrWhiteSpace(evidence.Digest.Hex)))
        {
            throw new ConformanceException(ConformanceErrorCodes.InvalidResult, "Conformance provider returned an invalid result.");
        }
    }

    private static ConformanceResult CopyResult(ConformanceResult result) =>
        new(result.CheckId, result.CheckVersion, result.Outcome, result.Reason, Array.AsReadOnly(result.Evidence.ToArray()));

    private sealed record PlanSelection(HashSet<string> Capabilities, bool HasExtensions);
}

internal static class ConformanceReportJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public static byte[] Serialize(ConformanceSchedule schedule, IReadOnlyList<ConformanceResult> results)
    {
        var inputs = schedule.Checks.ToDictionary(check => check.CheckId, check => check.InputDigest, StringComparer.Ordinal);
        var checks = results.Select(result => new CheckDocument(
            result.CheckId,
            result.CheckVersion,
            inputs[result.CheckId].Tagged,
            Outcome(result.Outcome),
            result.Reason,
            result.Evidence
                .OrderBy(evidence => evidence.ArtifactId, StringComparer.Ordinal)
                .ThenBy(evidence => evidence.MediaType, StringComparer.Ordinal)
                .ThenBy(evidence => evidence.Digest.Tagged, StringComparer.Ordinal)
                .Select(evidence => new ArtifactDocument(evidence.ArtifactId, evidence.MediaType, evidence.Digest.Tagged))
                .ToArray()))
            .OrderBy(check => check.CheckId, StringComparer.Ordinal)
            .ToArray();
        return CanonicalJson.Serialize(new ReportDocument("pep.conformance-report/v1", schedule.PlanDigest.Tagged, checks), Options);
    }

    private static string Outcome(ConformanceOutcome outcome) => outcome switch
    {
        ConformanceOutcome.Pass => "pass",
        ConformanceOutcome.Fail => "fail",
        ConformanceOutcome.Skipped => "skipped",
        ConformanceOutcome.NotApplicable => "not_applicable",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown Conformance outcome.")
    };

    private sealed record ReportDocument(string Schema, string PlanDigest, IReadOnlyList<CheckDocument> Checks);
    private sealed record CheckDocument(
        string CheckId,
        string CheckVersion,
        string InputDigest,
        string Outcome,
        string? Reason,
        IReadOnlyList<ArtifactDocument> Evidence);
    private sealed record ArtifactDocument(string ArtifactId, string MediaType, string Digest);
}
