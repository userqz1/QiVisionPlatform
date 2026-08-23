# QiVision PEP Application Contract 最小候选

| 项目 | 内容 |
|---|---|
| 文档 | `QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1` |
| 状态 | **Gate PEP-0 范围已批准**；Catalog Snapshot 查询由 [DR-PEP-008](../../decisions/DR-PEP-008.md) 批准；PEP-6 运维只读查询由 [DR-PEP-011](../../decisions/DR-PEP-011.md) 批准；仍不等于完整长期 Application Contract v1.0 |
| 目的 | 让 Workbench、CLI、测试替身和 Forge 模块对命令、查询、状态、错误、Port 与崩溃恢复只有一种解释 |
| 上游 | [PEP 总体架构](./QiVision_PEP_总体架构_v1.0.md)、[Forge 模块与接口](./QiVision_Forge_引擎模块与接口_v0.1.md)、[身份与规范化契约](./QiVision_PEP_Identity_Canonicalization_Contract_v0.1.md) |
| 非范围 | 不冻结 C# 方法名、网络协议、数据库、序列化库、正式插件 ABI、真实签名体系或子产品 Runtime 接口 |

---

## 1. 契约位置与实现门槛

本契约是 **Forge Engine API 的逻辑语义**。第一阶段可由同进程 `.NET` 接口实现；未来若改成本地服务，命令、查询、身份、状态、错误、幂等和恢复语义不得改变。Workbench、F-CLI、PEP SDK 只依赖该能力面，不依赖 F-* 实现类或 Infrastructure 类型。

PEP-0 是本契约的唯一公共写者，负责把本文投影为版本化 DTO、内部 JSON Schema、错误注册表和 Conformance 向量。PEP-0 合并前，PEP-1 及以后模块不得复制或自行补写公共 DTO。本文足以启动 PEP-0；本文本身不声称机器投影已经存在。

```plantuml
@startuml
' UML 2.0 component diagram
title 1. 契约位置与实现门槛
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "PEP Workbench" as WB
component "PEP Application Contract" as API
WB --> API
component "F-CLI / CI" as CLI
CLI --> API
component "PEP SDK" as SDK
SDK --> API
component "Commands" as CMD
API --> CMD
component "Queries" as QRY
API --> QRY
component "Operation Events" as EVT
API --> EVT
component "Forge Application / F-* modules" as FORGE
CMD --> FORGE
QRY --> FORGE
EVT --> WB
EVT --> CLI
@enduml
```

## 2. 两类对象：产品资产与工程过程

[资产模型](./QiVision_PEP_资产模型与产品派生_v0.1.md)的十对象是产品定义、解析、交付和审计资产。下列对象是应用过程对象，不增加第十一种产品资产，也不进入客户安装包：

| 过程对象 | 身份 | Owner | 持久化要求 |
|---|---|---|---|
| `DerivationOperation` | `operation_id` | F-PIPELINE | 开始后必须可恢复；终态不可逆 |
| `OperationEvent` | `(operation_kind, operation_id, sequence)` | F-PIPELINE/F-PUBLISH / EventStore | `operation_kind=derivation|publish`；每个 Operation 内序号严格递增；终态事件不得丢失 |
| `Candidate` | `candidate_id` | CandidateStore；身份规则归 Identity Contract | sealed 后不可变；发布前不可见；可 quarantine |
| `PublishOperation` | `publish_operation_id` | F-PUBLISH | 绑定 request digest、`publication_id`、正式发布键与精确 Candidate |
| `IdempotencyEntry` | `(operation_kind, idempotency_key)` | IdempotencyStore | pending/completed；同 key 异 request digest 冲突 |

`Build Record` 仍是资产模型中的审计对象，不等同于 `DerivationOperation`。Operation 表达执行控制，Record 表达不可变事实；二者通过 `operation_id` 与 `build_record_id` 双向引用。

## 3. 通用请求、响应与错误封套

### 3.1 Command Envelope

命令封套可以包含下列字段；每项操作的“必需输入”决定哪些字段为必需。所有改变状态的请求必须携带 `request_id`，只有被声明为可安全重试的命令才必须携带 `idempotency_key`：

| 字段 | 规则 |
|---|---|
| `request_id` | 每次调用唯一，用于日志与追踪；不能充当幂等键 |
| `actor` | 第一阶段为内部调用者标识；不等于权限批准 |
| `requested_utc` | 审计时间，不进入产品身份 |
| `expected_revision` | 仅条件写命令携带；含义由目标对象定义 |
| `idempotency_key` | 可安全重试的写命令必需；同一命令域内唯一 |

### 3.2 Response Envelope

响应只能是：

- `accepted`：命令已经形成持久化事实；长任务同时返回 Operation 身份；
- `completed`：同步短命令已完成并返回结果；
- `rejected`：没有发生目标状态变化，并返回结构化错误。

返回 `accepted` 不代表 Derivation/Publish 已成功。UI 必须查询 Operation 或消费事件得到终态。

### 3.3 Error

```text
PepError {
  code, category, owner_module, rule_id,
  message, location?, evidence_refs[], retryability
}
```

`category` 只能为：`validation | conflict | concurrency | not_found | integrity | execution | canceled | publication | internal`。`retryability` 只能为 `never | same_request | new_operation | after_external_change`。不得通过异常文本猜测业务分支。

## 4. Forge Engine API 逻辑能力面

下表冻结操作语义；PEP-0 可以把相邻操作组织为 C# 接口，但不得合并 Owner 或删除前置/后置条件。

### 4.1 Definition 与 Catalog

| 操作 | 必需输入 | 成功输出 | 核心语义 |
|---|---|---|---|
| `ListDefinitions` | filter + page cursor | Definition 摘要列表 | 稳定排序；不读取 Workbench 私有状态 |
| `OpenDefinition` | product identity | 类型化 Definition + semantic digest/projection + source revision/projection | 两种 Revision 同时返回 |
| `CreateDefinition` | initial Definition | 新 source revision | 以目标产品身份执行 create-if-absent；已存在时拒绝，不覆盖 |
| `SaveDefinition` | Definition bytes + expected source revision | 新 semantic digest + source revision | 条件写；只改注释也使旧 revision 冲突 |
| `ListAssets` / `GetAsset` | kind、ID、范围/精确版本 | 稳定排序列表/精确对象 | 不返回“最近似”对象；摘要不符即失败 |
| `GetCatalogSnapshot` | 无业务参数 | `catalog_snapshot_id` + 可复算规范投影 | 只读；客户端不得复制投影算法、使用隐式 current 或自动升级 stale snapshot |
| `GetReleaseCapabilityIndex` | 精确 Catalog Snapshot + Platform Release 身份 | Release 能力成员与投影摘要 | F-CATALOG 唯一解析；Snapshot stale 拒绝，不自动升级 |

### 4.2 Analysis

| 操作 | 必需输入 | 成功输出 | 核心语义 |
|---|---|---|---|
| `ValidateDefinition` | Definition snapshot | `input_semantic_digest` + 完整 Validation Finding 集（每条含 `severity=error\|warning`） | 不因第一个错误短路；未知/禁止字段拒绝；severity 是封闭机器词汇，UI 不得按文案推断 |
| `ResolveDefinition` | 已校验 Definition snapshot + 精确 `catalog_snapshot_id` | `input_semantic_digest` + Plan envelope 或稳定 subset-minimal conflict set | 重算当前投影；失配返回 `PEP.RESOLVER.INPUT_INTEGRITY`/`catalog_snapshot_mismatch`，不启动 Derivation、不写 Candidate/Release |

Catalog snapshot 投影固定为 `pep.catalog-snapshot/v1`，覆盖 platform-release、capability、extension、
template、feature 五类完整分页结果，按 `(kind,id,version,digest)` Ordinal 排序后以 JCS + SHA-256
得到 `catalog-sha256-<hex>`。Analysis 输出包含输入摘要；保存 Definition 或 Catalog 变化后，旧 Analysis
结果不得冒充新 Revision/snapshot 的结果。

### 4.3 Derivation

| 操作 | 必需输入 | 成功输出 | 核心语义 |
|---|---|---|---|
| `StartDerivation` | product identity、expected source revision、单一 target、idempotency key | `operation_id + build_record_id` | 立即返回；Definition 已变化则拒绝；相同 key+request digest 返回原身份 |
| `CancelDerivation` | operation_id、idempotency key | 当前 Operation snapshot | 只提出请求；终态须等待执行器停止与 canceled Record 定稿 |
| `GetOperation` | operation_id | Operation snapshot | 查询不续租、不改变状态 |
| `ListDerivationOperations` | state? + opaque cursor + page size | Operation/Record/Definition/target 只读视图页 | 稳定 Ordinal 分页；逐条验证 Operation 与 Record；损坏时整页失败 |
| `GetOperationEvents` | operation_kind + operation_id + after_sequence | 有序事件页 + next cursor | 同时支持 Derivation/Publish；至少一次读取；按 event_id 去重；终态可重读 |
| `GetBuildRecord` | build_record_id | 类型化只读 `build_record_view`（draft/finalized、outcome、record_hash、Definition 身份、target、Plan/Candidate 引用、各 stage 结果/产物、failure/cancellation） | 解析责任属 F-PROVENANCE/adapter；前端不见 Store 信封、不解析私有 JSON；draft 损坏或 finalized hash 不符即整体拒绝，不返回部分事实 |
| `LookupProvenance` | 现场定位符（`build_record_id`、`pep://build-records/...`、`candidate_id`、`distribution_id`、`publication_id` 五类之一） | 定位符类别 + 权威 Build Record 视图 + 关联 Candidate/Distribution/Publication 身份 | 只经 Candidate、Release binding 与 Record 的既有权威关系解析；未知、歧义、损坏或跨身份重绑必须可判定失败；不做模糊搜索、不扫描 message 文本 |
| `ListOperationArtifacts` | operation_id + stage? | ArtifactRef 列表 | 只返回受管引用，不返回裸临时路径句柄 |
| `GetResolvedPlanView` | build_record_id | 类型化 Plan、显式/依赖闭包 Capability、Extension、Template | F-RESOLVER 唯一解析；不得把 target 写入 Plan；Plan/Record/Definition 交叉绑定 |

### 4.4 Candidate 与 Publish

| 操作 | 必需输入 | 成功输出 | 核心语义 |
|---|---|---|---|
| `GetCandidate` | candidate_id | sealed/quarantined snapshot | 未 sealed staging 不对 API 暴露为 Candidate |
| `PreviewManifest` | candidate_id | 只读 Manifest + signature status | 不发布、不重新签名 |
| `PublishCandidate` | candidate_id、release key、idempotency key | publish_operation_id 或既有 Publication Receipt | 正式发布键绑定精确 Candidate；同 Distribution 的另一 Candidate 也冲突 |
| `GetPublishOperation` | publish_operation_id | Publish snapshot | 终态不可逆 |
| `ListPublishOperations` | publication/candidate/release/state 过滤 + opaque cursor | 完整 Publish Operation 页 | Publication 至多一项；Candidate/release 可返回多项且不得任意挑选 |
| `ListDistributions` | filter + cursor | Published Binding 列表 | 返回 release key、candidate_id、distribution_id、publication_id 与 receipt |
| `ExportDistribution` | release_key + expected_candidate_id + destination_directory | Distribution Export Result | 只导出精确公开 binding；显式调用、幂等、不得覆盖非匹配目录 |

## 5. Operation 状态与阶段

### 5.1 Derivation 状态

```plantuml
@startuml
' UML 2.0 state machine
title 5.1 Derivation 状态
hide empty description
skinparam shadowing false
[*] --> initializing
initializing --> queued: Operation 与 Record 草稿均可恢复
queued --> running: Coordinator 取得 owner lease
running --> cancel_requested: 接受取消请求
running --> succeeded: Candidate sealed + succeeded Record finalized
running --> failed: failed Record finalized
cancel_requested --> canceled: executor stopped + canceled Record finalized
cancel_requested --> failed: 无法安全确认取消或 process_lost
initializing --> failed: start_incomplete 经恢复收口
@enduml
```

终态为 `succeeded | failed | canceled`。终态不可逆；重试必须创建新 Operation。`process_lost` 是 `failed` 的原因，不是第四种终态。

### 5.2 Derivation Stage

`initialize → validate → resolve → materialize → build → conformance → package → seal_candidate → finalize_record`。

状态与阶段正交，但 `finalize_record` 是成功提交意图的线性化点：进入该阶段前可以接受 `cancel_requested`；已以有效 owner fence 和原子 outbox 进入 `running/finalize_record` 后，取消请求只能返回 `SuccessCommitStarted` 且不得写入状态、version、sequence 或 outbox。事件和 Record fact 必须同时携带 stage；没有 Plan 的失败/取消只能发生在 `initialize|validate|resolve`，并明确 `plan_created=false`。

`finalize_record` 第一阶段专用于成功提交窗口。F-PIPELINE 只能在 Package 和全部 required Conformance 通过、Candidate 已 sealed 且身份/摘要已验证、Candidate 不可变引用已 append-once 进入 Record 草稿后，携带当前未过期 owner fence 推进该阶段。失败、取消和 `process_lost` 必须从其实际 stage 收口，不得借用 `finalize_record`。

### 5.3 Candidate 状态

`staging | sealed | quarantined | published`：

- staging 不是可查询 Candidate，不得发布；
- sealed 不可变但尚未对客户可见；
- sealed 后 Record 成功定稿前崩溃，只能转 quarantined；
- published 是根据正式 Release binding 派生的可见性状态，不是对 Candidate 载荷的可变写入；Candidate 字节与身份仍不可变；
- quarantined 不得重新变为 sealed/published；重试生成新 candidate_id。

### 5.4 Publish 状态

`initializing → validating → committing → succeeded | failed`。`succeeded` 要求正式 Release binding 已可见且 Publication Receipt 已可恢复；`failed` 只允许发生在 binding 可见之前。进入 `committing` 后崩溃时，恢复器必须先读取正式 binding：若 binding 已指向本次精确 Candidate，只能补齐 Receipt 并推进 `succeeded`；不得改写为 `failed` 或产生第二次发布。

## 6. Event Contract

`OperationEvent` 最小字段：

```text
event_id, operation_kind, operation_id, sequence, event_type,
occurred_utc, stage?, state?, progress?, message?, artifact_refs[], error?
```

规则：

1. `sequence` 在单个 `(operation_kind, operation_id)` 内从 1 单调递增；缺号可以重读，不能由 UI 猜补；
2. EventStore 提供至少一次读取，消费者按 `event_id` 去重；
3. Progress 只作展示，范围 `0..100` 且不得作为状态判断；
4. 终态事件必须引用最终 Build Record 或 Publication Receipt；
5. 日志大文本存 Artifact，事件只携带引用与摘要；
6. Workbench 断线后以 `after_sequence` 续读；没有新事件不是 Operation 成功。

状态与 EventStore 不要求处于同一物理数据库，但不得做不受保护的双写。每次需要对外发布的状态/阶段变化，必须在对应 OperationStore 的同一次 CAS 中写入确定的 `event_id + sequence + event payload` 到 durable outbox；事件分发器随后向 EventStore `append-if-absent(event_id)`，成功后再确认 outbox。崩溃恢复必须重放未确认 outbox；重复重放不得产生第二个事件。状态查询可以短暂领先于事件流，但终态 outbox 未确认时 Operation 不得被物理清理。

## 7. Port 责任与最小操作

此表补充 Forge 文档 §7.1。方法名为逻辑操作名，不冻结语言签名。

| Port | Owner/调用者 | 最小操作 | 禁止行为 |
|---|---|---|---|
| DefinitionRepo | F-CATALOG | list/open/create/conditional-save | 以 semantic digest 代替 source revision 做并发控制 |
| AssetRepo | F-CATALOG；Pipeline 只读字节 | enumerate/get/put-immutable/verify | 返回摘要不匹配字节；覆盖既有 identity+version |
| OperationStore | F-PIPELINE | create-if-absent/get/CAS-state-with-outbox/get-owner/acquire-owner/attested-takeover/renew-release-owner/read-ack-outbox | 终态回退；仅凭 lease 超时接管；无 owner fence 写状态；状态与事件无保护双写 |
| PlanBlobStore | F-PIPELINE | put-if-absent/get/verify | 覆盖同 digest；Blob 缺失仍进入下游 |
| RecordStore | F-PROVENANCE | create-draft/append-fact/finalize-once/get | Pipeline 直写；finalized 后追加 |
| CandidateStore | F-PIPELINE/F-PUBLISH | seal/get/quarantine | 以 distribution_id 当唯一键；发布 staging/quarantined；通过修改 Candidate 载荷表达“已发布” |
| BuildExecutor | F-PIPELINE | start/request-cancel/confirm-exited/get-result | 只杀父进程不管进程树；吞掉 stdout/stderr/exit code |
| ConformanceProvider | F-PIPELINE | enumerate-checks/execute | 把 SKIPPED 当 PASS；自行批准 Waiver |
| Signer | F-PACKAGE | sign/verify/describe-identity | Mock Signer 宣称 trusted/production |
| ReleaseRepo | F-PUBLISH | acquire-writer/read-binding/commit-binding/list | 发布键覆盖；查询依赖写锁；把 Receipt 决定性字段留在 binding 之外 |
| PublishOperationStore | F-PUBLISH | create-if-absent/get/CAS-state-with-outbox/read-ack-outbox | binding 已可见后写 failed；终态回退；状态与事件无保护双写 |
| IdempotencyStore | F-PIPELINE/F-PUBLISH | begin/get/complete | 同 key 异 digest 返回旧成功；忽略 `operation_kind` 造成跨命令域碰撞 |
| EventStore | F-PIPELINE/F-PUBLISH | append-if-absent(event_id)/read-after | 丢失终态；按时间而非 sequence 排序；同 event_id 生成第二条事件；模块写入不属于自己的 operation_kind |

## 8. 跨存储提交与崩溃恢复

“原子”描述的是对观察者不可见半状态，不要求把所有 Port 放进同一数据库事务。第一阶段必须按以下可恢复顺序实现；若同一物理 Store 能提供事务，可以优化实现但不能改变可见语义。

### 8.1 Start Derivation

1. 根据 idempotency entry 预分配 operation_id 与 build_record_id；
2. 创建带 operation_id/request digest 的 Record 草稿（create-if-absent）；
3. 创建引用该 Record 的 initializing Operation（create-if-absent）；
4. 两者均可读后转 queued，API 才返回 accepted；
5. 崩溃留下孤立草稿时，恢复器按 request/operation identity 定位；无法完成配对则以 `start_incomplete` 定稿，不伪造成功 Operation。

### 8.2 Attach Plan

1. 先把规范 Plan Core `put-if-absent` 写入内容寻址 PlanBlobStore；
2. 校验读回摘要；
3. 通过 F-PROVENANCE 向 Record 草稿追加 plan_ref（CAS/append-once）；
4. 只有引用可读后 Operation 才能从 resolve 前进到 materialize；
5. 崩溃产生的无引用 Blob 是可清理孤儿，不影响任何 Operation；有引用但 stage 未前进时，恢复器按引用继续收口或失败。

### 8.3 Complete Derivation

成功严格为：`Seal Candidate → append candidate identity → owner-fenced running/finalize_record + outbox → FinalizeSucceeded Record → Operation succeeded`。进入 `finalize_record` 是成功提交意图的唯一线性化点：取消先落盘则阶段 CAS 失败且走 canceled 收口；阶段 CAS 先落盘则后续取消返回 `SuccessCommitStarted` 且零写入。失败/取消严格为：`append terminal fact → Finalize Record → Operation terminal`。Record 已定稿、Operation 尚未终态时，恢复器只能把 Operation 推进到与 Record 相同的终态；不得重写 Record。

若在 `running/finalize_record` 后崩溃：已定稿 succeeded Record 必须在验证 sealed Candidate 后恢复为 Operation succeeded；仍是 draft Record 则不得猜测成功，必须 quarantine Candidate/staging 并以 `failed/process_lost` 收口。不得放开 `cancel_requested → succeeded`。

### 8.4 Publish

1. 以 idempotency key + request digest 预分配 `publish_operation_id` 与 `publication_id`，并建立 pending entry；
2. create-if-absent 建立 `initializing` PublishOperation，转入 `validating` 后校验 Candidate sealed、对应 Record succeeded 且所有摘要一致；
3. 校验通过后进入 `committing`，在 ReleaseRepo 单写者租约内写不可变对象与待提交 binding；
4. 以原子替换/CAS 使 `release_key → candidate_id + distribution_id + publication_id + published_utc + binding_version` 一次可见；`published_utc` 与 `binding_version` 在提交 binding 时确定且不可改写；
5. Publication Receipt 是上述 binding 的确定性只读投影；推进 PublishOperation `succeeded` 并完成 idempotency entry，终态事件引用该 Receipt。若第 4 步后第 5 步前崩溃，恢复器必须从 Release binding 重建逐字段相同的 Receipt 与同一 Operation 终态，不得重新取时、重新编号、重复发布或改绑；
6. binding 可见前的失败必须持久化 `failed` Operation 与结构化错误；一旦 binding 可见，不得以任何后续记账失败对外报告发布失败。

## 9. 幂等、取消与租约

- `SaveDefinition` 使用 source revision 条件写，不使用 idempotency key 代替并发控制；
- `StartDerivation`、`CancelDerivation`、`PublishCandidate` 必须持久化幂等；
- `CancelDerivation` 与 owner-fenced `running → running/finalize_record` 必须在同一 OperationStore 原子竞争域内线性化；取消先赢则返回 `Requested`，成功提交先赢则返回 `SuccessCommitStarted` 且不产生取消事件。`requested_utc` 在后一结果中不得被消费；
- request digest 由版本化逻辑请求 DTO 的规范化投影计算，不含 request_id/requested_utc；
- owner lease 只表明 Coordinator 最近续租，不证明外部进程已死亡；process_lost 必须确认 BuildExecutor 进程树不存在；
- 普通 owner acquire 只允许取得真正无 owner 的槽位；过期 owner 仍须经显式 takeover。takeover 原子检查 Store 权威时钟已过期、owner epoch 与 Operation version 匹配、Operation 非终态及结构化 RecoveryAttestation，并生成新 token 与单调递增且永不复用的 epoch；
- `stage < build` 可以使用 `PreBuildNoExecutor`；`build` 及之后必须携带已经由 F-PIPELINE 确认退出的精确 `execution_id + process_identity` 与证据引用。未发现 handle 或仅凭 lease 超时不得构造退出事实；
- 除唯一的 ownerless `initializing → queued` 建立步骤外，状态与 outbox CAS 必须携带当前且未过期的 owner fence。旧、过期或不匹配 fence 对 renew/release/CAS 必须返回可判定失败且零写入；owner 只读观察不得暴露 lease token；
- Workbench 关闭不转移 owner，不隐式成功。第一阶段同进程宿主关闭时请求取消并等待有界收口；无法确认执行器退出则保留非终态并在下次启动恢复。

## 10. PEP-0 必须产出的机器制品

PEP-0 完成定义是以下制品同时存在且互相引用，而不是“写完若干类”：

1. `ProductDefinition v0.1` 内部 Schema 与正/负向向量；现有 `product-definition.example.yaml` 是预 Schema fixture，PEP-0 必须在同一提交中把它迁移到 v0.1、重新计算所有下游 Golden，并证明旧字段不能绕过新 Schema；
2. 本文命令、查询、Operation/Event/Error 的版本化 DTO Schema；
3. Identity Contract 的 JCS/SHA-256 可执行 Golden；
4. Port 测试契约（内存替身 + 文件适配器共用）；
5. Error Registry（稳定 code、Owner、retryability）；
6. State transition tests；
7. 崩溃注入测试脚本接口（Start/AttachPlan/Seal/Finalize/Publish 五个断点）；
8. 从 docs/pep/examples 固化的 Mock Camera Viewer fixture。

没有上述机器制品时只能实现 PEP-0，不能把 PEP-1 多模块并行标为已解锁。

## 11. 最小 Conformance 场景

| ID | 场景 | 必须结果 |
|---|---|---|
| PAPP-CF-01 | 两客户端从同一 source revision 保存 | 仅一个成功；另一方 RevisionConflict，原文不被覆盖 |
| PAPP-CF-02 | StartDerivation 同 key+同 digest 重试 | 返回同 operation_id/build_record_id |
| PAPP-CF-03 | StartDerivation 同 key+异 digest | IdempotencyConflict |
| PAPP-CF-04 | Resolver 成功后、Record 引用前崩溃 | 无引用 Plan Blob 可清理；Operation 不进入 materialize |
| PAPP-CF-05 | Record 已引用 Plan、stage 未推进时崩溃 | 恢复后引用不丢失，不重复生成不同 Plan |
| PAPP-CF-06 | Candidate seal 后、成功 Record 定稿前崩溃 | Candidate quarantined；Record/Operation failed；无假成功 |
| PAPP-CF-07 | Record succeeded 后、Operation 前崩溃 | 恢复只推进 Operation succeeded，不重写 Record |
| PAPP-CF-08 | 同发布键发布同 Distribution 的另一 Candidate | 冲突；原绑定不变 |
| PAPP-CF-09 | 发布指针提交后、receipt 前崩溃 | 重试返回同 binding/receipt；不产生第二次发布 |
| PAPP-CF-10 | Event 客户端断线重连 | after_sequence 续读，终态可重读且 event_id 可去重 |
| PAPP-CF-11 | cancel_requested 但执行器仍存活 | 不得显示 canceled，不得复用 staging |
| PAPP-CF-12 | Workbench 与 CLI 操作同一 Definition/Operation | 看到同状态、同错误、同终态；无入口私有事实 |
| PAPP-CF-13 | Operation 状态 CAS 后、EventStore 追加前崩溃 | 恢复器重放 outbox；终态事件最终可读且只有一条 |
| PAPP-CF-14 | EventStore 追加成功、outbox 确认前崩溃 | 重放按 event_id 幂等；sequence 不增加、不重复显示 |
| PAPP-CF-15 | 取消与 owner-fenced `running/finalize_record` 并发 | 同一 Store 临界区内恰一方获胜；取消先赢则阶段 CAS 零写入，成功提交先赢则返回 `SuccessCommitStarted` 且取消零写入 |

## 12. AI 分工边界

- PEP-0 只有一个公共契约 Builder；可另设只读 Reviewer，不并行修改 DTO/Schema/Golden；
- PEP-1 起，Catalog、Validator、Resolver 可以分支实现，但只消费 PEP-0 制品；
- Infrastructure Adapter Builder 只能实现 Port，不能修改 Domain 身份、状态和错误；
- Workbench/CLI Builder 只能消费 Application DTO，不直连 Store 或 F-* 内部模块；
- 任何实现发现本文无法唯一回答字段、终态、Owner 或恢复路径时必须提出契约修订，不得在模块内建立第二套规则。

## 13. 仍不在本轮冻结的内容

- 真实签名算法、密钥托管、证书轮换；
- 正式 C-PLUGIN 与 Service Payload Profile；
- 客户权限、多人在线协作、远程 Forge 服务；
- 真实子产品构建工具链与可重复构建承诺；
- 数据库或制品库选型；
- C# 接口拆分、命名空间和物理程序集数量。

这些项目不阻塞 PEP-0 Mock 纵向闭环，也不得由 PEP-0 暗中冻结。

## 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 Candidate | 首版：定义 Application 命令/查询、过程对象、状态、事件、错误、Port 操作、跨存储可恢复提交、Conformance 与 AI 实现门槛 |
| DR-PEP-007 | 增补 Derivation 成功提交与取消线性化；`running/finalize_record` 为不可逆成功提交意图，提交先赢时取消返回 `SuccessCommitStarted` 且零写入 |
| DR-PEP-011 / PEP6-A | 增补四项运维只读查询：Derivation/Publish 历史、类型化 Plan 视图与 Release Capability 索引；查询不取租约、不触发恢复、不复制 Owner 算法 |
