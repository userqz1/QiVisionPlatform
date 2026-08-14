using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;
using System.Text.RegularExpressions;

namespace QiVision.Pep.Conformance;

public enum ConformanceLayer
{
    ContractVectors,
    ExtensionEnvelope,
    PayloadOwner,
    ProductSmoke
}

public sealed record ConformanceCheckDefinition
{
    private static readonly Regex CheckIdPattern = new(
        "^[A-Z0-9]+(?:[._-][A-Z0-9]+)*$",
        RegexOptions.CultureInvariant);

    public ConformanceCheckDefinition(
        string checkId,
        string checkVersion,
        ConformanceLayer layer,
        IReadOnlyList<string>? requiredCapabilities = null,
        IReadOnlyList<string>? applicableTargets = null,
        bool requiresExtension = false)
    {
        CheckId = RequiredText(checkId, nameof(checkId));
        if (!CheckIdPattern.IsMatch(CheckId))
        {
            throw new ArgumentException("Conformance check ID does not match the v1 report contract.", nameof(checkId));
        }
        CheckVersion = RequiredText(checkVersion, nameof(checkVersion));
        if (!Enum.IsDefined(layer))
        {
            throw new ArgumentOutOfRangeException(nameof(layer), layer, "Unknown Conformance layer.");
        }

        Layer = layer;
        RequiredCapabilities = NormalizeSet(requiredCapabilities, nameof(requiredCapabilities));
        ApplicableTargets = NormalizeSet(applicableTargets, nameof(applicableTargets));
        RequiresExtension = requiresExtension;
    }

    public string CheckId { get; }
    public string CheckVersion { get; }
    public ConformanceLayer Layer { get; }
    public IReadOnlyList<string> RequiredCapabilities { get; }
    public IReadOnlyList<string> ApplicableTargets { get; }
    public bool RequiresExtension { get; }

    private static IReadOnlyList<string> NormalizeSet(IReadOnlyList<string>? values, string parameterName)
    {
        var result = (values ?? [])
            .Select(value => RequiredText(value, parameterName))
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (result.Distinct(StringComparer.Ordinal).Count() != result.Length)
        {
            throw new ArgumentException("Conformance applicability values must be unique.", parameterName);
        }

        return Array.AsReadOnly(result);
    }

    private static string RequiredText(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        return value;
    }
}

public sealed record ConformanceInput(
    CanonicalDocument PlanCore,
    string Target,
    Sha256Digest InputDigest);

public sealed class ScheduledConformanceCheck
{
    internal ScheduledConformanceCheck(
        string checkId,
        string checkVersion,
        ConformanceLayer layer,
        Sha256Digest inputDigest,
        bool isApplicable,
        string? notApplicableReason)
    {
        CheckId = checkId;
        CheckVersion = checkVersion;
        Layer = layer;
        InputDigest = inputDigest;
        IsApplicable = isApplicable;
        NotApplicableReason = notApplicableReason;
    }

    public string CheckId { get; }
    public string CheckVersion { get; }
    public ConformanceLayer Layer { get; }
    public Sha256Digest InputDigest { get; }
    public bool IsApplicable { get; }
    public string? NotApplicableReason { get; }
}

public sealed class ConformanceSchedule
{
    internal ConformanceSchedule(
        Sha256Digest planDigest,
        string target,
        IReadOnlyList<ScheduledConformanceCheck> checks)
    {
        PlanDigest = planDigest;
        Target = target;
        Checks = Array.AsReadOnly(checks.ToArray());
    }

    public Sha256Digest PlanDigest { get; }
    public string Target { get; }
    public IReadOnlyList<ScheduledConformanceCheck> Checks { get; }
}

public sealed class ConformanceEvaluation
{
    internal ConformanceEvaluation(
        CanonicalDocument report,
        IReadOnlyList<ConformanceResult> results,
        bool canProceed)
    {
        Report = report;
        Results = Array.AsReadOnly(results.ToArray());
        CanProceed = canProceed;
    }

    public CanonicalDocument Report { get; }
    public IReadOnlyList<ConformanceResult> Results { get; }
    public bool CanProceed { get; }
}

public sealed class ConformanceException : Exception
{
    public ConformanceException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public ConformanceException(string code, string message, Exception innerException)
        : base(message, innerException)
    {
        Code = code;
    }

    public string Code { get; }
}

public static class ConformanceErrorCodes
{
    public const string InvalidMatrix = "PEP.CONFORMANCE.INVALID_MATRIX";
    public const string InvalidPlan = "PEP.CONFORMANCE.INVALID_PLAN";
    public const string InvalidResult = "PEP.CONFORMANCE.INVALID_RESULT";
}
