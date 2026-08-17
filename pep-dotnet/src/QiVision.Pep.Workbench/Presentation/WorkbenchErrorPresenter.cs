using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;

namespace QiVision.Pep.Workbench.Presentation;

/// <summary>
/// Single place where a structured <see cref="PepError"/> becomes a presentation decision.
///
/// Rules this type exists to enforce (PEP4-C brief §5):
///   1. The branch is chosen from <c>Category</c> / stable <c>Code</c> only. Never from message text.
///   2. The retry affordance is projected from <c>Retryability</c>. The UI never offers a retry the
///      contract forbids, and never silently upgrades "never" to a retry button.
///   3. An UNKNOWN code or out-of-range category is not a crash and not a guess. It degrades to
///      ExecutionError, keeps the raw code visible, and offers no retry for unknown retryability.
///      This is what keeps the Workbench forward-compatible with additive Error Registry entries.
///   4. The message is passed through unchanged — the Workbench visualises, it does not rewrite.
///   5. Validation severity comes from the public <see cref="ValidationFinding.Severity"/> field
///      only; the presenter never infers Error/Warning from finding text.
/// </summary>
public static class WorkbenchErrorPresenter
{
    /// <summary>
    /// Codes whose presentation differs from their category default. Kept deliberately small:
    /// every entry is a claim that the category default would mislead the operator.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, WorkbenchSurfaceState> CodeOverrides =
        new Dictionary<string, WorkbenchSurfaceState>(StringComparer.Ordinal)
        {
            // A resolve that does not bind the CURRENT Catalog Snapshot is a stale-input condition:
            // the surface must mark itself Stale and wait for an explicit reload — it must not
            // implicitly fetch "current" and retry (PEP4-C brief §5). The category default for
            // integrity (ExecutionError) would wrongly discard the on-screen content.
            ["PEP.RESOLVER.INPUT_INTEGRITY"] = WorkbenchSurfaceState.Stale
        };

    public static WorkbenchSurfaceState MapState(PepError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        if (CodeOverrides.TryGetValue(error.Code, out var overridden))
        {
            return overridden;
        }

        return error.Category switch
        {
            PepErrorCategory.Validation => WorkbenchSurfaceState.ValidationError,
            PepErrorCategory.Conflict => WorkbenchSurfaceState.Conflict,
            PepErrorCategory.Publication => WorkbenchSurfaceState.Conflict,
            PepErrorCategory.Concurrency => WorkbenchSurfaceState.Stale,
            PepErrorCategory.NotFound => WorkbenchSurfaceState.ExecutionError,
            PepErrorCategory.Integrity => WorkbenchSurfaceState.ExecutionError,
            PepErrorCategory.Execution => WorkbenchSurfaceState.ExecutionError,
            PepErrorCategory.Canceled => WorkbenchSurfaceState.ExecutionError,
            PepErrorCategory.Internal => WorkbenchSurfaceState.ExecutionError,

            // Unknown category (registry grew, this build did not): conservative, still legible.
            _ => WorkbenchSurfaceState.ExecutionError
        };
    }

    public static WorkbenchRetryAffordance MapRetry(PepError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return error.Retryability switch
        {
            PepRetryability.Never => WorkbenchRetryAffordance.None,
            PepRetryability.SameRequest => WorkbenchRetryAffordance.RetrySameRequest,
            PepRetryability.NewOperation => WorkbenchRetryAffordance.StartNewOperation,
            PepRetryability.AfterExternalChange => WorkbenchRetryAffordance.ReloadThenRetry,

            // Unknown retryability must NOT become a retry button.
            _ => WorkbenchRetryAffordance.None
        };
    }

    public static UiSeverity MapSeverity(PepError error) =>
        MapState(error) switch
        {
            WorkbenchSurfaceState.Stale => UiSeverity.Warning,
            WorkbenchSurfaceState.Ready or WorkbenchSurfaceState.Empty => UiSeverity.Info,
            _ => UiSeverity.Error
        };

    /// <summary>Projects one error into the single line a banner or list row renders.</summary>
    public static UiErrorLine ToLine(PepError error)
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
    public static SurfaceStatus ToStatus(PepError error, bool isReadOnly = false)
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
    /// Projects a validation result. The state is decided by the public Severity field alone:
    /// any Error finding puts the surface in ValidationError; Warning-only findings keep the
    /// surface Ready while every warning stays visible as a line. An undefined severity value is
    /// a schema violation and is treated conservatively as Error.
    /// </summary>
    public static SurfaceStatus ToValidationStatus(
        IReadOnlyList<ValidationFinding> findings,
        bool isReadOnly = false)
    {
        ArgumentNullException.ThrowIfNull(findings);

        if (findings.Count == 0)
        {
            return new SurfaceStatus(WorkbenchSurfaceState.Ready, headline: "校验通过：0 错误 0 警告", isReadOnly: isReadOnly);
        }

        var lines = findings
            .Select(finding => new UiErrorLine(
                finding.RuleId,
                SeverityOf(finding),
                finding.Message,
                finding.Location,
                OwnerModule: null))
            .ToArray();

        var errorCount = lines.Count(line => line.Severity == UiSeverity.Error);
        var warningCount = lines.Length - errorCount;

        if (errorCount == 0)
        {
            return new SurfaceStatus(
                WorkbenchSurfaceState.Ready,
                headline: $"校验通过：0 错误 {warningCount} 警告",
                detail: "警告不阻塞后续动作；下列条目为完整结果。",
                isReadOnly: isReadOnly,
                errors: lines);
        }

        return new SurfaceStatus(
            WorkbenchSurfaceState.ValidationError,
            headline: $"校验未通过：{errorCount} 错误 {warningCount} 警告",
            detail: "校验不因第一个错误短路；下列条目为完整结果。",
            retry: WorkbenchRetryAffordance.ReloadThenRetry,
            isReadOnly: isReadOnly,
            errors: lines);
    }

    private static UiSeverity SeverityOf(ValidationFinding finding) => finding.Severity switch
    {
        ValidationSeverity.Warning => UiSeverity.Warning,
        ValidationSeverity.Error => UiSeverity.Error,
        // Undefined enum value = schema violation; degrade conservatively, never guess "warning".
        _ => UiSeverity.Error
    };

    /// <summary>Standard status for a surface whose host is unavailable.</summary>
    public static SurfaceStatus OfflineStatus(string? detail = null) => new(
        WorkbenchSurfaceState.Offline,
        headline: "Forge Host 不可用",
        detail: detail ?? "宿主已停止或已释放；页面数据可能过时，但不会自动丢弃。",
        retry: WorkbenchRetryAffordance.RetrySameRequest);

    private static string HeadlineFor(WorkbenchSurfaceState state) => state switch
    {
        WorkbenchSurfaceState.ValidationError => "定义未通过校验",
        WorkbenchSurfaceState.Conflict => "存在冲突，需要修改输入",
        WorkbenchSurfaceState.Stale => "内容已过期",
        WorkbenchSurfaceState.ExecutionError => "操作失败",
        WorkbenchSurfaceState.Offline => "Forge Host 不可用",
        WorkbenchSurfaceState.Empty => "没有内容",
        WorkbenchSurfaceState.Loading => "加载中",
        _ => "操作失败"
    };
}
