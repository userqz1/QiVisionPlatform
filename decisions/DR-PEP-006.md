# DR-PEP-006 — PEP3-D 可恢复阶段推进与取消公共面修订

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-006` |
| Status | **DRAFT · NOT APPROVED** |
| Decision scope | F-PIPELINE 开工前的阶段推进、非终态扫描、持久化取消与 Provenance 只读恢复投影 |
| Human Approver | `<待人类填写>` |
| Approver role | `<待人类填写>` |
| Decided at | `<待人类填写 UTC>` |
| Approval input | `<待冻结候选 commit>` |
| Effective baseline | `main@bcaa9ebf1b9bf99b4e31c7e8abcb70c258e4537c` |
| Supersedes / superseded by | 扩展 DR-PEP-004/005 的 F-PIPELINE 可执行公共面；不改变其余决定 |

## 1. 输入事实

PEP3-C1/C2/C3/C4 已独立审查 PASS 并合入本地 main。开始实现 F-PIPELINE 时机械复现：

1. 状态机拒绝 `running → running`，九阶段只能进入第一阶段，无法持久化后续进度；
2. OperationStore 无非终态列举，重启后台处理器无法发现待恢复对象；
3. 非 owner Host 无法持久化取消请求，进程内取消信号会在崩溃或多 Host 场景丢失；
4. Build Record 草稿承载恢复事实，但 F-PROVENANCE 无只读恢复面；Pipeline 若直读
   IRecordStore 会破坏模块所有权。

精确复现、候选形状与 Conformance 见
[WI-PEP3-D-RECOVERY-CONTRACT-001](../docs/work-items/WI-PEP3-D-RECOVERY-CONTRACT-001.md)。

## 2. 批准候选

| # | 候选决定 | 约束 |
|---|---|---|
| 1 | 允许 `running → running` | 仅用于同一 Operation 的 stage 单调推进；owner fence、身份不变、sequence+outbox 原子性继续强制；终态不放宽 |
| 2 | `IOperationStore.ListNonTerminalAsync` | 稳定分页、只读、不取 owner、不续租；重启扫描持久对象的唯一入口 |
| 3 | `IOperationStore.RequestCancellationAsync` | 仅 `queued|running → cancel_requested`，状态与 outbox 原子写；不需要 owner fence但不能推进 stage/终态；重复与终态请求零写入且结果可判定 |
| 4 | F-PROVENANCE 只读恢复投影 | 严格验证并复制 Store 已持久化事实；不改 IRecordStore，不允许 Pipeline 旁路或形成第二权威 |
| 5 | 单一 Contract Editor 与必需 Conformance | 先独立落地和审查本修订，再恢复 PEP3-D；现有 DR-PEP-004 lease/takeover/fence 负向语义必须保持 |

## 3. 明确不批准

- F-PIPELINE 直接依赖或解析 `IRecordStore`；
- 以进程内队列、字典或 CancellationToken 作为取消与恢复权威；
- 仅凭 owner lease 超时接管，或省略 Build 后的执行器退出证明；
- stage 回退、终态原地重试、取消请求直接写 canceled；
- PEP3-E、PEP-4、Workbench 正式实现、真实构建工具链、具体容量/Deadline/租约值；
- 身份投影、Manifest、Candidate、Publish、Release 或既有 Golden 的变化。

## 4. 实施顺序

1. 独立 Reviewer 只读审查本候选；
2. Human Architecture Owner 明确批准并绑定候选 commit；
3. 单一 Contract Editor 实现公共修订、文件 Store、F-PROVENANCE 与 Conformance；
4. 独立 Reviewer PASS 后合入本地 main；
5. F-PIPELINE 从新 main 继续，仍不得依赖 F-PUBLISH。

## 5. Human Approval

尚未发生。Reviewer PASS 不等于 Human Approval；本节不得由 Builder 预填。

## 6. 后续替代

批准发布后不原地改写；纠正、撤销或扩大范围时创建新的 Decision Record 并显式 supersedes。
