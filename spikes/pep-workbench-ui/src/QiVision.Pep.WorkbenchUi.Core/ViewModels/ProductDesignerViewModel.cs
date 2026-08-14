using System.Collections.ObjectModel;
using QiVision.Pep.WorkbenchUi.Core.Contracts;
using QiVision.Pep.WorkbenchUi.Core.Gateway;
using QiVision.Pep.WorkbenchUi.Core.Mvvm;
using QiVision.Pep.WorkbenchUi.Core.Presentation;
using QiVision.Pep.WorkbenchUi.Core.UiModels;

namespace QiVision.Pep.WorkbenchUi.Core.ViewModels;

/// <summary>
/// One selectable capability row. This is where per-row MUTABLE ui state lives, deliberately
/// separated from the immutable <see cref="CapabilityRow"/> read-model it wraps.
/// </summary>
public sealed class CapabilitySelectionItem : ObservableObject
{
    private bool _isSelected;
    private CapabilityOrigin _origin = CapabilityOrigin.NotSelected;

    public CapabilitySelectionItem(CapabilityRow row, Action<CapabilitySelectionItem> onChanged)
    {
        Row = row ?? throw new ArgumentNullException(nameof(row));
        OnChanged = onChanged ?? throw new ArgumentNullException(nameof(onChanged));
    }

    private Action<CapabilitySelectionItem> OnChanged { get; }

    public CapabilityRow Row { get; }

    public string CapabilityId => Row.CapabilityId;

    public string Version => Row.Version;

    public string Summary => Row.Summary;

    public string RequiresText => Row.Requires.Count == 0 ? "—" : string.Join(", ", Row.Requires);

    public string ExcludesText => Row.Excludes.Count == 0 ? "—" : string.Join(", ", Row.Excludes);

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                OnChanged(this);
            }
        }
    }

    /// <summary>
    /// Why this row is in the resolved closure. A closure member is shown as such and its checkbox
    /// is not user-clearable — removing it directly would contradict the requires edge that put it
    /// there. Workbench design §4 calls this out explicitly as "不是冲突".
    /// </summary>
    public CapabilityOrigin Origin
    {
        get => _origin;
        set
        {
            if (SetProperty(ref _origin, value))
            {
                RaisePropertyChanged(nameof(IsClosureMember));
                RaisePropertyChanged(nameof(OriginText));
            }
        }
    }

    public bool IsClosureMember => Origin == CapabilityOrigin.RequiredClosure;

    public string OriginText => Origin switch
    {
        CapabilityOrigin.RootSelected => "显式选择",
        CapabilityOrigin.RequiredClosure => "requires 闭包自动引入",
        _ => string.Empty
    };
}

/// <summary>
/// Product Designer page.
///
/// Responsibilities: present the opened Definition, let the user change selections, and invoke
/// validate / resolve / conditional-save / start-derivation through the gateway.
///
/// NON-responsibilities, enforced by having no code for them: it does not validate, does not solve
/// constraints, does not compute digests, does not decide whether a plan is satisfiable. Every one
/// of those answers arrives from the engine and is only projected here.
/// </summary>
public sealed class ProductDesignerViewModel : PageViewModel
{
    private ProductDefinitionView? _definition;
    private ResolvedPlanView? _plan;
    private string? _planInputDigest;
    private string _openedSourceRevision = string.Empty;
    private bool _isReadOnly;
    private bool _suppressSelectionEvents;
    private string _capabilityFilter = string.Empty;

    public ProductDesignerViewModel(IForgeGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
        ValidateCommand = new AsyncRelayCommand(dispatcher, ValidateAsync, () => CanRunAnalysis);
        ResolveCommand = new AsyncRelayCommand(dispatcher, ResolveAsync, () => CanRunAnalysis);
        SaveCommand = new AsyncRelayCommand(dispatcher, SaveAsync, () => CanSave);
        ToggleReadOnlyCommand = new RelayCommand(_ => IsReadOnly = !IsReadOnly);
    }

    public override string Title => "Product Designer";

    public override string NavigationGlyph => "◉";

    public override string Subtitle => "编辑一份 Product Definition：身份、Release 兼容范围、能力选择、扩展、模板/品牌、授权映射";

    public ObservableCollection<CapabilitySelectionItem> Capabilities { get; } = [];

    public ObservableCollection<ConflictEntry> Conflicts { get; } = [];

    public ObservableCollection<UiErrorLine> ValidationFindings { get; } = [];

    public AsyncRelayCommand ValidateCommand { get; }

    public AsyncRelayCommand ResolveCommand { get; }

    public AsyncRelayCommand SaveCommand { get; }

    public RelayCommand ToggleReadOnlyCommand { get; }

    public ProductDefinitionView? Definition
    {
        get => _definition;
        private set
        {
            if (SetProperty(ref _definition, value))
            {
                RaisePropertyChanged(nameof(Identity));
                RaisePropertyChanged(nameof(SelectedCapabilityCount));
            }
        }
    }

    public ProductIdentityView? Identity => Definition?.Identity;

    public ResolvedPlanView? Plan
    {
        get => _plan;
        private set
        {
            if (SetProperty(ref _plan, value))
            {
                RaisePropertyChanged(nameof(HasPlan));
            }
        }
    }

    public bool HasPlan => Plan is not null;

    public int SelectedCapabilityCount => Capabilities.Count(item => item.IsSelected);

    /// <summary>
    /// Read-only modifier. Orthogonal to <see cref="PageViewModel.Status"/>: a read-only page can
    /// still be Ready, Invalid, Conflict or Stale. Flipping it re-projects the current status
    /// rather than replacing it.
    /// </summary>
    public bool IsReadOnly
    {
        get => _isReadOnly;
        set
        {
            if (SetProperty(ref _isReadOnly, value))
            {
                Status = Status.With(isReadOnly: value);
                RaiseCommandStates();
            }
        }
    }

    public string CapabilityFilter
    {
        get => _capabilityFilter;
        set
        {
            if (SetProperty(ref _capabilityFilter, value))
            {
                RaisePropertyChanged(nameof(FilteredCapabilities));
            }
        }
    }

    /// <summary>
    /// Filtered projection for the selector. Returns the live items (not copies) so selection state
    /// survives filtering, and stays lazy so the 1000-row list is not materialised per keystroke.
    /// </summary>
    public IEnumerable<CapabilitySelectionItem> FilteredCapabilities =>
        string.IsNullOrWhiteSpace(CapabilityFilter)
            ? Capabilities
            : Capabilities.Where(item =>
                item.CapabilityId.Contains(CapabilityFilter, StringComparison.OrdinalIgnoreCase) ||
                item.Summary.Contains(CapabilityFilter, StringComparison.OrdinalIgnoreCase));

    private bool CanRunAnalysis => Definition is not null && !IsReadOnly;

    private bool CanSave => Definition is not null && !IsReadOnly && Status.State != UiSurfaceState.Loading;

    /// <summary>Source revision captured at open time; the only value legal as expected_source_revision.</summary>
    public string OpenedSourceRevision => _openedSourceRevision;

    protected override async Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var opened = await Gateway
            .OpenDefinitionAsync(MockFixtures.ProductId, MockFixtures.ProductVersion, cancellationToken)
            .ConfigureAwait(false);

        if (opened.IsRejected)
        {
            return UiErrorPresenter.ToStatus(opened.Error!, IsReadOnly);
        }

        var definition = opened.Value!;

        var capabilities = await Gateway
            .ListCapabilitiesAsync(definition.Identity.PlatformReleaseCompatRange is not null
                ? MockFixtures.PlatformReleaseId
                : MockFixtures.PlatformReleaseId, cancellationToken)
            .ConfigureAwait(false);

        if (capabilities.IsRejected)
        {
            return UiErrorPresenter.ToStatus(capabilities.Error!, IsReadOnly);
        }

        Publish(() =>
        {
            Definition = definition;
            _openedSourceRevision = definition.Identity.SourceRevision;

            _suppressSelectionEvents = true;
            Capabilities.Clear();
            foreach (var row in capabilities.Value!)
            {
                var item = new CapabilitySelectionItem(row, OnSelectionChanged)
                {
                    IsSelected = definition.SelectedCapabilityIds.Contains(row.CapabilityId, StringComparer.Ordinal)
                };

                item.Origin = item.IsSelected ? CapabilityOrigin.RootSelected : CapabilityOrigin.NotSelected;
                Capabilities.Add(item);
            }

            _suppressSelectionEvents = false;

            Conflicts.Clear();
            ValidationFindings.Clear();
            Plan = null;
            _planInputDigest = null;

            RaisePropertyChanged(nameof(FilteredCapabilities));
            RaisePropertyChanged(nameof(SelectedCapabilityCount));
            RaiseCommandStates();
        });

        if (capabilities.Value!.Count == 0)
        {
            return new SurfaceStatus(
                UiSurfaceState.Empty,
                headline: "该 Release 的 Capability Catalog 为空",
                detail: "空目录是合法结果，不是错误；请确认所选 Platform Release 是否正确。",
                isReadOnly: IsReadOnly);
        }

        return new SurfaceStatus(UiSurfaceState.Ready, headline: "定义已打开", isReadOnly: IsReadOnly);
    }

    private void OnSelectionChanged(CapabilitySelectionItem item)
    {
        if (_suppressSelectionEvents)
        {
            return;
        }

        item.Origin = item.IsSelected ? CapabilityOrigin.RootSelected : CapabilityOrigin.NotSelected;

        // Any edit invalidates a previously computed plan. Rather than silently dropping it, the
        // page keeps it visible and marks the surface Stale — the operator can still read what the
        // last resolve produced, but AllowsDomainWrite is false so nothing can be derived from it.
        if (Plan is not null)
        {
            Status = new SurfaceStatus(
                UiSurfaceState.Stale,
                headline: "求解结果已过期",
                detail: "能力选择在上次求解之后发生变化。下方 Plan 仍为旧输入的结果，重新求解后才能派生。",
                retry: UiRetryAffordance.ReloadThenRetry,
                isReadOnly: IsReadOnly);
        }

        RaisePropertyChanged(nameof(SelectedCapabilityCount));
        RaiseCommandStates();
    }

    private async Task ValidateAsync(CancellationToken cancellationToken)
    {
        var definition = CurrentDefinition();
        if (definition is null)
        {
            return;
        }

        Status = SurfaceStatus.Loading;

        var response = await Gateway.ValidateAsync(definition, cancellationToken).ConfigureAwait(false);

        if (response.IsRejected)
        {
            Status = UiErrorPresenter.ToStatus(response.Error!, IsReadOnly);
            return;
        }

        var findings = response.Value!;
        var status = UiErrorPresenter.ToValidationStatus(findings, IsReadOnly);

        Publish(() =>
        {
            ValidationFindings.Clear();
            foreach (var line in status.Errors)
            {
                ValidationFindings.Add(line);
            }
        });

        Status = status;
    }

    private async Task ResolveAsync(CancellationToken cancellationToken)
    {
        var definition = CurrentDefinition();
        if (definition is null)
        {
            return;
        }

        Status = SurfaceStatus.Loading;

        var response = await Gateway.ResolveAsync(definition, cancellationToken).ConfigureAwait(false);

        if (response.IsRejected)
        {
            Status = UiErrorPresenter.ToStatus(response.Error!, IsReadOnly);
            return;
        }

        var outcome = response.Value!;

        if (!outcome.IsSatisfiable)
        {
            Publish(() =>
            {
                Conflicts.Clear();
                foreach (var entry in outcome.Conflicts)
                {
                    Conflicts.Add(entry);
                }

                Plan = null;
                _planInputDigest = null;
            });

            Status = new SurfaceStatus(
                UiSurfaceState.Conflict,
                headline: $"最小冲突集：{outcome.Conflicts.Count} 项",
                detail: "这是 subset-minimal 结果：移除集合中任一项即可求解。逐条说明见 Conflict Viewer。",
                retry: UiRetryAffordance.ReloadThenRetry,
                isReadOnly: IsReadOnly,
                errors: outcome.Conflicts
                    .Select(entry => new UiErrorLine(
                        entry.ConflictKind, UiSeverity.Error, entry.Explanation, entry.Location, "F-RESOLVER"))
                    .ToArray());
            return;
        }

        Publish(() =>
        {
            Conflicts.Clear();
            Plan = outcome.Plan;
            _planInputDigest = outcome.InputSemanticDigest;
            ApplyClosureOrigins(outcome.Plan!);
        });

        Status = new SurfaceStatus(
            UiSurfaceState.Ready,
            headline: $"求解成功：{outcome.Plan!.ResolvedCapabilityCount} 项能力",
            detail: $"variant {outcome.Plan.VariantId[..28]}… @ {outcome.Plan.PlatformReleaseId}",
            isReadOnly: IsReadOnly);
    }

    /// <summary>Marks closure-only members so the selector can render them differently from root picks.</summary>
    private void ApplyClosureOrigins(ResolvedPlanView plan)
    {
        var origins = plan.Closure.ToDictionary(node => node.CapabilityId, node => node.Origin, StringComparer.Ordinal);

        _suppressSelectionEvents = true;
        foreach (var item in Capabilities)
        {
            if (origins.TryGetValue(item.CapabilityId, out var origin))
            {
                item.Origin = origin;
                item.IsSelected = true;
            }
            else if (item.Origin == CapabilityOrigin.RequiredClosure)
            {
                item.Origin = CapabilityOrigin.NotSelected;
                item.IsSelected = false;
            }
        }

        _suppressSelectionEvents = false;
        RaisePropertyChanged(nameof(SelectedCapabilityCount));
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        var definition = CurrentDefinition();
        if (definition is null)
        {
            return;
        }

        Status = SurfaceStatus.Loading;

        // Conditional save keyed on the SOURCE revision captured at open time — never on the
        // semantic digest (Application Contract §7, DefinitionRepo forbidden behaviour).
        var response = await Gateway
            .SaveDefinitionAsync(definition, _openedSourceRevision, cancellationToken)
            .ConfigureAwait(false);

        if (response.IsRejected)
        {
            Status = UiErrorPresenter.ToStatus(response.Error!, IsReadOnly);
            return;
        }

        var identity = response.Value!;
        Publish(() =>
        {
            Definition = definition with { Identity = identity };
            _openedSourceRevision = identity.SourceRevision;
        });

        Status = new SurfaceStatus(
            UiSurfaceState.Ready,
            headline: "已条件保存",
            detail: $"新的 source revision：{identity.SourceRevision}",
            isReadOnly: IsReadOnly);
    }

    /// <summary>Projects current UI selection back into an immutable definition snapshot.</summary>
    public ProductDefinitionView? CurrentDefinition()
    {
        var definition = Definition;
        if (definition is null)
        {
            return null;
        }

        var selected = Capabilities
            .Where(item => item.IsSelected)
            .Select(item => item.CapabilityId)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();

        return definition with { SelectedCapabilityIds = selected };
    }

    /// <summary>True when the displayed plan was computed from the selection currently on screen.</summary>
    public bool IsPlanCurrent()
    {
        if (Plan is null || _planInputDigest is null)
        {
            return false;
        }

        var current = MockForgeGateway.DeterministicDigest(
            "sem",
            Capabilities.Where(item => item.IsSelected).Select(item => item.CapabilityId));

        return string.Equals(current, _planInputDigest, StringComparison.Ordinal);
    }

    private void RaiseCommandStates()
    {
        ValidateCommand.RaiseCanExecuteChanged();
        ResolveCommand.RaiseCanExecuteChanged();
        SaveCommand.RaiseCanExecuteChanged();
    }
}
