using System.Globalization;
using QiVision.Pep.WorkbenchUi.Core.Contracts;
using QiVision.Pep.WorkbenchUi.Core.UiModels;

namespace QiVision.Pep.WorkbenchUi.Core.Gateway;

/// <summary>
/// Which behaviour the gallery should demonstrate. This is a SPIKE-ONLY affordance so a reviewer can
/// reach every state without a real engine. A production gateway has no such switch.
/// </summary>
public enum MockScenario
{
    /// <summary>Everything resolves and derives cleanly.</summary>
    Success,

    /// <summary>Resolve returns a subset-minimal conflict set.</summary>
    ResolveConflict,

    /// <summary>Validation returns findings.</summary>
    ValidationErrors,

    /// <summary>Derivation fails at the build stage with PEP.OPERATION.PROCESS_LOST.</summary>
    DerivationFailure,

    /// <summary>Conditional save is rejected with PEP.DEFINITION.REVISION_CONFLICT.</summary>
    RevisionConflict,

    /// <summary>Catalogue and lists come back empty.</summary>
    EmptyRepository
}

/// <summary>
/// In-memory <see cref="IForgeGateway"/> over the frozen fixtures.
///
/// It does NOT reimplement Validator, Resolver, Materializer or Pipeline rules. The closure walk in
/// <see cref="ResolveAsync"/> is a display fixture that reproduces the one worked example the
/// approved documents already state (selecting cap.workflow.engine pulls cap.runtime.core in as a
/// requires-closure member, which is NOT a conflict). It is not a solver and must never be promoted
/// into one — that logic belongs to F-RESOLVER.
///
/// Thread-safety: operation state is guarded by a lock because the pipeline ViewModel polls from a
/// thread-pool thread while a cancel arrives from the UI thread.
/// </summary>
public sealed class MockForgeGateway : IForgeGateway
{
    private readonly object _gate = new();
    private readonly Dictionary<string, MockOperation> _operations = new(StringComparer.Ordinal);
    private int _operationCounter;

    public MockForgeGateway(MockScenario scenario = MockScenario.Success, TimeSpan? simulatedLatency = null)
    {
        Scenario = scenario;
        SimulatedLatency = simulatedLatency ?? TimeSpan.Zero;
    }

    public MockScenario Scenario { get; set; }

    /// <summary>
    /// Artificial delay so the gallery can show a real Loading state. Tests set it to zero; nothing
    /// in the produced DATA depends on it, so determinism is unaffected.
    /// </summary>
    public TimeSpan SimulatedLatency { get; set; }

    /// <summary>Events released per <c>GetOperationEvents</c> call, so the timeline advances visibly.</summary>
    public int EventsPerPoll { get; set; } = 2;

    // ------------------------------------------------------------------------------------------
    // Catalog / Definition
    // ------------------------------------------------------------------------------------------

    public async Task<ForgeResponse<ForgePage<ProductCatalogRow>>> ListProductsAsync(
        string? filter,
        string? cursor,
        CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken).ConfigureAwait(false);

        if (Scenario == MockScenario.EmptyRepository)
        {
            return ForgeResponse<ForgePage<ProductCatalogRow>>.Completed(
                new ForgePage<ProductCatalogRow>(Array.Empty<ProductCatalogRow>(), null));
        }

        var rows = MockFixtures.CatalogRows.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(filter))
        {
            rows = rows.Where(row =>
                row.ProductId.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                row.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase));
        }

        return ForgeResponse<ForgePage<ProductCatalogRow>>.Completed(
            new ForgePage<ProductCatalogRow>(rows.ToArray(), null));
    }

    public async Task<ForgeResponse<ProductDefinitionView>> OpenDefinitionAsync(
        string productId,
        string productVersion,
        CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken).ConfigureAwait(false);

        if (!string.Equals(productId, MockFixtures.ProductId, StringComparison.Ordinal))
        {
            return ForgeResponse<ProductDefinitionView>.Rejected(new ForgeError(
                "PEP.DEFINITION.NOT_FOUND",
                ForgeErrorCategory.NotFound,
                "F-CATALOG",
                "definition.not-found",
                $"未找到 Product Definition '{productId}@{productVersion}'。",
                ForgeRetryability.AfterExternalChange,
                Array.Empty<string>()));
        }

        return ForgeResponse<ProductDefinitionView>.Completed(MockFixtures.Definition);
    }

    public async Task<ForgeResponse<ProductIdentityView>> SaveDefinitionAsync(
        ProductDefinitionView definition,
        string expectedSourceRevision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        await DelayAsync(cancellationToken).ConfigureAwait(false);

        // Conditional write on the SOURCE revision. A semantic digest match is deliberately not
        // accepted as a substitute: a comment-only edit by another writer must still conflict.
        if (Scenario == MockScenario.RevisionConflict ||
            !string.Equals(expectedSourceRevision, MockFixtures.SourceRevision, StringComparison.Ordinal))
        {
            return ForgeResponse<ProductIdentityView>.Rejected(new ForgeError(
                "PEP.DEFINITION.REVISION_CONFLICT",
                ForgeErrorCategory.Concurrency,
                "F-CATALOG",
                "definition.conditional-save",
                "另一位写入者已修改该定义的源修订。请重新打开并合并后再保存；本次保存未覆盖任何字节。",
                ForgeRetryability.AfterExternalChange,
                Array.Empty<string>(),
                Location: $"{definition.Identity.ProductId}@{definition.Identity.ProductVersion}"));
        }

        // A real save produces a NEW source revision. The mock derives one deterministically from
        // the selection so repeated runs are identical.
        var newRevision = DeterministicDigest("rev", definition.SelectedCapabilityIds);
        var newSemantic = DeterministicDigest("sem", definition.SelectedCapabilityIds);

        return ForgeResponse<ProductIdentityView>.Completed(
            definition.Identity with { SourceRevision = newRevision, SemanticDigest = newSemantic });
    }

    // ------------------------------------------------------------------------------------------
    // Capability catalogue
    // ------------------------------------------------------------------------------------------

    public async Task<ForgeResponse<IReadOnlyList<CapabilityRow>>> ListCapabilitiesAsync(
        string platformReleaseId,
        CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken).ConfigureAwait(false);

        if (Scenario == MockScenario.EmptyRepository)
        {
            return ForgeResponse<IReadOnlyList<CapabilityRow>>.Completed(Array.Empty<CapabilityRow>());
        }

        // The catalogue belongs to one EXACT release. A mismatch is not "nearest match".
        if (!string.Equals(platformReleaseId, MockFixtures.PlatformReleaseId, StringComparison.Ordinal))
        {
            return ForgeResponse<IReadOnlyList<CapabilityRow>>.Rejected(new ForgeError(
                "PEP.CATALOG.ASSET_DIGEST_MISMATCH",
                ForgeErrorCategory.Integrity,
                "F-CATALOG",
                "catalog.exact-release",
                $"Capability Catalog 属于精确 Release；请求的 '{platformReleaseId}' 无法用最近似目录代替。",
                ForgeRetryability.Never,
                Array.Empty<string>()));
        }

        return ForgeResponse<IReadOnlyList<CapabilityRow>>.Completed(MockFixtures.AllCapabilities);
    }

    // ------------------------------------------------------------------------------------------
    // Analysis
    // ------------------------------------------------------------------------------------------

    public async Task<ForgeResponse<IReadOnlyList<ForgeValidationFinding>>> ValidateAsync(
        ProductDefinitionView definition,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        await DelayAsync(cancellationToken).ConfigureAwait(false);

        if (Scenario == MockScenario.ValidationErrors)
        {
            // Validation does not short-circuit on the first error (Application Contract §4.2).
            return ForgeResponse<IReadOnlyList<ForgeValidationFinding>>.Completed(
            [
                new ForgeValidationFinding(
                    "PEP.SCHEMA.UNKNOWN_FIELD",
                    "$.licensing.feature_map.cap.unknown",
                    "未知字段：feature_map 引用了不在所选能力集内的 'cap.unknown'。"),
                new ForgeValidationFinding(
                    "PEP.SCHEMA.SEMVER",
                    "$.extensions[0].version_range",
                    "版本范围 '>=0.1 <0.2' 不是合法 SemVer 范围；需要三段版本号。"),
                new ForgeValidationFinding(
                    "PEP.SCHEMA.REQUIRED",
                    "$.identity.owner_team",
                    "必填字段 owner_team 缺失。")
            ]);
        }

        if (definition.SelectedCapabilityIds.Count == 0)
        {
            return ForgeResponse<IReadOnlyList<ForgeValidationFinding>>.Completed(
            [
                new ForgeValidationFinding(
                    "PEP.SCHEMA.CAPABILITIES",
                    "$.capabilities",
                    "至少必须选择一项能力。")
            ]);
        }

        return ForgeResponse<IReadOnlyList<ForgeValidationFinding>>.Completed(
            Array.Empty<ForgeValidationFinding>());
    }

    public async Task<ForgeResponse<ResolutionOutcome>> ResolveAsync(
        ProductDefinitionView definition,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        await DelayAsync(cancellationToken).ConfigureAwait(false);

        var byId = MockFixtures.AllCapabilities.ToDictionary(row => row.CapabilityId, StringComparer.Ordinal);
        var inputDigest = DeterministicDigest("sem", definition.SelectedCapabilityIds);

        // --- requires closure -----------------------------------------------------------------
        var closure = new Dictionary<string, CapabilityOrigin>(StringComparer.Ordinal);
        var pending = new Queue<string>();

        foreach (var rootId in definition.SelectedCapabilityIds.OrderBy(id => id, StringComparer.Ordinal))
        {
            closure[rootId] = CapabilityOrigin.RootSelected;
            pending.Enqueue(rootId);
        }

        while (pending.Count > 0)
        {
            var current = pending.Dequeue();
            if (!byId.TryGetValue(current, out var row))
            {
                return ForgeResponse<ResolutionOutcome>.Rejected(new ForgeError(
                    "PEP.RESOLVER.INVALID_CONSTRAINT",
                    ForgeErrorCategory.Validation,
                    "F-RESOLVER",
                    "resolver.unknown-capability",
                    $"所选能力 '{current}' 不在该精确 Release 的目录中。",
                    ForgeRetryability.Never,
                    Array.Empty<string>(),
                    Location: "$.capabilities"));
            }

            foreach (var required in row.Requires)
            {
                if (closure.ContainsKey(required))
                {
                    continue;
                }

                closure[required] = CapabilityOrigin.RequiredClosure;
                pending.Enqueue(required);
            }
        }

        // --- excludes check -------------------------------------------------------------------
        var conflicts = new List<ConflictEntry>();
        foreach (var (id, _) in closure.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            foreach (var excluded in byId[id].Excludes)
            {
                if (!closure.ContainsKey(excluded))
                {
                    continue;
                }

                conflicts.Add(new ConflictEntry(
                    $"{id} ⇄ {excluded}",
                    "excludes",
                    $"'{id}' 声明与 '{excluded}' 互斥，但两者都出现在当前闭包中。移除其一，或改为不引入该依赖的能力。",
                    "$.capabilities"));
            }
        }

        if (Scenario == MockScenario.ResolveConflict && conflicts.Count == 0)
        {
            // Deterministic demonstration conflict for the gallery's Conflict state.
            conflicts.Add(new ConflictEntry(
                "cap.viewer.2d.basic ⇄ cap.mock.bulk.0036",
                "excludes",
                "'cap.mock.bulk.0036' 声明与 'cap.mock.bulk.0035' 互斥；当前选择同时要求两者。这是最小冲突集，移除任一项即可求解。",
                "$.capabilities"));
            conflicts.Add(new ConflictEntry(
                "compat_range",
                "range",
                "所选能力集在 '>=1.0.0 <2.0.0' 范围内没有同时满足全部约束的精确 Release。",
                "$.platform_release.compat_range"));
        }

        if (conflicts.Count > 0)
        {
            return ForgeResponse<ResolutionOutcome>.Completed(
                new ResolutionOutcome(null, conflicts, inputDigest));
        }

        // --- plan projection ------------------------------------------------------------------
        var nodes = closure
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new CapabilityTreeNode(
                pair.Key,
                byId[pair.Key].Version,
                pair.Value,
                pair.Value == CapabilityOrigin.RequiredClosure
                    ? $"由 requires 闭包自动引入（不是冲突）：{DescribeRequirers(pair.Key, closure.Keys, byId)}"
                    : "定义中显式选择",
                byId[pair.Key].Requires
                    .Where(closure.ContainsKey)
                    .OrderBy(id => id, StringComparer.Ordinal)
                    .Select(id => new CapabilityTreeNode(
                        id,
                        byId[id].Version,
                        closure[id],
                        "requires",
                        Array.Empty<CapabilityTreeNode>()))
                    .ToArray()))
            .ToArray();

        var plan = new ResolvedPlanView(
            MockFixtures.VariantId,
            MockFixtures.PlanDigest,
            MockFixtures.PlatformReleaseId,
            definition.Identity.PlatformReleaseCompatRange,
            nodes,
            nodes.Length,
            definition.Extensions.Count,
            TemplateCount: 2);

        return ForgeResponse<ResolutionOutcome>.Completed(
            new ResolutionOutcome(plan, Array.Empty<ConflictEntry>(), inputDigest));
    }

    private static string DescribeRequirers(
        string capabilityId,
        IEnumerable<string> closure,
        IReadOnlyDictionary<string, CapabilityRow> byId)
    {
        var requirers = closure
            .Where(id => byId[id].Requires.Contains(capabilityId, StringComparer.Ordinal))
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();

        return requirers.Length == 0 ? "(未知来源)" : string.Join(", ", requirers);
    }

    // ------------------------------------------------------------------------------------------
    // Derivation
    // ------------------------------------------------------------------------------------------

    public async Task<ForgeResponse<ForgeDerivationSnapshot>> StartDerivationAsync(
        string productId,
        string productVersion,
        string expectedSourceRevision,
        string target,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken).ConfigureAwait(false);

        lock (_gate)
        {
            // Idempotency: same key + same request digest returns the ORIGINAL identity
            // (Application Contract PAPP-CF-02), it does not start a second operation.
            var requestDigest = DeterministicDigest(
                "req",
                [productId, productVersion, expectedSourceRevision, target]);

            var existing = _operations.Values.FirstOrDefault(op =>
                string.Equals(op.IdempotencyKey, idempotencyKey, StringComparison.Ordinal));

            if (existing is not null)
            {
                if (!string.Equals(existing.RequestDigest, requestDigest, StringComparison.Ordinal))
                {
                    return ForgeResponse<ForgeDerivationSnapshot>.Rejected(new ForgeError(
                        "PEP.IDEMPOTENCY.CONFLICT",
                        ForgeErrorCategory.Conflict,
                        "F-PIPELINE/F-PUBLISH",
                        "idempotency.same-key-different-digest",
                        "同一幂等键被用于不同的请求内容。请使用新的幂等键。",
                        ForgeRetryability.Never,
                        Array.Empty<string>()));
                }

                return ForgeResponse<ForgeDerivationSnapshot>.Accepted(existing.Snapshot());
            }

            _operationCounter++;
            var operationId = string.Create(CultureInfo.InvariantCulture, $"op-mock-{_operationCounter:D4}");
            var recordId = string.Create(CultureInfo.InvariantCulture, $"br-20260813-{_operationCounter:D4}");

            var operation = new MockOperation(
                operationId,
                recordId,
                requestDigest,
                idempotencyKey,
                Scenario == MockScenario.DerivationFailure);

            _operations[operationId] = operation;
            return ForgeResponse<ForgeDerivationSnapshot>.Accepted(operation.Snapshot());
        }
    }

    public async Task<ForgeResponse<ForgeDerivationSnapshot>> RequestCancelAsync(
        string operationId,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken).ConfigureAwait(false);

        lock (_gate)
        {
            if (!_operations.TryGetValue(operationId, out var operation))
            {
                return NotFoundOperation<ForgeDerivationSnapshot>(operationId);
            }

            operation.RequestCancel();
            return ForgeResponse<ForgeDerivationSnapshot>.Accepted(operation.Snapshot());
        }
    }

    public async Task<ForgeResponse<ForgePage<ForgeOperationEvent>>> GetOperationEventsAsync(
        string operationId,
        long afterSequence,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken).ConfigureAwait(false);

        lock (_gate)
        {
            if (!_operations.TryGetValue(operationId, out var operation))
            {
                return NotFoundOperation<ForgePage<ForgeOperationEvent>>(operationId);
            }

            operation.ReleaseMore(EventsPerPoll);
            var page = operation.ReadAfter(afterSequence, pageSize);
            return ForgeResponse<ForgePage<ForgeOperationEvent>>.Completed(page);
        }
    }

    public async Task<ForgeResponse<ForgeDerivationSnapshot>> GetOperationAsync(
        string operationId,
        CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken).ConfigureAwait(false);

        lock (_gate)
        {
            return _operations.TryGetValue(operationId, out var operation)
                ? ForgeResponse<ForgeDerivationSnapshot>.Completed(operation.Snapshot())
                : NotFoundOperation<ForgeDerivationSnapshot>(operationId);
        }
    }

    private static ForgeResponse<T> NotFoundOperation<T>(string operationId) =>
        ForgeResponse<T>.Rejected(new ForgeError(
            "PEP.OPERATION.INVALID_TRANSITION",
            ForgeErrorCategory.NotFound,
            "F-PIPELINE",
            "operation.not-found",
            $"未找到 Operation '{operationId}'。",
            ForgeRetryability.Never,
            Array.Empty<string>()));

    // ------------------------------------------------------------------------------------------
    // Provenance / Publishing
    // ------------------------------------------------------------------------------------------

    public async Task<ForgeResponse<BuildRecordView>> GetBuildRecordAsync(
        string buildRecordId,
        CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken).ConfigureAwait(false);
        return ForgeResponse<BuildRecordView>.Completed(BuildFinalizedRecord(buildRecordId));
    }

    public async Task<ForgeResponse<BuildRecordView>> FindBuildRecordByLocatorAsync(
        string locator,
        CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken).ConfigureAwait(false);

        var known =
            string.Equals(locator, MockFixtures.DistributionId, StringComparison.Ordinal) ||
            string.Equals(locator, MockFixtures.CandidateId, StringComparison.Ordinal) ||
            string.Equals(locator, MockFixtures.BuildRecordId, StringComparison.Ordinal) ||
            string.Equals(locator, "publication-mock-0001", StringComparison.Ordinal);

        if (!known)
        {
            return ForgeResponse<BuildRecordView>.Rejected(new ForgeError(
                "PEP.DEFINITION.NOT_FOUND",
                ForgeErrorCategory.NotFound,
                "F-PROVENANCE",
                "provenance.locator-not-found",
                $"定位符 '{locator}' 不对应任何已知 Build Record。请核对现场 Manifest 中的 distribution_id 或 publication_id。",
                ForgeRetryability.AfterExternalChange,
                Array.Empty<string>()));
        }

        return ForgeResponse<BuildRecordView>.Completed(BuildFinalizedRecord(MockFixtures.BuildRecordId));
    }

    public async Task<ForgeResponse<ForgePage<DistributionView>>> ListDistributionsAsync(
        string? filter,
        string? cursor,
        CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken).ConfigureAwait(false);

        if (Scenario == MockScenario.EmptyRepository)
        {
            return ForgeResponse<ForgePage<DistributionView>>.Completed(
                new ForgePage<DistributionView>(Array.Empty<DistributionView>(), null));
        }

        var rows = MockFixtures.Distributions.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(filter))
        {
            rows = rows.Where(row => row.ReleaseKey.Contains(filter, StringComparison.OrdinalIgnoreCase));
        }

        return ForgeResponse<ForgePage<DistributionView>>.Completed(
            new ForgePage<DistributionView>(rows.ToArray(), null));
    }

    private static BuildRecordView BuildFinalizedRecord(string buildRecordId)
    {
        var stages = PipelineStageMap.DisplayRows
            .Select((row, index) => new PipelineStageView(
                row.DisplayName,
                row.ContractStages,
                PipelineStageOutcome.Passed,
                DescribeRecordedStage(index),
                100))
            .ToArray();

        return new BuildRecordView(
            buildRecordId,
            "finalized",
            "succeeded",
            MockFixtures.ProductId,
            MockFixtures.ProductVersion,
            MockFixtures.Target,
            "mock-build-engineer",
            MockFixtures.SemanticDigest,
            MockFixtures.SourceRevision,
            MockFixtures.VariantId,
            MockFixtures.PlanDigest,
            MockFixtures.PlatformReleaseId,
            stages,
            MockFixtures.ConformanceLayers,
            MockFixtures.Outputs,
            MockFixtures.CandidateId,
            MockFixtures.DistributionId,
            MockFixtures.RecordHash,
            MockFixtures.EpochUtc.AddMinutes(5).AddSeconds(45));
    }

    private static string DescribeRecordedStage(int index) => index switch
    {
        0 => "0 错误 0 警告",
        1 => $"variant: {MockFixtures.VariantId[..24]}…",
        2 => "5 件组合物",
        3 => "executor=mock",
        4 => "5 层，其中 1 层 NOT_APPLICABLE",
        5 => "packaging_profile=mock-directory@1",
        6 => "record_hash 已定稿",
        _ => string.Empty
    };

    private async Task DelayAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (SimulatedLatency > TimeSpan.Zero)
        {
            await Task.Delay(SimulatedLatency, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Stable, content-derived pseudo-digest. FNV-1a over the ordinal-sorted parts: no Random, no
    /// clock, no machine state, so the same inputs always yield the same string. It is a display
    /// fixture only and is never presented as a real SHA-256.
    /// </summary>
    internal static string DeterministicDigest(string prefix, IEnumerable<string> parts)
    {
        unchecked
        {
            const ulong offsetBasis = 14695981039346656037UL;
            const ulong prime = 1099511628211UL;

            var hash = offsetBasis;
            foreach (var part in parts.OrderBy(value => value, StringComparer.Ordinal))
            {
                foreach (var character in part)
                {
                    hash ^= character;
                    hash *= prime;
                }

                // Explicit separator so ["ab","c"] cannot collide with ["a","bc"].
                hash ^= 0x1F;
                hash *= prime;
            }

            return string.Create(CultureInfo.InvariantCulture, $"mock-{prefix}-sha256-{hash:x16}");
        }
    }
}
