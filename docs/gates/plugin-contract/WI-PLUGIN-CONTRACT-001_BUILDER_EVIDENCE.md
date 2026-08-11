# WI-PLUGIN-CONTRACT-001 Builder Evidence

| 项目 | 内容 |
|---|---|
| Work Item | `WI-PLUGIN-CONTRACT-001` |
| Builder | Codex（独立 worktree） |
| 候选文件 | [QiVision Plugin Contract — Minimal Candidate](../../architecture/QiVision_Plugin_Contract_Minimal_Candidate_v0.1.md) |
| 候选 SHA-256 | `ff7a5170a40c582717923489c7a887014d1aa4f38acaf2d5b1263d9b8694c33d` |
| 结论 | Builder 自检通过；仍须独立 Reviewer 与 Human Contract Owner 批准 |

## 1. 机械检查

- 规范条款：83 个定义、83 个唯一 ID、0 个重复。
- Conformance：22 个场景（`PL-CF-01`～`PL-CF-22`）。
- 开放项：9 个（`PL-OD-01`～`PL-OD-09`）。
- Markdown 围栏：4 个，成对闭合。
- 全仓本地链接与围栏：治理预检 `DOC-001 PASS`。
- 写集与保护路径：治理预检 `SCOPE-002 PASS`、`SCOPE-003 PASS`。
- 产品构建：不适用；本工作项仅增加契约候选与证据。

## 2. 权威与依赖核验

候选只拥有插件包、Manifest、能力注册、Host/Plugin 生命周期、执行模式、信任与隔离、版本兼容、错误与资源、权限和诊断的共同语义；下列权威保持引用关系：

- 数据类型、坐标、时间、Buffer 与数值等价仍属于 C-DATA；
- Node、DAG、Run、交付、重试和 ExternalEffect 仍属于 C-WORKFLOW；
- Project/Recipe Revision、Deployment 锁定和策略仍属于 C-PROJECT；
- 远程会话、命令、状态、事件和 Capability 协商仍属于 C-PROTOCOL；
- Artifact、RunRecord、Recording、Retention 与跨进程 Lease 回收仍属于数据管理架构；
- 设备、算法、存储、加速器和集成领域行为仍由各 Profile 拥有。

未冻结 C ABI、IDL、RPC、序列化、共享内存布局、签名算法、证书体系、线程库或沙箱实现。未修改其他契约候选、硬件 Profile、`contracts/**` 或根构建文件。

## 3. 前向回看

未批准的 DC、DM、Workflow、Project、Protocol 与 Device/I/O Profile 依赖已经集中登记在候选 §14。任一来源条款批准或改变后，C-PLUGIN 必须回看对应 PL 条款；候选引用不构成循环批准依据。

## 4. 证据边界

本文件是 Builder 自检摘要，不代替：

- 由独立 Reviewer 完成的语义审查；
- Human Contract Owner 的 Decision Record；
- 后续 SDK Interface、Plugin ABI、Manifest Schema 与隔离 Host Spike 的实现证据。

精确 Builder 提交、制品哈希、必需检查和验收映射由仓库外生成的 `qivision.evidence-manifest/1` 清单绑定，交由 Integrator 复核。
