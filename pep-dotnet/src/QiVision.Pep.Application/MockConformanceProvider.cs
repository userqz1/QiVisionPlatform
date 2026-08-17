using System.Text;
using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Application;

/// <summary>
/// First-phase Conformance Provider. Explicitly a MOCK in the DR-PEP-005 sense — it stands in for
/// the real product check toolchain — but it is not a rubber stamp: every check executes a real,
/// deterministic machine rule over the canonical conformance input and returns an auditable
/// result whose evidence binds the exact input digest. A malformed input, a missing extension
/// payload, a payload path collision, or an absent product entry point produces a FAIL with a
/// concrete machine reason.
/// </summary>
public sealed class MockConformanceProvider : IConformanceProvider
{
    public const string ContractVectors = "PEP3.CONTRACT.VECTORS";
    public const string ExtensionEnvelope = "PEP3.EXTENSION.ENVELOPE";
    public const string PayloadOwner = "PEP3.PAYLOAD.OWNER";
    public const string ProductSmoke = "PEP3.PRODUCT.SMOKE";

    // The owned payload roots of the first-phase mock product: executor outputs (bin/, config/,
    // logs/), materialized composition documents, extension payloads, and staged evidence.
    private static readonly string[] PayloadRoots = ["bin", "composition", "config", "extensions", "evidence", "logs"];

    // Extension artifact declarations observed per Plan digest during enumeration. The coordinator
    // always enumerates and executes within one conformance evaluation over the same plan, so the
    // execute step can audit the exact declarations without re-reading module-private state.
    private readonly Dictionary<string, IReadOnlyList<string>> _extensionArtifactsByPlan = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public ValueTask<IReadOnlyList<string>> EnumerateChecksAsync(string planJson, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var document = JsonDocument.Parse(planJson);
        var root = document.RootElement;
        var extensionArtifacts = new List<string>();
        var hasExtensions = false;
        if (root.TryGetProperty("extensions", out var extensions) &&
            extensions.ValueKind == JsonValueKind.Array &&
            extensions.GetArrayLength() > 0)
        {
            hasExtensions = true;
            foreach (var extension in extensions.EnumerateArray())
            {
                if (extension.TryGetProperty("artifacts", out var artifacts) && artifacts.ValueKind == JsonValueKind.Array)
                {
                    extensionArtifacts.AddRange(artifacts.EnumerateArray()
                        .Select(artifact => artifact.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.String
                            ? path.GetString()!
                            : string.Empty));
                }
            }
        }

        var planDigest = Sha256Digest.Compute(Encoding.UTF8.GetBytes(planJson)).Tagged;
        lock (_gate)
        {
            _extensionArtifactsByPlan[planDigest] = extensionArtifacts;
        }

        var checks = new List<string> { ContractVectors };
        if (hasExtensions)
        {
            checks.Add(ExtensionEnvelope);
        }
        checks.Add(PayloadOwner);
        checks.Add(ProductSmoke);
        return ValueTask.FromResult<IReadOnlyList<string>>(checks.Order(StringComparer.Ordinal).ToArray());
    }

    public ValueTask<ConformanceResult> ExecuteAsync(string checkId, string inputJson, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var inputBytes = Encoding.UTF8.GetBytes(inputJson);
        var inputDigest = Sha256Digest.Compute(inputBytes);
        var evidence = new[]
        {
            new ArtifactRef("conformance-input-sha256-" + inputDigest.Hex, "application/json", inputDigest)
        };

        if (!CanonicalJson.Canonicalize(inputBytes).AsSpan().SequenceEqual(inputBytes))
        {
            return Result(checkId, ConformanceOutcome.Fail, "Conformance input is not canonical JSON.", evidence);
        }

        using var document = JsonDocument.Parse(inputJson);
        var root = document.RootElement;
        if (!TryReadInput(root, out var planDigest, out var paths, out var digests, out var failure))
        {
            return Result(checkId, ConformanceOutcome.Fail, failure, evidence);
        }

        var (outcome, reason) = checkId switch
        {
            ContractVectors => CheckContractVectors(planDigest, paths, digests, inputDigest),
            ExtensionEnvelope => CheckExtensionEnvelope(planDigest),
            PayloadOwner => CheckPayloadOwner(paths),
            ProductSmoke => CheckProductSmoke(paths),
            _ => throw new InvalidOperationException($"Mock Conformance Provider has no check '{checkId}'.")
        };
        return Result(checkId, outcome, reason, evidence);
    }

    private static (ConformanceOutcome Outcome, string Reason) CheckContractVectors(
        string planDigest,
        IReadOnlyList<string> paths,
        IReadOnlyList<string> digests,
        Sha256Digest inputDigest)
    {
        if (!IsTaggedSha256(planDigest))
        {
            return (ConformanceOutcome.Fail, $"Plan digest '{planDigest}' is not a tagged sha256 value.");
        }
        if (paths.Count == 0)
        {
            return (ConformanceOutcome.Fail, "No staged artifacts were presented for conformance.");
        }
        foreach (var digest in digests)
        {
            if (!IsTaggedSha256(digest))
            {
                return (ConformanceOutcome.Fail, $"Artifact digest '{digest}' is not a tagged sha256 value.");
            }
        }
        foreach (var path in paths)
        {
            if (!IsCanonicalRelativePath(path))
            {
                return (ConformanceOutcome.Fail, $"Artifact path '{path}' is not a canonical relative path.");
            }
        }
        return (ConformanceOutcome.Pass,
            $"{paths.Count} artifact identities verified against input {inputDigest.Tagged}.");
    }

    // First-phase reality: the mock build stages no extension payload bytes, so this check audits
    // the Plan's own extension artifact declarations — every declared artifact must be a canonical
    // relative path rooted under extensions/. A declaration that escapes the extension envelope
    // fails the derivation; an execute call whose plan was never enumerated fails closed.
    private (ConformanceOutcome Outcome, string Reason) CheckExtensionEnvelope(string planDigest)
    {
        IReadOnlyList<string>? declared;
        lock (_gate)
        {
            _ = _extensionArtifactsByPlan.TryGetValue(planDigest, out declared);
        }
        if (declared is null)
        {
            return (ConformanceOutcome.Fail, $"Plan '{planDigest}' was not enumerated by this provider instance.");
        }
        foreach (var path in declared)
        {
            if (!path.StartsWith("extensions/", StringComparison.Ordinal) || !IsCanonicalRelativePath(path))
            {
                return (ConformanceOutcome.Fail,
                    $"Declared extension artifact '{path}' escapes the extensions/ envelope or is not canonical.");
            }
        }
        return (ConformanceOutcome.Pass,
            $"{declared.Count} declared extension artifact(s) stay inside the extensions/ envelope.");
    }

    private static (ConformanceOutcome Outcome, string Reason) CheckPayloadOwner(IReadOnlyList<string> paths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            if (!seen.Add(path))
            {
                return (ConformanceOutcome.Fail, $"Artifact path '{path}' collides case-insensitively with another payload.");
            }
            var root = path.Split('/', 2)[0];
            if (!PayloadRoots.Contains(root, StringComparer.Ordinal))
            {
                return (ConformanceOutcome.Fail, $"Artifact path '{path}' is outside the owned payload roots.");
            }
        }
        return (ConformanceOutcome.Pass, $"{paths.Count} payload path(s) unique and inside owned roots.");
    }

    private static (ConformanceOutcome Outcome, string Reason) CheckProductSmoke(IReadOnlyList<string> paths)
    {
        var hasEntryPoint = paths.Any(path =>
            path.StartsWith("bin/", StringComparison.Ordinal) &&
            path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        if (!hasEntryPoint)
        {
            return (ConformanceOutcome.Fail, "No product entry point (bin/*.exe) was staged.");
        }
        return paths.Contains("composition/composition-manifest.json", StringComparer.Ordinal)
            ? (ConformanceOutcome.Pass, "Product entry point and composition manifest are both staged.")
            : (ConformanceOutcome.Fail, "Composition manifest composition/composition-manifest.json is missing.");
    }

    private static bool TryReadInput(
        JsonElement root,
        out string planDigest,
        out IReadOnlyList<string> paths,
        out IReadOnlyList<string> digests,
        out string failure)
    {
        planDigest = string.Empty;
        paths = [];
        digests = [];
        failure = string.Empty;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("plan_digest", out var plan) || plan.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("artifacts", out var artifacts) || artifacts.ValueKind != JsonValueKind.Array)
        {
            failure = "Conformance input lacks plan_digest or artifacts.";
            return false;
        }

        planDigest = plan.GetString()!;
        var pathList = new List<string>();
        var digestList = new List<string>();
        foreach (var artifact in artifacts.EnumerateArray())
        {
            if (artifact.ValueKind != JsonValueKind.Object ||
                !artifact.TryGetProperty("path", out var path) || path.ValueKind != JsonValueKind.String ||
                !artifact.TryGetProperty("digest", out var digest) || digest.ValueKind != JsonValueKind.String)
            {
                failure = "Conformance input artifact entry lacks path or digest.";
                return false;
            }
            pathList.Add(path.GetString()!);
            digestList.Add(digest.GetString()!);
        }
        paths = pathList;
        digests = digestList;
        return true;
    }

    private static bool IsTaggedSha256(string value)
    {
        if (!value.StartsWith("sha256:", StringComparison.Ordinal) || value.Length != "sha256:".Length + 64)
        {
            return false;
        }
        return value.Skip("sha256:".Length).All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');
    }

    private static bool IsCanonicalRelativePath(string value)
    {
        try
        {
            _ = new CanonicalRelativePath(value);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static ValueTask<ConformanceResult> Result(
        string checkId,
        ConformanceOutcome outcome,
        string reason,
        IReadOnlyList<ArtifactRef> evidence) =>
        ValueTask.FromResult(new ConformanceResult(checkId, "1", outcome, reason, evidence));
}
