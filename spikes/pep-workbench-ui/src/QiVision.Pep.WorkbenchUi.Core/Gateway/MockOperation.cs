using System.Globalization;
using QiVision.Pep.WorkbenchUi.Core.Contracts;
using QiVision.Pep.WorkbenchUi.Core.UiModels;

namespace QiVision.Pep.WorkbenchUi.Core.Gateway;

/// <summary>
/// One simulated derivation.
///
/// It reproduces the Application Contract's observable event semantics, which is what the Pipeline
/// ViewModel has to be written against:
///   * <c>sequence</c> starts at 1 and increases strictly within the operation;
///   * events are read with <c>after_sequence</c> and are re-readable (at-least-once), so the
///     consumer must de-duplicate on <c>event_id</c>;
///   * a terminal event always exists and references the Build Record;
///   * cancel only moves to <c>cancel_requested</c>; <c>canceled</c> appears one release later,
///     modelling "executor stopped and canceled Record finalized" (§5.1).
///
/// The whole script is materialised up front and then released gradually, so the content is
/// deterministic while the arrival is progressive.
/// </summary>
internal sealed class MockOperation
{
    private readonly List<ForgeOperationEvent> _script = [];
    private readonly bool _failsAtBuild;
    private int _released;
    private bool _cancelInjected;

    public MockOperation(
        string operationId,
        string buildRecordId,
        string requestDigest,
        string idempotencyKey,
        bool failsAtBuild)
    {
        OperationId = operationId;
        BuildRecordId = buildRecordId;
        RequestDigest = requestDigest;
        IdempotencyKey = idempotencyKey;
        _failsAtBuild = failsAtBuild;

        BuildScript();

        // §8.1: the API returns accepted only once Operation and Record draft are both readable,
        // which is the queued state — not initializing.
        _released = 1;
    }

    public string OperationId { get; }

    public string BuildRecordId { get; }

    public string RequestDigest { get; }

    public string IdempotencyKey { get; }

    public bool CancelRequested { get; private set; }

    private ForgeOperationEvent Last => _script[Math.Min(_released, _script.Count) - 1];

    public ForgeDerivationSnapshot Snapshot()
    {
        var last = Last;
        var state = ParseState(last.State);

        return new ForgeDerivationSnapshot(
            OperationId,
            BuildRecordId,
            state,
            last.Stage ?? DerivationStage.Initialize,
            RequestDigest,
            CancelRequested,
            _released + 1,
            MockFixtures.EpochUtc.AddSeconds(_released * 20));
    }

    /// <summary>Releases up to <paramref name="count"/> further scripted events.</summary>
    public void ReleaseMore(int count)
    {
        if (count <= 0)
        {
            return;
        }

        _released = Math.Min(_script.Count, _released + count);
    }

    public ForgePage<ForgeOperationEvent> ReadAfter(long afterSequence, int pageSize)
    {
        var visible = _script.Take(_released).Where(item => item.Sequence > afterSequence).ToArray();
        var page = visible.Take(Math.Max(1, pageSize)).ToArray();
        var next = page.Length < visible.Length
            ? page[^1].Sequence.ToString(CultureInfo.InvariantCulture)
            : null;

        return new ForgePage<ForgeOperationEvent>(page, next);
    }

    /// <summary>
    /// Truncates the remaining script and appends the two-step cancel tail. Idempotent: a second
    /// cancel request must not append a second pair of events.
    /// </summary>
    public void RequestCancel()
    {
        if (_cancelInjected || IsTerminalState(ParseState(Last.State)))
        {
            CancelRequested = true;
            return;
        }

        _cancelInjected = true;
        CancelRequested = true;

        var keep = _script.Take(_released).ToList();
        var stage = keep[^1].Stage ?? DerivationStage.Build;
        var sequence = keep[^1].Sequence;

        keep.Add(Event(
            ++sequence,
            "state-changed",
            stage,
            nameof(DerivationState.CancelRequested),
            null,
            "已提出取消请求；执行器尚未确认停止。此时不得显示为 canceled。"));

        keep.Add(Event(
            ++sequence,
            "terminal",
            stage,
            nameof(DerivationState.Canceled),
            null,
            $"执行器已停止，canceled Build Record 已定稿：{BuildRecordId}",
            error: new ForgeError(
                "PEP.OPERATION.INVALID_TRANSITION",
                ForgeErrorCategory.Canceled,
                "F-PIPELINE",
                "derivation.canceled",
                "派生已按请求取消。重试必须创建新的 Operation。",
                ForgeRetryability.NewOperation,
                [BuildRecordId])));

        _script.Clear();
        _script.AddRange(keep);
        _released = _script.Count;
    }

    private void BuildScript()
    {
        var sequence = 0L;

        _script.Add(Event(++sequence, "state-changed", DerivationStage.Initialize,
            nameof(DerivationState.Queued), 0, "Operation 与 Build Record 草稿均已可读。"));

        var rows = PipelineStageMap.DisplayRows;
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var (displayName, contractStages) = rows[rowIndex];
            var progressBase = (int)Math.Round(rowIndex * 100.0 / rows.Count);

            foreach (var stage in contractStages)
            {
                if (stage == DerivationStage.Initialize)
                {
                    continue; // already emitted as the queued event
                }

                if (_failsAtBuild && stage == DerivationStage.Build)
                {
                    _script.Add(Event(++sequence, "stage-started", stage,
                        nameof(DerivationState.Running), progressBase, $"{displayName} 开始"));

                    _script.Add(Event(++sequence, "terminal", stage,
                        nameof(DerivationState.Failed), progressBase,
                        $"failed Build Record 已定稿：{BuildRecordId}",
                        error: new ForgeError(
                            "PEP.OPERATION.PROCESS_LOST",
                            ForgeErrorCategory.Execution,
                            "F-PIPELINE",
                            "executor.process-tree-absent",
                            "已确认 BuildExecutor 进程树不存在。process_lost 是 failed 的原因，不是第四种终态；重试必须创建新的 Operation。",
                            ForgeRetryability.NewOperation,
                            [BuildRecordId])));
                    return;
                }

                _script.Add(Event(++sequence, "stage-started", stage,
                    nameof(DerivationState.Running), progressBase, $"{displayName} 开始"));

                _script.Add(Event(++sequence, "stage-completed", stage,
                    nameof(DerivationState.Running),
                    (int)Math.Round((rowIndex + 1) * 100.0 / rows.Count),
                    $"{displayName} 完成",
                    artifacts: ArtifactsFor(stage)));
            }
        }

        _script.Add(Event(++sequence, "terminal", DerivationStage.FinalizeRecord,
            nameof(DerivationState.Succeeded), 100,
            $"Candidate 已 sealed，succeeded Build Record 已定稿：{BuildRecordId}",
            artifacts: [new ForgeArtifactRef(MockFixtures.CandidateId, "application/vnd.qivision.pep.candidate", MockFixtures.RecordHash)]));
    }

    private static IReadOnlyList<ForgeArtifactRef> ArtifactsFor(DerivationStage stage) => stage switch
    {
        DerivationStage.Materialize => MockFixtures.Outputs
            .Where(output => output.Path.StartsWith("composition/", StringComparison.Ordinal))
            .Select(output => new ForgeArtifactRef(output.Path, "application/json", output.Hash))
            .ToArray(),
        DerivationStage.Package =>
            [new ForgeArtifactRef("distribution-manifest.json", "application/json",
                "sha256:77de3faa185b7276f3f363d90323ff620f65527621a7ef010dc41a5fc1426a55")],
        _ => Array.Empty<ForgeArtifactRef>()
    };

    private ForgeOperationEvent Event(
        long sequence,
        string eventType,
        DerivationStage stage,
        string state,
        int? progress,
        string message,
        IReadOnlyList<ForgeArtifactRef>? artifacts = null,
        ForgeError? error = null) =>
        new(
            // event_id is a pure function of (operation, sequence): stable across re-reads, which is
            // exactly what the consumer's de-duplication relies on.
            string.Create(CultureInfo.InvariantCulture, $"event-{OperationId}-{sequence:D4}"),
            OperationId,
            sequence,
            eventType,
            MockFixtures.EpochUtc.AddSeconds(sequence * 20),
            stage,
            state,
            progress,
            message,
            artifacts ?? Array.Empty<ForgeArtifactRef>(),
            error);

    private static DerivationState ParseState(string? state) =>
        Enum.TryParse<DerivationState>(state, ignoreCase: false, out var parsed)
            ? parsed
            : DerivationState.Initializing;

    private static bool IsTerminalState(DerivationState state) =>
        state is DerivationState.Succeeded or DerivationState.Failed or DerivationState.Canceled;
}
