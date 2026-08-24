using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json.Nodes;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;
using QiVision.Pep.Workbench.UiModels;

namespace QiVision.Pep.Workbench.ViewModels;

/// <summary>
/// Product Designer — open, edit, conditionally save, validate and resolve one Product Definition.
///
/// Analysis-staleness rule (DR-PEP-009): a ValidationResult/ResolutionResult carries the exact
/// <c>InputSemanticDigest</c> it analyzed. The page compares that digest against the currently
/// opened definition's semantic digest — mechanically, never by recomputing — and marks the stale
/// side without re-running anything on its own.
///
/// Analysis targets the OPENED (stored) definition: while the editor holds unsaved local edits the
/// analyze/derive commands are disabled, because their results would describe bytes the user is no
/// longer looking at. Saving uses the conditional write keyed on the source revision captured at
/// open time, so a concurrent writer surfaces as the contract's revision conflict (→ Stale).
/// </summary>
public sealed class ProductDesignerViewModel : PageViewModel
{
    private readonly WorkbenchSession _session;

    private string? _productId;
    private string? _productVersion;
    private OpenedDefinition? _opened;
    private string? _catalogSnapshotId;
    private ValidationResult? _validation;
    private string _sourceText = string.Empty;
    private string _openedSourceText = string.Empty;
    private bool _isReadOnly;

    public ProductDesignerViewModel(IWorkbenchGateway gateway, IUiDispatcher dispatcher, WorkbenchSession session)
        : base(gateway, dispatcher)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));

        ValidateCommand = new AsyncRelayCommand(dispatcher, ValidateAsync, CanAnalyze);
        ResolveCommand = new AsyncRelayCommand(dispatcher, ResolveAsync, CanAnalyze);
        SaveCommand = new AsyncRelayCommand(dispatcher, SaveAsync, () => _opened is not null && !_isReadOnly);
        CreateCommand = new AsyncRelayCommand(
            dispatcher,
            CreateAsync,
            () => _opened is null && !_isReadOnly && !string.IsNullOrWhiteSpace(_sourceText));
        NewFromTemplateCommand = new RelayCommand(
            _ => BeginNewFromTemplate(),
            _ => _opened is null && !_isReadOnly);
    }

    public override string Title => "Product Designer";

    public override string NavigationGlyph => "✎";

    public override string Subtitle => "打开 / 条件保存 / 校验 / 求解 · 分析结果按 input_semantic_digest 机械判旧";

    public AsyncRelayCommand ValidateCommand { get; }

    public AsyncRelayCommand ResolveCommand { get; }

    public AsyncRelayCommand SaveCommand { get; }

    public AsyncRelayCommand CreateCommand { get; }

    public RelayCommand NewFromTemplateCommand { get; }

    public ObservableCollection<UiErrorLine> ValidationLines { get; } = [];

    public ObservableCollection<string> ConflictSet { get; } = [];

    // ----- identity / content ---------------------------------------------------------------

    public string ProductId => _opened?.Summary.ProductId ?? _productId ?? string.Empty;

    public string ProductVersion => _opened?.Summary.ProductVersion ?? _productVersion ?? string.Empty;

    public string DisplayName => _opened?.Summary.DisplayName ?? string.Empty;

    public string SemanticDigest => _opened?.Summary.SemanticDigest.Tagged ?? string.Empty;

    public string SourceRevision => _opened?.Summary.SourceRevision.Tagged ?? string.Empty;

    public string CatalogSnapshotId => _catalogSnapshotId ?? string.Empty;

    public string SourceText
    {
        get => _sourceText;
        set
        {
            if (SetProperty(ref _sourceText, value))
            {
                RaisePropertyChanged(nameof(IsDirty));
                RefreshCommands();
            }
        }
    }

    /// <summary>Local edits not yet written through the conditional save. Mechanical text compare.</summary>
    public bool IsDirty => _opened is not null && !string.Equals(_sourceText, _openedSourceText, StringComparison.Ordinal);

    /// <summary>
    /// True while the page is preparing a definition that has not yet been persisted. The first-run
    /// entry bar is bound to this rather than being hidden by the Empty surface state.
    /// </summary>
    public bool IsNewDefinition => _opened is null;

    public bool IsReadOnly
    {
        get => _isReadOnly;
        set
        {
            if (SetProperty(ref _isReadOnly, value))
            {
                Status = Status.With(isReadOnly: value);
                RefreshCommands();
            }
        }
    }

    // ----- analysis results and their digest-bound staleness --------------------------------

    public ValidationResult? Validation => _validation;

    public ResolutionResult? Resolution => _session.LastResolution;

    /// <summary>Stale ⇔ the analyzed digest no longer equals the opened definition's digest.</summary>
    public bool IsValidationStale =>
        _validation is not null && _opened is not null &&
        _validation.InputSemanticDigest != _opened.Summary.SemanticDigest;

    public bool IsResolutionStale =>
        _session.LastResolution is not null && _opened is not null &&
        _session.LastResolution.InputSemanticDigest != _opened.Summary.SemanticDigest;

    public string ValidationDigest => _validation?.InputSemanticDigest.Tagged ?? string.Empty;

    public string ResolutionDigest => _session.LastResolution?.InputSemanticDigest.Tagged ?? string.Empty;

    public bool HasPlan => _session.LastResolution?.Plan is not null;

    public string PlanDigest => _session.LastResolution?.Plan?.Digest.Tagged ?? string.Empty;

    // ----- navigation entry ------------------------------------------------------------------

    /// <summary>Called by the shell when the catalog opens a definition here.</summary>
    public void SelectDefinition(string productId, string productVersion)
    {
        _productId = productId;
        _productVersion = productVersion;
    }

    protected override async Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        if (_productId is null || _productVersion is null)
        {
            if (!string.IsNullOrWhiteSpace(_sourceText))
            {
                return new SurfaceStatus(
                    WorkbenchSurfaceState.Ready,
                    headline: "新 Product Definition 尚未创建",
                    detail: "编辑模板后执行“创建”；创建成功后将从公共 API 重新打开。",
                    isReadOnly: _isReadOnly);
            }

            return new SurfaceStatus(
                WorkbenchSurfaceState.Empty,
                headline: "未选择 Product Definition",
                detail: "从产品目录打开一个定义，或使用上方“从模板新建”开始。",
                isReadOnly: _isReadOnly);
        }

        var opened = await Gateway.OpenDefinitionAsync(_productId, _productVersion, cancellationToken).ConfigureAwait(false);
        if (!opened.IsCompleted || opened.Value is null)
        {
            return StatusFor(opened).With(isReadOnly: _isReadOnly);
        }

        var snapshot = await Gateway.GetCatalogSnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (!snapshot.IsCompleted || snapshot.Value is null)
        {
            return StatusFor(snapshot).With(isReadOnly: _isReadOnly);
        }

        var text = Encoding.UTF8.GetString(opened.Value.SourceBytes.Span);
        Publish(() =>
        {
            _opened = opened.Value;
            _catalogSnapshotId = snapshot.Value.SnapshotId;
            _openedSourceText = text;
            _sourceText = text;
            _session.CurrentDefinition = opened.Value;
            RaiseAllContentProperties();
            RefreshCommands();
        });

        return new SurfaceStatus(WorkbenchSurfaceState.Ready, isReadOnly: _isReadOnly);
    }

    // ----- commands --------------------------------------------------------------------------

    private bool CanAnalyze() => _opened is not null && !IsDirty && !_isReadOnly;

    private async Task ValidateAsync(CancellationToken cancellationToken)
    {
        var opened = _opened;
        if (opened is null)
        {
            return;
        }

        var result = await Gateway.ValidateDefinitionAsync(opened, cancellationToken).ConfigureAwait(false);
        if (!result.IsCompleted || result.Value is null)
        {
            Status = StatusFor(result).With(isReadOnly: _isReadOnly);
            return;
        }

        Publish(() =>
        {
            _validation = result.Value;
            ValidationLines.Clear();
            var status = WorkbenchErrorPresenter.ToValidationStatus(result.Value.Findings, _isReadOnly);
            foreach (var line in status.Errors)
            {
                ValidationLines.Add(line);
            }

            RaisePropertyChanged(nameof(Validation));
            RaisePropertyChanged(nameof(ValidationDigest));
            RaisePropertyChanged(nameof(IsValidationStale));
            ApplyExternalStatus(status);
        });
    }

    private async Task ResolveAsync(CancellationToken cancellationToken)
    {
        var opened = _opened;
        var snapshotId = _catalogSnapshotId;
        if (opened is null || snapshotId is null)
        {
            return;
        }

        var result = await Gateway.ResolveDefinitionAsync(opened, snapshotId, cancellationToken).ConfigureAwait(false);
        if (!result.IsCompleted || result.Value is null)
        {
            // PEP.RESOLVER.INPUT_INTEGRITY (snapshot mismatch) presents as Stale via the presenter;
            // the page does NOT refetch the current snapshot on its own.
            Status = StatusFor(result).With(isReadOnly: _isReadOnly);
            return;
        }

        Publish(() =>
        {
            _session.LastResolution = result.Value;
            _session.LastResolutionCatalogSnapshotId = snapshotId;
            ConflictSet.Clear();
            foreach (var conflict in result.Value.MinimalConflictSet)
            {
                ConflictSet.Add(conflict);
            }

            RaisePropertyChanged(nameof(Resolution));
            RaisePropertyChanged(nameof(ResolutionDigest));
            RaisePropertyChanged(nameof(IsResolutionStale));
            RaisePropertyChanged(nameof(HasPlan));
            RaisePropertyChanged(nameof(PlanDigest));

            ApplyExternalStatus(result.Value.MinimalConflictSet.Count > 0
                ? new SurfaceStatus(
                    WorkbenchSurfaceState.Conflict,
                    headline: $"求解不可满足：MinimalConflictSet {result.Value.MinimalConflictSet.Count} 项",
                    detail: "冲突集合来自 Resolver，逐项原样显示；修改输入后重新求解。",
                    retry: WorkbenchRetryAffordance.ReloadThenRetry,
                    isReadOnly: _isReadOnly)
                : new SurfaceStatus(
                    WorkbenchSurfaceState.Ready,
                    headline: "求解成功",
                    detail: $"plan digest {result.Value.Plan!.Digest.Tagged}",
                    isReadOnly: _isReadOnly));
        });
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        var opened = _opened;
        if (opened is null)
        {
            return;
        }

        var bytes = Encoding.UTF8.GetBytes(_sourceText);
        var saved = await Gateway.SaveDefinitionAsync(
            new DefinitionIdentity(opened.Summary.ProductId, opened.Summary.ProductVersion),
            bytes,
            opened.Summary.SourceRevision,
            idempotencyKey: "wb-save-" + Guid.NewGuid().ToString("N"),
            cancellationToken).ConfigureAwait(false);

        if (!saved.IsCompleted || saved.Value is null)
        {
            // A concurrent writer (REVISION_CONFLICT) presents as Stale with reload-then-retry.
            Status = StatusFor(saved).With(isReadOnly: _isReadOnly);
            return;
        }

        // Reopen through the public API so the new digests come from the authority. Prior
        // analyses keep displaying, and their digest comparison now marks them stale — nothing
        // here recomputes or auto-reruns them.
        await LoadAsync(cancellationToken).ConfigureAwait(false);
        Publish(() =>
        {
            RaisePropertyChanged(nameof(IsValidationStale));
            RaisePropertyChanged(nameof(IsResolutionStale));
        });
    }

    private async Task CreateAsync(CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(_sourceText);
        var created = await Gateway.CreateDefinitionAsync(
            bytes,
            idempotencyKey: "wb-create-" + Guid.NewGuid().ToString("N"),
            cancellationToken).ConfigureAwait(false);

        if (!created.IsCompleted || created.Value is null)
        {
            Status = StatusFor(created).With(isReadOnly: _isReadOnly);
            return;
        }

        // The created definition's identity is read from the editor's own JSON (a mechanical field
        // read of the public product-definition schema) so the page can reopen what it just wrote.
        var identity = TryReadIdentity(_sourceText);
        if (identity is null)
        {
            Status = new SurfaceStatus(
                WorkbenchSurfaceState.Ready,
                headline: "已创建，但无法从编辑器文本读取 identity 以自动打开",
                isReadOnly: _isReadOnly);
            return;
        }

        _productId = identity.Value.ProductId;
        _productVersion = identity.Value.ProductVersion;
        await LoadAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Starts a fresh draft from the bundled minimal template. This is presentation orchestration:
    /// persistence still happens only through <see cref="IWorkbenchGateway.CreateDefinitionAsync"/>.
    /// </summary>
    public void BeginNewFromTemplate()
    {
        _productId = null;
        _productVersion = null;
        _opened = null;
        _catalogSnapshotId = null;
        _validation = null;
        _session.CurrentDefinition = null;
        _session.LastResolution = null;
        _session.LastResolutionCatalogSnapshotId = null;
        _openedSourceText = string.Empty;
        ValidationLines.Clear();
        ConflictSet.Clear();

        SourceText = """
        {
          "schema": "pep.product-definition/v0.1",
          "identity": {
            "product_id": "mock.camera-viewer",
            "product_version": "0.1.0",
            "display_name": "Mock Camera Viewer",
            "family": "mock",
            "owner_team": "mock-product-team"
          },
          "platform_release": { "compat_range": ">=1.0.0 <2.0.0" },
          "capabilities": [
            "cap.device.acquisition.core",
            "cap.studio.shell",
            "cap.viewer.2d.basic"
          ],
          "extensions": [
            { "extension_id": "ext.mock.devices-panel", "version_range": ">=0.1.0 <0.2.0" }
          ],
          "template": "tpl.mock.viewer-workspace",
          "brand": "brand.mock.default",
          "licensing": {
            "feature_map": { "cap.device.acquisition.core": "feature.mock.camera-basic" }
          }
        }
        """;
        RaiseAllContentProperties();
        RaisePropertyChanged(nameof(IsNewDefinition));
        RefreshCommands();
        Status = new SurfaceStatus(
            WorkbenchSurfaceState.Ready,
            headline: "模板已填充，编辑后执行“创建”",
            isReadOnly: _isReadOnly);
    }

    private static (string ProductId, string ProductVersion)? TryReadIdentity(string sourceText)
    {
        try
        {
            var identity = JsonNode.Parse(sourceText)?["identity"];
            var productId = identity?["product_id"]?.GetValue<string>();
            var productVersion = identity?["product_version"]?.GetValue<string>();
            return productId is null || productVersion is null ? null : (productId, productVersion);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>Publishes a command-produced status without disturbing load-generation ownership.</summary>
    private void ApplyExternalStatus(SurfaceStatus status) => Status = status;

    private void RaiseAllContentProperties()
    {
        RaisePropertyChanged(nameof(ProductId));
        RaisePropertyChanged(nameof(ProductVersion));
        RaisePropertyChanged(nameof(DisplayName));
        RaisePropertyChanged(nameof(SemanticDigest));
        RaisePropertyChanged(nameof(SourceRevision));
        RaisePropertyChanged(nameof(CatalogSnapshotId));
        RaisePropertyChanged(nameof(SourceText));
        RaisePropertyChanged(nameof(IsDirty));
        RaisePropertyChanged(nameof(IsNewDefinition));
        RaisePropertyChanged(nameof(IsValidationStale));
        RaisePropertyChanged(nameof(IsResolutionStale));
        RaisePropertyChanged(nameof(HasPlan));
        RaisePropertyChanged(nameof(PlanDigest));
    }

    private void RefreshCommands()
    {
        ValidateCommand.RaiseCanExecuteChanged();
        ResolveCommand.RaiseCanExecuteChanged();
        SaveCommand.RaiseCanExecuteChanged();
        CreateCommand.RaiseCanExecuteChanged();
        NewFromTemplateCommand.RaiseCanExecuteChanged();
    }
}
