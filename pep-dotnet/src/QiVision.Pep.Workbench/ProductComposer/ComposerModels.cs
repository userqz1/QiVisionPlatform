using System.Collections.ObjectModel;
using System.IO;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.ProductComposition;
using QiVision.Pep.Workbench.Mvvm;

namespace QiVision.Pep.Workbench.ProductComposer;

public sealed class ComponentCatalogItemViewModel
{
    public ComponentCatalogItemViewModel(ProductComponentReadBundle bundle)
    {
        Bundle = bundle ?? throw new ArgumentNullException(nameof(bundle));
        Manifest = ProductCompositionContractParser.ParseComponentManifest(bundle.Manifest.Bytes.Span);
        ParameterSchema = ProductCompositionContractParser.ParseParameterSchema(bundle.ParameterSchema.Bytes.Span);
        EditorHints = bundle.EditorHints is null
            ? null
            : ProductCompositionContractParser.ParseEditorHints(bundle.EditorHints.Bytes.Span);
    }

    public ProductComponentReadBundle Bundle { get; }
    public ProductComponentManifest Manifest { get; }
    public ProductParameterSchema ParameterSchema { get; }
    public EditorHints? EditorHints { get; }
    public string ComponentId => Manifest.ComponentId;
    public string Version => Manifest.Version;
    public string Kind => Manifest.ComponentKind;
    public string Owner => Manifest.Owner;
    public string Summary => $"{ComponentId}@{Version} · {Kind}";
}

public sealed class ComponentInstanceEditorViewModel : ObservableObject
{
    private readonly Action _changed;
    private string _instanceId;

    public ComponentInstanceEditorViewModel(
        ProductComponentInstance instance,
        ComponentCatalogItemViewModel component,
        Action changed)
    {
        Source = instance;
        Component = component;
        _changed = changed;
        _instanceId = instance.InstanceId;

        var assignments = instance.ParameterValues.ToDictionary(item => item.ParameterId, StringComparer.Ordinal);
        var hintMap = (component.EditorHints?.Groups ?? [])
            .SelectMany(group => group.Parameters.Select(hint => (group, hint)))
            .ToDictionary(item => item.hint.ParameterId, StringComparer.Ordinal);

        for (var index = 0; index < component.ParameterSchema.Parameters.Count; index++)
        {
            var definition = component.ParameterSchema.Parameters[index];
            if (!assignments.TryGetValue(definition.ParameterId, out var assignment))
            {
                if (definition.DefaultValue is null)
                {
                    throw new InvalidDataException($"Instance '{instance.InstanceId}' is missing required parameter '{definition.ParameterId}'.");
                }
                assignment = new ProductParameterAssignment { ParameterId = definition.ParameterId, Value = definition.DefaultValue };
            }

            hintMap.TryGetValue(definition.ParameterId, out var hinted);
            Parameters.Add(ParameterEditorViewModel.Create(
                definition,
                assignment.Value,
                hinted.group,
                hinted.hint,
                index,
                changed));
        }
    }

    public ProductComponentInstance Source { get; }
    public ComponentCatalogItemViewModel Component { get; }
    public ObservableCollection<ParameterEditorViewModel> Parameters { get; } = [];
    public string ComponentId => Component.ComponentId;
    public string Version => Component.Version;
    public string Summary => $"{InstanceId} → {ComponentId}@{Version}";

    public string InstanceId
    {
        get => _instanceId;
        set
        {
            if (SetProperty(ref _instanceId, value))
            {
                RaisePropertyChanged(nameof(Summary));
                _changed();
            }
        }
    }

    public ProductComponentInstance ToContract() => new()
    {
        InstanceId = InstanceId,
        ComponentId = Component.ComponentId,
        Version = Component.Version,
        ManifestDigest = Component.Bundle.Manifest.Identity.Digest.Tagged,
        ParameterSchemaDigest = Component.Bundle.ParameterSchema.Identity.Digest.Tagged,
        ParameterValues = Parameters.OrderBy(item => item.ParameterId, StringComparer.Ordinal).Select(item => item.ToAssignment()).ToArray()
    };
}

public sealed class RelationEditorViewModel : ObservableObject
{
    private readonly Action _changed;
    private string _sourceInstanceId;
    private string _targetInstanceId;
    private string _relationKind;

    public RelationEditorViewModel(ProductComponentRelation relation, Action changed)
    {
        _changed = changed;
        _sourceInstanceId = relation.SourceInstanceId;
        _targetInstanceId = relation.TargetInstanceId;
        _relationKind = relation.RelationKind;
    }

    public string SourceInstanceId { get => _sourceInstanceId; set => Change(ref _sourceInstanceId, value); }
    public string TargetInstanceId { get => _targetInstanceId; set => Change(ref _targetInstanceId, value); }
    public string RelationKind { get => _relationKind; set => Change(ref _relationKind, value); }
    public string Summary => $"{SourceInstanceId} —{RelationKind}→ {TargetInstanceId}";
    public ProductComponentRelation ToContract() => new()
    {
        SourceInstanceId = SourceInstanceId,
        TargetInstanceId = TargetInstanceId,
        RelationKind = RelationKind
    };

    private void Change(ref string field, string value)
    {
        if (!SetProperty(ref field, value)) return;
        RaisePropertyChanged(nameof(Summary));
        _changed();
    }
}

public sealed class UiWidgetEditorViewModel : ObservableObject
{
    private readonly Action _changed;
    private string _widgetId;
    private string _widgetType;
    private string _bindingKind;
    private string _sourceId;
    private string _fieldId;
    private string _access;

    public UiWidgetEditorViewModel(ProductUiWidget widget, Action changed)
    {
        _changed = changed;
        _widgetId = widget.WidgetId;
        _widgetType = widget.WidgetType;
        _bindingKind = widget.Binding.BindingKind;
        _sourceId = widget.Binding.SourceId;
        _fieldId = widget.Binding.FieldId;
        _access = widget.Access;
    }

    public string WidgetId { get => _widgetId; set => Change(ref _widgetId, value); }
    public string WidgetType { get => _widgetType; set => Change(ref _widgetType, value); }
    public string BindingKind { get => _bindingKind; set => Change(ref _bindingKind, value); }
    public string SourceId { get => _sourceId; set => Change(ref _sourceId, value); }
    public string FieldId { get => _fieldId; set => Change(ref _fieldId, value); }
    public string Access { get => _access; set => Change(ref _access, value); }
    public string Summary => $"{WidgetId} · {WidgetType} · {BindingKind}:{SourceId}.{FieldId}";
    public ProductUiWidget ToContract() => new()
    {
        WidgetId = WidgetId,
        WidgetType = WidgetType,
        Binding = new ProductUiBinding { BindingKind = BindingKind, SourceId = SourceId, FieldId = FieldId },
        Access = Access
    };

    private void Change(ref string field, string value)
    {
        if (!SetProperty(ref field, value)) return;
        RaisePropertyChanged(nameof(Summary));
        _changed();
    }
}

public sealed class UiRegionEditorViewModel : ObservableObject
{
    private readonly Action _changed;
    private string _regionId;

    public UiRegionEditorViewModel(ProductUiRegion region, Action changed)
    {
        _changed = changed;
        _regionId = region.RegionId;
        Widgets = new ObservableCollection<UiWidgetEditorViewModel>(
            region.Widgets.Select(widget => new UiWidgetEditorViewModel(widget, changed)));
    }

    public string RegionId { get => _regionId; set => Change(ref _regionId, value); }
    public ObservableCollection<UiWidgetEditorViewModel> Widgets { get; }
    public ProductUiRegion ToContract() => new() { RegionId = RegionId, Widgets = Widgets.Select(item => item.ToContract()).ToArray() };

    private void Change(ref string field, string value)
    {
        if (!SetProperty(ref field, value)) return;
        _changed();
    }
}

public sealed class UiPageEditorViewModel : ObservableObject
{
    private readonly Action _changed;
    private string _pageId;
    private string _titleKey;

    public UiPageEditorViewModel(ProductUiPage page, Action changed)
    {
        _changed = changed;
        _pageId = page.PageId;
        _titleKey = page.TitleKey;
        Regions = new ObservableCollection<UiRegionEditorViewModel>(
            page.Regions.Select(region => new UiRegionEditorViewModel(region, changed)));
    }

    public string PageId { get => _pageId; set => Change(ref _pageId, value); }
    public string TitleKey { get => _titleKey; set => Change(ref _titleKey, value); }
    public ObservableCollection<UiRegionEditorViewModel> Regions { get; }
    public string Summary => $"{PageId} · {TitleKey} · {Regions.Sum(region => region.Widgets.Count)} widgets";
    public ProductUiPage ToContract() => new() { PageId = PageId, TitleKey = TitleKey, Regions = Regions.Select(item => item.ToContract()).ToArray() };

    public void NotifyStructureChanged()
    {
        RaisePropertyChanged(nameof(Summary));
        _changed();
    }

    private void Change(ref string field, string value)
    {
        if (!SetProperty(ref field, value)) return;
        RaisePropertyChanged(nameof(Summary));
        _changed();
    }
}
