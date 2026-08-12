# DR-DM-L-001 — 数据生命周期、资源池与观察端口边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-DM-L-001` |
| Status | **APPROVED** |
| Human Approver | `zqfly` |
| Approver role | QiVision Architecture Owner |
| Decided at | `2026-08-12T15:16:36Z` |
| Decision scope | `DM-1`～`DM-5`、`DM-14`、`DM-16` |
| Effective contract state | DM-L七项冻结；DM-E与DM-S九项继续未批准 |
| Supersedes | None |

> 本记录保存Human Architecture Owner最终授权。技术分析、Builder建议和Reviewer结论均不替代本批准。

## 1. 不可变批准输入

| 文档 | Commit | SHA-256 | 行数 |
|---|---|---|---|
| `docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md` | `02be22f7e2379af49444c047bb9d208bc59fa1d3` | `b71c7c80241aed0a77269f4eac6f4fc0b561fcc05995e89a1bd67eff78241596` | 942 |
| `docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md` | 同上 | `25ef6a5979a6c46438277ce8189eee44e4679d67992907b0d62ca41c2fc0a219` | 433 |
| `docs/architecture/QiVision_模块边界与依赖规则_v0.1.md` | 同上 | `f9ee8d44d725088ce942bee88498b723487fe82544459554262117de3fb58500` | 576 |

上述Git commit是可恢复的不可变批准快照。批准后对当前文件增加Decision Record链接、批准索引和状态元信息，不改变本记录绑定的规范性候选。任何规范性正文变化必须重新进入评审并创建新的Decision Record。

Preparation Work Item：`WI-DML-PREAPPROVAL-001`。

## 2. 逐项决定

| Decision ID | 批准值 | Outcome | 关键条件 |
|---|---|---|---|
| `DM-1` | Payload仅在Filling可写；Seal冻结载荷；Publish冻结完整DataObject；Seal后未发布进入`AbandonedBeforePublish`并归因、安全回收 | **APPROVED** | 放弃载荷不构成成功输出DataRef，不跨attempt沿用；物理复用仍等待全部holder结束并推进generation |
| `DM-2` | `data_id`、`buffer_handle`、`artifact_id`、`content_hash`严格分离 | **APPROVED** | 不提前冻结ArtifactIdentityDescriptor规范编码；该部分仍归DM-8 |
| `DM-3` | 受控引用沿有界Workflow Edge传递；热路径不经全局DataManager或数据库 | **APPROVED** | 不冻结队列实现、容量数值或DM-6交付策略 |
| `DM-4` | View/Lease有限作用域；generation仅检测安全释放后的陈旧访问；跨进程超时先隔离，确认进程终止且映射关闭后才复用同一区域 | **APPROVED** | 仅PID不是进程身份；会话区只能换新region/epoch恢复，旧区继续quarantined |
| `DM-5` | Production、Preview、Recording Staging及按需Plugin/Export Session的预算、队列、指标与所有权逻辑隔离 | **APPROVED** | 共享Allocator承担Production保留能力举证责任；证明不足采用物理分区、Production预分配或独立Export区域 |
| `DM-14` | Preview非阻塞获取、独立Pool、有界latest-wins；复制/LOD后释放Production Lease，后续压缩/IPC不得持有它 | **APPROVED** | 不批准LOD算法、帧率、编码、Transport或零拷贝路径 |
| `DM-16` | C-WORKFLOW增设窄`DataPublicationPort`，只发布事实与受控获取能力；调度线程发布有界非阻塞且不内联订阅者工作 | **APPROVED** | `delivery_profile`取值及accepted/rejected语义仍归DM-6；保留`FD-WF051-DM6`与`FD-DM16-DM6`回看 |

## 3. 边界与非授权

- 本记录不批准`DM-6`、`DM-7`～`DM-13`、`DM-15`；DM-E与DM-S仍须分别形成Decision Record；
- 不冻结Buffer ABI、IDL、共享内存布局、状态枚举编码、具体容量/Deadline/超时数值、线程/队列/Transport实现；
- 不批准Workflow Contract本身；WF-060/WF-CF-10只是必须消费本记录的候选落点，仍需A-102机器定义、Conformance、独立审查和Human Contract Owner范围批准；
- 不授权A-2xx生产实现，也不表示Gate A全部入口条件满足；
- 不把逻辑Pool隔离解释为必须存在四个物理Allocator，但实现必须承担举证责任。

## 4. 前向依赖

`DM-16`先于`DM-6`批准。DM-E评审若改变Profile分类、交付保证、丢失或accepted/rejected语义，必须同时回看：

- 数据管理规格的`DataPublication.delivery_profile`；
- Workflow Contract的WF-050、WF-060及`FD-WF051-DM6`；
- Gate A的`FD-DM16-DM6`；
- Platform Protocol的Preview/Recording投影。

有规范性影响时重新批准受影响范围，不得静默沿用本记录。

## 5. 人类批准声明

```text
I approve DM-L: DM-1 through DM-5, DM-14 and DM-16 against commit
02be22f7e2379af49444c047bb9d208bc59fa1d3 and the three SHA-256
bindings recorded in section 1.

This approval freezes only publication/abandonment lifecycle, identity
separation, hot-path routing, Lease safety, resource-pool isolation,
Preview isolation and DataPublicationPort responsibility boundaries.
It does not approve DM-6, DM-E, DM-S, ABI/IDL, concrete capacity or
timeout values, thread/queue/Transport implementations, or A-2xx code.

Approver: zqfly
Role: QiVision Architecture Owner
UTC timestamp: 2026-08-12T15:16:36Z
Approval method: authenticated interactive task instruction
```

## 6. 后续替代

本记录发布后保持不变。纠正、撤销或改变范围时创建新的Decision Record，并以`supersedes`连接。
