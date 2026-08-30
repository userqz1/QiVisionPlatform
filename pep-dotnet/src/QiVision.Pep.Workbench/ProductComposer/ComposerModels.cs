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

public sealed class RelationEditorViewModel(ProductComponentRelation relation)
{
    public string SourceInstanceId { get; set; } = relation.SourceInstanceId;
    public string TargetInstanceId { get; set; } = relation.TargetInstanceId;
    public string RelationKind { get; set; } = relation.RelationKind;
    public string Summary => $"{SourceInstanceId} —{RelationKind}→ {TargetInstanceId}";
    public ProductComponentRelation ToContract() => new()
    {
        SourceInstanceId = SourceInstanceId,
        TargetInstanceId = TargetInstanceId,
        RelationKind = RelationKind
    };
}

public sealed class UiWidgetEditorViewModel(ProductUiWidget widget)
{
    public string WidgetId { get; set; } = widget.WidgetId;
    public string WidgetType { get; set; } = widget.WidgetType;
    public string BindingKind { get; set; } = widget.Binding.BindingKind;
    public string SourceId { get; set; } = widget.Binding.SourceId;
    public string FieldId { get; set; } = widget.Binding.FieldId;
    public string Access { get; set; } = widget.Access;
    public string Summary => $"{WidgetId} · {WidgetType} · {BindingKind}:{SourceId}.{FieldId}";
    public ProductUiWidget ToContract() => new()
    {
        WidgetId = WidgetId,
        WidgetType = WidgetType,
        Binding = new ProductUiBinding { BindingKind = BindingKind, SourceId = SourceId, FieldId = FieldId },
        Access = Access
    };
}

public sealed class UiRegionEditorViewModel(ProductUiRegion region)
{
    public string RegionId { get; set; } = region.RegionId;
    public ObservableCollection<UiWidgetEditorViewModel> Widgets { get; } = new(region.Widgets.Select(widget => new UiWidgetEditorViewModel(widget)));
    public ProductUiRegion ToContract() => new() { RegionId = RegionId, Widgets = Widgets.Select(item => item.ToContract()).ToArray() };
}

public sealed class UiPageEditorViewModel(ProductUiPage page)
{
    public string PageId { get; set; } = page.PageId;
    public string TitleKey { get; set; } = page.TitleKey;
    public ObservableCollection<UiRegionEditorViewModel> Regions { get; } = new(page.Regions.Select(region => new UiRegionEditorViewModel(region)));
    public string Summary => $"{PageId} · {TitleKey} · {Regions.Sum(region => region.Widgets.Count)} widgets";
    public ProductUiPage ToContract() => new() { PageId = PageId, TitleKey = TitleKey, Regions = Regions.Select(item => item.ToContract()).ToArray() };
}
