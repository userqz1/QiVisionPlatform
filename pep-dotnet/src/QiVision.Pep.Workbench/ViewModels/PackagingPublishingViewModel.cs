using QiVision.Pep.Application;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Composition;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;
using QiVision.Pep.Workbench.UiModels;

namespace QiVision.Pep.Workbench.ViewModels;

/// <summary>
/// Packaging / Signing / Publishing — inspect a sealed Candidate, preview its Manifest, and
/// publish EXPLICITLY.
///
/// Publish discipline (PEP4-C brief §4): a successful build never auto-publishes. This page only
/// ever publishes when the user invokes 显式发布 with a release key they typed; the button is a
/// separate command from everything the Pipeline does. Signing status is whatever the public
/// Candidate/Manifest facts say (first phase: the Mock signer — untrusted, non-production).
/// </summary>
public sealed class PackagingPublishingViewModel : PageViewModel
{
    private readonly WorkbenchSession _session;
    private readonly WorkbenchHostController? _hostController;
    private readonly object _localRunGate = new();

    private string _candidateIdText = string.Empty;
    private string _releaseKey = string.Empty;
    private CandidateSnapshot? _candidate;
    private string _manifestPreview = string.Empty;
    private PublishOperationSnapshot? _publishOperation;
    private PublishAccepted? _publishAccepted;
    private LocalRunSessionSnapshot? _localRun;
    private CancellationTokenSource? _localRunPoll;
    private long _localRunGeneration;

    public PackagingPublishingViewModel(
        IWorkbenchGateway gateway,
        IUiDispatcher dispatcher,
        WorkbenchSession session,
        WorkbenchHostController? hostController = null)
        : base(gateway, dispatcher)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _hostController = hostController;

        InspectCommand = new AsyncRelayCommand(dispatcher, InspectAsync, () => !string.IsNullOrWhiteSpace(_candidateIdText));
        PublishCommand = new AsyncRelayCommand(
            dispatcher,
            PublishAsync,
            () => _candidate is not null && !string.IsNullOrWhiteSpace(_releaseKey));
        RefreshPublishCommand = new AsyncRelayCommand(dispatcher, RefreshPublishAsync, () => _publishAccepted is not null);
        StartLocalRunCommand = new AsyncRelayCommand(
            dispatcher,
            StartLocalRunAsync,
            () => _hostController is { IsAvailable: true } && _candidate is not null && (_localRun?.IsTerminal ?? true));
        StopLocalRunCommand = new AsyncRelayCommand(
            dispatcher,
            StopLocalRunAsync,
            () => _hostController is { IsAvailable: true } && _localRun is { IsTerminal: false });
        RefreshLocalRunCommand = new AsyncRelayCommand(
            dispatcher,
            RefreshLocalRunAsync,
            () => _hostController is { IsAvailable: true } && _localRun is not null);
    }

    public override string Title => "Candidate 运行与发布";

    public override string NavigationGlyph => "⇪";

    public override string Subtitle => "Manifest 检视 · 发布前本地运行 · 发布必须显式发起";

    public AsyncRelayCommand InspectCommand { get; }

    public AsyncRelayCommand PublishCommand { get; }

    public AsyncRelayCommand RefreshPublishCommand { get; }

    public AsyncRelayCommand StartLocalRunCommand { get; }

    public AsyncRelayCommand StopLocalRunCommand { get; }

    public AsyncRelayCommand RefreshLocalRunCommand { get; }

    /// <summary>Candidate id, prefilled from the session's last successful build or typed in.</summary>
    public string CandidateIdText
    {
        get => _candidateIdText;
        set
        {
            if (SetProperty(ref _candidateIdText, value))
            {
                InspectCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string ReleaseKey
    {
        get => _releaseKey;
        set
        {
            if (SetProperty(ref _releaseKey, value))
            {
                PublishCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public CandidateSnapshot? Candidate => _candidate;

    public string ManifestPreview
    {
        get => _manifestPreview;
        private set => SetProperty(ref _manifestPreview, value);
    }

    public PublishOperationSnapshot? PublishOperation => _publishOperation;

    public string PublishOperationIdText => _publishAccepted?.OperationId.ToString() ?? string.Empty;

    public string PublishStateText => _publishOperation?.State.ToString() ?? string.Empty;

    public PublicationBinding? CommittedBinding => _publishOperation?.CommittedBinding;

    public bool HasLocalRunHost => _hostController is not null;

    public LocalRunSessionSnapshot? LocalRun => _localRun;

    public string LocalRunSessionId => _localRun?.SessionId ?? string.Empty;

    public string LocalRunStateText => _localRun?.State.ToString() ?? "NotStarted";

    public string LocalRunProcessIdText => _localRun?.ProcessId?.ToString() ?? string.Empty;

    public string LocalRunExitCodeText => _localRun?.ExitCode?.ToString() ?? string.Empty;

    public string LocalRunWorkspace => _localRun?.WorkspacePath ?? string.Empty;

    public string LocalRunLogText => _localRun is null
        ? ""
        : string.Join(Environment.NewLine, _localRun.Logs.Select(entry =>
            $"{entry.Sequence:D4} [{entry.Stream}] {entry.Text}"));

    /// <summary>Navigation hook: Pipeline hands over its candidate id; nothing is published.</summary>
    public void PrefillCandidate(string candidateId) => CandidateIdText = candidateId;

    protected override Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        if (_candidate is null)
        {
            return Task.FromResult(new SurfaceStatus(
                WorkbenchSurfaceState.Empty,
                headline: "尚未检视 Candidate",
                detail: "输入（或从流水线带入）candidate_id 并检视；发布永远不会自动发生。"));
        }

        return Task.FromResult(SurfaceStatus.Ready);
    }

    private async Task InspectAsync(CancellationToken cancellationToken)
    {
        var candidateId = new CandidateId(_candidateIdText.Trim());

        var candidate = await Gateway.GetCandidateAsync(candidateId, cancellationToken).ConfigureAwait(false);
        if (!candidate.IsCompleted || candidate.Value is null)
        {
            Status = StatusFor(candidate);
            return;
        }

        var manifest = await Gateway.PreviewManifestAsync(candidateId, cancellationToken).ConfigureAwait(false);

        Publish(() =>
        {
            _candidate = candidate.Value;
            ManifestPreview = manifest.IsCompleted && manifest.Value is not null
                ? manifest.Value
                : manifest.Error is null ? string.Empty : $"{manifest.Error.Code}: {manifest.Error.Message}";
            RaisePropertyChanged(nameof(Candidate));
            PublishCommand.RaiseCanExecuteChanged();
            StartLocalRunCommand.RaiseCanExecuteChanged();
            Status = manifest.IsCompleted
                ? SurfaceStatus.Ready
                : StatusFor(manifest);
        });
    }

    private async Task StartLocalRunAsync(CancellationToken cancellationToken)
    {
        if (_hostController is null || _candidate is null)
        {
            return;
        }

        try
        {
            var snapshot = await _hostController
                .StartLocalRunAsync(_candidate.CandidateId, cancellationToken)
                .ConfigureAwait(false);
            var generation = BeginLocalRunPolling();
            ApplyLocalRun(generation, snapshot);
            _ = Task.Run(() => PollLocalRunAsync(generation, snapshot.SessionId, CurrentLocalRunToken()), CancellationToken.None);
        }
        catch (LocalRunException exception)
        {
            Publish(() => Status = new SurfaceStatus(
                WorkbenchSurfaceState.ExecutionError,
                headline: "本地运行启动失败",
                detail: exception.Message,
                errors: [new UiErrorLine(exception.Code, UiSeverity.Error, exception.Message, null, "PEP-LOCAL-RUN")]));
        }
    }

    private async Task StopLocalRunAsync(CancellationToken cancellationToken)
    {
        var controller = _hostController;
        var current = _localRun;
        if (controller is null || current is null)
        {
            return;
        }

        var snapshot = await controller.StopLocalRunAsync(current.SessionId, cancellationToken).ConfigureAwait(false);
        if (snapshot is not null)
        {
            ApplyLocalRun(CurrentLocalRunGeneration(), snapshot);
        }
    }

    private async Task RefreshLocalRunAsync(CancellationToken cancellationToken)
    {
        var controller = _hostController;
        var current = _localRun;
        if (controller is null || current is null)
        {
            return;
        }

        var snapshot = await controller.GetLocalRunAsync(current.SessionId, cancellationToken).ConfigureAwait(false);
        if (snapshot is not null)
        {
            ApplyLocalRun(CurrentLocalRunGeneration(), snapshot);
        }
    }

    private async Task PollLocalRunAsync(long generation, string sessionId, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var snapshot = await _hostController!
                    .GetLocalRunAsync(sessionId, cancellationToken)
                    .ConfigureAwait(false);
                if (snapshot is null)
                {
                    return;
                }
                ApplyLocalRun(generation, snapshot);
                if (snapshot.IsTerminal)
                {
                    return;
                }
                await Task.Delay(TimeSpan.FromMilliseconds(150), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // A newer run session or Workbench shutdown owns the page now.
        }
        catch (Exception exception)
        {
            ApplyExternalStatusIfCurrent(generation, new SurfaceStatus(
                WorkbenchSurfaceState.ExecutionError,
                headline: "本地运行观察中断",
                detail: exception.Message,
                retry: WorkbenchRetryAffordance.RetrySameRequest));
        }
    }

    private long BeginLocalRunPolling()
    {
        CancellationTokenSource? previous;
        long generation;
        lock (_localRunGate)
        {
            generation = ++_localRunGeneration;
            previous = _localRunPoll;
            _localRunPoll = new CancellationTokenSource();
        }
        previous?.Cancel();
        previous?.Dispose();
        return generation;
    }

    private CancellationToken CurrentLocalRunToken()
    {
        lock (_localRunGate)
        {
            return _localRunPoll?.Token ?? CancellationToken.None;
        }
    }

    private long CurrentLocalRunGeneration()
    {
        lock (_localRunGate)
        {
            return _localRunGeneration;
        }
    }

    private void ApplyLocalRun(long generation, LocalRunSessionSnapshot snapshot) => Publish(() =>
    {
        if (generation != CurrentLocalRunGeneration())
        {
            return;
        }

        _localRun = snapshot;
        RaisePropertyChanged(nameof(LocalRun));
        RaisePropertyChanged(nameof(LocalRunSessionId));
        RaisePropertyChanged(nameof(LocalRunStateText));
        RaisePropertyChanged(nameof(LocalRunProcessIdText));
        RaisePropertyChanged(nameof(LocalRunExitCodeText));
        RaisePropertyChanged(nameof(LocalRunWorkspace));
        RaisePropertyChanged(nameof(LocalRunLogText));
        StartLocalRunCommand.RaiseCanExecuteChanged();
        StopLocalRunCommand.RaiseCanExecuteChanged();
        RefreshLocalRunCommand.RaiseCanExecuteChanged();
    });

    private void ApplyExternalStatusIfCurrent(long generation, SurfaceStatus status) => Publish(() =>
    {
        if (generation == CurrentLocalRunGeneration())
        {
            Status = status;
        }
    });

    public void DetachForShutdown()
    {
        lock (_localRunGate)
        {
            _localRunGeneration++;
            _localRunPoll?.Cancel();
            _localRunPoll?.Dispose();
            _localRunPoll = null;
        }
    }

    private async Task PublishAsync(CancellationToken cancellationToken)
    {
        var candidate = _candidate;
        if (candidate is null)
        {
            return;
        }

        // EXPLICIT publish: this call happens here and nowhere else in the Workbench.
        var accepted = await Gateway.PublishCandidateAsync(
            candidate.CandidateId,
            ReleaseKey.Trim(),
            idempotencyKey: "wb-publish-" + Guid.NewGuid().ToString("N"),
            cancellationToken).ConfigureAwait(false);

        if (accepted.Value is null)
        {
            Status = StatusFor(accepted);
            return;
        }

        Publish(() =>
        {
            _publishAccepted = accepted.Value;
            RaisePropertyChanged(nameof(PublishOperationIdText));
            RefreshPublishCommand.RaiseCanExecuteChanged();
        });

        await RefreshPublishAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task RefreshPublishAsync(CancellationToken cancellationToken)
    {
        var acceptedOperation = _publishAccepted;
        if (acceptedOperation is null)
        {
            return;
        }

        var operation = await Gateway.GetPublishOperationAsync(acceptedOperation.OperationId, cancellationToken).ConfigureAwait(false);
        if (!operation.IsCompleted || operation.Value is null)
        {
            Status = StatusFor(operation);
            return;
        }

        Publish(() =>
        {
            _publishOperation = operation.Value;
            RaisePropertyChanged(nameof(PublishOperation));
            RaisePropertyChanged(nameof(PublishStateText));
            RaisePropertyChanged(nameof(CommittedBinding));

            Status = operation.Value.State switch
            {
                PublishState.Succeeded => new SurfaceStatus(
                    WorkbenchSurfaceState.Ready,
                    headline: "发布成功",
                    detail: operation.Value.CommittedBinding is { } binding
                        ? $"release_key={binding.ReleaseKey} → publication {binding.PublicationId.Value}"
                        : null),
                PublishState.Failed => new SurfaceStatus(
                    WorkbenchSurfaceState.ExecutionError,
                    headline: "发布失败",
                    retry: WorkbenchRetryAffordance.StartNewOperation),
                _ => new SurfaceStatus(
                    WorkbenchSurfaceState.Ready,
                    headline: $"发布进行中：{operation.Value.State}",
                    detail: "刷新以观察发布 Operation 的最新状态。")
            };
        });
    }
}
