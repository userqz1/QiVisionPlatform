using QiVision.Pep.WorkbenchUi.Core.Contracts;
using QiVision.Pep.WorkbenchUi.Core.UiModels;

namespace QiVision.Pep.WorkbenchUi.Core.Gateway;

/// <summary>
/// The ONLY seam between the Workbench presentation layer and the Forge Application API.
///
/// Boundary rules this interface encodes (Application Contract §12, AGENTS.md architecture invariants):
///   * Every member returns an already-adapted UI read-model. The presentation layer never sees a
///     Store, an F-* module type, a file path, or a repository handle.
///   * Every member is async and takes a CancellationToken. There is no synchronous door.
///   * Nothing here mutates a Product Definition except <see cref="SaveDefinitionAsync"/>, which is
///     a conditional write keyed on the expected source revision — never on the semantic digest.
///   * Read operations return <see cref="ForgeResponse{T}"/> so a structured rejection is a normal
///     return value, not an exception. The UI must branch on codes, not catch text.
///
/// In the spike this is implemented by <see cref="MockForgeGateway"/> over frozen fixture data.
/// In the real Workbench it is implemented by an adapter over <c>IForgeApplication</c>. No other
/// implementation is legitimate: a second implementation that reaches past the Application API
/// would be the architecture violation described in Workbench design §7.5.
/// </summary>
public interface IForgeGateway
{
    // --- Catalog / Definition -----------------------------------------------------------------

    Task<ForgeResponse<ForgePage<ProductCatalogRow>>> ListProductsAsync(
        string? filter,
        string? cursor,
        CancellationToken cancellationToken);

    Task<ForgeResponse<ProductDefinitionView>> OpenDefinitionAsync(
        string productId,
        string productVersion,
        CancellationToken cancellationToken);

    /// <summary>
    /// Conditional save. <paramref name="expectedSourceRevision"/> is the byte revision captured at
    /// open time. A comment-only edit by another writer must still conflict.
    /// </summary>
    Task<ForgeResponse<ProductIdentityView>> SaveDefinitionAsync(
        ProductDefinitionView definition,
        string expectedSourceRevision,
        CancellationToken cancellationToken);

    // --- Capability catalog -------------------------------------------------------------------

    /// <summary>
    /// Capabilities of one exact Platform Release. Returns the full set; paging is the caller's
    /// concern because the selector must virtualize rather than page.
    /// </summary>
    Task<ForgeResponse<IReadOnlyList<CapabilityRow>>> ListCapabilitiesAsync(
        string platformReleaseId,
        CancellationToken cancellationToken);

    // --- Analysis -----------------------------------------------------------------------------

    Task<ForgeResponse<IReadOnlyList<ForgeValidationFinding>>> ValidateAsync(
        ProductDefinitionView definition,
        CancellationToken cancellationToken);

    /// <summary>
    /// Resolve. Mirrors the approved <c>ResolutionResult(Plan?, MinimalConflictSet)</c> shape: an
    /// unsatisfiable input is a COMPLETED query result carrying a conflict set, not a transport
    /// rejection. Only a malformed constraint or an input-integrity failure rejects.
    /// </summary>
    Task<ForgeResponse<ResolutionOutcome>> ResolveAsync(
        ProductDefinitionView definition,
        CancellationToken cancellationToken);

    // --- Derivation ---------------------------------------------------------------------------

    Task<ForgeResponse<ForgeDerivationSnapshot>> StartDerivationAsync(
        string productId,
        string productVersion,
        string expectedSourceRevision,
        string target,
        string idempotencyKey,
        CancellationToken cancellationToken);

    /// <summary>Requests cancellation only. The terminal state still comes from the event stream.</summary>
    Task<ForgeResponse<ForgeDerivationSnapshot>> RequestCancelAsync(
        string operationId,
        string idempotencyKey,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reads events strictly after <paramref name="afterSequence"/>. At-least-once delivery: the
    /// caller de-duplicates on event id. Returning no new events is NOT success.
    /// </summary>
    Task<ForgeResponse<ForgePage<ForgeOperationEvent>>> GetOperationEventsAsync(
        string operationId,
        long afterSequence,
        int pageSize,
        CancellationToken cancellationToken);

    Task<ForgeResponse<ForgeDerivationSnapshot>> GetOperationAsync(
        string operationId,
        CancellationToken cancellationToken);

    // --- Provenance / Publishing --------------------------------------------------------------

    Task<ForgeResponse<BuildRecordView>> GetBuildRecordAsync(
        string buildRecordId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reverse lookup from a field manifest locator to the Build Record.
    ///
    /// ARCHITECTURE GAP GAP-UI-05: the approved Application projection has no such query. It offers
    /// only GetBuildRecord(build_record_id). The Workbench page "Build Record 与现场版本反查" cannot
    /// be built without it. The spike declares the shape the UI needs; the mock satisfies it locally.
    /// </summary>
    Task<ForgeResponse<BuildRecordView>> FindBuildRecordByLocatorAsync(
        string locator,
        CancellationToken cancellationToken);

    Task<ForgeResponse<ForgePage<DistributionView>>> ListDistributionsAsync(
        string? filter,
        string? cursor,
        CancellationToken cancellationToken);
}

/// <summary>
/// Resolve result. Exactly one of <see cref="Plan"/> / non-empty <see cref="Conflicts"/> is present,
/// mirroring the approved <c>ResolutionResult(Plan?, MinimalConflictSet)</c>.
///
/// <see cref="InputSemanticDigest"/> is an ADDITION the UI needs and the contract does not yet have:
/// without it the Workbench cannot tell whether a displayed plan still matches the definition on
/// screen, which is precisely the Stale state the contract asks for in §4.2. See GAP-UI-06.
/// </summary>
public sealed record ResolutionOutcome
{
    public ResolutionOutcome(
        ResolvedPlanView? plan,
        IReadOnlyList<ConflictEntry> conflicts,
        string inputSemanticDigest)
    {
        ArgumentNullException.ThrowIfNull(conflicts);
        ArgumentException.ThrowIfNullOrEmpty(inputSemanticDigest);

        if ((plan is not null) == (conflicts.Count > 0))
        {
            throw new ArgumentException(
                "A resolution yields either a plan or a non-empty conflict set, never both and never neither.",
                nameof(plan));
        }

        Plan = plan;
        Conflicts = conflicts;
        InputSemanticDigest = inputSemanticDigest;
    }

    public ResolvedPlanView? Plan { get; }

    /// <summary>Subset-minimal conflict set. Empty exactly when <see cref="Plan"/> is present.</summary>
    public IReadOnlyList<ConflictEntry> Conflicts { get; }

    public string InputSemanticDigest { get; }

    public bool IsSatisfiable => Plan is not null;
}
