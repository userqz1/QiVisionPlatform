using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using QiVision.Pep.Domain.ProductComposition;
using QiVision.Pep.Workbench.Mvvm;

namespace QiVision.Pep.Workbench.ProductComposer;

/// <summary>The closed PEP8-C presentation mapping for Product Parameter value_type.</summary>
public enum ParameterEditorKind
{
    Boolean,
    Integer,
    Number,
    String,
    Enum,
    ResourceReference,
    SecretReference
}

/// <summary>
/// One schema-driven parameter editor. The View binds to this single shape; adding another
/// ordinary parameter to a schema creates another instance and requires no page/XAML branch.
/// Editor Hints only affect group/order/help/suggestion. They never change the value kind.
/// </summary>
public sealed partial class ParameterEditorViewModel : ObservableObject
{
    private static readonly Regex DigestPattern = DigestRegex();
    private readonly Action _changed;
    private bool _booleanValue;
    private string _textValue = string.Empty;
    private string _resourceId = string.Empty;
    private string _resourceDigest = string.Empty;
    private string _localFormatError = string.Empty;

    private ParameterEditorViewModel(
        ProductParameterDefinition definition,
        ParameterEditorKind kind,
        string groupId,
        string groupTitle,
        int order,
        string helpKey,
        string suggestedEditor,
        Action changed)
    {
        Definition = definition;
        EditorKind = kind;
        GroupId = groupId;
        GroupTitle = groupTitle;
        Order = order;
        HelpKey = helpKey;
        SuggestedEditor = suggestedEditor;
        _changed = changed;
        AllowedValues = definition.Constraints.AllowedValues?.ToArray() ?? [];
    }

    public ProductParameterDefinition Definition { get; }
    public string ParameterId => Definition.ParameterId;
    public string ValueType => Definition.ValueType;
    public string Unit => Definition.Unit ?? string.Empty;
    public string Exposure => Definition.Exposure;
    public string UpdatePolicy => Definition.UpdatePolicy;
    public ParameterEditorKind EditorKind { get; }
    public string GroupId { get; }
    public string GroupTitle { get; }
    public int Order { get; }
    public string HelpKey { get; }
    public string SuggestedEditor { get; }
    public IReadOnlyList<string> AllowedValues { get; }

    public bool BooleanValue
    {
        get => _booleanValue;
        set { if (SetProperty(ref _booleanValue, value)) Changed(); }
    }

    /// <summary>String, enum, integer, number and secret-slot text share one generic binding.</summary>
    public string TextValue
    {
        get => _textValue;
        set { if (SetProperty(ref _textValue, value)) Changed(); }
    }

    public string ResourceId
    {
        get => _resourceId;
        set { if (SetProperty(ref _resourceId, value)) Changed(); }
    }

    public string ResourceDigest
    {
        get => _resourceDigest;
        set { if (SetProperty(ref _resourceDigest, value)) Changed(); }
    }

    public string LocalFormatError
    {
        get => _localFormatError;
        private set
        {
            if (SetProperty(ref _localFormatError, value))
            {
                RaisePropertyChanged(nameof(HasLocalFormatError));
            }
        }
    }

    public bool HasLocalFormatError => !string.IsNullOrEmpty(LocalFormatError);

    public static ParameterEditorViewModel Create(
        ProductParameterDefinition definition,
        ProductParameterValue value,
        EditorHintGroup? group,
        ParameterEditorHint? hint,
        int schemaOrder,
        Action changed)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(value);

        var kind = definition.ValueType switch
        {
            "boolean" => ParameterEditorKind.Boolean,
            "integer" => ParameterEditorKind.Integer,
            "number" => ParameterEditorKind.Number,
            "string" => ParameterEditorKind.String,
            "enum" => ParameterEditorKind.Enum,
            "resource-reference" => ParameterEditorKind.ResourceReference,
            "secret-reference" => ParameterEditorKind.SecretReference,
            _ => throw new InvalidDataException($"Unknown required Product Parameter value_type '{definition.ValueType}'.")
        };

        var editor = new ParameterEditorViewModel(
            definition,
            kind,
            group?.GroupId ?? "general",
            group?.TitleKey ?? "editor.general.title",
            hint?.Order ?? schemaOrder,
            hint?.HelpKey ?? $"parameter.{definition.ParameterId}.help",
            hint?.EditorKind ?? DefaultEditor(kind),
            changed);

        editor.Load(value);
        editor.ValidateFormat();
        return editor;
    }

    public ProductParameterAssignment ToAssignment()
    {
        ValidateFormat();
        if (HasLocalFormatError)
        {
            throw new InvalidDataException($"Parameter '{ParameterId}': {LocalFormatError}");
        }

        var value = EditorKind switch
        {
            ParameterEditorKind.Boolean => new ProductParameterValue { Kind = "boolean", BooleanValue = BooleanValue },
            ParameterEditorKind.Integer => new ProductParameterValue { Kind = "integer", IntegerValue = long.Parse(TextValue, NumberStyles.Integer, CultureInfo.InvariantCulture) },
            ParameterEditorKind.Number => new ProductParameterValue { Kind = "number", NumberValue = TextValue },
            ParameterEditorKind.String => new ProductParameterValue { Kind = "string", StringValue = TextValue },
            ParameterEditorKind.Enum => new ProductParameterValue { Kind = "enum", EnumValue = TextValue },
            ParameterEditorKind.ResourceReference => new ProductParameterValue
            {
                Kind = "resource-reference",
                ResourceReference = new ExactContentReference { ResourceId = ResourceId, ContentDigest = ResourceDigest }
            },
            ParameterEditorKind.SecretReference => new ProductParameterValue { Kind = "secret-reference", SecretSlot = TextValue },
            _ => throw new InvalidDataException($"Unsupported editor kind '{EditorKind}'.")
        };

        return new ProductParameterAssignment { ParameterId = ParameterId, Value = value };
    }

    private void Load(ProductParameterValue value)
    {
        _booleanValue = value.BooleanValue ?? false;
        _textValue = EditorKind switch
        {
            ParameterEditorKind.Integer => value.IntegerValue?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            ParameterEditorKind.Number => value.NumberValue ?? string.Empty,
            ParameterEditorKind.String => value.StringValue ?? string.Empty,
            ParameterEditorKind.Enum => value.EnumValue ?? string.Empty,
            ParameterEditorKind.SecretReference => value.SecretSlot ?? string.Empty,
            _ => string.Empty
        };
        _resourceId = value.ResourceReference?.ResourceId ?? string.Empty;
        _resourceDigest = value.ResourceReference?.ContentDigest ?? string.Empty;
    }

    private void Changed()
    {
        ValidateFormat();
        _changed();
    }

    private void ValidateFormat()
    {
        LocalFormatError = EditorKind switch
        {
            ParameterEditorKind.Integer when !long.TryParse(TextValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) => "请输入十进制整数。",
            ParameterEditorKind.Number when !decimal.TryParse(TextValue, NumberStyles.Float, CultureInfo.InvariantCulture, out _) => "请输入使用句点的小数。",
            ParameterEditorKind.String when Definition.Required && string.IsNullOrEmpty(TextValue) => "必填字符串不能为空。",
            ParameterEditorKind.Enum when !AllowedValues.Contains(TextValue, StringComparer.Ordinal) => "请选择 Schema 允许的枚举值。",
            ParameterEditorKind.ResourceReference when string.IsNullOrWhiteSpace(ResourceId) => "资源引用必须包含 resource_id。",
            ParameterEditorKind.ResourceReference when !DigestPattern.IsMatch(ResourceDigest) => "资源引用必须包含 sha256 摘要。",
            ParameterEditorKind.SecretReference when string.IsNullOrWhiteSpace(TextValue) => "请选择 secret slot；不得在此输入秘密正文。",
            _ => string.Empty
        };
    }

    private static string DefaultEditor(ParameterEditorKind kind) => kind switch
    {
        ParameterEditorKind.Boolean => "checkbox",
        ParameterEditorKind.Enum => "combo-box",
        ParameterEditorKind.Integer or ParameterEditorKind.Number => "numeric",
        ParameterEditorKind.ResourceReference => "resource-selector",
        ParameterEditorKind.SecretReference => "secret-slot-selector",
        _ => "text"
    };

    [GeneratedRegex("^sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex DigestRegex();
}
