using QiVision.Pep.ComponentCatalog;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.ProductComposition;

namespace QiVision.Pep.CompositionValidator;

public sealed class ProductAssemblyValidator
{
    private readonly ProductComponentCatalog _catalog;

    public ProductAssemblyValidator(ProductComponentCatalog catalog) =>
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));

    public async ValueTask<ProductAssemblyValidationResult> ValidateAsync(
        OpenedProductAssembly assembly,
        string catalogSnapshotId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        await _catalog.RequireSnapshotAsync(catalogSnapshotId, cancellationToken).ConfigureAwait(false);
        var bundle = assembly.Bundle;
        var composition = ProductCompositionContractParser.ParseComposition(bundle.Composition.Bytes.Span);
        var ui = ProductCompositionContractParser.ParseUiComposition(bundle.UiComposition.Bytes.Span);
        var findings = new List<ProductAssemblyFinding>();
        var schemasByInstance = new Dictionary<string, ProductParameterSchema>(StringComparer.Ordinal);

        foreach (var instance in composition.Instances)
        {
            var manifestIdentity = new AssetIdentity(
                ProductCatalogAssetKinds.ProductComponentManifest,
                instance.ComponentId,
                instance.Version,
                new Sha256Digest(instance.ManifestDigest));
            ProductComponentReadBundle component;
            try
            {
                component = await _catalog.ReadBundleAsync(manifestIdentity, cancellationToken).ConfigureAwait(false);
            }
            catch (KeyNotFoundException)
            {
                findings.Add(Finding(
                    "PEP.RESOURCE.NOT_FOUND", PepErrorCategory.NotFound,
                    "component_manifest_missing", $"/composition/instances/{instance.InstanceId}",
                    $"Component Manifest {instance.ComponentId}@{instance.Version} is unavailable."));
                continue;
            }
            catch (InvalidDataException exception)
            {
                findings.Add(Finding(
                    "PEP.INTEGRITY.DIGEST_MISMATCH", PepErrorCategory.Integrity,
                    "component_bundle_integrity", $"/composition/instances/{instance.InstanceId}", exception.Message));
                continue;
            }

            var manifest = ProductCompositionContractParser.ParseComponentManifest(component.Manifest.Bytes.Span);
            var schema = ProductCompositionContractParser.ParseParameterSchema(component.ParameterSchema.Bytes.Span);
            schemasByInstance.Add(instance.InstanceId, schema);
            if (manifest.ComponentId != instance.ComponentId || manifest.Version != instance.Version ||
                component.Manifest.Identity.Digest.Tagged != instance.ManifestDigest ||
                component.ParameterSchema.Identity.Digest.Tagged != instance.ParameterSchemaDigest ||
                schema.OwnerComponentId != instance.ComponentId)
            {
                findings.Add(Finding(
                    "PEP.INTEGRITY.DIGEST_MISMATCH", PepErrorCategory.Integrity,
                    "component_identity_mismatch", $"/composition/instances/{instance.InstanceId}",
                    "Component instance identity, Manifest, Parameter Schema or owner binding differs."));
            }

            var schemaParameters = schema.Parameters.ToDictionary(item => item.ParameterId, StringComparer.Ordinal);
            foreach (var assignment in instance.ParameterValues)
            {
                if (!schemaParameters.TryGetValue(assignment.ParameterId, out var definition))
                {
                    findings.Add(Finding(
                        "PEP.SCHEMA.INVALID", PepErrorCategory.Validation,
                        "unknown_parameter", $"/composition/instances/{instance.InstanceId}/parameter_values/{assignment.ParameterId}",
                        "Parameter override is not declared by the bound Parameter Schema."));
                }
                else if (!SatisfiesParameterDefinition(instance, assignment, definition))
                {
                    findings.Add(Finding(
                        "PEP.SCHEMA.INVALID", PepErrorCategory.Validation,
                        "parameter_value_constraint",
                        $"/composition/instances/{instance.InstanceId}/parameter_values/{assignment.ParameterId}",
                        "Parameter override does not satisfy its bound Parameter Schema definition."));
                }
            }

            if (component.EditorHints is not null)
            {
                var hints = ProductCompositionContractParser.ParseEditorHints(component.EditorHints.Bytes.Span);
                foreach (var hint in hints.Groups.SelectMany(group => group.Parameters))
                {
                    if (!schemaParameters.ContainsKey(hint.ParameterId))
                    {
                        findings.Add(Finding(
                            "PEP.SCHEMA.INVALID", PepErrorCategory.Validation,
                            "editor_hint_unknown_parameter", $"/editor_hints/{hint.ParameterId}",
                            "Editor Hint references a parameter absent from its Parameter Schema."));
                    }
                }
            }
        }

        foreach (var widget in ui.Pages.SelectMany(page => page.Regions).SelectMany(region => region.Widgets))
        {
            if (widget.Binding.BindingKind != "product-parameter") continue;
            if (!schemasByInstance.TryGetValue(widget.Binding.SourceId, out var schema))
            {
                findings.Add(Finding(
                    "PEP.RESOURCE.NOT_FOUND", PepErrorCategory.NotFound,
                    "ui_parameter_owner_missing", $"/ui/widgets/{widget.WidgetId}/binding",
                    "UI parameter binding references an unknown component instance."));
                continue;
            }
            var parameter = schema.Parameters.SingleOrDefault(item => item.ParameterId == widget.Binding.FieldId);
            if (parameter is null)
            {
                findings.Add(Finding(
                    "PEP.RESOURCE.NOT_FOUND", PepErrorCategory.NotFound,
                    "ui_parameter_missing", $"/ui/widgets/{widget.WidgetId}/binding",
                    "UI parameter binding references an unknown parameter."));
            }
            else if (parameter.ValueType == "secret-reference")
            {
                findings.Add(Finding(
                    "PEP.SCHEMA.INVALID", PepErrorCategory.Validation,
                    "secret_parameter_ui_exposure", $"/ui/widgets/{widget.WidgetId}/binding",
                    "Secret-reference parameters must not be exposed in Product UI."));
            }
            else if (widget.Access == "read-write" && parameter.Exposure != "operator-write")
            {
                findings.Add(Finding(
                    "PEP.SCHEMA.INVALID", PepErrorCategory.Validation,
                    "ui_write_exposure_mismatch", $"/ui/widgets/{widget.WidgetId}/access",
                    "Read-write UI requires an operator-write Parameter exposure."));
            }
        }

        await _catalog.RequireSnapshotAsync(catalogSnapshotId, cancellationToken).ConfigureAwait(false);
        return new ProductAssemblyValidationResult(
            assembly.AssemblyRevision,
            catalogSnapshotId,
            findings.OrderBy(item => item.RuleId, StringComparer.Ordinal)
                .ThenBy(item => item.Path, StringComparer.Ordinal).ToArray());
    }

    private static bool SatisfiesParameterDefinition(
        ProductComponentInstance instance,
        ProductParameterAssignment assignment,
        ProductParameterDefinition definition)
    {
        var isolatedSchema = new ProductParameterSchema
        {
            Schema = ProductCompositionContractParser.ParameterSchema,
            SchemaId = "validation.parameter",
            Version = "1.0.0",
            OwnerComponentId = instance.ComponentId,
            Parameters = [definition]
        };
        var schemaDigest = Pep8IdentityProjection.ComputeParameterSchemaDigest(isolatedSchema).Tagged;
        var placeholderDigest = "sha256:" + new string('0', 64);
        var resolution = new ResolvedProductComposition
        {
            Projection = ProductCompositionContractParser.ResolutionProjection,
            DefinitionSemanticDigest = placeholderDigest,
            CompositionDigest = placeholderDigest,
            UiCompositionDigest = placeholderDigest,
            Components = [new ResolvedProductComponent
            {
                InstanceId = instance.InstanceId,
                ComponentId = instance.ComponentId,
                Version = instance.Version,
                ManifestDigest = instance.ManifestDigest,
                ParameterSchemaDigest = schemaDigest,
                Parameters = [assignment]
            }]
        };
        try
        {
            _ = ProductCompositionContractParser.VerifyResolution(
                resolution,
                new Dictionary<string, ProductParameterSchema>(StringComparer.Ordinal)
                {
                    [schemaDigest] = isolatedSchema
                });
            return true;
        }
        catch (PepCanonicalizationException)
        {
            return false;
        }
    }

    private static ProductAssemblyFinding Finding(
        string code,
        PepErrorCategory category,
        string ruleId,
        string path,
        string message) =>
        new(code, category, ruleId, path, message, ValidationSeverity.Error);
}
