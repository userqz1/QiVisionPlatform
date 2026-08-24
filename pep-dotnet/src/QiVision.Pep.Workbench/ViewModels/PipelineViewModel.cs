using System.Collections.ObjectModel;
using System.ComponentModel;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;
using QiVision.Pep.Workbench.UiModels;

namespace QiVision.Pep.Workbench.ViewModels;

/// <summary>One applied operation event, projected for the log list.</summary>
public sealed record OperationEventRow(
    long Sequence,
    string EventType,
    string Stage,
    string State,
    string Message,
    bool IsError);

/// <summary>
/// Build / Test Pipeline — start a derivation, observe its Operation and event stream, request
/// cancellation, and inspect stage artifacts and the typed Build Record.
///
/// Displayed stages are the NINE contract Derivation Stages, one row each (DR-PEP-009 outcome #2).
///
/// Truthfulness rules:
///   * accepted ≠ success — the terminal state only ever comes from the Operation snapshot;
///   * cancel only REQUESTS — "canceled" appears when the engine confirms it;
///   * events are read after a monotonic cursor and de-duplicated on event id;
///   * a derivation success never triggers Publish — packaging is a separate explicit page;
///   * the page shows only Operations this session started or ids the user typed in
///     (Operation history enumeration is an approved deferred item, DR-PEP-009 §3).
/// </summary>
public sealed class PipelineViewModel : PageViewModel
{
    private readonly WorkbenchSession _session;

    private readonly object _attachGate = new();
    private readonly object _eventGate = new();
    private long _attachGeneration;
    private long _eventGeneration;
    private CancellationTokenSource? _pollCts;

    private OperationId? _operationId;
    private BuildRecordId? _buildRecordId;
    private DerivationOperationSnapshot? _snapshot;
    private BuildRecordView? _record;
    private string _target = "windows-x64";
    private string _attachText = string.Empty;
    private long _lastSequence;
    private readonly HashSet<EventId> _appliedEvents = [];

    public PipelineViewModel(IWorkbenchGateway gateway, IUiDispatcher dispatcher, WorkbenchSession session)
        : base(gateway, dispatcher)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));

        StartCommand = new AsyncRelayCommand(dispatcher, StartAsync, () => _session.CurrentDefinition is not null);
        CancelCommand = new AsyncRelayCommand(dispatcher, CancelAsync, () => _operationId is not null && !(IsTerminal));
        AttachCommand = new AsyncRelayCommand(dispatcher, AttachTypedAsync, () => !string.IsNullOrWhiteSpace(_attachText));

        Stages = PipelineStageRows.Create();
        _session.PropertyChanged += OnSessionPropertyChanged;
    }

    public override string Title => "构建流水线";

    public override string NavigationGlyph => "⚙";

    public override string Subtitle => "九个契约 Derivation Stage 一行一个 · accepted 不是成功 · 取消只提请求";

    public AsyncRelayCommand StartCommand { get; }

    public AsyncRelayCommand CancelCommand { get; }

    public AsyncRelayCommand AttachCommand { get; }

    /// <summary>
    /// Independent presentation fact used by the declarative keyboard gate. It deliberately comes
    /// from the shared session, not from Button.IsEnabled, so a broken Command binding or disabled
    /// control cannot make the gate silently shrink its expected set.
    /// </summary>
    public bool CanStart => _session.CurrentDefinition is not null;

    /// <summary>The nine contract stage rows, contract order.</summary>
    public IReadOnlyList<PipelineStageRow> Stages { get; }

    public ObservableCollection<OperationEventRow> Log { get; } = [];

    public ObservableCollection<ArtifactRef> Artifacts { get; } = [];

    public ObservableCollection<KnownOperation> SessionOperations => _session.KnownOperations;

    public string Target
    {
        get => _target;
        set => SetProperty(ref _target, value);
    }

    /// <summary>User-typed Operation id ("op-&lt;guid&gt;" or bare guid) to attach explicitly.</summary>
    public string AttachText
    {
        get => _attachText;
        set
        {
            if (SetProperty(ref _attachText, value))
            {
                AttachCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string OperationIdText => _operationId?.ToString() ?? string.Empty;

    public string BuildRecordIdText => _buildRecordId?.Value ?? string.Empty;

    public string StateText => _snapshot?.State.ToString() ?? string.Empty;

    public string StageText => _snapshot?.Stage.ToString() ?? string.Empty;

    public bool CancelRequested => _snapshot?.CancelRequested ?? false;

    public bool IsTerminal => _snapshot?.State.IsTerminal() ?? false;

    public DerivationState? State => _snapshot?.State;

    public BuildRecordView? Record => _record;

    public string CandidateIdText => _record?.Candidate?.CandidateId.Value ?? string.Empty;

    internal long LastSequence
    {
        get { lock (_eventGate) { return _lastSequence; } }
    }

    internal long AttachGeneration => CurrentAttachGeneration();

    internal int AppliedEventCount
    {
        get { lock (_eventGate) { return _appliedEvents.Count; } }
    }

    protected override Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        if (_operationId is null)
        {
            return Task.FromResult(new SurfaceStatus(
                WorkbenchSurfaceState.Empty,
                headline: "本次会话尚无附着的派生 Operation",
                detail: "从当前定义发起派生，或输入明确的 Operation ID 附着。不扫描 Store，不虚构历史。"));
        }

        return Task.FromResult(SurfaceStatus.Ready);
    }

    // ----- start / attach / cancel ----------------------------------------------------------

    private async Task StartAsync(CancellationToken cancellationToken)
    {
        var definition = _session.CurrentDefinition;
        if (definition is null)
        {
            return;
        }

        var accepted = await Gateway.StartDerivationAsync(
            new DefinitionIdentity(definition.Summary.ProductId, definition.Summary.ProductVersion),
            definition.Summary.SourceRevision,
            Target,
            idempotencyKey: "wb-derive-" + Guid.NewGuid().ToString("N"),
            cancellationToken).ConfigureAwait(false);

        if (accepted.Value is null)
        {
            Status = StatusFor(accepted);
            return;
        }

        _session.RememberOperation(
            accepted.Value.OperationId,
            accepted.Value.BuildRecordId,
            source: "session-start",
            observedUtc: DateTimeOffset.UtcNow);

        Attach(accepted.Value.OperationId, accepted.Value.BuildRecordId);
    }

    private async Task AttachTypedAsync(CancellationToken cancellationToken)
    {
        var parsed = TryParseOperationId(_attachText);
        if (parsed is null)
        {
            Status = new SurfaceStatus(
                WorkbenchSurfaceState.ValidationError,
                headline: "Operation ID 无法解析",
                detail: "接受 op-<guid> 或裸 GUID；不做模糊搜索。",
                errors: [new UiErrorLine("PEP.WORKBENCH.OPERATION_ID_SYNTAX", UiSeverity.Error, "输入不符合 Operation ID 语法。", null, "PEP4-WORKBENCH")]);
            return;
        }

        var operation = await Gateway.GetOperationAsync(parsed.Value, cancellationToken).ConfigureAwait(false);
        if (!operation.IsCompleted || operation.Value is null)
        {
            Status = StatusFor(operation);
            return;
        }

        _session.RememberOperation(
            operation.Value.OperationId,
            operation.Value.BuildRecordId,
            source: "user-attach",
            observedUtc: DateTimeOffset.UtcNow);

        Attach(operation.Value.OperationId, operation.Value.BuildRecordId);
    }

    private async Task CancelAsync(CancellationToken cancellationToken)
    {
        var operationId = _operationId;
        if (operationId is null)
        {
            return;
        }

        var result = await Gateway.CancelDerivationAsync(operationId.Value, cancellationToken).ConfigureAwait(false);
        if (result.Value is null)
        {
            Status = StatusFor(result);
            return;
        }

        // Accepted = the REQUEST is durable; Completed = the operation was already terminal.
        // Either way the snapshot is authoritative and the poll loop keeps observing — nothing
        // here paints a terminal "canceled".
        ApplySnapshot(CurrentAttachGeneration(), result.Value);
    }

    // ----- attach + poll loop ----------------------------------------------------------------

    /// <summary>
    /// Attaches the page to one Operation. Each attach claims a new generation; only callbacks
    /// carrying the current generation may write page state, so a re-attach can never be repainted
    /// by the previous operation's in-flight poll.
    /// </summary>
    private void Attach(OperationId operationId, BuildRecordId buildRecordId)
    {
        CancellationTokenSource cts;
        CancellationTokenSource? previous;
        long generation;

        lock (_attachGate)
        {
            generation = ++_attachGeneration;
            previous = _pollCts;
            cts = new CancellationTokenSource();
            _pollCts = cts;
        }

        // Event cursor/dedup state belongs to this attach generation. Reset it synchronously
        // before the new poll starts; a delayed event from the previous operation is rejected at
        // the same lock before it can consume an event id or advance the new operation's cursor.
        lock (_eventGate)
        {
            _eventGeneration = generation;
            _lastSequence = 0;
            _appliedEvents.Clear();
        }

        previous?.Cancel();

        Publish(() =>
        {
            if (generation != CurrentAttachGeneration())
            {
                return;
            }

            _operationId = operationId;
            _buildRecordId = buildRecordId;
            _snapshot = null;
            _record = null;

            Log.Clear();
            Artifacts.Clear();
            foreach (var row in Stages)
            {
                row.Outcome = StageRowOutcome.NotRun;
                row.Detail = string.Empty;
            }

            RaiseOperationProperties();
            ApplyExternalStatus(SurfaceStatus.Ready);
        });

        _ = Task.Run(() => PollAsync(generation, operationId, cts.Token), CancellationToken.None);
    }

    private async Task PollAsync(long generation, OperationId operationId, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var operation = await Gateway.GetOperationAsync(operationId, cancellationToken).ConfigureAwait(false);
                if (operation.IsOffline)
                {
                    ApplyExternalStatusIfCurrent(generation, WorkbenchErrorPresenter.OfflineStatus());
                    return;
                }

                if (operation.Value is not null)
                {
                    ApplySnapshot(generation, operation.Value);
                }

                await DrainEventsAsync(generation, operationId, cancellationToken).ConfigureAwait(false);

                if (operation.Value is not null && operation.Value.State.IsTerminal())
                {
                    await LoadTerminalFactsAsync(generation, operationId, operation.Value, cancellationToken).ConfigureAwait(false);
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(150), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded attach or shutdown: the new generation owns the page now.
        }
        catch (Exception exception)
        {
            // A background failure must never kill the UI update loop; it surfaces as a page
            // status if this poll still owns the page, and the loop ends.
            ApplyExternalStatusIfCurrent(generation, new SurfaceStatus(
                WorkbenchSurfaceState.ExecutionError,
                headline: "流水线轮询出现未预期异常",
                detail: $"{exception.GetType().Name}: {exception.Message}",
                retry: WorkbenchRetryAffordance.RetrySameRequest));
        }
    }

    private async Task DrainEventsAsync(long generation, OperationId operationId, CancellationToken cancellationToken)
    {
        while (true)
        {
            long after;
            lock (_eventGate)
            {
                if (generation != _eventGeneration)
                {
                    return;
                }

                after = _lastSequence;
            }

            var page = await Gateway.GetOperationEventsAsync(
                OperationKind.Derivation,
                operationId.ToString(),
                after,
                pageSize: 64,
                cancellationToken).ConfigureAwait(false);

            if (page.Value is null || page.Value.Items.Count == 0)
            {
                return;
            }

            foreach (var operationEvent in page.Value.Items)
            {
                ApplyEvent(generation, operationEvent);
            }

            if (page.Value.NextCursor is null)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Applies one event: at-least-once delivery is normalised by de-duplicating on event id, and
    /// the sequence cursor only ever moves forward. Internal so the conformance suite can drive
    /// the event protocol deterministically.
    /// </summary>
    internal void ApplyEvent(long generation, OperationEvent operationEvent)
    {
        lock (_eventGate)
        {
            if (generation != _eventGeneration)
            {
                return;
            }

            if (!_appliedEvents.Add(operationEvent.EventId))
            {
                return;
            }

            if (operationEvent.Sequence > _lastSequence)
            {
                _lastSequence = operationEvent.Sequence;
            }
        }

        Publish(() =>
        {
            if (generation != CurrentAttachGeneration())
            {
                return;
            }

            Log.Add(new OperationEventRow(
                operationEvent.Sequence,
                operationEvent.EventType,
                operationEvent.Stage?.ToString() ?? string.Empty,
                operationEvent.State ?? string.Empty,
                operationEvent.Error is null
                    ? operationEvent.Message ?? string.Empty
                    : $"{operationEvent.Error.Code}: {operationEvent.Error.Message}",
                operationEvent.Error is not null));

            if (operationEvent.Stage is { } stage)
            {
                var row = Stages.First(item => item.Stage == stage);
                if (operationEvent.ArtifactRefs.Count > 0)
                {
                    row.Detail = $"{operationEvent.EventType} · {operationEvent.ArtifactRefs.Count} artifact(s)";
                }
                else if (operationEvent.Error is not null)
                {
                    row.Detail = operationEvent.Error.Code;
                }
            }
        });
    }

    /// <summary>Conformance seam: applies an event under the CURRENT attach generation.</summary>
    internal void ApplyEvent(OperationEvent operationEvent) => ApplyEvent(CurrentAttachGeneration(), operationEvent);

    private void ApplySnapshot(long generation, DerivationOperationSnapshot snapshot) =>
        Publish(() =>
        {
            if (generation != CurrentAttachGeneration())
            {
                return;
            }

            _snapshot = snapshot;
            _buildRecordId = snapshot.BuildRecordId;
            PipelineStageRows.Apply(Stages, snapshot.State, snapshot.Stage);
            RaiseOperationProperties();
            CancelCommand.RaiseCanExecuteChanged();
        });

    private async Task LoadTerminalFactsAsync(
        long generation,
        OperationId operationId,
        DerivationOperationSnapshot terminal,
        CancellationToken cancellationToken)
    {
        var record = await Gateway.GetBuildRecordAsync(terminal.BuildRecordId, cancellationToken).ConfigureAwait(false);
        var artifacts = await Gateway.ListOperationArtifactsAsync(operationId, stage: null, cursor: null, cancellationToken).ConfigureAwait(false);

        Publish(() =>
        {
            if (generation != CurrentAttachGeneration())
            {
                return;
            }

            if (record.IsCompleted && record.Value is not null)
            {
                _record = record.Value;
                RaisePropertyChanged(nameof(Record));
                RaisePropertyChanged(nameof(CandidateIdText));
            }

            Artifacts.Clear();
            if (artifacts.Value is not null)
            {
                foreach (var artifact in artifacts.Value.Items)
                {
                    Artifacts.Add(artifact);
                }
            }
        });

        // The terminal presentation states are mechanical projections of the Operation state.
        // Success does NOT trigger Publish: packaging/publishing stays an explicit user act on
        // its own page.
        var status = terminal.State switch
        {
            DerivationState.Succeeded => new SurfaceStatus(
                WorkbenchSurfaceState.Ready,
                headline: "派生成功",
                detail: record.Value?.Candidate is { } candidate
                    ? $"candidate {candidate.CandidateId.Value} 已密封；发布需要在打包/发布页显式发起。"
                    : "Record 已定稿。"),
            DerivationState.Canceled => new SurfaceStatus(
                WorkbenchSurfaceState.Ready,
                headline: "派生已取消",
                detail: "取消是明确的操作者意图；canceled Record 已定稿，可发起新的派生。"),
            DerivationState.Failed => FailureStatus(record.Value),
            _ => SurfaceStatus.Ready
        };

        ApplyExternalStatusIfCurrent(generation, status);
    }

    private static SurfaceStatus FailureStatus(BuildRecordView? record)
    {
        var failure = record?.Failure;
        var line = failure is null
            ? new UiErrorLine("PEP.DERIVATION.STAGE_FAILED", UiSeverity.Error, "派生失败。", null, "F-PIPELINE")
            : new UiErrorLine(failure.Code, UiSeverity.Error, failure.Message, failure.Stage, "F-PIPELINE");

        return new SurfaceStatus(
            WorkbenchSurfaceState.ExecutionError,
            headline: "派生失败",
            detail: failure is null ? null : $"stage={failure.Stage}",
            retry: WorkbenchRetryAffordance.StartNewOperation,
            errors: [line]);
    }

    private long CurrentAttachGeneration()
    {
        lock (_attachGate)
        {
            return _attachGeneration;
        }
    }

    private void ApplyExternalStatus(SurfaceStatus status) => Status = status;

    private void ApplyExternalStatusIfCurrent(long generation, SurfaceStatus status) =>
        Publish(() =>
        {
            if (generation != CurrentAttachGeneration())
            {
                return;
            }

            ApplyExternalStatus(status);
        });

    private void RaiseOperationProperties()
    {
        RaisePropertyChanged(nameof(OperationIdText));
        RaisePropertyChanged(nameof(BuildRecordIdText));
        RaisePropertyChanged(nameof(StateText));
        RaisePropertyChanged(nameof(StageText));
        RaisePropertyChanged(nameof(CancelRequested));
        RaisePropertyChanged(nameof(IsTerminal));
        RaisePropertyChanged(nameof(State));
        StartCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
    }

    internal static OperationId? TryParseOperationId(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.StartsWith("op-", StringComparison.Ordinal))
        {
            trimmed = trimmed["op-".Length..];
        }

        return Guid.TryParseExact(trimmed, "D", out var guid) ? new OperationId(guid) : null;
    }

    /// <summary>Stops the poll loop; called by the shell during shutdown.</summary>
    public void DetachForShutdown()
    {
        long generation;
        lock (_attachGate)
        {
            generation = ++_attachGeneration;
            _pollCts?.Cancel();
            _pollCts = null;
        }

        lock (_eventGate)
        {
            _eventGeneration = generation;
            _lastSequence = 0;
            _appliedEvents.Clear();
        }
    }

    /// <summary>The operation this page is attached to, if any (shutdown cancel uses it).</summary>
    public OperationId? AttachedOperationId => _operationId;

    /// <summary>True when the attached operation is known non-terminal (shutdown cancel uses it).</summary>
    public bool HasLiveOperation => _operationId is not null && !(IsTerminal);

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName != nameof(WorkbenchSession.CurrentDefinition))
        {
            return;
        }

        Publish(() =>
        {
            RaisePropertyChanged(nameof(CanStart));
            StartCommand.RaiseCanExecuteChanged();
        });
    }
}
