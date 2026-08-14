using System.Collections.ObjectModel;
using System.Globalization;
using QiVision.Pep.WorkbenchUi.Core.Contracts;
using QiVision.Pep.WorkbenchUi.Core.Gateway;
using QiVision.Pep.WorkbenchUi.Core.Mvvm;
using QiVision.Pep.WorkbenchUi.Core.Presentation;
using QiVision.Pep.WorkbenchUi.Core.UiModels;

namespace QiVision.Pep.WorkbenchUi.Core.ViewModels;

/// <summary>One timeline row, mutable because it is updated in place as events arrive.</summary>
public sealed class PipelineStageItem : ObservableObject
{
    private PipelineStageOutcome _outcome = PipelineStageOutcome.Pending;
    private string? _detail;
    private int? _progress;

    public PipelineStageItem(string displayName, IReadOnlyList<DerivationStage> contractStages)
    {
        DisplayName = displayName;
        ContractStages = contractStages;
    }

    public string DisplayName { get; }

    /// <summary>
    /// The contract stages this row covers. Surfaced in the UI as a tooltip so a collapsed row can
    /// never hide which contract stage actually ran. See GAP-UI-02.
    /// </summary>
    public IReadOnlyList<DerivationStage> ContractStages { get; }

    public string ContractStagesText => string.Join(" + ", ContractStages.Select(stage => stage.ToString()));

    public PipelineStageOutcome Outcome
    {
        get => _outcome;
        set => SetProperty(ref _outcome, value);
    }

    public string? Detail
    {
        get => _detail;
        set => SetProperty(ref _detail, value);
    }

    public int? Progress
    {
        get => _progress;
        set => SetProperty(ref _progress, value);
    }
}

/// <summary>
/// Build / Test Pipeline page.
///
/// The rules it exists to demonstrate (Application Contract §5, §6 and Workbench design §7.1):
///   * <c>accepted</c> is not success. The terminal state comes only from the event stream.
///   * Events are read with <c>after_sequence</c>; delivery is at-least-once, so the consumer
///     de-duplicates on <c>event_id</c> and never invents a missing sequence number.
///   * Progress is display-only and must not drive a state decision.
///   * Cancel produces <c>cancel_requested</c>. <c>canceled</c> appears only once the engine has
///     confirmed the executor stopped and the canceled Record was finalized.
///   * Navigating away does not cancel the operation.
/// </summary>
public sealed class PipelineViewModel : PageViewModel
{
    private readonly HashSet<string> _seenEventIds = new(StringComparer.Ordinal);

    private string? _operationId;
    private string? _buildRecordId;
    private long _lastSequence;
    private DerivationState _state = DerivationState.Initializing;
    private bool _cancelRequested;
    private int _progressPercent;
    private string _target = MockFixtures.Target;
    private CancellationTokenSource? _pollCts;

    public PipelineViewModel(IForgeGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
        foreach (var (displayName, contractStages) in PipelineStageMap.DisplayRows)
        {
            Stages.Add(new PipelineStageItem(displayName, contractStages));
        }

        StartCommand = new AsyncRelayCommand(dispatcher, StartAsync, () => !IsRunning);
        CancelCommand = new AsyncRelayCommand(dispatcher, RequestCancelAsync, () => IsRunning && !_cancelRequested);
    }

    public override string Title => "Build / Test Pipeline";

    public override string NavigationGlyph => "▶";

    public override string Subtitle => "七个显示行覆盖契约的九个 stage；逐阶段日志与产物";

    public ObservableCollection<PipelineStageItem> Stages { get; } = [];

    public ObservableCollection<LogLine> Log { get; } = [];

    public ObservableCollection<BuildOutputRow> Artifacts { get; } = [];

    public AsyncRelayCommand StartCommand { get; }

    public AsyncRelayCommand CancelCommand { get; }

    public string? OperationId
    {
        get => _operationId;
        private set => SetProperty(ref _operationId, value);
    }

    public string? BuildRecordId
    {
        get => _buildRecordId;
        private set => SetProperty(ref _buildRecordId, value);
    }

    public string Target
    {
        get => _target;
        set => SetProperty(ref _target, value);
    }

    public DerivationState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                RaisePropertyChanged(nameof(StateText));
                RaisePropertyChanged(nameof(IsRunning));
                RaisePropertyChanged(nameof(IsTerminal));
                StartCommand.RaiseCanExecuteChanged();
                CancelCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string StateText => State switch
    {
        DerivationState.Initializing => "initializing",
        DerivationState.Queued => "queued",
        DerivationState.Running => "running",
        DerivationState.CancelRequested => "cancel_requested（尚未确认停止）",
        DerivationState.Succeeded => "succeeded",
        DerivationState.Failed => "failed",
        DerivationState.Canceled => "canceled",
        _ => State.ToString()
    };

    public bool IsRunning => OperationId is not null && !IsTerminal;

    public bool IsTerminal =>
        State is DerivationState.Succeeded or DerivationState.Failed or DerivationState.Canceled;

    /// <summary>Display-only. Never used to decide state (Application Contract §6 rule 3).</summary>
    public int ProgressPercent
    {
        get => _progressPercent;
        private set => SetProperty(ref _progressPercent, value);
    }

    protected override Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        // The page has no server-side state of its own until a derivation is started. Returning
        // Empty is the honest answer, not a fabricated "ready".
        if (OperationId is null)
        {
            return Task.FromResult(new SurfaceStatus(
                UiSurfaceState.Empty,
                headline: "尚未发起派生",
                detail: "从 Product Designer 求解通过后发起派生，或在此页直接发起一次 Mock 派生。"));
        }

        return Task.FromResult(CurrentStatus());
    }

    private async Task StartAsync(CancellationToken cancellationToken)
    {
        ResetForNewOperation();

        // Idempotency key is per logical attempt. Reusing a key with different content must be
        // rejected by the engine, so the key incorporates the request content, not a clock.
        var idempotencyKey = MockForgeGateway.DeterministicDigest(
            "idem",
            [MockFixtures.ProductId, MockFixtures.ProductVersion, MockFixtures.SourceRevision, Target]);

        var accepted = await Gateway.StartDerivationAsync(
            MockFixtures.ProductId,
            MockFixtures.ProductVersion,
            MockFixtures.SourceRevision,
            Target,
            idempotencyKey,
            cancellationToken).ConfigureAwait(false);

        if (accepted.IsRejected)
        {
            Status = UiErrorPresenter.ToStatus(accepted.Error!);
            return;
        }

        var snapshot = accepted.Value!;
        Publish(() =>
        {
            OperationId = snapshot.OperationId;
            BuildRecordId = snapshot.BuildRecordId;
            State = snapshot.State;
            AppendLog(0, "initialize", UiLogLevel.Info,
                $"accepted：operation={snapshot.OperationId}，record={snapshot.BuildRecordId}。accepted 不代表成功。");
        });

        Status = CurrentStatus();

        // Polling continues independently of the command that started it, so leaving the page does
        // not cancel the derivation (Workbench design §7.1).
        var pollCts = new CancellationTokenSource();
        _pollCts = pollCts;
        _ = PollAsync(snapshot.OperationId, pollCts.Token);
    }

    private async Task PollAsync(string operationId, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested && !IsTerminal)
            {
                var page = await Gateway
                    .GetOperationEventsAsync(operationId, _lastSequence, pageSize: 32, cancellationToken)
                    .ConfigureAwait(false);

                if (page.IsRejected)
                {
                    Status = UiErrorPresenter.ToStatus(page.Error!);
                    return;
                }

                foreach (var evt in page.Value!.Items)
                {
                    ApplyEvent(evt);
                }

                Status = CurrentStatus();

                if (IsTerminal)
                {
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(120), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Host shutdown or an explicit stop of the poll loop. The engine-side operation is
            // unaffected: stopping the reader is not cancelling the derivation.
        }
    }

    /// <summary>
    /// Applies one event. De-duplicates on event id (at-least-once delivery) and advances the
    /// cursor monotonically. A gap in <c>sequence</c> is never filled in by the UI.
    /// </summary>
    internal void ApplyEvent(ForgeOperationEvent evt)
    {
        ArgumentNullException.ThrowIfNull(evt);

        if (!_seenEventIds.Add(evt.EventId))
        {
            return;
        }

        _lastSequence = Math.Max(_lastSequence, evt.Sequence);

        Publish(() =>
        {
            if (evt.State is not null &&
                Enum.TryParse<DerivationState>(evt.State, ignoreCase: false, out var parsed))
            {
                State = parsed;
                _cancelRequested = parsed == DerivationState.CancelRequested || _cancelRequested;
            }

            if (evt.Progress is { } progress)
            {
                ProgressPercent = Math.Clamp(progress, 0, 100);
            }

            if (evt.Stage is { } stage)
            {
                UpdateStageRow(stage, evt);
            }

            foreach (var artifact in evt.ArtifactRefs)
            {
                Artifacts.Add(new BuildOutputRow(artifact.ArtifactId, artifact.Digest, artifact.MediaType));
            }

            var level = evt.Error is null
                ? UiLogLevel.Info
                : UiErrorPresenter.MapSeverity(evt.Error) == UiSeverity.Warning
                    ? UiLogLevel.Warning
                    : UiLogLevel.Error;

            AppendLog(
                evt.Sequence,
                evt.Stage?.ToString() ?? "-",
                level,
                evt.Error is null
                    ? evt.Message ?? evt.EventType
                    : $"[{evt.Error.Code}] {evt.Error.Message}");

            CancelCommand.RaiseCanExecuteChanged();
        });
    }

    private void UpdateStageRow(DerivationStage stage, ForgeOperationEvent evt)
    {
        var rowIndex = PipelineStageMap.RowIndexOf(stage);
        var row = Stages[rowIndex];

        row.Outcome = evt.EventType switch
        {
            "stage-started" => PipelineStageOutcome.Running,
            "stage-completed" => PipelineStageOutcome.Passed,
            "terminal" => evt.State switch
            {
                nameof(DerivationState.Succeeded) => PipelineStageOutcome.Passed,
                nameof(DerivationState.Failed) => PipelineStageOutcome.Failed,
                nameof(DerivationState.Canceled) => PipelineStageOutcome.Canceled,
                _ => row.Outcome
            },
            _ => row.Outcome
        };

        row.Detail = evt.Error is null ? evt.Message : $"[{evt.Error.Code}] {evt.Error.Message}";
        row.Progress = evt.Progress;

        // Rows before the active one are settled; leaving them Pending would misreport the run.
        for (var index = 0; index < rowIndex; index++)
        {
            if (Stages[index].Outcome == PipelineStageOutcome.Pending)
            {
                Stages[index].Outcome = PipelineStageOutcome.Passed;
            }
        }
    }

    private async Task RequestCancelAsync(CancellationToken cancellationToken)
    {
        var operationId = OperationId;
        if (operationId is null)
        {
            return;
        }

        var idempotencyKey = MockForgeGateway.DeterministicDigest("cancel", [operationId]);

        var response = await Gateway
            .RequestCancelAsync(operationId, idempotencyKey, cancellationToken)
            .ConfigureAwait(false);

        if (response.IsRejected)
        {
            Status = UiErrorPresenter.ToStatus(response.Error!);
            return;
        }

        Publish(() =>
        {
            _cancelRequested = true;
            AppendLog(_lastSequence, "-", UiLogLevel.Warning,
                "已提出取消请求。终态必须等待执行器停止且 canceled Build Record 定稿后才显示。");
            CancelCommand.RaiseCanExecuteChanged();
        });

        Status = CurrentStatus();
    }

    private SurfaceStatus CurrentStatus() => State switch
    {
        DerivationState.Succeeded => new SurfaceStatus(
            UiSurfaceState.Ready,
            headline: "派生成功",
            detail: $"Candidate 已 sealed；Build Record {BuildRecordId} 已定稿。发布是另一次显式动作。"),

        DerivationState.Failed => new SurfaceStatus(
            UiSurfaceState.Failed,
            headline: "派生失败",
            detail: $"failed Build Record {BuildRecordId} 已定稿。终态不可逆；重试必须创建新的 Operation。",
            retry: UiRetryAffordance.StartNewOperation,
            errors: Log.Where(line => line.Level == UiLogLevel.Error)
                .Select(line => new UiErrorLine("PEP.OPERATION.PROCESS_LOST", UiSeverity.Error, line.Message, line.Stage, "F-PIPELINE"))
                .ToArray()),

        DerivationState.Canceled => new SurfaceStatus(
            UiSurfaceState.Warning,
            headline: "派生已取消",
            detail: $"执行器已停止，canceled Build Record {BuildRecordId} 已定稿。",
            retry: UiRetryAffordance.StartNewOperation),

        DerivationState.CancelRequested => new SurfaceStatus(
            UiSurfaceState.Warning,
            headline: "已请求取消",
            detail: "执行器尚未确认停止；此时显示 canceled 会是假终态。"),

        _ => new SurfaceStatus(
            UiSurfaceState.Ready,
            headline: $"派生进行中：{StateText}",
            detail: $"operation={OperationId}；进度仅供显示，不作为状态判断。")
    };

    private void ResetForNewOperation()
    {
        _pollCts?.Cancel();
        _pollCts?.Dispose();
        _pollCts = null;

        Publish(() =>
        {
            _seenEventIds.Clear();
            _lastSequence = 0;
            _cancelRequested = false;
            ProgressPercent = 0;
            OperationId = null;
            BuildRecordId = null;
            State = DerivationState.Initializing;
            Log.Clear();
            Artifacts.Clear();

            foreach (var stage in Stages)
            {
                stage.Outcome = PipelineStageOutcome.Pending;
                stage.Detail = null;
                stage.Progress = null;
            }
        });
    }

    private void AppendLog(long sequence, string stage, UiLogLevel level, string message) =>
        Log.Add(new LogLine(
            sequence,
            MockFixtures.EpochUtc.AddSeconds(sequence * 20),
            stage,
            level,
            message));

    /// <summary>Test seam: how many distinct events have been applied.</summary>
    internal int AppliedEventCount => _seenEventIds.Count;

    /// <summary>Test seam: the event cursor the next read would use.</summary>
    internal long LastSequence => _lastSequence;

    internal string DescribeCursor() =>
        string.Create(CultureInfo.InvariantCulture, $"after_sequence={_lastSequence}, seen={_seenEventIds.Count}");
}
