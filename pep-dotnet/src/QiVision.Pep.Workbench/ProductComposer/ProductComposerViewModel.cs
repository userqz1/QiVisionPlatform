using System.Collections.ObjectModel;
using System.IO;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Serialization;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Domain.ProductComposition;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;
using QiVision.Pep.Workbench.ViewModels;

namespace QiVision.Pep.Workbench.ProductComposer;

/// <summary>
/// Formal PEP Product Composer. It edits only the closed PEP8 Product Assembly model and delegates
/// every authoritative read, validation, resolution and save to the six public Application APIs.
/// </summary>
public sealed class ProductComposerViewModel : PageViewModel
{
    public static IReadOnlyList<string> RelationKinds { get; } =
        ["contributes-ui", "hosts", "provides-runtime-capability", "requires"];
    public static IReadOnlyList<string> WidgetTypes { get; } =
        ["alarm-list", "command-button", "image-view", "parameter-selector", "recipe-selector", "result-text", "status-indicator"];
    public static IReadOnlyList<string> BindingKinds { get; } =
        ["product-parameter", "public-command", "public-result", "public-status"];
    public static IReadOnlyList<string> WidgetAccessValues { get; } = ["invoke", "read", "read-write"];

    private string _productId = string.Empty;
    private string _productVersion = string.Empty;
    private string _filter = string.Empty;
    private string _catalogSnapshotId = string.Empty;
    private string _loadedFilter = string.Empty;
    private OpenedProductAssembly? _opened;
    private ComponentCatalogItemViewModel? _selectedCatalogComponent;
    private ComponentInstanceEditorViewModel? _selectedInstance;
    private RelationEditorViewModel? _selectedRelation;
    private UiPageEditorViewModel? _selectedUiPage;
    private bool _isDirty;
    private bool _isReadOnly;
    private bool _isSnapshotStale;
    private string _newRelationSource = string.Empty;
    private string _newRelationTarget = string.Empty;
    private string _newRelationKind = "requires";

    public ProductComposerViewModel(IWorkbenchGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
        OpenCommand = new AsyncRelayCommand(dispatcher, OpenAsync, CanOpen);
        RefreshCatalogCommand = new AsyncRelayCommand(dispatcher, RefreshCatalogAsync);
        ValidateCommand = new AsyncRelayCommand(dispatcher, ValidateAsync, CanAnalyzeOrSave);
        ResolveCommand = new AsyncRelayCommand(dispatcher, ResolveAsync, CanAnalyzeOrSave);
        SaveCommand = new AsyncRelayCommand(dispatcher, SaveAsync, CanSave);
        AddComponentCommand = new RelayCommand(_ => AddComponent(), _ => SelectedCatalogComponent is not null && !IsReadOnly);
        RemoveComponentCommand = new RelayCommand(_ => RemoveComponent(), _ => SelectedInstance is not null && !IsReadOnly);
        AddRelationCommand = new RelayCommand(_ => AddRelation(), _ => CanAddRelation());
        RemoveRelationCommand = new RelayCommand(_ => RemoveRelation(), _ => SelectedRelation is not null && !IsReadOnly);
        AddUiPageCommand = new RelayCommand(_ => AddUiPage(), _ => _opened is not null && !IsReadOnly);
        AddWidgetCommand = new RelayCommand(_ => AddWidget(), _ => SelectedUiPage is not null && !IsReadOnly);
    }

    public override string Title => "Product Composer";
    public override string NavigationGlyph => "▦";
    public override string Subtitle => "组件、参数、依赖与封闭 Product UI · 权威校验/求解来自 Application";

    public ObservableCollection<ComponentCatalogItemViewModel> AvailableComponents { get; } = [];
    public ObservableCollection<ComponentInstanceEditorViewModel> Instances { get; } = [];
    public ObservableCollection<RelationEditorViewModel> Relations { get; } = [];
    public ObservableCollection<UiPageEditorViewModel> UiPages { get; } = [];
    public ObservableCollection<UiErrorLine> Findings { get; } = [];
    public ObservableCollection<string> ConflictSet { get; } = [];

    public AsyncRelayCommand OpenCommand { get; }
    public AsyncRelayCommand RefreshCatalogCommand { get; }
    public AsyncRelayCommand ValidateCommand { get; }
    public AsyncRelayCommand ResolveCommand { get; }
    public AsyncRelayCommand SaveCommand { get; }
    public RelayCommand AddComponentCommand { get; }
    public RelayCommand RemoveComponentCommand { get; }
    public RelayCommand AddRelationCommand { get; }
    public RelayCommand RemoveRelationCommand { get; }
    public RelayCommand AddUiPageCommand { get; }
    public RelayCommand AddWidgetCommand { get; }

    public string ProductId { get => _productId; set { if (SetProperty(ref _productId, value)) RefreshCommands(); } }
    public string ProductVersion { get => _productVersion; set { if (SetProperty(ref _productVersion, value)) RefreshCommands(); } }
    public string Filter { get => _filter; set => SetProperty(ref _filter, value); }
    public string CatalogSnapshotId => _catalogSnapshotId;
    public string AssemblyRevision => _opened?.AssemblyRevision.Tagged ?? string.Empty;
    public bool HasAssembly => _opened is not null;
    public bool IsDirty { get => _isDirty; private set { if (SetProperty(ref _isDirty, value)) RefreshCommands(); } }
    public bool IsSnapshotStale { get => _isSnapshotStale; private set => SetProperty(ref _isSnapshotStale, value); }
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

    public ComponentCatalogItemViewModel? SelectedCatalogComponent
    {
        get => _selectedCatalogComponent;
        set { if (SetProperty(ref _selectedCatalogComponent, value)) AddComponentCommand.RaiseCanExecuteChanged(); }
    }

    public ComponentInstanceEditorViewModel? SelectedInstance
    {
        get => _selectedInstance;
        set { if (SetProperty(ref _selectedInstance, value)) RemoveComponentCommand.RaiseCanExecuteChanged(); }
    }

    public RelationEditorViewModel? SelectedRelation
    {
        get => _selectedRelation;
        set { if (SetProperty(ref _selectedRelation, value)) RemoveRelationCommand.RaiseCanExecuteChanged(); }
    }

    public UiPageEditorViewModel? SelectedUiPage
    {
        get => _selectedUiPage;
        set { if (SetProperty(ref _selectedUiPage, value)) AddWidgetCommand.RaiseCanExecuteChanged(); }
    }

    public string NewRelationSource { get => _newRelationSource; set { if (SetProperty(ref _newRelationSource, value)) AddRelationCommand.RaiseCanExecuteChanged(); } }
    public string NewRelationTarget { get => _newRelationTarget; set { if (SetProperty(ref _newRelationTarget, value)) AddRelationCommand.RaiseCanExecuteChanged(); } }
    public string NewRelationKind { get => _newRelationKind; set { if (SetProperty(ref _newRelationKind, value)) AddRelationCommand.RaiseCanExecuteChanged(); } }

    protected override async Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var snapshot = await Gateway.GetProductCatalogSnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (!snapshot.IsCompleted || snapshot.Value is null)
        {
            return StatusFor(snapshot).With(isReadOnly: IsReadOnly);
        }

        var normalizedFilter = Filter.Trim();
        var canReuseCatalog = string.Equals(_catalogSnapshotId, snapshot.Value.SnapshotId, StringComparison.Ordinal) &&
                              string.Equals(_loadedFilter, normalizedFilter, StringComparison.Ordinal) &&
                              AvailableComponents.Count > 0;
        if (!canReuseCatalog)
        {
            var componentRead = await ReadAllComponentsAsync(
                snapshot.Value.SnapshotId,
                normalizedFilter,
                cancellationToken).ConfigureAwait(false);
            if (componentRead.Failure is not null)
            {
                Publish(() => IsSnapshotStale = IsCatalogMismatch(componentRead.Failure.Error));
                return StatusFor(componentRead.Failure).With(isReadOnly: IsReadOnly);
            }
            var components = componentRead.Items;
            Publish(() =>
            {
                _catalogSnapshotId = snapshot.Value.SnapshotId;
                _loadedFilter = normalizedFilter;
                IsSnapshotStale = false;
                AvailableComponents.Clear();
                foreach (var component in components)
                {
                    AvailableComponents.Add(component);
                }
                RaisePropertyChanged(nameof(CatalogSnapshotId));
            });
        }

        if (!CanOpen())
        {
            return new SurfaceStatus(
                WorkbenchSurfaceState.Ready,
                headline: $"Catalog Snapshot 已加载：{AvailableComponents.Count} 个 Product Component",
                detail: "输入 product_id 与 product_version 后打开 Product Assembly。",
                isReadOnly: IsReadOnly);
        }

        var opened = await Gateway.OpenProductAssemblyAsync(
            new ProductAssemblyIdentity(ProductId, ProductVersion), cancellationToken).ConfigureAwait(false);
        if (!opened.IsCompleted || opened.Value is null)
        {
            return StatusFor(opened).With(isReadOnly: IsReadOnly);
        }

        Publish(() => ApplyOpened(opened.Value));
        return new SurfaceStatus(WorkbenchSurfaceState.Ready, headline: "Product Assembly 已打开", isReadOnly: IsReadOnly);
    }

    private async Task OpenAsync(CancellationToken cancellationToken) => await LoadAsync(cancellationToken).ConfigureAwait(false);

    private async Task RefreshCatalogAsync(CancellationToken cancellationToken) => await LoadAsync(cancellationToken).ConfigureAwait(false);

    private async Task ValidateAsync(CancellationToken cancellationToken)
    {
        var candidate = TryBuildCandidate();
        if (candidate is null) return;
        var result = await Gateway.ValidateProductAssemblyAsync(candidate, CatalogSnapshotId, cancellationToken).ConfigureAwait(false);
        if (!result.IsCompleted || result.Value is null)
        {
            ApplyRejected(result);
            return;
        }

        Publish(() =>
        {
            Findings.Clear();
            foreach (var finding in result.Value.Findings)
            {
                Findings.Add(new UiErrorLine(
                    finding.Code,
                    finding.Severity == ValidationSeverity.Warning ? UiSeverity.Warning : UiSeverity.Error,
                    finding.Message,
                    finding.Path,
                    finding.RuleId));
            }

            var errors = Findings.Count(item => item.Severity == UiSeverity.Error);
            Status = new SurfaceStatus(
                errors == 0 ? WorkbenchSurfaceState.Ready : WorkbenchSurfaceState.ValidationError,
                headline: errors == 0 ? $"Assembly 校验通过：{Findings.Count} 条提示" : $"Assembly 校验未通过：{errors} 个错误",
                isReadOnly: IsReadOnly,
                errors: Findings.ToArray());
        });
    }

    private async Task ResolveAsync(CancellationToken cancellationToken)
    {
        var candidate = TryBuildCandidate();
        if (candidate is null) return;
        var result = await Gateway.ResolveProductAssemblyAsync(candidate, CatalogSnapshotId, cancellationToken).ConfigureAwait(false);
        if (!result.IsCompleted || result.Value is null)
        {
            ApplyRejected(result);
            return;
        }

        Publish(() =>
        {
            ConflictSet.Clear();
            foreach (var conflict in result.Value.MinimalConflictSet) ConflictSet.Add(conflict);
            Status = result.Value.Resolution is not null
                ? new SurfaceStatus(WorkbenchSurfaceState.Ready, headline: "Product Composition 求解成功", detail: result.Value.Resolution.Digest.Tagged, isReadOnly: IsReadOnly)
                : new SurfaceStatus(WorkbenchSurfaceState.Conflict, headline: $"存在 {ConflictSet.Count} 个最小冲突", detail: "冲突集合来自 Application，Workbench 不重算。", isReadOnly: IsReadOnly);
        });
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        var current = _opened;
        var candidate = TryBuildCandidate();
        if (current is null || candidate is null) return;
        var result = await Gateway.SaveProductAssemblyAsync(
            new ProductAssemblyIdentity(ProductId, ProductVersion),
            candidate.Bundle,
            current.AssemblyRevision,
            "wb-product-assembly-save-" + Guid.NewGuid().ToString("N"),
            cancellationToken).ConfigureAwait(false);
        if (!result.IsCompleted || result.Value is null)
        {
            ApplyRejected(result);
            return;
        }

        await LoadAsync(cancellationToken).ConfigureAwait(false);
    }

    private void ApplyRejected<T>(GatewayResult<T> result)
    {
        Publish(() =>
        {
            IsSnapshotStale = IsCatalogMismatch(result.Error);
            Status = StatusFor(result).With(isReadOnly: IsReadOnly);
        });
    }

    private async Task<ComponentReadOutcome> ReadAllComponentsAsync(
        string snapshotId,
        string? filter,
        CancellationToken cancellationToken)
    {
        var result = new List<ComponentCatalogItemViewModel>();
        string? cursor = null;
        do
        {
            var page = await Gateway.ListProductComponentsAsync(snapshotId, filter, cursor, cancellationToken).ConfigureAwait(false);
            if (!page.IsCompleted || page.Value is null)
            {
                return new ComponentReadOutcome([], page);
            }
            if (!string.Equals(page.Value.CatalogSnapshotId, snapshotId, StringComparison.Ordinal))
            {
                throw new InvalidDataException("Product Component page changed Catalog Snapshot identity.");
            }
            result.AddRange(page.Value.Items.Select(item => new ComponentCatalogItemViewModel(item)));
            cursor = page.Value.NextCursor;
        }
        while (cursor is not null);
        return new ComponentReadOutcome(
            result.OrderBy(item => item.ComponentId, StringComparer.Ordinal).ThenBy(item => item.Version, StringComparer.Ordinal).ToArray(),
            null);
    }

    private void ApplyOpened(OpenedProductAssembly opened)
    {
        _opened = opened;
        _productId = opened.Bundle.Definition.Summary.ProductId;
        _productVersion = opened.Bundle.Definition.Summary.ProductVersion;
        var composition = ProductCompositionContractParser.ParseComposition(opened.Bundle.Composition.Bytes.Span);
        var ui = ProductCompositionContractParser.ParseUiComposition(opened.Bundle.UiComposition.Bytes.Span);

        Instances.Clear();
        foreach (var instance in composition.Instances)
        {
            var component = AvailableComponents.SingleOrDefault(item =>
                string.Equals(item.ComponentId, instance.ComponentId, StringComparison.Ordinal) &&
                string.Equals(item.Version, instance.Version, StringComparison.Ordinal) &&
                string.Equals(item.Bundle.Manifest.Identity.Digest.Tagged, instance.ManifestDigest, StringComparison.Ordinal));
            if (component is null)
            {
                throw new InvalidDataException($"Assembly instance '{instance.InstanceId}' is not bound to exactly one catalog component.");
            }
            Instances.Add(new ComponentInstanceEditorViewModel(instance, component, MarkDirty));
        }

        Relations.Clear();
        foreach (var relation in composition.Relations) Relations.Add(new RelationEditorViewModel(relation));
        UiPages.Clear();
        foreach (var page in ui.Pages) UiPages.Add(new UiPageEditorViewModel(page));
        IsDirty = false;
        IsSnapshotStale = false;
        RaisePropertyChanged(nameof(ProductId));
        RaisePropertyChanged(nameof(ProductVersion));
        RaisePropertyChanged(nameof(AssemblyRevision));
        RaisePropertyChanged(nameof(HasAssembly));
        RefreshCommands();
    }

    private OpenedProductAssembly? TryBuildCandidate()
    {
        try
        {
            if (_opened is null) return null;
            var originalComposition = ProductCompositionContractParser.ParseComposition(_opened.Bundle.Composition.Bytes.Span);
            var composition = new ProductComposition
            {
                Schema = originalComposition.Schema,
                CompositionId = originalComposition.CompositionId,
                Version = originalComposition.Version,
                Instances = Instances.Select(item => item.ToContract()).OrderBy(item => item.InstanceId, StringComparer.Ordinal).ToArray(),
                Relations = Relations.Select(item => item.ToContract())
                    .OrderBy(item => item.SourceInstanceId, StringComparer.Ordinal)
                    .ThenBy(item => item.TargetInstanceId, StringComparer.Ordinal)
                    .ThenBy(item => item.RelationKind, StringComparer.Ordinal).ToArray()
            };
            var compositionBytes = Pep8IdentityProjection.CreateCompositionProjection(composition);
            var compositionSnapshot = new AssetSnapshot(
                _opened.Bundle.Composition.Identity with { Digest = Sha256Digest.Compute(compositionBytes) }, compositionBytes);

            var originalUi = ProductCompositionContractParser.ParseUiComposition(_opened.Bundle.UiComposition.Bytes.Span);
            var ui = new ProductUiComposition
            {
                Schema = originalUi.Schema,
                UiCompositionId = originalUi.UiCompositionId,
                Version = originalUi.Version,
                ShellTemplate = originalUi.ShellTemplate,
                Pages = UiPages.Select(item => item.ToContract()).OrderBy(item => item.PageId, StringComparer.Ordinal).ToArray()
            };
            var uiBytes = Pep8IdentityProjection.CreateUiCompositionProjection(ui);
            var uiSnapshot = new AssetSnapshot(
                _opened.Bundle.UiComposition.Identity with { Digest = Sha256Digest.Compute(uiBytes) }, uiBytes);

            var oldDefinition = ProductCompositionContractParser.ParseProductDefinitionV02(_opened.Bundle.Definition.SourceBytes.Span);
            var definition = new ProductDefinitionV02
            {
                Schema = oldDefinition.Schema,
                Identity = oldDefinition.Identity,
                PlatformRelease = oldDefinition.PlatformRelease,
                Capabilities = oldDefinition.Capabilities,
                Extensions = oldDefinition.Extensions,
                Template = oldDefinition.Template,
                Brand = oldDefinition.Brand,
                Licensing = oldDefinition.Licensing,
                ProductComposition = new ExactAssetReference
                {
                    AssetId = compositionSnapshot.Identity.Id,
                    Version = compositionSnapshot.Identity.Version,
                    ContentDigest = compositionSnapshot.Identity.Digest.Tagged
                },
                ProductUiComposition = new ExactAssetReference
                {
                    AssetId = uiSnapshot.Identity.Id,
                    Version = uiSnapshot.Identity.Version,
                    ContentDigest = uiSnapshot.Identity.Digest.Tagged
                }
            };
            var sourceBytes = CanonicalJson.Serialize(definition, PepContractJson.Options);
            var semanticBytes = Pep8IdentityProjection.CreateProductDefinitionV02SemanticProjection(definition);
            var semanticDigest = Sha256Digest.Compute(semanticBytes);
            var openedDefinition = new OpenedDefinition(
                new DefinitionSummary(
                    definition.Identity.ProductId,
                    definition.Identity.ProductVersion,
                    definition.Identity.DisplayName,
                    semanticDigest,
                    Sha256Digest.Compute(sourceBytes)),
                sourceBytes,
                new CanonicalDocument(ProjectionVersions.DefinitionSemanticV2, semanticDigest, semanticBytes));

            return ProductAssemblyRevisionIdentity.Open(new ProductAssemblyRevisionBundle(
                openedDefinition,
                compositionSnapshot,
                uiSnapshot,
                _opened.Bundle.EditorHints,
                actor: "pep-workbench",
                savedUtc: DateTimeOffset.UtcNow));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidDataException or FormatException)
        {
            Status = new SurfaceStatus(
                WorkbenchSurfaceState.ValidationError,
                headline: "本地输入格式尚未形成合法 Assembly",
                detail: exception.Message,
                isReadOnly: IsReadOnly);
            return null;
        }
    }

    private void AddComponent()
    {
        var component = SelectedCatalogComponent;
        if (component is null) return;
        var suffix = 1;
        var stem = component.ComponentId.Split('.').Last();
        string instanceId;
        do instanceId = $"{stem}-{suffix++}"; while (Instances.Any(item => item.InstanceId == instanceId));
        var values = component.ParameterSchema.Parameters.Select((parameter, index) => new ProductParameterAssignment
        {
            ParameterId = parameter.ParameterId,
            Value = parameter.DefaultValue ?? Placeholder(parameter.ValueType, index)
        }).ToArray();
        var instance = new ProductComponentInstance
        {
            InstanceId = instanceId,
            ComponentId = component.ComponentId,
            Version = component.Version,
            ManifestDigest = component.Bundle.Manifest.Identity.Digest.Tagged,
            ParameterSchemaDigest = component.Bundle.ParameterSchema.Identity.Digest.Tagged,
            ParameterValues = values
        };
        Instances.Add(new ComponentInstanceEditorViewModel(instance, component, MarkDirty));
        MarkDirty();
    }

    private void RemoveComponent()
    {
        if (SelectedInstance is null) return;
        var id = SelectedInstance.InstanceId;
        Instances.Remove(SelectedInstance);
        foreach (var relation in Relations.Where(item => item.SourceInstanceId == id || item.TargetInstanceId == id).ToArray()) Relations.Remove(relation);
        SelectedInstance = null;
        MarkDirty();
    }

    private bool CanAddRelation() => !IsReadOnly &&
        RelationKinds.Contains(NewRelationKind, StringComparer.Ordinal) &&
        Instances.Any(item => item.InstanceId == NewRelationSource) &&
        Instances.Any(item => item.InstanceId == NewRelationTarget) &&
        NewRelationSource != NewRelationTarget;

    private void AddRelation()
    {
        if (!CanAddRelation()) return;
        Relations.Add(new RelationEditorViewModel(new ProductComponentRelation
        {
            SourceInstanceId = NewRelationSource,
            TargetInstanceId = NewRelationTarget,
            RelationKind = NewRelationKind
        }));
        MarkDirty();
    }

    private void RemoveRelation()
    {
        if (SelectedRelation is null) return;
        Relations.Remove(SelectedRelation);
        SelectedRelation = null;
        MarkDirty();
    }

    private void AddUiPage()
    {
        var suffix = UiPages.Count + 1;
        UiPages.Add(new UiPageEditorViewModel(new ProductUiPage
        {
            PageId = $"page-{suffix}",
            TitleKey = $"product.page-{suffix}.title",
            Regions = [new ProductUiRegion { RegionId = "content", Widgets = [] }]
        }));
        MarkDirty();
    }

    private void AddWidget()
    {
        var page = SelectedUiPage;
        if (page is null) return;
        var region = page.Regions.FirstOrDefault();
        if (region is null) return;
        region.Widgets.Add(new UiWidgetEditorViewModel(new ProductUiWidget
        {
            WidgetId = $"widget-{region.Widgets.Count + 1}",
            WidgetType = "status-indicator",
            Binding = new ProductUiBinding { BindingKind = "public-status", SourceId = "product", FieldId = "status" },
            Access = "read"
        }));
        MarkDirty();
    }

    private void MarkDirty()
    {
        IsDirty = true;
        RaisePropertyChanged(nameof(Instances));
    }

    private bool CanOpen() => !string.IsNullOrWhiteSpace(ProductId) && !string.IsNullOrWhiteSpace(ProductVersion);
    private bool CanAnalyzeOrSave() => _opened is not null && !IsReadOnly;
    private bool CanSave() => CanAnalyzeOrSave() && IsDirty;

    private void RefreshCommands()
    {
        OpenCommand.RaiseCanExecuteChanged();
        ValidateCommand.RaiseCanExecuteChanged();
        ResolveCommand.RaiseCanExecuteChanged();
        SaveCommand.RaiseCanExecuteChanged();
        AddComponentCommand.RaiseCanExecuteChanged();
        RemoveComponentCommand.RaiseCanExecuteChanged();
        AddRelationCommand.RaiseCanExecuteChanged();
        RemoveRelationCommand.RaiseCanExecuteChanged();
        AddUiPageCommand.RaiseCanExecuteChanged();
        AddWidgetCommand.RaiseCanExecuteChanged();
    }

    private static ProductParameterValue Placeholder(string valueType, int ordinal) => valueType switch
    {
        "boolean" => new ProductParameterValue { Kind = "boolean", BooleanValue = false },
        "integer" => new ProductParameterValue { Kind = "integer", IntegerValue = 0 },
        "number" => new ProductParameterValue { Kind = "number", NumberValue = "0" },
        "string" => new ProductParameterValue { Kind = "string", StringValue = string.Empty },
        "enum" => new ProductParameterValue { Kind = "enum", EnumValue = $"unset.{ordinal}" },
        "resource-reference" => new ProductParameterValue { Kind = "resource-reference", ResourceReference = new ExactContentReference { ResourceId = $"resource.unset.{ordinal}", ContentDigest = "sha256:" + new string('0', 64) } },
        "secret-reference" => new ProductParameterValue { Kind = "secret-reference", SecretSlot = $"secret.unset.{ordinal}" },
        _ => throw new InvalidDataException($"Unknown required Product Parameter value_type '{valueType}'.")
    };

    private static bool IsCatalogMismatch(QiVision.Pep.Contracts.Errors.PepError? error) =>
        error is { Code: "PEP.RESOLVER.INPUT_INTEGRITY" } ||
        string.Equals(error?.RuleId, "catalog_snapshot_mismatch", StringComparison.Ordinal);

    private sealed record ComponentReadOutcome(
        IReadOnlyList<ComponentCatalogItemViewModel> Items,
        GatewayResult<ProductComponentPage>? Failure);
}
