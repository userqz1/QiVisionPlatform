using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;

namespace QiVision.Pep.Testing;

public sealed class InMemoryDefinitionRepository : IDefinitionRepository
{
    private readonly Lock _gate = new();
    private readonly Dictionary<(string ProductId, string ProductVersion), OpenedDefinition> _definitions = [];

    public ValueTask<Page<DefinitionSummary>> ListAsync(string? filter, string? cursor, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var items = _definitions.Values
                .Select(item => item.Summary)
                .Where(item => string.IsNullOrWhiteSpace(filter) || item.ProductId.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item.ProductId, StringComparer.Ordinal)
                .ThenBy(item => item.ProductVersion, StringComparer.Ordinal)
                .ToArray();
            return ValueTask.FromResult(new Page<DefinitionSummary>(items, null));
        }
    }

    public ValueTask<OpenedDefinition?> OpenAsync(string productId, string productVersion, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult<OpenedDefinition?>(
                _definitions.TryGetValue((productId, productVersion), out var definition) ? definition : null);
        }
    }

    public ValueTask<bool> CreateIfAbsentAsync(OpenedDefinition definition, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return ValueTask.FromResult(_definitions.TryAdd(
                (definition.Summary.ProductId, definition.Summary.ProductVersion),
                definition));
        }
    }

    public ValueTask<DefinitionConditionalSaveResult> ConditionalSaveAsync(
        string productId,
        string productVersion,
        Sha256Digest expectedSourceRevision,
        ReadOnlyMemory<byte> sourceBytes,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parsed = ProductDefinitionParser.Parse(sourceBytes.Span);
        if (!string.Equals(parsed.Identity.ProductId, productId, StringComparison.Ordinal) ||
            !string.Equals(parsed.Identity.ProductVersion, productVersion, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Conditional save cannot change the Definition identity.");
        }

        var semanticBytes = ProductDefinitionParser.CreateSemanticProjection(parsed);
        var semanticDigest = Sha256Digest.Compute(semanticBytes);
        var sourceRevision = DefinitionRevision.ComputeSourceRevision(sourceBytes.Span);
        var replacement = new OpenedDefinition(
            new DefinitionSummary(productId, productVersion, parsed.Identity.DisplayName, semanticDigest, sourceRevision),
            sourceBytes.ToArray(),
            new CanonicalDocument(ProjectionVersions.DefinitionSemantic, semanticDigest, semanticBytes));

        lock (_gate)
        {
            var key = (productId, productVersion);
            if (!_definitions.TryGetValue(key, out var existing))
            {
                return ValueTask.FromResult(new DefinitionConditionalSaveResult(DefinitionSaveOutcome.NotFound, null));
            }

            if (existing.Summary.SourceRevision != expectedSourceRevision)
            {
                return ValueTask.FromResult(new DefinitionConditionalSaveResult(DefinitionSaveOutcome.RevisionConflict, null));
            }

            _definitions[key] = replacement;
            return ValueTask.FromResult(new DefinitionConditionalSaveResult(
                DefinitionSaveOutcome.Saved,
                new DefinitionSaveResult(semanticDigest, sourceRevision)));
        }
    }

    public static OpenedDefinition Open(ReadOnlyMemory<byte> sourceBytes)
    {
        var parsed = ProductDefinitionParser.Parse(sourceBytes.Span);
        var semanticBytes = ProductDefinitionParser.CreateSemanticProjection(parsed);
        var semanticDigest = Sha256Digest.Compute(semanticBytes);
        var sourceRevision = DefinitionRevision.ComputeSourceRevision(sourceBytes.Span);
        return new OpenedDefinition(
            new DefinitionSummary(
                parsed.Identity.ProductId,
                parsed.Identity.ProductVersion,
                parsed.Identity.DisplayName,
                semanticDigest,
                sourceRevision),
            sourceBytes.ToArray(),
            new CanonicalDocument(ProjectionVersions.DefinitionSemantic, semanticDigest, semanticBytes));
    }
}
