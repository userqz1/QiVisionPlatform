namespace QiVision.Pep.WorkbenchUi.Core.Presentation;

/// <summary>
/// The eight mutually exclusive presentation states every data-bearing Workbench surface can be in.
///
/// These are *presentation* states, not domain states. They are derived from Application Contract
/// results (PepError.category, Operation state, emptiness of a page) by <see cref="UiErrorPresenter"/>
/// and by each ViewModel. A View never computes one.
///
/// Read-only and disabled are deliberately NOT members of this enum: they compose with every state
/// (a conflicted panel can also be read-only). They are modelled as orthogonal flags on
/// <see cref="SurfaceStatus"/>. See the component-system document, section "状态模型".
/// </summary>
public enum UiSurfaceState
{
    /// <summary>A request is in flight and no usable prior snapshot is being shown.</summary>
    Loading,

    /// <summary>The request completed and the result set is legitimately empty. Not an error.</summary>
    Empty,

    /// <summary>Content is present and consistent with the current revision.</summary>
    Ready,

    /// <summary>Content is usable but carries non-blocking findings the user should see.</summary>
    Warning,

    /// <summary>Validation findings block the next domain action (PepErrorCategory.Validation).</summary>
    Invalid,

    /// <summary>
    /// A domain conflict the user must resolve by changing inputs: unsatisfiable resolution,
    /// release-key conflict, idempotency conflict (PepErrorCategory.Conflict / Publication).
    /// </summary>
    Conflict,

    /// <summary>
    /// The displayed content was computed from an input revision that is no longer current,
    /// or a concurrent writer moved the source revision (PepErrorCategory.Concurrency).
    /// Content stays visible but must be visibly marked and must not be used to start work.
    /// </summary>
    Stale,

    /// <summary>Execution, integrity, not-found or internal failure. Content is not trustworthy.</summary>
    Failed
}

/// <summary>
/// Retry affordance the surface may offer, projected 1:1 from the contract's
/// <c>retryability</c> field. The UI never invents a retry path that the contract forbids.
/// </summary>
public enum UiRetryAffordance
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

/// <summary>
/// Complete status of one surface: one exclusive state plus the orthogonal modifiers.
/// Immutable so a snapshot can be handed across threads without tearing.
/// </summary>
public sealed record SurfaceStatus
{
    public static readonly SurfaceStatus Loading = new(UiSurfaceState.Loading);
    public static readonly SurfaceStatus Empty = new(UiSurfaceState.Empty);
    public static readonly SurfaceStatus Ready = new(UiSurfaceState.Ready);

    public SurfaceStatus(
        UiSurfaceState state,
        string? headline = null,
        string? detail = null,
        UiRetryAffordance retry = UiRetryAffordance.None,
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

    public UiSurfaceState State { get; }

    /// <summary>Short human line. Never the raw exception text of an unknown failure.</summary>
    public string? Headline { get; }

    public string? Detail { get; }

    public UiRetryAffordance Retry { get; }

    /// <summary>Modifier: the surface renders content but forbids edits.</summary>
    public bool IsReadOnly { get; }

    /// <summary>Modifier: the surface is inert because a precondition is unmet.</summary>
    public bool IsDisabled { get; }

    /// <summary>Structured findings, already projected from stable error codes.</summary>
    public IReadOnlyList<UiErrorLine> Errors { get; }

    /// <summary>
    /// True when the surface has content worth showing.
    ///
    /// Stale is included deliberately: a stale plan must stay READABLE (the operator needs to see
    /// what the last resolve produced) while being unusable as the basis for a new action. Those are
    /// two different questions, and <see cref="AllowsDomainWrite"/> answers the second. Only Failed
    /// hides content outright, because a failed read has nothing trustworthy to show.
    /// </summary>
    public bool HasUsableContent =>
        State is UiSurfaceState.Ready
            or UiSurfaceState.Warning
            or UiSurfaceState.Invalid
            or UiSurfaceState.Conflict
            or UiSurfaceState.Stale;

    /// <summary>
    /// True when a domain action that writes state may be offered. Stale and Failed both
    /// forbid it: the Application Contract requires a fresh expected_source_revision.
    /// </summary>
    public bool AllowsDomainWrite =>
        !IsReadOnly
        && !IsDisabled
        && State is UiSurfaceState.Ready or UiSurfaceState.Warning;

    /// <summary>Returns the same state with different modifier flags.</summary>
    public SurfaceStatus With(bool? isReadOnly = null, bool? isDisabled = null) =>
        new(State, Headline, Detail, Retry, isReadOnly ?? IsReadOnly, isDisabled ?? IsDisabled, Errors);

    /// <summary>Returns the same state and modifiers with different display text.</summary>
    public SurfaceStatus Relabel(string? headline, string? detail = null) =>
        new(State, headline, detail ?? Detail, Retry, IsReadOnly, IsDisabled, Errors);
}

/// <summary>
/// One presentable finding. <see cref="Code"/> is the stable contract error code or validation
/// rule id; it is displayed verbatim so a support engineer can match it against the Error Registry.
/// </summary>
public sealed record UiErrorLine(
    string Code,
    UiSeverity Severity,
    string Message,
    string? Location,
    string? OwnerModule);

public enum UiSeverity
{
    Info,
    Warning,
    Error
}
