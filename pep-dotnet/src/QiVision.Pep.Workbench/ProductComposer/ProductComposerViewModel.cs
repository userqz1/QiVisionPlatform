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
    private IReadOnlyList<ComponentCatalogItemViewModel> _catalogComponents = [];
    private OpenedProductAssembly? _opened;
    private ComponentCatalogItemViewModel? _selectedCatalogComponent;
    private ExactAssetChoiceViewModel? _selectedCompositionAsset;
    private ExactAssetChoiceViewModel? _selectedUiCompositionAsset;
    private ComponentInstanceEditorViewModel? _selectedInstance;
    private RelationEditorViewModel? _selectedRelation;
    private UiPageEditorViewModel? _selectedUiPage;
    private UiRegionEditorViewModel? _selectedUiRegion;
    private UiWidgetEditorViewModel? _selectedUiWidget;
    private bool _isDirty;
    private bool _isReadOnly;
    private bool _isSnapshotStale;
    private string _newRelationSource = string.Empty;
    private string _newRelationTarget = string.Empty;
    private string _newRelationKind = "requires";
    private string _shellTemplateId = string.Empty;
    private string _shellTemplateVersion = string.Empty;
    private string _shellTemplateDigest = string.Empty;
    private string _creationCompositionId = string.Empty;
    private string _creationCompositionVersion = string.Empty;
    private string _creationCompositionDigest = string.Empty;
    private string _creationUiCompositionId = string.Empty;
    private string _creationUiCompositionVersion = string.Empty;
    private string _creationUiCompositionDigest = string.Empty;

    public ProductComposerViewModel(IWorkbenchGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
        OpenCommand = new AsyncRelayCommand(dispatcher, OpenAsync, CanOpen);
        CreateAssemblyCommand = new AsyncRelayCommand(dispatcher, CreateAssemblyAsync, () => CanCreateAssembly);
        RefreshCatalogCommand = new AsyncRelayCommand(dispatcher, RefreshCatalogAsync);
        ValidateCommand = new AsyncRelayCommand(dispatcher, ValidateAsync, CanAnalyzeOrSave);
        ResolveCommand = new AsyncRelayCommand(dispatcher, ResolveAsync, CanAnalyzeOrSave);
        SaveCommand = new AsyncRelayCommand(dispatcher, SaveAsync, CanSave);
        AddComponentCommand = new RelayCommand(_ => AddComponent(), _ => _opened is not null && SelectedCatalogComponent is not null && !IsReadOnly);
        RemoveComponentCommand = new RelayCommand(_ => RemoveComponent(), _ => SelectedInstance is not null && !IsReadOnly);
        AddRelationCommand = new RelayCommand(_ => AddRelation(), _ => CanAddRelation());
        RemoveRelationCommand = new RelayCommand(_ => RemoveRelation(), _ => SelectedRelation is not null && !IsReadOnly);
        AddUiPageCommand = new RelayCommand(_ => AddUiPage(), _ => _opened is not null && !IsReadOnly);
        RemoveUiPageCommand = new RelayCommand(_ => RemoveUiPage(), _ => SelectedUiPage is not null && !IsReadOnly);
        AddRegionCommand = new RelayCommand(_ => AddRegion(), _ => SelectedUiPage is not null && !IsReadOnly);
        RemoveRegionCommand = new RelayCommand(_ => RemoveRegion(), _ => SelectedUiPage is not null && SelectedUiRegion is not null && !IsReadOnly);
        AddWidgetCommand = new RelayCommand(_ => AddWidget(), _ => SelectedUiPage is not null && SelectedUiRegion is not null && !IsReadOnly);
        RemoveWidgetCommand = new RelayCommand(_ => RemoveWidget(), _ => SelectedUiPage is not null && SelectedUiRegion is not null && SelectedUiWidget is not null && !IsReadOnly);
    }

    public override string Title => "Product Composer";
    public override string NavigationGlyph => "▦";
    public override string Subtitle => "组件、参数、依赖与封闭 Product UI · 权威校验/求解来自 Application";

    public ObservableCollection<ComponentCatalogItemViewModel> AvailableComponents { get; } = [];
    public ObservableCollection<ExactAssetChoiceViewModel> AvailableCompositionAssets { get; } = [];
    public ObservableCollection<ExactAssetChoiceViewModel> AvailableUiCompositionAssets { get; } = [];
    public ObservableCollection<ComponentInstanceEditorViewModel> Instances { get; } = [];
    public ObservableCollection<RelationEditorViewModel> Relations { get; } = [];
    public ObservableCollection<UiPageEditorViewModel> UiPages { get; } = [];
    public ObservableCollection<UiErrorLine> Findings { get; } = [];
    public ObservableCollection<string> ConflictSet { get; } = [];

    public AsyncRelayCommand OpenCommand { get; }
    public AsyncRelayCommand CreateAssemblyCommand { get; }
    public AsyncRelayCommand RefreshCatalogCommand { get; }
    public AsyncRelayCommand ValidateCommand { get; }
    public AsyncRelayCommand ResolveCommand { get; }
    public AsyncRelayCommand SaveCommand { get; }
    public RelayCommand AddComponentCommand { get; }
    public RelayCommand RemoveComponentCommand { get; }
    public RelayCommand AddRelationCommand { get; }
    public RelayCommand RemoveRelationCommand { get; }
    public RelayCommand AddUiPageCommand { get; }
    public RelayCommand RemoveUiPageCommand { get; }
    public RelayCommand AddRegionCommand { get; }
    public RelayCommand RemoveRegionCommand { get; }
    public RelayCommand AddWidgetCommand { get; }
    public RelayCommand RemoveWidgetCommand { get; }

    public string ProductId
    {
        get => _productId;
        set
        {
            if (!SetProperty(ref _productId, value)) return;
            RaisePropertyChanged(nameof(CanOpenAssembly));
            RaisePropertyChanged(nameof(CanCreateAssembly));
            RefreshCommands();
        }
    }

    public string ProductVersion
    {
        get => _productVersion;
        set
        {
            if (!SetProperty(ref _productVersion, value)) return;
            RaisePropertyChanged(nameof(CanOpenAssembly));
            RaisePropertyChanged(nameof(CanCreateAssembly));
            RefreshCommands();
        }
    }
    public string Filter
    {
        get => _filter;
        set
        {
            if (!SetProperty(ref _filter, value)) return;
            ApplyComponentFilter();
        }
    }
    public string CatalogSnapshotId => _catalogSnapshotId;
    public string AssemblyRevision => _opened?.AssemblyRevision.Tagged ?? string.Empty;
    public bool HasAssembly => _opened is not null;
    public bool CanOpenAssembly => CanOpen();
    public bool CanCreateAssembly => _opened is null && CanOpen() &&
        !string.IsNullOrWhiteSpace(CreationCompositionId) &&
        !string.IsNullOrWhiteSpace(CreationCompositionVersion) &&
        !string.IsNullOrWhiteSpace(CreationCompositionDigest) &&
        !string.IsNullOrWhiteSpace(CreationUiCompositionId) &&
        !string.IsNullOrWhiteSpace(CreationUiCompositionVersion) &&
        !string.IsNullOrWhiteSpace(CreationUiCompositionDigest);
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

    public ExactAssetChoiceViewModel? SelectedCompositionAsset
    {
        get => _selectedCompositionAsset;
        set
        {
            if (!SetProperty(ref _selectedCompositionAsset, value) || value is null) return;
            CreationCompositionId = value.Identity.Id;
            CreationCompositionVersion = value.Identity.Version;
            CreationCompositionDigest = value.Identity.Digest.Tagged;
        }
    }

    public ExactAssetChoiceViewModel? SelectedUiCompositionAsset
    {
        get => _selectedUiCompositionAsset;
        set
        {
            if (!SetProperty(ref _selectedUiCompositionAsset, value) || value is null) return;
            CreationUiCompositionId = value.Identity.Id;
            CreationUiCompositionVersion = value.Identity.Version;
            CreationUiCompositionDigest = value.Identity.Digest.Tagged;
        }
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
        set
        {
            if (!SetProperty(ref _selectedUiPage, value)) return;
            SelectedUiRegion = value?.Regions.FirstOrDefault();
            RemoveUiPageCommand.RaiseCanExecuteChanged();
            AddRegionCommand.RaiseCanExecuteChanged();
            RefreshWidgetCommands();
        }
    }

    public UiRegionEditorViewModel? SelectedUiRegion
    {
        get => _selectedUiRegion;
        set
        {
            if (!SetProperty(ref _selectedUiRegion, value)) return;
            SelectedUiWidget = value?.Widgets.FirstOrDefault();
            RefreshWidgetCommands();
        }
    }

    public UiWidgetEditorViewModel? SelectedUiWidget
    {
        get => _selectedUiWidget;
        set
        {
            if (SetProperty(ref _selectedUiWidget, value)) RefreshWidgetCommands();
        }
    }

    public string ShellTemplateId { get => _shellTemplateId; set => SetUiField(ref _shellTemplateId, value); }
    public string ShellTemplateVersion { get => _shellTemplateVersion; set => SetUiField(ref _shellTemplateVersion, value); }
    public string ShellTemplateDigest { get => _shellTemplateDigest; set => SetUiField(ref _shellTemplateDigest, value); }
    public string CreationCompositionId { get => _creationCompositionId; set => SetCreationField(ref _creationCompositionId, value); }
    public string CreationCompositionVersion { get => _creationCompositionVersion; set => SetCreationField(ref _creationCompositionVersion, value); }
    public string CreationCompositionDigest { get => _creationCompositionDigest; set => SetCreationField(ref _creationCompositionDigest, value); }
    public string CreationUiCompositionId { get => _creationUiCompositionId; set => SetCreationField(ref _creationUiCompositionId, value); }
    public string CreationUiCompositionVersion { get => _creationUiCompositionVersion; set => SetCreationField(ref _creationUiCompositionVersion, value); }
    public string CreationUiCompositionDigest { get => _creationUiCompositionDigest; set => SetCreationField(ref _creationUiCompositionDigest, value); }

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

        var canReuseCatalog = string.Equals(_catalogSnapshotId, snapshot.Value.SnapshotId, StringComparison.Ordinal) &&
                              _catalogComponents.Count > 0;
        if (!canReuseCatalog)
        {
            var componentRead = await ReadAllComponentsAsync(
                snapshot.Value.SnapshotId,
                filter: null,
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
                _catalogComponents = components;
                IsSnapshotStale = false;
                ApplyComponentFilter();
                RaisePropertyChanged(nameof(CatalogSnapshotId));
            });
        }

        var compositionRead = await ReadAllAssetIdentitiesAsync(
            ProductCatalogAssetKinds.ProductComposition,
            cancellationToken).ConfigureAwait(false);
        if (compositionRead.Failure is not null)
        {
            return StatusFor(compositionRead.Failure).With(isReadOnly: IsReadOnly);
        }
        var uiCompositionRead = await ReadAllAssetIdentitiesAsync(
            ProductCatalogAssetKinds.ProductUiComposition,
            cancellationToken).ConfigureAwait(false);
        if (uiCompositionRead.Failure is not null)
        {
            return StatusFor(uiCompositionRead.Failure).With(isReadOnly: IsReadOnly);
        }
        Publish(() => ApplyCreationAssetChoices(compositionRead.Items, uiCompositionRead.Items));

        if (!CanOpen())
        {
            return new SurfaceStatus(
                WorkbenchSurfaceState.Ready,
                headline: $"Catalog Snapshot 已加载：{_catalogComponents.Count} 个 Product Component",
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

    private async Task CreateAssemblyAsync(CancellationToken cancellationToken)
    {
        if (!CanCreateAssembly) return;
        var definitionResult = await Gateway.OpenDefinitionAsync(ProductId, ProductVersion, cancellationToken).ConfigureAwait(false);
        if (!definitionResult.IsCompleted || definitionResult.Value is null)
        {
            ApplyRejected(definitionResult);
            return;
        }

        ExactAssetReference compositionReference;
        ExactAssetReference uiCompositionReference;
        ProductDefinitionV02MigrationResult migration;
        try
        {
            compositionReference = CreationReference(
                CreationCompositionId,
                CreationCompositionVersion,
                CreationCompositionDigest,
                "Product Composition");
            uiCompositionReference = CreationReference(
                CreationUiCompositionId,
                CreationUiCompositionVersion,
                CreationUiCompositionDigest,
                "Product UI Composition");
            var source = ProductDefinitionParser.Parse(definitionResult.Value.SourceBytes.Span);
            migration = ProductDefinitionV02Migration.Migrate(source, compositionReference, uiCompositionReference);
        }
        catch (Exception exception) when (exception is InvalidDataException or PepCanonicalizationException or ArgumentException)
        {
            Publish(() => Status = new SurfaceStatus(
                WorkbenchSurfaceState.ValidationError,
                headline: "Product Definition 无法迁移为可组装的 v0.2",
                detail: exception.Message));
            return;
        }

        var migratedDefinition = new OpenedDefinition(
            new DefinitionSummary(
                migration.Definition.Identity.ProductId,
                migration.Definition.Identity.ProductVersion,
                migration.Definition.Identity.DisplayName,
                migration.SemanticDigest,
                migration.SourceRevision),
            migration.CanonicalSourceBytes,
            new CanonicalDocument(
                ProjectionVersions.DefinitionSemanticV2,
                migration.SemanticDigest,
                migration.CanonicalSourceBytes));

        var compositionResult = await Gateway.GetAssetAsync(
            ExactIdentity(ProductCatalogAssetKinds.ProductComposition, compositionReference), cancellationToken).ConfigureAwait(false);
        if (!compositionResult.IsCompleted || compositionResult.Value is null)
        {
            ApplyRejected(compositionResult);
            return;
        }
        var uiResult = await Gateway.GetAssetAsync(
            ExactIdentity(ProductCatalogAssetKinds.ProductUiComposition, uiCompositionReference), cancellationToken).ConfigureAwait(false);
        if (!uiResult.IsCompleted || uiResult.Value is null)
        {
            ApplyRejected(uiResult);
            return;
        }

        var bundle = new ProductAssemblyRevisionBundle(
            migratedDefinition,
            compositionResult.Value,
            uiResult.Value,
            editorHints: null,
            actor: "pep-workbench",
            savedUtc: DateTimeOffset.UtcNow);
        var identity = new ProductAssemblyIdentity(ProductId, ProductVersion);
        var save = await Gateway.SaveProductAssemblyAsync(
            identity,
            bundle,
            new Sha256Digest(new string('0', 64)),
            $"wb-product-assembly-create-{ProductId}-{ProductVersion}",
            cancellationToken).ConfigureAwait(false);
        if (!save.IsCompleted)
        {
            // A concurrent creator may have committed the same identity. Open is the authority for
            // convergence; no client-side comparison or repository rule is reproduced here.
            var concurrent = await Gateway.OpenProductAssemblyAsync(identity, cancellationToken).ConfigureAwait(false);
            if (!concurrent.IsCompleted || concurrent.Value is null)
            {
                ApplyRejected(save);
                return;
            }
        }

        await LoadAsync(cancellationToken).ConfigureAwait(false);
    }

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

    private async Task<AssetIdentityReadOutcome> ReadAllAssetIdentitiesAsync(
        string kind,
        CancellationToken cancellationToken)
    {
        var result = new List<AssetIdentity>();
        string? cursor = null;
        do
        {
            var page = await Gateway.ListAssetsAsync(
                kind,
                versionRange: null,
                cursor,
                cancellationToken).ConfigureAwait(false);
            if (!page.IsCompleted || page.Value is null)
            {
                return new AssetIdentityReadOutcome([], page);
            }
            result.AddRange(page.Value.Items);
            cursor = page.Value.NextCursor;
        }
        while (cursor is not null);

        return new AssetIdentityReadOutcome(
            result.OrderBy(item => item.Id, StringComparer.Ordinal)
                .ThenBy(item => item.Version, StringComparer.Ordinal)
                .ThenBy(item => item.Digest.Tagged, StringComparer.Ordinal)
                .ToArray(),
            null);
    }

    private void ApplyCreationAssetChoices(
        IReadOnlyList<AssetIdentity> compositionAssets,
        IReadOnlyList<AssetIdentity> uiCompositionAssets)
    {
        ReplaceChoices(AvailableCompositionAssets, compositionAssets);
        ReplaceChoices(AvailableUiCompositionAssets, uiCompositionAssets);
        SelectedCompositionAsset = MatchChoice(
            AvailableCompositionAssets,
            CreationCompositionId,
            CreationCompositionVersion,
            CreationCompositionDigest);
        SelectedUiCompositionAsset = MatchChoice(
            AvailableUiCompositionAssets,
            CreationUiCompositionId,
            CreationUiCompositionVersion,
            CreationUiCompositionDigest);

        // One exact immutable identity is unambiguous. Multiple identities are never interpreted
        // as an implicit "current" selection; the user must choose one explicitly in the UI.
        if (SelectedCompositionAsset is null && AvailableCompositionAssets.Count == 1)
        {
            SelectedCompositionAsset = AvailableCompositionAssets[0];
        }
        if (SelectedUiCompositionAsset is null && AvailableUiCompositionAssets.Count == 1)
        {
            SelectedUiCompositionAsset = AvailableUiCompositionAssets[0];
        }

        static void ReplaceChoices(
            ObservableCollection<ExactAssetChoiceViewModel> target,
            IReadOnlyList<AssetIdentity> source)
        {
            target.Clear();
            foreach (var identity in source) target.Add(new ExactAssetChoiceViewModel(identity));
        }

        static ExactAssetChoiceViewModel? MatchChoice(
            IEnumerable<ExactAssetChoiceViewModel> choices,
            string id,
            string version,
            string digest) => choices.SingleOrDefault(choice =>
                string.Equals(choice.Identity.Id, id, StringComparison.Ordinal) &&
                string.Equals(choice.Identity.Version, version, StringComparison.Ordinal) &&
                string.Equals(choice.Identity.Digest.Tagged, digest, StringComparison.Ordinal));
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
            var component = _catalogComponents.SingleOrDefault(item =>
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
        foreach (var relation in composition.Relations) Relations.Add(new RelationEditorViewModel(relation, MarkDirty));
        _shellTemplateId = ui.ShellTemplate.AssetId;
        _shellTemplateVersion = ui.ShellTemplate.Version;
        _shellTemplateDigest = ui.ShellTemplate.ContentDigest;
        _creationCompositionId = opened.Bundle.Composition.Identity.Id;
        _creationCompositionVersion = opened.Bundle.Composition.Identity.Version;
        _creationCompositionDigest = opened.Bundle.Composition.Identity.Digest.Tagged;
        _creationUiCompositionId = opened.Bundle.UiComposition.Identity.Id;
        _creationUiCompositionVersion = opened.Bundle.UiComposition.Identity.Version;
        _creationUiCompositionDigest = opened.Bundle.UiComposition.Identity.Digest.Tagged;
        UiPages.Clear();
        foreach (var page in ui.Pages) UiPages.Add(new UiPageEditorViewModel(page, MarkDirty));
        SelectedUiPage = UiPages.FirstOrDefault();
        IsDirty = false;
        IsSnapshotStale = false;
        RaisePropertyChanged(nameof(ProductId));
        RaisePropertyChanged(nameof(ProductVersion));
        RaisePropertyChanged(nameof(AssemblyRevision));
        RaisePropertyChanged(nameof(HasAssembly));
        RaisePropertyChanged(nameof(CanOpenAssembly));
        RaisePropertyChanged(nameof(CanCreateAssembly));
        RaisePropertyChanged(nameof(ShellTemplateId));
        RaisePropertyChanged(nameof(ShellTemplateVersion));
        RaisePropertyChanged(nameof(ShellTemplateDigest));
        RaisePropertyChanged(nameof(CreationCompositionId));
        RaisePropertyChanged(nameof(CreationCompositionVersion));
        RaisePropertyChanged(nameof(CreationCompositionDigest));
        RaisePropertyChanged(nameof(CreationUiCompositionId));
        RaisePropertyChanged(nameof(CreationUiCompositionVersion));
        RaisePropertyChanged(nameof(CreationUiCompositionDigest));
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
                ShellTemplate = new ExactAssetReference
                {
                    AssetId = ShellTemplateId,
                    Version = ShellTemplateVersion,
                    ContentDigest = ShellTemplateDigest
                },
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
        }, MarkDirty));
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
        var pageId = NextId("page", UiPages.Select(item => item.PageId));
        var page = new UiPageEditorViewModel(new ProductUiPage
        {
            PageId = pageId,
            TitleKey = $"product.{pageId}.title",
            Regions = [new ProductUiRegion { RegionId = "content", Widgets = [] }]
        }, MarkDirty);
        UiPages.Add(page);
        SelectedUiPage = page;
        MarkDirty();
    }

    private void RemoveUiPage()
    {
        if (SelectedUiPage is null) return;
        UiPages.Remove(SelectedUiPage);
        SelectedUiPage = UiPages.FirstOrDefault();
        MarkDirty();
    }

    private void AddRegion()
    {
        var page = SelectedUiPage;
        if (page is null) return;
        var regionId = NextId("region", page.Regions.Select(item => item.RegionId));
        var region = new UiRegionEditorViewModel(
            new ProductUiRegion { RegionId = regionId, Widgets = [] }, MarkDirty);
        page.Regions.Add(region);
        SelectedUiRegion = region;
        page.NotifyStructureChanged();
    }

    private void RemoveRegion()
    {
        var page = SelectedUiPage;
        var region = SelectedUiRegion;
        if (page is null || region is null) return;
        page.Regions.Remove(region);
        SelectedUiRegion = page.Regions.FirstOrDefault();
        page.NotifyStructureChanged();
    }

    private void AddWidget()
    {
        var page = SelectedUiPage;
        var region = SelectedUiRegion;
        if (page is null || region is null) return;
        var widgetId = NextId("widget", region.Widgets.Select(item => item.WidgetId));
        var widget = new UiWidgetEditorViewModel(new ProductUiWidget
        {
            WidgetId = widgetId,
            WidgetType = "status-indicator",
            Binding = new ProductUiBinding { BindingKind = "public-status", SourceId = "product", FieldId = "status" },
            Access = "read"
        }, MarkDirty);
        region.Widgets.Add(widget);
        SelectedUiWidget = widget;
        page.NotifyStructureChanged();
    }

    private void RemoveWidget()
    {
        var page = SelectedUiPage;
        var region = SelectedUiRegion;
        var widget = SelectedUiWidget;
        if (page is null || region is null || widget is null) return;
        region.Widgets.Remove(widget);
        SelectedUiWidget = region.Widgets.FirstOrDefault();
        page.NotifyStructureChanged();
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
        CreateAssemblyCommand.RaiseCanExecuteChanged();
        ValidateCommand.RaiseCanExecuteChanged();
        ResolveCommand.RaiseCanExecuteChanged();
        SaveCommand.RaiseCanExecuteChanged();
        AddComponentCommand.RaiseCanExecuteChanged();
        RemoveComponentCommand.RaiseCanExecuteChanged();
        AddRelationCommand.RaiseCanExecuteChanged();
        RemoveRelationCommand.RaiseCanExecuteChanged();
        AddUiPageCommand.RaiseCanExecuteChanged();
        RemoveUiPageCommand.RaiseCanExecuteChanged();
        AddRegionCommand.RaiseCanExecuteChanged();
        RemoveRegionCommand.RaiseCanExecuteChanged();
        AddWidgetCommand.RaiseCanExecuteChanged();
        RemoveWidgetCommand.RaiseCanExecuteChanged();
    }

    private void RefreshWidgetCommands()
    {
        RemoveUiPageCommand.RaiseCanExecuteChanged();
        AddRegionCommand.RaiseCanExecuteChanged();
        RemoveRegionCommand.RaiseCanExecuteChanged();
        AddWidgetCommand.RaiseCanExecuteChanged();
        RemoveWidgetCommand.RaiseCanExecuteChanged();
    }

    private void SetUiField(ref string field, string value)
    {
        if (!SetProperty(ref field, value)) return;
        MarkDirty();
    }

    private void SetCreationField(ref string field, string value)
    {
        if (!SetProperty(ref field, value)) return;
        RaisePropertyChanged(nameof(CanCreateAssembly));
        CreateAssemblyCommand.RaiseCanExecuteChanged();
    }

    private static ExactAssetReference CreationReference(string id, string version, string digest, string name)
    {
        try
        {
            return new ExactAssetReference
            {
                AssetId = id,
                Version = version,
                ContentDigest = new Sha256Digest(digest).Tagged
            };
        }
        catch (Exception exception) when (exception is ArgumentException or PepCanonicalizationException)
        {
            throw new InvalidDataException($"{name} exact reference is invalid.", exception);
        }
    }

    private void ApplyComponentFilter()
    {
        var filter = Filter.Trim();
        var filtered = _catalogComponents.Where(item =>
            filter.Length == 0 ||
            item.ComponentId.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            item.Kind.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            item.Owner.Contains(filter, StringComparison.OrdinalIgnoreCase));
        AvailableComponents.Clear();
        foreach (var component in filtered) AvailableComponents.Add(component);
    }

    private static AssetIdentity ExactIdentity(string kind, ExactAssetReference reference) =>
        new(kind, reference.AssetId, reference.Version, new Sha256Digest(reference.ContentDigest));

    private static string NextId(string stem, IEnumerable<string> existing)
    {
        var occupied = existing.ToHashSet(StringComparer.Ordinal);
        for (var suffix = 1; ; suffix++)
        {
            var candidate = $"{stem}-{suffix}";
            if (!occupied.Contains(candidate)) return candidate;
        }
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

    private sealed record AssetIdentityReadOutcome(
        IReadOnlyList<AssetIdentity> Items,
        GatewayResult<Page<AssetIdentity>>? Failure);
}

public sealed record ExactAssetChoiceViewModel(AssetIdentity Identity)
{
    public string DisplayText => $"{Identity.Id}@{Identity.Version} · {Identity.Digest.Tagged}";
}
