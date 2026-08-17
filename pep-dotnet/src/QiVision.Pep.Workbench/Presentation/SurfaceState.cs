namespace QiVision.Pep.Workbench.Presentation;

/// <summary>
/// The eight mutually exclusive presentation states every data-bearing Workbench surface can be in
/// (PEP4-C brief §5). These are presentation states, not domain states: they are derived from
/// Application Contract results (PepError.Category / stable codes, Operation state, emptiness of a
/// page) by <see cref="WorkbenchErrorPresenter"/> and by each ViewModel. A View never computes one.
///
/// Read-only and disabled are deliberately NOT members of this enum: they compose with every state
/// (a conflicted panel can also be read-only) and are modelled as orthogonal flags on
/// <see cref="SurfaceStatus"/>. They must never become a ninth or tenth exclusive state.
/// </summary>
public enum WorkbenchSurfaceState
{
    /// <summary>A request is in flight and no usable prior snapshot is being shown.</summary>
    Loading,

    /// <summary>Content is present and consistent with the current revision.</summary>
    Ready,

    /// <summary>The request completed and the result set is legitimately empty. Not an error.</summary>
    Empty,

    /// <summary>
    /// Validation blocks the next domain action: any Error-severity ValidationFinding, or a
    /// rejection whose category is validation. Warning-only findings do NOT enter this state —
    /// they ride on Ready as visible lines, because the contract severity field says they do not
    /// block.
    /// </summary>
    ValidationError,

    /// <summary>
    /// A domain conflict the user must resolve by changing inputs: unsatisfiable resolution,
    /// release-key conflict, idempotency conflict (category conflict / publication).
    /// </summary>
    Conflict,

    /// <summary>Execution, integrity, not-found or internal failure. Content is not trustworthy.</summary>
    ExecutionError,

    /// <summary>
    /// The Forge Host in this process is disposed or otherwise unable to take calls. Data on
    /// screen may be outdated but is not wrong; no domain action may be offered.
    /// </summary>
    Offline,

    /// <summary>
    /// The displayed content was computed from an input revision that is no longer current:
    /// an analysis whose input_semantic_digest no longer equals the reopened Definition's digest,
    /// a concurrent writer moving the source revision, or a Catalog Snapshot mismatch. Content
    /// stays visible but must be visibly marked and must not be used to start work. The surface
    /// never refetches "current" implicitly to escape this state.
    /// </summary>
    Stale
}

/// <summary>
/// Retry affordance a surface may offer, projected 1:1 from the contract's retryability field.
/// The UI never invents a retry path the contract forbids.
/// </summary>
public enum WorkbenchRetryAffordance
{
    /// <summary>retryability = never. No retry control is shown at all.</summary>
    None,

    /// <summary>retryability = same_request. The identical request may be re-sent.</summary>
    RetrySameRequest,

    /// <summary>retryability = new_operation. A fresh operation id is required; never reuse.</summary>
    StartNewOperation,

    /// <summary>retryability = after_external_change. Reload inputs first, then retry.</summary>
    ReloadThenRetry
}

public enum UiSeverity
{
    Info,
    Warning,
    Error
}

/// <summary>
/// One presentable finding. <see cref="Code"/> is the stable contract error code or validation
/// rule id; it is displayed verbatim so an operator can match it against the Error Registry.
/// </summary>
public sealed record UiErrorLine(
    string Code,
    UiSeverity Severity,
    string Message,
    string? Location,
    string? OwnerModule);

/// <summary>
/// Complete status of one surface: exactly one of the eight exclusive states plus the orthogonal
/// modifiers. Immutable so a snapshot can be handed across threads without tearing.
/// </summary>
public sealed record SurfaceStatus
{
    public static readonly SurfaceStatus Loading = new(WorkbenchSurfaceState.Loading);
    public static readonly SurfaceStatus Empty = new(WorkbenchSurfaceState.Empty);
    public static readonly SurfaceStatus Ready = new(WorkbenchSurfaceState.Ready);

    public SurfaceStatus(
        WorkbenchSurfaceState state,
        string? headline = null,
        string? detail = null,
        WorkbenchRetryAffordance retry = WorkbenchRetryAffordance.None,
        bool isReadOnly = false,
        bool isDisabled = false,
        IReadOnlyList<UiErrorLine>? errors = null)
    {
        if (!Enum.IsDefined(state))
        {
            throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown surface state.");
        }

        if (!Enum.IsDefined(retry))
        {
            throw new ArgumentOutOfRangeException(nameof(retry), retry, "Unknown retry affordance.");
        }

        State = state;
        Headline = headline;
        Detail = detail;
        Retry = retry;
        IsReadOnly = isReadOnly;
        IsDisabled = isDisabled;
        Errors = errors ?? Array.Empty<UiErrorLine>();
    }

    public WorkbenchSurfaceState State { get; }

    /// <summary>Short human line. Never the raw exception text of an unknown failure.</summary>
    public string? Headline { get; }

    public string? Detail { get; }

    public WorkbenchRetryAffordance Retry { get; }

    /// <summary>Modifier: the surface renders content but forbids edits.</summary>
    public bool IsReadOnly { get; }

    /// <summary>Modifier: the surface is inert because a precondition is unmet.</summary>
    public bool IsDisabled { get; }

    /// <summary>Structured findings, already projected from stable error codes.</summary>
    public IReadOnlyList<UiErrorLine> Errors { get; }

    /// <summary>
    /// True when the surface has content worth showing.
    ///
    /// Stale and Offline are included deliberately: a stale plan must stay READABLE (the operator
    /// needs to see what the last resolve produced) while being unusable as the basis for a new
    /// action, and an offline surface keeps its last-known data visible. ValidationError and
    /// Conflict keep content so the operator can see the selections that caused them. Only
    /// ExecutionError hides content outright, because a failed read has nothing trustworthy left.
    /// </summary>
    public bool HasUsableContent =>
        State is WorkbenchSurfaceState.Ready
            or WorkbenchSurfaceState.ValidationError
            or WorkbenchSurfaceState.Conflict
            or WorkbenchSurfaceState.Stale
            or WorkbenchSurfaceState.Offline;

    /// <summary>
    /// True when a domain action that writes state may be offered. Only Ready qualifies:
    /// Stale forbids it (the contract requires a fresh expected revision), Offline forbids it
    /// (no host), and the modifiers veto it in every state.
    /// </summary>
    public bool AllowsDomainWrite =>
        !IsReadOnly
        && !IsDisabled
        && State is WorkbenchSurfaceState.Ready;

    /// <summary>Returns the same state with different modifier flags.</summary>
    public SurfaceStatus With(bool? isReadOnly = null, bool? isDisabled = null) =>
        new(State, Headline, Detail, Retry, isReadOnly ?? IsReadOnly, isDisabled ?? IsDisabled, Errors);

    /// <summary>Returns the same state and modifiers with different display text.</summary>
    public SurfaceStatus Relabel(string? headline, string? detail = null) =>
        new(State, headline, detail ?? Detail, Retry, IsReadOnly, IsDisabled, Errors);
}
