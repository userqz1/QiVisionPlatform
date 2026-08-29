namespace QiVision.Pep.Domain.Identity;

public static class ProjectionVersions
{
    public const string DefinitionSemantic = "pep.definition-semantic/v1";
    public const string DefinitionSemanticV2 = "pep.definition-semantic/v2";
    public const string DefinitionSource = "pep.definition-source/v1";
    public const string PlanCore = "pep.plan-core/v1";
    public const string CatalogSnapshot = "pep.catalog-snapshot/v1";
    public const string CatalogSnapshotV2 = "pep.catalog-snapshot/v2";
    public const string PayloadManifest = "pep.payload-manifest/v1";
    public const string Distribution = "pep.distribution/v1";
    public const string DistributionManifest = "pep.distribution-manifest/v1";
    public const string Candidate = "pep.candidate/v1";
    public const string BuildRecord = "pep.build-record/v1";
    public const string ProductLaunch = "qivision.product-launch/v1";
    public const string EngineeringKit = "pep.engineering-kit/v1";
    public const string DevelopmentRunConfiguration = "pep.development-run-config/v1";
    public const string ResolvedRunPlan = "pep.resolved-run-plan/v1";
    public const string ProductComponentManifest = "pep.product-component-manifest/v1";
    public const string ProductParameterSchema = "pep.product-parameter-schema/v1";
    public const string ProductComposition = "pep.product-composition/v1";
    public const string ProductUiComposition = "pep.product-ui-composition/v1";
    public const string ProductCompositionResolution = "pep.product-composition-resolution/v1";
    public const string ProductAssemblyRevision = "pep.product-assembly-revision/v1";

    public static IReadOnlyList<string> All { get; } =
    [
        DefinitionSemantic,
        DefinitionSemanticV2,
        DefinitionSource,
        PlanCore,
        CatalogSnapshot,
        CatalogSnapshotV2,
        PayloadManifest,
        Distribution,
        DistributionManifest,
        Candidate,
        BuildRecord,
        ProductLaunch,
        EngineeringKit,
        DevelopmentRunConfiguration,
        ResolvedRunPlan,
        ProductComponentManifest,
        ProductParameterSchema,
        ProductComposition,
        ProductUiComposition,
        ProductCompositionResolution,
        ProductAssemblyRevision
    ];
}
