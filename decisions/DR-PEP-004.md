# DR-PEP-004 — PEP2-D OperationStore Owner Lease 安全接管公共契约修订

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-004` |
| Status | **APPROVED** |
| Decision scope | `IOperationStore` owner lease 语义与恢复接管公共面修订（PEP2-D 前置契约修订） |
| Human Approver | `zqfly` |
| Approver role | `QiVision Architecture Owner` |
| Decided at | `2026-08-14T07:11:18Z`（批准消息发出于本 Builder 会话，见 §5 原文转录） |
| Effective baseline | `main@3c5ba4d`（PEP2-A CM-3 修订已合并） |
| Supersedes / superseded by | 扩展 [DR-PEP-003](./DR-PEP-003.md) PEP2-STORE 范围内 OperationStore 的公共语义；不改变 DR-PEP-001/002/003 其余任何决定 |

## 1. 背景与输入事实

PEP-0 冻结的 `IOperationStore` 提供 `TryAcquireOwnerAsync / RenewOwnerAsync / ReleaseOwnerAsync` 与 `CompareExchangeWithOutboxAsync`，但未定义租约过期后的**安全接管**语义：内存替身对已存在租约（含过期）一律拒绝获取，文件型 Store（PEP2-D 批准范围）必须回答"宿主崩溃后谁能接管、凭什么接管"。Application Contract §9 已确立"lease 超时不证明进程死亡；process_lost 必须确认 BuildExecutor 进程树不存在"。本修订把该语义落为可执行的公共契约。

## 2. 批准范围（逐项）

| # | 决定 | 约束 |
|---|---|---|
| 1 | 普通 `TryAcquireOwnerAsync` 只能取得**真正无 owner** 的槽位 | 租约过期**不得**自动抢占；过期槽位对普通获取仍视为占用 |
| 2 | 新增 owner **只读观察接口**与显式 `TryTakeoverExpiredOwnerAsync` | 观察不改状态、不续租；接管是显式、独立的公共操作 |
| 3 | 接管必须**同时**满足四条件 | Store 权威时钟确认租约过期；owner epoch 与 Operation version 匹配；Operation 非终态；携带结构化 `RecoveryAttestation` |
| 4 | Attestation 分级 | Build 阶段之前允许 `PreBuildNoExecutor` 证明；进入 Build 或之后必须携带**已确认退出**的精确 `ExecutionId + ProcessIdentity` 与证据引用；不得以"未发现 handle"或仅凭超时推断进程已死亡 |
| 5 | owner epoch **单调递增且不得复用** | 接管后产生新 token；旧 epoch 永久失效 |
| 6 | Operation 状态与 outbox 的 CAS 必须携带当前 **owner fence** | 唯一例外：`initializing → queued` 的明确无 owner 建立步骤允许无 fence |
| 7 | 旧、过期或不匹配 fence 对 renew / release / CAS **必须失败且零写入** | renew/release 返回可判定结果（不得以无差别布尔或异常掩盖原因） |
| 8 | 新增内存与文件 Store Conformance | 至少覆盖：双 Host 竞争、旧 owner 隔离（fenced-out 写入零生效）、重启恢复、process_lost 收口 |

## 3. 明确不批准

- F-PIPELINE 与任何生产 Operation 编排（仍属 PEP-3）；
- **自动**超时抢占（任何隐式接管路径）；
- BuildExecutor 实现；
- 具体租约时长取值（实现参数，不入契约）；
- 长期存储选型；
- PEP-3 及以后范围。

PEP2-D 其余三个 Store（PlanBlobStore、RecordStore、CandidateStore）的既有批准范围不变。

## 4. 实施安排

- 本修订触碰 PEP-0 公共 Port（`IOperationStore`）与相关 DTO（`OwnerLease`、新增 `RecoveryAttestation` 等），按 DR-PEP-003 PEP2-A 先例由**单一 Contract Editor** 实施：契约修订 + 内存替身 + 文件 Store 同步落地 + Conformance，一次成卡；
- 该卡先于（或并入）PEP2-D OperationStore 文件实现合并；PEP2-E 集成必须消费修订后的语义；
- Error Registry 如需新码仅 additive，沿 DR-PEP-002 裁定流程由独立 Reviewer 裁定；
- 既有冻结面其余部分（身份投影、Schema、Golden、version-range、Error Registry 既有条目）零修改。

## 5. 人类批准声明（原文转录）

```text
我批准 PEP2-D OperationStore owner lease 安全接管公共契约修订。
批准范围仅包括：
1. 普通 TryAcquireOwnerAsync 只能取得真正无 owner 的槽位；租约过期不得自动抢占。
2. 新增 owner 只读观察接口，以及显式 TryTakeoverExpiredOwnerAsync。
3. 接管必须同时验证：Store 权威时钟确认租约过期、owner epoch 与 Operation version 匹配、
   Operation 非终态，以及结构化 RecoveryAttestation。
4. Build 阶段之前可以使用 PreBuildNoExecutor 证明；进入 Build 或之后，必须携带已确认退出的
   精确 ExecutionId + ProcessIdentity 与证据引用。不得因未发现 handle 或仅凭超时推断进程已经死亡。
5. owner epoch 单调递增且不得复用；接管后产生新 token。
6. Operation 状态与 outbox 的 CAS 必须携带当前 owner fence；仅 initializing → queued 的明确
   无 owner 建立步骤允许无 fence。
7. 旧、过期或不匹配的 fence 对 renew、release、CAS 必须失败且零写入；renew/release 返回可判定结果。
8. 增加相应内存与文件 Store Conformance，包括双 Host 竞争、旧 owner 隔离、重启恢复和
   process_lost 收口。
本次批准仅修订 OperationStore owner lease 与恢复接管公共面，不批准 F-PIPELINE、自动超时抢占、
BuildExecutor 实现、具体租约时长、长期存储选型或 PEP-3；PEP2-D 其余三个 Store 的既有范围不变。
Approver: zqfly
Role: QiVision Architecture Owner
UTC timestamp (recorded): 2026-08-14T07:11:18Z
Approval reference/signature method: 本仓库 Builder 会话中由 Human Architecture Owner
发出的明确批准消息，由 Builder 逐字转录（与 DR-PEP-001/002/003 的记录方式一致）
```

## 6. 后续替代

本记录发布后不原地改写；纠正、撤销或扩展时创建新的 Decision Record 并显式 `supersedes`。
