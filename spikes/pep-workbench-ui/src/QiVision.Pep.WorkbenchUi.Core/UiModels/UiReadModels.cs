using QiVision.Pep.WorkbenchUi.Core.Contracts;

namespace QiVision.Pep.WorkbenchUi.Core.UiModels;

// ---------------------------------------------------------------------------------------------
// UI read-models.
//
// These are the "专门的 UI DTO/Adapter" layer. They are NOT the Application DTOs and they are NOT
// mutable inflations of them. Three rules hold across this file:
//
//   1. Every type here is immutable (record / init-only). Mutable per-row UI state such as
//      "is this checkbox ticked" lives on a ViewModel wrapper, never on the read-model, so a
//      snapshot can be replaced wholesale without diffing.
//   2. Every type carries only what a surface renders. Adding a field here because "the engine has
//      it" is how a DTO turns into a god object.
//   3. Digests, ids and release keys stay opaque strings. The UI displays and correlates them; it
//      never parses, recomputes or compares them semantically.
// ---------------------------------------------------------------------------------------------

/// <summary>One row in CapabilitySelector / CapabilityBrowser. Kept small: 1000+ instances are live.</summary>
public sealed record CapabilityRow(
    string CapabilityId,
    string Version,
    string Summary,
    IReadOnlyList<string> Requires,
    IReadOnlyList<string> Excludes)
{
    /// <summary>Display-only sort key. Ordinal so the order is stable across cultures.</summary>
    public string SortKey => CapabilityId;
}

/// <summary>
/// How a capability came to be in the resolved set. The Workbench design §4 is explicit that an
/// auto-added <c>requires</c> closure member must read as a closure member, not as a conflict.
/// </summary>
public enum CapabilityOrigin
{
    /// <summary>Not selected and not implied.</summary>
    NotSelected,

    /// <summary>Explicitly listed in the Product Definition.</summary>
    RootSelected,

    /// <summary>Pulled in by another capability's requires closure. Not user-removable directly.</summary>
    RequiredClosure
}

/// <summary>A node in CapabilityDependencyTree.</summary>
public sealed record CapabilityTreeNode(
    string CapabilityId,
    string Version,
    CapabilityOrigin Origin,
    string Explanation,
    IReadOnlyList<CapabilityTreeNode> Children);

/// <summary>
/// One member of a subset-minimal conflict set, already turned into something explainable.
///
/// The contract projection currently returns <c>IReadOnlyList&lt;string&gt;</c> for the conflict
/// set, which cannot carry the per-entry explanation the Workbench design requires. This shape is
/// what the UI needs; see architecture gap GAP-UI-03.
/// </summary>
public sealed record ConflictEntry(
    string Subject,
    string ConflictKind,
    string Explanation,
    string? Location);

/// <summary>Identity + revision block shown by ProductDefinitionHeader and ProductIdentityEditor.</summary>
public sealed record ProductIdentityView(
    string ProductId,
    string ProductVersion,
    string DisplayName,
    string Family,
    string OwnerTeam,
    string PlatformReleaseCompatRange,
    string SemanticDigest,
    string SourceRevision);

/// <summary>An entry in ProductExtensionList.</summary>
public sealed record ProductExtensionView(
    string ExtensionId,
    string VersionRange,
    string SignatureStatus,
    bool IsMockSignature);

/// <summary>An entry in LicenseFeatureMappingEditor.</summary>
public sealed record LicenseFeatureMappingView(string CapabilityId, string FeatureId);

/// <summary>Template / brand selection shown by TemplateAndBrandSelector.</summary>
public sealed record TemplateBrandView(string TemplateId, string BrandId);

/// <summary>The whole opened definition, as one immutable snapshot.</summary>
public sealed record ProductDefinitionView(
    ProductIdentityView Identity,
    IReadOnlyList<string> SelectedCapabilityIds,
    IReadOnlyList<ProductExtensionView> Extensions,
    TemplateBrandView TemplateAndBrand,
    IReadOnlyList<LicenseFeatureMappingView> LicenseFeatureMap);

/// <summary>Resolved plan summary shown by ResolvedPlanSummary.</summary>
public sealed record ResolvedPlanView(
    string VariantId,
    string PlanDigest,
    string PlatformReleaseId,
    string ResolvedFromRange,
    IReadOnlyList<CapabilityTreeNode> Closure,
    int ResolvedCapabilityCount,
    int ExtensionCount,
    int TemplateCount);

/// <summary>
/// One row of PipelineStageTimeline. <see cref="ContractStages"/> keeps the traceability from a
/// displayed row back to the contract stages it represents, so a collapsed row can never hide a
/// stage that actually ran.
/// </summary>
public sealed record PipelineStageView(
    string DisplayName,
    IReadOnlyList<DerivationStage> ContractStages,
    PipelineStageOutcome Outcome,
    string? Detail,
    int? ProgressPercent);

public enum PipelineStageOutcome
{
    Pending,
    Running,
    Passed,
    Failed,
    Canceled,
    Skipped,
    NotApplicable
}

/// <summary>One row of BuildOutputPanel / the artifact list.</summary>
public sealed record BuildOutputRow(string Path, string Hash, string Source);

/// <summary>One conformance layer result shown inside BuildRecordViewer.</summary>
public sealed record ConformanceLayerView(
    string Layer,
    ConformanceOutcome Outcome,
    string? Reason,
    string? Mode);

/// <summary>
/// The typed Build Record projection BuildRecordViewer / ProvenanceTracePanel render.
///
/// The Application projection currently returns the record as an untyped JSON <c>string</c>. Doing
/// the parse in the UI would put record-schema knowledge in the presentation layer, so this shape
/// is what the UI requires from a future typed query; see architecture gap GAP-UI-01.
/// </summary>
public sealed record BuildRecordView(
    string BuildRecordId,
    string RecordState,
    string Outcome,
    string ProductId,
    string ProductVersion,
    string Target,
    string Operator,
    string DefinitionSemanticDigest,
    string DefinitionSourceRevision,
    string VariantId,
    string PlanDigest,
    string PlatformReleaseId,
    IReadOnlyList<PipelineStageView> Stages,
    IReadOnlyList<ConformanceLayerView> ConformanceLayers,
    IReadOnlyList<BuildOutputRow> Outputs,
    string CandidateId,
    string DistributionId,
    string? RecordHash,
    DateTimeOffset? FinalizedUtc)
{
    /// <summary>
    /// A draft record must never present a final record_hash (Application Contract §4.3).
    /// The viewer keys its "draft" chrome off this rather than off a null check somewhere in XAML.
    /// </summary>
    public bool IsDraft => !string.Equals(RecordState, "finalized", StringComparison.Ordinal);
}

/// <summary>One step of ProvenanceTracePanel: field manifest locator back to every input.</summary>
public sealed record ProvenanceStep(
    string Label,
    string Value,
    string Kind);

/// <summary>An entry in DistributionSummary / Release Center.</summary>
public sealed record DistributionView(
    string ReleaseKey,
    string CandidateId,
    string DistributionId,
    string PublicationId,
    string Target,
    DateTimeOffset PublishedUtc,
    long BindingVersion,
    string SupportStatus);

/// <summary>A product row in Product Catalog.</summary>
public sealed record ProductCatalogRow(
    string ProductId,
    string ProductVersion,
    string DisplayName,
    string Family,
    string OwnerTeam,
    string LastActivity);

/// <summary>A tile on the Dashboard.</summary>
public sealed record DashboardTile(
    string Title,
    string Value,
    string Caption,
    DashboardTileTone Tone);

public enum DashboardTileTone
{
    Neutral,
    Success,
    Warning,
    Error
}

/// <summary>One line in LogViewer. Kept flat and virtualization-friendly.</summary>
public sealed record LogLine(
    long Sequence,
    DateTimeOffset OccurredUtc,
    string Stage,
    UiLogLevel Level,
    string Message);

public enum UiLogLevel
{
    Trace,
    Info,
    Warning,
    Error
}

/// <summary>A queued or shown notification in the Toast / Notification Center.</summary>
public sealed record NotificationItem(
    string Id,
    string Title,
    string? Body,
    UiLogLevel Level,
    DateTimeOffset RaisedUtc,
    string? CorrelationId);
