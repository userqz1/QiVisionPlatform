using System.Collections.ObjectModel;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;

namespace QiVision.Pep.Workbench.ViewModels;

/// <summary>One diagnostics sample: a labelled SurfaceStatus for visual inspection.</summary>
public sealed record StateSample(string Label, string Explanation, SurfaceStatus Status);

/// <summary>
/// 组件诊断 — a DEVELOPMENT page (never a business page, and labelled as such by
/// <see cref="IsDevelopmentPage"/>): renders each of the eight exclusive states and both
/// orthogonal modifiers so reviewers can inspect the state hosts and badge vocabulary without
/// manufacturing real failures.
/// </summary>
public sealed class DiagnosticsViewModel : PageViewModel
{
    public DiagnosticsViewModel(IWorkbenchGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
    }

    public override string Title => "组件诊断";

    public override string NavigationGlyph => "⚑";

    public override string Subtitle => "开发功能：八互斥状态与正交修饰的可视核对，不承载业务数据";

    public override bool IsDevelopmentPage => true;

    public ObservableCollection<StateSample> Samples { get; } = [];

    protected override Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        Publish(() =>
        {
            if (Samples.Count > 0)
            {
                return;
            }

            Samples.Add(new StateSample(
                "Loading", "请求进行中且没有可用旧快照。",
                new SurfaceStatus(WorkbenchSurfaceState.Loading, headline: "加载中")));
            Samples.Add(new StateSample(
                "Ready", "内容与当前修订一致。",
                new SurfaceStatus(WorkbenchSurfaceState.Ready, headline: "就绪")));
            Samples.Add(new StateSample(
                "Empty", "结果合法为空，不是错误。",
                new SurfaceStatus(WorkbenchSurfaceState.Empty, headline: "没有内容", detail: "合法的空结果。")));
            Samples.Add(new StateSample(
                "ValidationError", "Severity=error 的 Finding 阻塞下一步动作。",
                new SurfaceStatus(
                    WorkbenchSurfaceState.ValidationError,
                    headline: "校验未通过：1 错误 1 警告",
                    retry: WorkbenchRetryAffordance.ReloadThenRetry,
                    errors:
                    [
                        new UiErrorLine("schema.capability_reference", UiSeverity.Error, "capability 'cap.missing' 不在目录中。", "/capabilities/3", null),
                        new UiErrorLine("schema.display_name_length", UiSeverity.Warning, "display_name 建议不超过 64 字符。", "/identity/display_name", null)
                    ])));
            Samples.Add(new StateSample(
                "Conflict", "用户可解的域冲突（如不可满足求解）。",
                new SurfaceStatus(
                    WorkbenchSurfaceState.Conflict,
                    headline: "MinimalConflictSet：2 项",
                    retry: WorkbenchRetryAffordance.ReloadThenRetry,
                    errors: [new UiErrorLine("PEP.RESOLVER.UNSATISFIABLE", UiSeverity.Error, "移除集合中任一项即可求解。", null, "F-RESOLVER")])));
            Samples.Add(new StateSample(
                "ExecutionError", "执行/完整性/内部失败；内容不可信，不再显示。",
                new SurfaceStatus(
                    WorkbenchSurfaceState.ExecutionError,
                    headline: "操作失败",
                    retry: WorkbenchRetryAffordance.StartNewOperation,
                    errors: [new UiErrorLine("PEP.OPERATION.PROCESS_LOST", UiSeverity.Error, "运行中的派生失去了执行器所有权。", null, "F-PIPELINE")])));
            Samples.Add(new StateSample(
                "Offline", "宿主不可用；屏上数据可能过时但不是错误数据。",
                WorkbenchErrorPresenter.OfflineStatus()));
            Samples.Add(new StateSample(
                "Stale", "input_semantic_digest 不再等于当前定义摘要。",
                new SurfaceStatus(
                    WorkbenchSurfaceState.Stale,
                    headline: "内容已过期",
                    detail: "保存产生了新修订；旧分析保留展示但不能作为新动作依据。",
                    retry: WorkbenchRetryAffordance.ReloadThenRetry)));
            Samples.Add(new StateSample(
                "Ready + ReadOnly", "只读是修饰，不是第九个状态。",
                new SurfaceStatus(WorkbenchSurfaceState.Ready, headline: "就绪（只读）", isReadOnly: true)));
            Samples.Add(new StateSample(
                "Conflict + Disabled", "禁用与冲突并存：修饰正交于八状态。",
                new SurfaceStatus(
                    WorkbenchSurfaceState.Conflict,
                    headline: "冲突且禁用",
                    isDisabled: true,
                    errors: [new UiErrorLine("PEP.IDEMPOTENCY.CONFLICT", UiSeverity.Error, "同 key 不同内容。", null, "F-PIPELINE/F-PUBLISH")])));
        });

        return Task.FromResult(SurfaceStatus.Ready);
    }
}
