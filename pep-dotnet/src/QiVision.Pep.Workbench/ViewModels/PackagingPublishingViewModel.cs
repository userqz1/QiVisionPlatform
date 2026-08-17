using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Workbench.Gateway;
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

    private string _candidateIdText = string.Empty;
    private string _releaseKey = string.Empty;
    private CandidateSnapshot? _candidate;
    private string _manifestPreview = string.Empty;
    private PublishOperationSnapshot? _publishOperation;
    private PublishAccepted? _publishAccepted;

    public PackagingPublishingViewModel(IWorkbenchGateway gateway, IUiDispatcher dispatcher, WorkbenchSession session)
        : base(gateway, dispatcher)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));

        InspectCommand = new AsyncRelayCommand(dispatcher, InspectAsync, () => !string.IsNullOrWhiteSpace(_candidateIdText));
        PublishCommand = new AsyncRelayCommand(
            dispatcher,
            PublishAsync,
            () => _candidate is not null && !string.IsNullOrWhiteSpace(_releaseKey));
        RefreshPublishCommand = new AsyncRelayCommand(dispatcher, RefreshPublishAsync, () => _publishAccepted is not null);
    }

    public override string Title => "打包与发布";

    public override string NavigationGlyph => "⇪";

    public override string Subtitle => "Candidate 检视 · Manifest 预览 · 发布必须显式发起，构建成功不自动发布";

    public AsyncRelayCommand InspectCommand { get; }

    public AsyncRelayCommand PublishCommand { get; }

    public AsyncRelayCommand RefreshPublishCommand { get; }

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
            Status = manifest.IsCompleted
                ? SurfaceStatus.Ready
                : StatusFor(manifest);
        });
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
