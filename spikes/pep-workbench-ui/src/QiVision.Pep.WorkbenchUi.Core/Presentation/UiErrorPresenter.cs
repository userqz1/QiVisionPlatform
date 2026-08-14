using QiVision.Pep.WorkbenchUi.Core.Contracts;

namespace QiVision.Pep.WorkbenchUi.Core.Presentation;

/// <summary>
/// Single place where a structured <see cref="ForgeError"/> becomes a presentation decision.
///
/// Rules this type exists to enforce (Application Contract §3.3 and Workbench design §7.3):
///   1. The branch is chosen from <c>category</c> / <c>code</c> only. Never from message text.
///   2. The retry affordance is projected from <c>retryability</c>. The UI never offers a retry
///      the contract forbids, and never silently upgrades "never" to a retry button.
///   3. An UNKNOWN code is not a crash and not a guess. It degrades to Failed, keeps the raw code
///      visible, and takes the conservative affordance for its category. This is what makes the
///      Workbench forward-compatible with additive Error Registry entries.
///   4. The message is passed through unchanged. Workbench "只做可视化，不改写语义".
/// </summary>
public static class UiErrorPresenter
{
    /// <summary>
    /// Codes whose presentation differs from their category default. Kept deliberately small:
    /// every entry here is a claim that the category default would mislead the operator.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, UiSurfaceState> CodeOverrides =
        new Dictionary<string, UiSurfaceState>(StringComparer.Ordinal)
        {
            // A concurrent writer moved the source revision. Content on screen is still readable,
            // so this is Stale (keep + mark), not Failed (discard).
            ["PEP.DEFINITION.REVISION_CONFLICT"] = UiSurfaceState.Stale,

            // The definition vanished underneath an open editor. Nothing left to show.
            ["PEP.DEFINITION.NOT_FOUND"] = UiSurfaceState.Failed,

            // Unsatisfiable resolution is the ConflictViewer's entire reason to exist: it is a
            // user-resolvable conflict, not an engine failure.
            ["PEP.RESOLVER.UNSATISFIABLE"] = UiSurfaceState.Conflict,

            // Release key already bound to another candidate. User-resolvable at the release layer.
            ["PEP.PUBLICATION.RELEASE_KEY_CONFLICT"] = UiSurfaceState.Conflict
        };

    public static UiSurfaceState MapState(ForgeError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        if (CodeOverrides.TryGetValue(error.Code, out var overridden))
        {
            return overridden;
        }

        return error.Category switch
        {
            ForgeErrorCategory.Validation => UiSurfaceState.Invalid,
            ForgeErrorCategory.Conflict => UiSurfaceState.Conflict,
            ForgeErrorCategory.Publication => UiSurfaceState.Conflict,
            ForgeErrorCategory.Concurrency => UiSurfaceState.Stale,
            ForgeErrorCategory.Canceled => UiSurfaceState.Warning,
            ForgeErrorCategory.NotFound => UiSurfaceState.Failed,
            ForgeErrorCategory.Integrity => UiSurfaceState.Failed,
            ForgeErrorCategory.Execution => UiSurfaceState.Failed,
            ForgeErrorCategory.Internal => UiSurfaceState.Failed,

            // Unknown category (registry grew, this build did not). Conservative, still legible.
            _ => UiSurfaceState.Failed
        };
    }

    public static UiRetryAffordance MapRetry(ForgeError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return error.Retryability switch
        {
            ForgeRetryability.Never => UiRetryAffordance.None,
            ForgeRetryability.SameRequest => UiRetryAffordance.RetrySameRequest,
            ForgeRetryability.NewOperation => UiRetryAffordance.StartNewOperation,
            ForgeRetryability.AfterExternalChange => UiRetryAffordance.ReloadThenRetry,

            // Unknown retryability must NOT become a retry button.
            _ => UiRetryAffordance.None
        };
    }

    public static UiSeverity MapSeverity(ForgeError error) =>
        MapState(error) switch
        {
            UiSurfaceState.Warning => UiSeverity.Warning,
            UiSurfaceState.Ready or UiSurfaceState.Empty => UiSeverity.Info,
            _ => UiSeverity.Error
        };

    /// <summary>Projects one error into the single line a banner or list row renders.</summary>
    public static UiErrorLine ToLine(ForgeError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new UiErrorLine(
            error.Code,
            MapSeverity(error),
            error.Message,
            error.Location,
            error.OwnerModule);
    }

    /// <summary>Projects a rejected response into a complete surface status.</summary>
    public static SurfaceStatus ToStatus(ForgeError error, bool isReadOnly = false)
    {
        ArgumentNullException.ThrowIfNull(error);

        var state = MapState(error);
        return new SurfaceStatus(
            state,
            headline: HeadlineFor(state),
            detail: error.Message,
            retry: MapRetry(error),
            isReadOnly: isReadOnly,
            errors: new[] { ToLine(error) });
    }

    /// <summary>
    /// Projects a validation finding set. Findings carry no severity in the contract DTO, so every
    /// finding is presented at Error severity and the surface goes Invalid whenever the set is
    /// non-empty. See architecture gap GAP-UI-04: the Designer is specified to display
    /// "0 错误 0 警告" but ValidationFinding cannot express the warning half.
    /// </summary>
    public static SurfaceStatus ToValidationStatus(
        IReadOnlyList<ForgeValidationFinding> findings,
        bool isReadOnly = false)
    {
        ArgumentNullException.ThrowIfNull(findings);

        if (findings.Count == 0)
        {
            return new SurfaceStatus(UiSurfaceState.Ready, headline: "校验通过", isReadOnly: isReadOnly);
        }

        var lines = findings
            .Select(finding => new UiErrorLine(
                finding.RuleId,
                UiSeverity.Error,
                finding.Message,
                finding.Location,
                OwnerModule: null))
            .ToArray();

        return new SurfaceStatus(
            UiSurfaceState.Invalid,
            headline: $"{lines.Length} 项校验错误",
            detail: "校验不因第一个错误短路；下列条目为完整结果。",
            retry: UiRetryAffordance.ReloadThenRetry,
            isReadOnly: isReadOnly,
            errors: lines);
    }

    private static string HeadlineFor(UiSurfaceState state) => state switch
    {
        UiSurfaceState.Invalid => "定义未通过校验",
        UiSurfaceState.Conflict => "存在冲突，需要修改输入",
        UiSurfaceState.Stale => "内容已过期",
        UiSurfaceState.Warning => "已取消",
        UiSurfaceState.Failed => "操作失败",
        UiSurfaceState.Empty => "没有内容",
        UiSurfaceState.Loading => "加载中",
        _ => "操作失败"
    };
}
