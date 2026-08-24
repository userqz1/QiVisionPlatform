using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Deployment;

public interface IDistributionSignatureEnvelopeProvider
{
    ValueTask<CanonicalDocument> CreateAsync(
        ReadOnlyMemory<byte> exactDistributionManifestBytes,
        CancellationToken cancellationToken);
}

/// <summary>
/// Acceptance-only envelope assembler. It owns no key material: every signature is obtained through
/// an injected signer boundary. Trust is deliberately not decided here and remains target-local.
/// </summary>
public sealed partial class AcceptanceSignatureEnvelopeProvider : IDistributionSignatureEnvelopeProvider
{
    private readonly string _trustDomain;
    private readonly long _rootGeneration;
    private readonly string _role;
    private readonly IReadOnlyList<ISigner> _signers;

    public AcceptanceSignatureEnvelopeProvider(
        string trustDomain,
        long rootGeneration,
        string role,
        IReadOnlyList<ISigner> signers)
    {
        if (string.IsNullOrWhiteSpace(trustDomain) || !MachinePattern().IsMatch(trustDomain))
            throw new ArgumentException("Trust domain must be a machine-safe identity.", nameof(trustDomain));
        if (string.IsNullOrWhiteSpace(role) || !MachinePattern().IsMatch(role))
            throw new ArgumentException("Role must be a machine-safe identity.", nameof(role));
        ArgumentOutOfRangeException.ThrowIfLessThan(rootGeneration, 1);
        ArgumentNullException.ThrowIfNull(signers);
        if (signers.Count == 0) throw new ArgumentException("At least one acceptance signer is required.", nameof(signers));
        _trustDomain = trustDomain;
        _rootGeneration = rootGeneration;
        _role = role;
        _signers = signers.ToArray();
    }

    public async ValueTask<CanonicalDocument> CreateAsync(
        ReadOnlyMemory<byte> exactDistributionManifestBytes,
        CancellationToken cancellationToken)
    {
        var canonical = CanonicalJson.Canonicalize(exactDistributionManifestBytes.Span);
        if (!canonical.AsSpan().SequenceEqual(exactDistributionManifestBytes.Span))
            throw new InvalidDataException("The Distribution Manifest supplied for signing is not canonical JSON.");

        var inputDigest = Sha256Digest.Compute(canonical);
        var signed = new List<SignatureResult>(_signers.Count);
        var identities = new HashSet<string>(StringComparer.Ordinal);
        foreach (var signer in _signers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var declared = await signer.DescribeIdentityAsync(cancellationToken).ConfigureAwait(false);
            var signature = await signer.SignAsync(canonical, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(declared, signature.SignerKeyId, StringComparison.Ordinal) ||
                signature.InputDigest != inputDigest ||
                !identities.Add(signature.SignerKeyId) ||
                !MachinePattern().IsMatch(signature.SignerKeyId) ||
                !MachinePattern().IsMatch(signature.Algorithm) ||
                signature.Signature.IsEmpty)
                throw new InvalidDataException("An acceptance signer returned an inconsistent or duplicate identity.");
            signed.Add(signature);
        }
        var signatures = signed.OrderBy(value => value.SignerKeyId, StringComparer.Ordinal).Select(signature => (JsonNode?)new JsonObject
        {
            ["role"] = _role,
            ["key_id"] = signature.SignerKeyId,
            ["algorithm"] = signature.Algorithm,
            ["signature_base64"] = Convert.ToBase64String(signature.Signature.Span)
        }).ToArray();

        var node = new JsonObject
        {
            ["schema"] = "qivision.signature-envelope/v1",
            ["trust_domain"] = _trustDomain,
            ["root_generation"] = _rootGeneration,
            ["signed_projection"] = new JsonObject
            {
                ["projection"] = "pep.distribution-manifest/v1",
                ["digest"] = inputDigest.Tagged
            },
            ["signatures"] = new JsonArray(signatures),
            ["verification_material"] = new JsonArray()
        };
        var bytes = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString()));
        return new CanonicalDocument("qivision.signature-envelope/v1", Sha256Digest.Compute(bytes), bytes);
    }

    [GeneratedRegex("^[a-z0-9]+(?:[._-][a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex MachinePattern();
}
