using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Numerics;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Definitions;
using QiVision.Pep.Domain.Errors;

namespace QiVision.Pep.Domain.ProductComposition;

public static partial class ProductCompositionContractParser
{
    public const string ComponentManifestSchema = "pep.product-component-manifest/v1";
    public const string ParameterSchema = "pep.product-parameter-schema/v1";
    public const string CompositionSchema = "pep.product-composition/v1";
    public const string UiCompositionSchema = "pep.product-ui-composition/v1";
    public const string EditorHintsSchema = "pep.editor-hints/v1";
    public const string ProductDefinitionSchema = "pep.product-definition/v0.2";
    public const string ResolutionProjection = "pep.product-composition-resolution/v1";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly IReadOnlySet<string> ComponentKinds = Set(
        "branding", "device-manager", "documentation", "localization", "operator-ui-template",
        "product-extension", "product-shell", "recipe-manager", "runtime-capability-set",
        "studio-feature", "viewer");

    private static readonly IReadOnlySet<string> ValueTypes = Set(
        "boolean", "enum", "integer", "number", "resource-reference", "secret-reference", "string");

    private static readonly IReadOnlySet<string> Exposures = Set(
        "engineering-only", "operator-read", "operator-write");

    private static readonly IReadOnlySet<string> UpdatePolicies = Set(
        "design-time-only", "hot-reloadable", "restart-required");

    private static readonly IReadOnlySet<string> RelationKinds = Set(
        "contributes-ui", "hosts", "provides-runtime-capability", "requires");

    private static readonly IReadOnlySet<string> WidgetTypes = Set(
        "alarm-list", "command-button", "image-view", "parameter-selector", "recipe-selector",
        "result-text", "status-indicator");

    private static readonly IReadOnlySet<string> BindingKinds = Set(
        "product-parameter", "public-command", "public-result", "public-status");

    private static readonly IReadOnlySet<string> WidgetAccess = Set("invoke", "read", "read-write");

    private static readonly IReadOnlySet<string> EditorKinds = Set(
        "checkbox", "combo-box", "numeric", "resource-selector", "secret-slot-selector", "text");

    public static ProductComponentManifest ParseComponentManifest(ReadOnlySpan<byte> utf8Json) =>
        Parse<ProductComponentManifest>(utf8Json, ValidateComponentManifest);

    public static ProductParameterSchema ParseParameterSchema(ReadOnlySpan<byte> utf8Json) =>
        Parse<ProductParameterSchema>(utf8Json, ValidateParameterSchema);

    public static ProductComposition ParseComposition(ReadOnlySpan<byte> utf8Json) =>
        Parse<ProductComposition>(utf8Json, ValidateComposition);

    public static ProductUiComposition ParseUiComposition(ReadOnlySpan<byte> utf8Json) =>
        Parse<ProductUiComposition>(utf8Json, ValidateUiComposition);

    public static EditorHints ParseEditorHints(ReadOnlySpan<byte> utf8Json) =>
        Parse<EditorHints>(utf8Json, ValidateEditorHints);

    public static ProductDefinitionV02 ParseProductDefinitionV02(ReadOnlySpan<byte> utf8Json) =>
        Parse<ProductDefinitionV02>(utf8Json, ValidateProductDefinitionV02);

    public static VerifiedProductCompositionResolution ParseResolution(
        ReadOnlySpan<byte> utf8Json,
        IReadOnlyDictionary<string, ProductParameterSchema> parameterSchemasByDigest)
    {
        var resolution = Parse<ResolvedProductComposition>(utf8Json, ValidateResolutionShape);
        return VerifyResolution(resolution, parameterSchemasByDigest);
    }

    public static VerifiedProductCompositionResolution VerifyResolution(
        ResolvedProductComposition resolution,
        IReadOnlyDictionary<string, ProductParameterSchema> parameterSchemasByDigest)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        ArgumentNullException.ThrowIfNull(parameterSchemasByDigest);
        ValidateResolutionShape(resolution);
        foreach (var component in resolution.Components)
        {
            Require(parameterSchemasByDigest.TryGetValue(component.ParameterSchemaDigest, out var parameterSchema), $"Parameter Schema is unavailable for resolved component {component.InstanceId}.");
            ValidateParameterSchema(parameterSchema!);
            Require(Pep8IdentityProjection.ComputeParameterSchemaDigest(parameterSchema!).Tagged == component.ParameterSchemaDigest, $"Parameter Schema digest mismatch for resolved component {component.InstanceId}.");
            Require(string.Equals(parameterSchema!.OwnerComponentId, component.ComponentId, StringComparison.Ordinal), $"Parameter Schema owner mismatch for resolved component {component.InstanceId}.");

            var expectedIds = parameterSchema.Parameters.Select(item => item.ParameterId).ToArray();
            var actualIds = component.Parameters.Select(item => item.ParameterId).ToArray();
            Require(expectedIds.SequenceEqual(actualIds, StringComparer.Ordinal), $"Resolved parameters are not the exact Parameter Schema set for {component.InstanceId}.");
            for (var index = 0; index < parameterSchema.Parameters.Count; index++)
            {
                ValidateValueAgainstDefinition(component.Parameters[index].Value, parameterSchema.Parameters[index]);
            }
        }

        var canonicalBytes = CanonicalJson.Serialize(resolution, SerializerOptions);
        return new VerifiedProductCompositionResolution(canonicalBytes);
    }

    internal static JsonSerializerOptions JsonOptions => SerializerOptions;

    internal static void ValidateComponentManifest(ProductComponentManifest manifest)
    {
        RequireSchema(manifest.Schema, ComponentManifestSchema);
        ValidateId(manifest.ComponentId, "component_id");
        ValidateSemVer(manifest.Version, "version");
        RequireAllowed(manifest.ComponentKind, ComponentKinds, "component_kind");
        ValidateId(manifest.Owner, "owner");
        RequireSortedUnique(manifest.Targets, "targets", ValidateTarget);
        RequireNonEmpty(manifest.Payloads, "payloads");
        RequireSortedUnique(manifest.Payloads, item => item.RelativePath, "payload paths", item =>
        {
            ValidateId(item.ArtifactId, "artifact_id");
            ValidateSemVer(item.Version, "payload version");
            _ = CanonicalPath(item.RelativePath);
            ValidateDigest(item.ContentDigest, "payload content_digest");
        });

        if (manifest.Targets.Any(target => target.StartsWith("windows-", StringComparison.Ordinal)))
        {
            var folded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Require(manifest.Payloads.All(item => folded.Add(item.RelativePath)), "Payload paths collide on a case-insensitive target.");
        }

        ValidateRequirements(manifest.Dependencies, "dependencies");
        ValidateRequirements(manifest.Conflicts, "conflicts");
        var dependencies = manifest.Dependencies.Select(item => item.ComponentId).ToHashSet(StringComparer.Ordinal);
        Require(!manifest.Conflicts.Any(item => dependencies.Contains(item.ComponentId)), "A component cannot be both required and conflicting.");
        ValidateReference(manifest.ParameterSchema, "parameter_schema");
        RequireNonEmpty(manifest.ConformanceProfiles, "conformance_profiles");
        RequireSortedUnique(manifest.ConformanceProfiles, item => item.AssetId, "conformance_profiles", item => ValidateReference(item, "conformance profile"));
        RequireSortedUnique(manifest.RequiredSignerRoles, "required_signer_roles", role => ValidateId(role, "signer role"));
    }

    internal static void ValidateParameterSchema(ProductParameterSchema schema)
    {
        RequireSchema(schema.Schema, ParameterSchema);
        ValidateId(schema.SchemaId, "schema_id");
        ValidateSemVer(schema.Version, "version");
        ValidateId(schema.OwnerComponentId, "owner_component_id");
        RequireSortedUnique(schema.Parameters, item => item.ParameterId, "parameters", ValidateParameterDefinition);
    }

    internal static void ValidateComposition(ProductComposition composition)
    {
        RequireSchema(composition.Schema, CompositionSchema);
        ValidateId(composition.CompositionId, "composition_id");
        ValidateSemVer(composition.Version, "version");
        RequireNonEmpty(composition.Instances, "instances");
        RequireSortedUnique(composition.Instances, item => item.InstanceId, "instances", instance =>
        {
            ValidateId(instance.InstanceId, "instance_id");
            ValidateId(instance.ComponentId, "component_id");
            ValidateSemVer(instance.Version, "component version");
            ValidateDigest(instance.ManifestDigest, "manifest_digest");
            ValidateDigest(instance.ParameterSchemaDigest, "parameter_schema_digest");
            RequireSortedUnique(instance.ParameterValues, item => item.ParameterId, $"parameter_values for {instance.InstanceId}", assignment =>
            {
                ValidateId(assignment.ParameterId, "parameter_id");
                ValidateParameterValue(assignment.Value, null);
            });
        });

        var instanceIds = composition.Instances.Select(item => item.InstanceId).ToHashSet(StringComparer.Ordinal);
        RequireSortedUnique(composition.Relations, RelationKey, "relations", relation =>
        {
            ValidateId(relation.SourceInstanceId, "source_instance_id");
            ValidateId(relation.TargetInstanceId, "target_instance_id");
            Require(instanceIds.Contains(relation.SourceInstanceId) && instanceIds.Contains(relation.TargetInstanceId), "Relation references an unknown component instance.");
            Require(!string.Equals(relation.SourceInstanceId, relation.TargetInstanceId, StringComparison.Ordinal), "Self relations are not allowed.");
            RequireAllowed(relation.RelationKind, RelationKinds, "relation_kind");
        });
    }

    internal static void ValidateUiComposition(ProductUiComposition composition)
    {
        RequireSchema(composition.Schema, UiCompositionSchema);
        ValidateId(composition.UiCompositionId, "ui_composition_id");
        ValidateSemVer(composition.Version, "version");
        ValidateReference(composition.ShellTemplate, "shell_template");
        RequireSortedUnique(composition.Pages, item => item.PageId, "pages", page =>
        {
            ValidateId(page.PageId, "page_id");
            ValidateLocalizationKey(page.TitleKey, "title_key");
            RequireSortedUnique(page.Regions, item => item.RegionId, $"regions for {page.PageId}", region =>
            {
                ValidateId(region.RegionId, "region_id");
                RequireSortedUnique(region.Widgets, item => item.WidgetId, $"widgets for {region.RegionId}", widget =>
                {
                    ValidateId(widget.WidgetId, "widget_id");
                    RequireAllowed(widget.WidgetType, WidgetTypes, "widget_type");
                    RequireAllowed(widget.Access, WidgetAccess, "widget access");
                    RequireAllowed(widget.Binding.BindingKind, BindingKinds, "binding_kind");
                    ValidateId(widget.Binding.SourceId, "binding source_id");
                    ValidateId(widget.Binding.FieldId, "binding field_id");
                });
            });
        });
    }

    internal static void ValidateEditorHints(EditorHints hints)
    {
        RequireSchema(hints.Schema, EditorHintsSchema);
        ValidateReference(hints.TargetParameterSchema, "target_parameter_schema");
        RequireSortedUnique(hints.Groups, item => item.GroupId, "hint groups", group =>
        {
            ValidateId(group.GroupId, "group_id");
            ValidateLocalizationKey(group.TitleKey, "title_key");
            Require(group.Order >= 0, "Group order must be non-negative.");
            RequireSortedUnique(group.Parameters, item => item.ParameterId, $"hint parameters for {group.GroupId}", hint =>
            {
                ValidateId(hint.ParameterId, "parameter_id");
                RequireAllowed(hint.EditorKind, EditorKinds, "editor_kind");
                ValidateLocalizationKey(hint.HelpKey, "help_key");
                Require(hint.Order >= 0, "Parameter hint order must be non-negative.");
            });
        });
    }

    internal static void ValidateProductDefinitionV02(ProductDefinitionV02 definition)
    {
        RequireSchema(definition.Schema, ProductDefinitionSchema);
        ValidateVersionRange(definition.PlatformRelease.CompatibilityRange, "platform_release.compat_range");
        RequireSortedUnique(definition.Capabilities, "capabilities", capability => ValidateId(capability, "capability"));
        RequireSortedUnique(definition.Extensions, item => $"{item.ExtensionId}\u001f{item.VersionRange}", "extensions", item =>
        {
            ValidateId(item.ExtensionId, "extension_id");
            ValidateVersionRange(item.VersionRange, "Extension version_range");
        });
        RequireSortedUnique(definition.Licensing.FeatureMap, item => item.OwnerId, "licensing.feature_map", item =>
        {
            ValidateId(item.OwnerId, "license owner_id");
            ValidateId(item.FeatureId, "license feature_id");
        });
        var v01Projection = new ProductDefinition
        {
            Schema = ProductDefinitionParser.SchemaVersion,
            Identity = definition.Identity,
            PlatformRelease = definition.PlatformRelease,
            Capabilities = definition.Capabilities,
            Extensions = definition.Extensions,
            Template = definition.Template,
            Brand = definition.Brand,
            Licensing = new LicensingDefinition
            {
                FeatureMap = definition.Licensing.FeatureMap.ToDictionary(
                    static item => item.OwnerId,
                    static item => item.FeatureId,
                    StringComparer.Ordinal)
            }
        };
        _ = ProductDefinitionParser.CreateSemanticProjection(v01Projection);
        ValidateReference(definition.ProductComposition, "product_composition");
        ValidateReference(definition.ProductUiComposition, "product_ui_composition");
    }

    internal static void ValidateResolutionShape(ResolvedProductComposition resolution)
    {
        RequireSchema(resolution.Projection, ResolutionProjection);
        ValidateDigest(resolution.DefinitionSemanticDigest, "definition_semantic_digest");
        ValidateDigest(resolution.CompositionDigest, "composition_digest");
        ValidateDigest(resolution.UiCompositionDigest, "ui_composition_digest");
        RequireNonEmpty(resolution.Components, "resolved components");
        RequireSortedUnique(resolution.Components, item => item.InstanceId, "resolved components", component =>
        {
            ValidateId(component.InstanceId, "instance_id");
            ValidateId(component.ComponentId, "component_id");
            ValidateSemVer(component.Version, "component version");
            ValidateDigest(component.ManifestDigest, "manifest_digest");
            ValidateDigest(component.ParameterSchemaDigest, "parameter_schema_digest");
            RequireNonEmpty(component.Parameters, $"resolved parameters for {component.InstanceId}");
            RequireSortedUnique(component.Parameters, item => item.ParameterId, $"resolved parameters for {component.InstanceId}", assignment =>
            {
                ValidateId(assignment.ParameterId, "parameter_id");
                ValidateParameterValue(assignment.Value, null);
            });
        });
    }

    private static void ValidateRequirements(IReadOnlyList<ComponentVersionRequirement> requirements, string field)
    {
        RequireSortedUnique(requirements, item => item.ComponentId, field, item =>
        {
            ValidateId(item.ComponentId, "component_id");
            ValidateVersionRange(item.VersionRange, $"{field} version_range");
        });
    }

    private static void ValidateVersionRange(string value, string field)
    {
        Require(!string.IsNullOrWhiteSpace(value), $"{field} is required.");
        Require(string.Equals(value, value.Trim(), StringComparison.Ordinal), $"Unsupported {field}: {value}");
        Require(!value.Contains("||", StringComparison.Ordinal) &&
            !value.Contains(',') &&
            value is not "*" and not "x" and not "X", $"Unsupported {field}: {value}");

        var tokens = value.Split(' ');
        Require(tokens.Length > 0 && tokens.All(static token => token.Length > 0), $"Unsupported {field}: {value}");
        foreach (var token in tokens)
        {
            var operatorLength = token.StartsWith(">=", StringComparison.Ordinal) ||
                token.StartsWith("<=", StringComparison.Ordinal)
                    ? 2
                    : token.StartsWith('>') || token.StartsWith('<') || token.StartsWith('=')
                        ? 1
                        : 0;
            var version = token[operatorLength..];
            Require(tokens.Length == 1 || operatorLength > 0, $"Unsupported {field}: {value}");
            Require(version.Length > 0 && StrictSemVerPattern().IsMatch(version), $"Unsupported {field}: {value}");
        }
    }

    private static void ValidateParameterDefinition(ProductParameterDefinition definition)
    {
        ValidateId(definition.ParameterId, "parameter_id");
        RequireAllowed(definition.ValueType, ValueTypes, "value_type");
        RequireAllowed(definition.Exposure, Exposures, "exposure");
        RequireAllowed(definition.UpdatePolicy, UpdatePolicies, "update_policy");
        ValidateConstraintShape(definition);
        var constraints = definition.Constraints ?? throw Invalid("constraints is required.");
        if (definition.DefaultValue is not null)
        {
            ValidateValueAgainstDefinition(definition.DefaultValue, definition);
        }
        else
        {
            Require(!definition.Required, "A required parameter must declare a deterministic default in v1.");
        }

        if (definition.ValueType == "enum")
        {
            var allowedValues = constraints.AllowedValues;
            Require(allowedValues is { Count: > 0 }, "Enum parameters require allowed_values.");
            Require(definition.DefaultValue is not null && allowedValues!.Contains(definition.DefaultValue.EnumValue!, StringComparer.Ordinal), "Enum default is outside allowed_values.");
        }
        if (definition.ValueType == "secret-reference")
        {
            Require(definition.Exposure == "engineering-only", "Secret references cannot be exposed to the operator UI.");
        }
    }

    private static void ValidateConstraintShape(ProductParameterDefinition definition)
    {
        var constraints = definition.Constraints ?? throw Invalid("constraints is required.");
        if (constraints.Minimum.HasValue && constraints.Maximum.HasValue)
        {
            Require(constraints.Minimum <= constraints.Maximum, "minimum must not exceed maximum.");
        }
        if (constraints.MinLength.HasValue && constraints.MaxLength.HasValue)
        {
            Require(constraints.MinLength <= constraints.MaxLength, "String length constraints are invalid.");
        }
        Require(!constraints.MinLength.HasValue || constraints.MinLength >= 0, "min_length must be non-negative.");
        Require(!constraints.MaxLength.HasValue || constraints.MaxLength >= 0, "max_length must be non-negative.");
        if (constraints.AllowedValues is not null)
        {
            RequireSortedUnique(constraints.AllowedValues, "allowed_values", value => ValidateId(value, "allowed value"));
        }

        var hasNumeric = constraints.Minimum.HasValue || constraints.Maximum.HasValue;
        var hasString = constraints.MinLength.HasValue || constraints.MaxLength.HasValue || constraints.Pattern is not null;
        var hasAllowed = constraints.AllowedValues is not null;
        Require(!hasNumeric || definition.ValueType is "integer" or "number", "Numeric constraints require an integer or number parameter.");
        Require(!hasString || definition.ValueType == "string", "String constraints require a string parameter.");
        Require(!hasAllowed || definition.ValueType == "enum", "allowed_values requires an enum parameter.");

        if (constraints.Pattern is not null)
        {
            Require(constraints.Pattern.Length is > 0 and <= 256, "String pattern length is invalid.");
            try
            {
                _ = new Regex(constraints.Pattern, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(100));
            }
            catch (ArgumentException exception)
            {
                throw Invalid($"String pattern is invalid: {exception.Message}");
            }
        }
    }

    private static void ValidateValueAgainstDefinition(ProductParameterValue value, ProductParameterDefinition definition)
    {
        ValidateParameterValue(value, definition.ValueType);
        var constraints = definition.Constraints;
        switch (definition.ValueType)
        {
            case "integer":
                Require(!constraints.Minimum.HasValue || value.IntegerValue >= constraints.Minimum, $"Default/resolved value for {definition.ParameterId} is below minimum.");
                Require(!constraints.Maximum.HasValue || value.IntegerValue <= constraints.Maximum, $"Default/resolved value for {definition.ParameterId} is above maximum.");
                break;
            case "number":
                Require(!constraints.Minimum.HasValue || CompareCanonicalDecimalToInteger(value.NumberValue!, constraints.Minimum.Value) >= 0, $"Default/resolved value for {definition.ParameterId} is below minimum.");
                Require(!constraints.Maximum.HasValue || CompareCanonicalDecimalToInteger(value.NumberValue!, constraints.Maximum.Value) <= 0, $"Default/resolved value for {definition.ParameterId} is above maximum.");
                break;
            case "string":
                var length = value.StringValue!.EnumerateRunes().Count();
                Require(!constraints.MinLength.HasValue || length >= constraints.MinLength, $"Default/resolved value for {definition.ParameterId} is shorter than min_length.");
                Require(!constraints.MaxLength.HasValue || length <= constraints.MaxLength, $"Default/resolved value for {definition.ParameterId} is longer than max_length.");
                if (constraints.Pattern is not null)
                {
                    var regex = new Regex(constraints.Pattern, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(100));
                    Require(regex.IsMatch(value.StringValue), $"Default/resolved value for {definition.ParameterId} does not match pattern.");
                }
                break;
            case "enum":
                Require(constraints.AllowedValues!.Contains(value.EnumValue!, StringComparer.Ordinal), $"Default/resolved enum value for {definition.ParameterId} is outside allowed_values.");
                break;
        }
    }

    private static int CompareCanonicalDecimalToInteger(string value, long bound)
    {
        var negative = value[0] == '-';
        var unsigned = negative ? value[1..] : value;
        var separator = unsigned.IndexOf('.');
        var scale = separator < 0 ? 0 : unsigned.Length - separator - 1;
        var digits = separator < 0 ? unsigned : string.Concat(unsigned.AsSpan(0, separator), unsigned.AsSpan(separator + 1));
        var numerator = BigInteger.Parse(digits, System.Globalization.CultureInfo.InvariantCulture);
        if (negative)
        {
            numerator = -numerator;
        }
        var scaledBound = new BigInteger(bound) * BigInteger.Pow(10, scale);
        return numerator.CompareTo(scaledBound);
    }

    private static void ValidateParameterValue(ProductParameterValue value, string? expectedType)
    {
        RequireAllowed(value.Kind, ValueTypes, "parameter value kind");
        Require(expectedType is null || string.Equals(value.Kind, expectedType, StringComparison.Ordinal), "Parameter value kind does not match its Schema type.");
        var populated = 0;
        populated += value.BooleanValue.HasValue ? 1 : 0;
        populated += value.IntegerValue.HasValue ? 1 : 0;
        populated += value.NumberValue is not null ? 1 : 0;
        populated += value.StringValue is not null ? 1 : 0;
        populated += value.EnumValue is not null ? 1 : 0;
        populated += value.ResourceReference is not null ? 1 : 0;
        populated += value.SecretSlot is not null ? 1 : 0;
        Require(populated == 1, "A parameter value must contain exactly one value payload.");

        switch (value.Kind)
        {
            case "boolean": Require(value.BooleanValue.HasValue, "boolean_value is required."); break;
            case "integer": Require(value.IntegerValue.HasValue, "integer_value is required."); break;
            case "number": Require(value.NumberValue is not null && CanonicalDecimalPattern().IsMatch(value.NumberValue), "number_value must be a canonical decimal string."); break;
            case "string": Require(value.StringValue is not null, "string_value is required."); break;
            case "enum": Require(value.EnumValue is not null, "enum_value is required."); break;
            case "resource-reference":
                Require(value.ResourceReference is not null, "resource_reference is required.");
                ValidateId(value.ResourceReference!.ResourceId, "resource_id");
                ValidateDigest(value.ResourceReference.ContentDigest, "resource content_digest");
                break;
            case "secret-reference":
                Require(value.SecretSlot is not null, "secret_slot is required.");
                ValidateId(value.SecretSlot!, "secret_slot");
                break;
        }
    }

    private static void ValidateReference(ExactAssetReference reference, string field)
    {
        ValidateId(reference.AssetId, $"{field}.asset_id");
        ValidateSemVer(reference.Version, $"{field}.version");
        ValidateDigest(reference.ContentDigest, $"{field}.content_digest");
    }

    private static string RelationKey(ProductComponentRelation relation) =>
        $"{relation.SourceInstanceId}\u001f{relation.RelationKind}\u001f{relation.TargetInstanceId}";

    private static string CanonicalPath(string value)
    {
        try
        {
            return new CanonicalRelativePath(value).Value;
        }
        catch (ArgumentException exception)
        {
            throw Invalid($"Path is not canonical: {exception.Message}");
        }
    }

    private static void ValidateDigest(string value, string field)
    {
        try
        {
            Require(new Sha256Digest(value).Tagged == value, $"{field} must use lowercase tagged sha256 form.");
        }
        catch (ArgumentException exception)
        {
            throw Invalid($"Invalid {field}: {exception.Message}");
        }
    }

    private static void ValidateId(string value, string field) =>
        Require(value is not null && DottedIdPattern().IsMatch(value), $"Invalid {field}: {value}");

    private static void ValidateSemVer(string value, string field) =>
        Require(value is not null && StrictSemVerPattern().IsMatch(value), $"Invalid {field}: {value}");

    private static void ValidateTarget(string value) =>
        Require(TargetPattern().IsMatch(value), $"Invalid target: {value}");

    private static void ValidateLocalizationKey(string value, string field) =>
        Require(LocalizationKeyPattern().IsMatch(value), $"Invalid {field}: {value}");

    private static void RequireSchema(string actual, string expected) =>
        Require(string.Equals(actual, expected, StringComparison.Ordinal), $"Expected schema {expected}.");

    private static void RequireAllowed(string value, IReadOnlySet<string> allowed, string field) =>
        Require(allowed.Contains(value), $"Unknown {field}: {value}");

    private static void RequireNonEmpty<T>(IReadOnlyCollection<T> values, string field) =>
        Require(values.Count > 0, $"{field} must be non-empty.");

    private static void RequireSortedUnique(
        IReadOnlyList<string> values,
        string field,
        Action<string> validate)
    {
        for (var index = 0; index < values.Count; index++)
        {
            validate(values[index]);
            if (index > 0)
            {
                Require(StringComparer.Ordinal.Compare(values[index - 1], values[index]) < 0, $"{field} must be unique and Ordinal-sorted.");
            }
        }
    }

    private static void RequireSortedUnique<T>(
        IReadOnlyList<T> values,
        Func<T, string> key,
        string field,
        Action<T> validate)
    {
        for (var index = 0; index < values.Count; index++)
        {
            validate(values[index]);
            if (index > 0)
            {
                Require(StringComparer.Ordinal.Compare(key(values[index - 1]), key(values[index])) < 0, $"{field} must be unique and Ordinal-sorted.");
            }
        }
    }

    private static T Parse<T>(ReadOnlySpan<byte> utf8Json, Action<T> validate)
    {
        _ = CanonicalJson.Canonicalize(utf8Json);
        T value;
        try
        {
            value = JsonSerializer.Deserialize<T>(utf8Json, SerializerOptions)
                ?? throw Invalid("Machine document is empty.");
        }
        catch (JsonException exception)
        {
            throw Invalid(exception.Message);
        }
        validate(value);
        return value;
    }

    private static IReadOnlySet<string> Set(params string[] values) =>
        new HashSet<string>(values, StringComparer.Ordinal);

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw Invalid(message);
        }
    }

    private static PepCanonicalizationException Invalid(string message) =>
        new(PepDomainErrorCodes.SchemaInvalid, message);

    [GeneratedRegex("^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex DottedIdPattern();

    [GeneratedRegex("^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)(?:-(?:(?:0|[1-9][0-9]*)|[0-9A-Za-z-]*[A-Za-z-][0-9A-Za-z-]*)(?:\\.(?:(?:0|[1-9][0-9]*)|[0-9A-Za-z-]*[A-Za-z-][0-9A-Za-z-]*))*)?(?:\\+[0-9A-Za-z-]+(?:\\.[0-9A-Za-z-]+)*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex StrictSemVerPattern();

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex TargetPattern();

    [GeneratedRegex("^[a-z][a-z0-9]*(?:[._-][a-z0-9]+)+$", RegexOptions.CultureInvariant)]
    private static partial Regex LocalizationKeyPattern();

    [GeneratedRegex("^(?:0|-?(?:0\\.[0-9]*[1-9]|[1-9][0-9]*(?:\\.[0-9]*[1-9])?))$", RegexOptions.CultureInvariant)]
    private static partial Regex CanonicalDecimalPattern();
}
