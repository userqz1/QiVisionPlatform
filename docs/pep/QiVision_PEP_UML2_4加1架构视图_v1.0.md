# QiVision PEP UML 2.0 4+1 架构视图

| 项目 | 内容 |
|---|---|
| 状态 | **ACTIVE · 导航性架构视图**；不新增或取代规范语义 |
| 目的 | 以用例驱动的 UML 2.0 4+1 视图，把 PEP 的角色目标、领域对象、模块组织、运行协作和部署边界放在同一条可追踪路径上 |
| 规范来源 | [PEP 总体架构](./QiVision_PEP_总体架构_v1.0.md)、[资产模型](./QiVision_PEP_资产模型与产品派生_v0.1.md)、[Forge 模块与接口](./QiVision_Forge_引擎模块与接口_v0.1.md)、[Application Contract](./QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md)、[Workbench 设计](./QiVision_PEP_产品功能与Workbench设计_v0.1.md) |
| 图示规则 | [QiVision UML 2.0 图示规范](../architecture/QiVision_UML2_图示规范_v1.0.md) |
| 语义边界 | 本文只汇总和导航已存在的产品、对象、接口、状态与部署条款；冲突时以 Decision Record、编号契约、机器 Schema 和上述规范来源为准 |

## 1. 如何阅读 4+1 视图

PEP 采用“用例驱动、架构为中心”的 4+1 视图：`+1` 用例视图说明为什么构建系统；逻辑视图说明系统管理什么；开发视图说明代码如何分工；进程视图说明运行时如何协作和恢复；物理视图说明软件部署在哪里。五个视图不是五套模型，必须通过文末追踪表指向同一 Application API、同一身份投影和同一状态事实。

| 视图 | 本文回答的问题 | 不负责回答 |
|---|---|---|
| `+1` 用例视图 | 谁使用 PEP、希望完成什么业务目标 | 控件布局、类库命名、具体存储产品 |
| 逻辑视图 | 核心领域对象及其权威关系是什么 | JSON/YAML 物理编码；字段以 Schema 为准 |
| 开发视图 | Workbench、CLI、Application、Forge 模块如何依赖 | 第一版必须拆成多少程序集或进程 |
| 进程视图 | 派生、取消、崩溃恢复和发布如何交换消息 | 未经契约声明的跨 Store 分布式事务 |
| 物理视图 | 内部开发环境、构建子进程和客户现场如何隔离 | 远程 Forge 服务、长期制品库和网络协议 |

## 2. `+1` 用例视图

```plantuml
@startuml
' UML 2.0 use case diagram
title +1 用例视图：内部团队如何使用 QiVision PEP
left to right direction
skinparam shadowing false

actor "Platform Engineer" as Platform
actor "Capability Developer" as Capability
actor "Product Engineer" as Product
actor "Build / Release Engineer" as Release
actor "QA Engineer" as QA
actor "Support Engineer" as Support

rectangle "QiVision PEP（内部母产品）" {
  usecase "浏览 Platform Release\n与 Capability Catalog" as UC_BROWSE
  usecase "检查 Product Extension\n与 Conformance" as UC_EXTENSION
  usecase "管理 Product Definition" as UC_DEFINITION
  usecase "校验定义与解析依赖" as UC_ANALYZE
  usecase "派生 Product Distribution\n候选" as UC_DERIVE
  usecase "观察九阶段流水线\n与结构化错误" as UC_OBSERVE
  usecase "显式发布 Distribution" as UC_PUBLISH
  usecase "审查 Build Record\n与 Conformance 证据" as UC_AUDIT
  usecase "由现场定位符反查\n版本与全部输入" as UC_TRACE
}

Platform --> UC_BROWSE
Capability --> UC_BROWSE
Capability --> UC_EXTENSION
Product --> UC_DEFINITION
Product --> UC_ANALYZE
Product --> UC_DERIVE
Product --> UC_OBSERVE
Release --> UC_OBSERVE
Release --> UC_PUBLISH
QA --> UC_AUDIT
Support --> UC_TRACE

UC_DERIVE ..> UC_ANALYZE : <<include>>
UC_DERIVE ..> UC_AUDIT : <<include>>\n生成可审计事实
UC_PUBLISH ..> UC_AUDIT : <<include>>\n验证 succeeded Record
@enduml
```

边界：Capability/Extension 的代码仍在正常 IDE 与工具链中开发；PEP 管理其身份、公开依赖、Conformance、组合和发布，不把 Workbench 变成通用代码编辑器。发布永远是显式用例，派生成功不得自动发布。

## 3. 逻辑视图

```plantuml
@startuml
' UML 2.0 class diagram
title 逻辑视图：PEP 核心领域对象与权威关系
skinparam shadowing false
hide methods
hide circle

class "Platform Release" as PlatformRelease <<asset>>
class "Capability Package" as Capability <<asset>>
class "Product Extension" as Extension <<asset>>
class "Template" as Template <<asset>>
class "Product Definition" as Definition <<editable source>>
class "Resolved Product Plan" as Plan <<immutable>>
class "Product Variant" as Variant <<derived identity>>
class "Candidate Distribution" as Candidate <<sealed / quarantined>>
class "Product Distribution" as Distribution <<deliverable>>
class "Distribution Manifest" as Manifest <<signed>>
class "Build Record" as Record <<append then finalize>>
class "Release Binding" as Binding <<append once>>

PlatformRelease o-- Capability : 精确 Release 携带 Catalog
Definition ..> PlatformRelease : 声明范围；解析为精确版本
Definition ..> Capability : 按 ID 选择
Definition ..> Extension : 按 ID + version 引用
Definition ..> Template : 按 ID + version 引用
Plan ..> Definition : 绑定语义摘要
Plan ..> PlatformRelease : 绑定精确 Release
Plan ..> Capability : 绑定完整闭包
Plan ..> Extension : 绑定精确制品摘要
Plan ..> Template : 绑定精确内容摘要
Variant ..> Plan : variant_id = digest(plan_core)
Candidate *-- Distribution : 封存交付字节
Distribution ..> Variant : 绑定目标中立身份
Distribution *-- Manifest : 随包携带
Record ..> Plan : append-once 引用
Record ..> Candidate : 成功路径绑定 sealed Candidate
Binding --> Candidate : 正式发布键绑定
Binding --> Distribution : 记录 distribution_id
Manifest ..> Record : 仅携内部定位符

note right of Definition
  不包含客户 Project / Recipe、
  设备地址、工艺阈值或密钥
end note
note bottom of Distribution
  客户现场只取得 Distribution；
  不取得 Definition、Plan 或 Record 正文
end note
@enduml
```

这张类图只表示稳定身份、所有权、引用和派生关系。字段必需性、排序、哈希投影和规范编码以身份契约及机器 Schema 为准；图中关联不得被解释为可变对象导航或 ORM 映射。

## 4. 开发视图

```plantuml
@startuml
' UML 2.0 component diagram
title 开发视图：唯一公共入口与 Forge 模块分工
skinparam componentStyle uml2
skinparam shadowing false

package "Presentation" {
  component "PEP Workbench" as WB
  component "F-CLI" as CLI
}

package "Application" {
  interface "IForgeApplication\n26 operations" as API
  component "Forge Host\ncomposition root + lifecycle" as HOST
}

package "Forge Domain / Application Modules" {
  component "F-MODEL" as MODEL
  component "F-CATALOG" as CATALOG
  component "F-VALIDATOR" as VALIDATOR
  component "F-RESOLVER" as RESOLVER
  component "F-MATERIALIZER" as MATERIALIZER
  component "F-CONFORMANCE" as CONFORMANCE
  component "F-PACKAGE" as PACKAGE
  component "F-PROVENANCE" as PROVENANCE
  component "F-PIPELINE\n唯一 Derivation Coordinator" as PIPELINE
  component "F-PUBLISH\n显式发布" as PUBLISH
}

package "Ports / Infrastructure Adapters" {
  component "Definition + Asset Repositories" as ASSET
  component "Plan / Operation / Record /\nCandidate / Event Stores" as STORES
  component "Build Executor" as EXECUTOR
  component "Release Repository" as RELEASE
}

WB --> API
CLI --> API
API - HOST
HOST --> CATALOG
HOST --> VALIDATOR
HOST --> RESOLVER
HOST --> PIPELINE
HOST --> PROVENANCE
HOST --> PACKAGE
HOST --> PUBLISH
PIPELINE --> MATERIALIZER
PIPELINE --> CONFORMANCE
PIPELINE --> PACKAGE
PIPELINE --> PROVENANCE
PIPELINE --> EXECUTOR
CATALOG --> ASSET
PIPELINE --> STORES
PROVENANCE --> STORES
PUBLISH --> STORES
PUBLISH --> RELEASE
VALIDATOR --> MODEL
RESOLVER --> MODEL
MATERIALIZER --> MODEL
PACKAGE --> MODEL

WB ..> STORES : <<forbidden>>
CLI ..> STORES : <<forbidden>>
PIPELINE ..> PUBLISH : <<forbidden>>\n派生不得自动发布
@enduml
```

本图是包/组件级导航，不替代 Forge 文档的直接依赖矩阵。第一阶段可以采用同进程 `.NET` Host，但 Domain/Application 不得依赖 WPF；逻辑模块数量不等于必须存在同样数量的程序集或进程。

## 5. 进程视图

### 5.1 正常派生与显式发布

```plantuml
@startuml
' UML 2.0 sequence diagram
title 进程视图 A：正常派生与显式发布
hide footbox
skinparam shadowing false

actor "Product Engineer" as User
participant "Workbench / CLI" as Client
participant "IForgeApplication" as API
participant "F-PIPELINE" as Pipeline
participant "OperationStore\n+ durable outbox" as Operation
participant "Validator / Resolver /\nMaterializer / Executor / Conformance / Package" as Stages
participant "CandidateStore" as Candidate
participant "F-PROVENANCE" as Provenance
participant "F-PUBLISH" as Publish
participant "ReleaseRepository" as Release

User -> Client : StartDerivation(explicit definition + snapshot)
Client -> API : command + actor + idempotency key
API -> Pipeline : start / signal
Pipeline -> Operation : create accepted durable operation
API --> Client : accepted(operation_id)

loop 九阶段；每次推进携 owner fence
  Pipeline -> Stages : validate / resolve / materialize / build / conformance / package
  Stages --> Pipeline : typed result + evidence
  Pipeline -> Operation : CAS state + outbox
end
Pipeline -> Candidate : seal immutable distribution
Pipeline -> Provenance : append candidate fact
Pipeline -> Operation : running/seal_candidate -> running/finalize_record
Pipeline -> Provenance : finalize succeeded Record
Pipeline -> Operation : succeeded + terminal outbox

Client -> API : GetOperation / GetEvents / GetBuildRecord
API --> Client : same persisted facts

User -> Client : PublishCandidate（显式动作）
Client -> API : candidate + release key + idempotency key
API -> Publish : execute publish operation
Publish -> Candidate : verify sealed bytes and identity
Publish -> Provenance : verify finalized succeeded Record
Publish -> Release : commit binding with writer fence
Release --> Publish : committed binding
Publish --> API : succeeded publication identity
API --> Client : public binding view
@enduml
```

### 5.2 取消与成功提交线性化

```plantuml
@startuml
' UML 2.0 sequence diagram
title 进程视图 B：取消与成功提交在同一 OperationStore 竞争域内线性化
hide footbox
skinparam shadowing false

participant "Client" as Client
participant "IForgeApplication" as API
participant "F-PIPELINE owner" as Pipeline
participant "OperationStore" as Store
participant "F-PROVENANCE" as Provenance

par 取消请求
  Client -> API : CancelDerivation(requested_utc 仅审计)
  API -> Store : RequestCancellationAsync
else 成功提交意图
  Pipeline -> Store : owner-fenced CAS\nrunning/seal_candidate -> running/finalize_record
end

alt 取消先落盘
  Store --> API : Requested
  Store --> Pipeline : finalize_record CAS = false
  Pipeline -> Provenance : finalize canceled Record
  Pipeline -> Store : canceled + terminal outbox
else finalize_record 先落盘
  Store --> Pipeline : CAS = true
  Store --> API : SuccessCommitStarted（零写入）
  Pipeline -> Provenance : finalize succeeded Record
  Pipeline -> Store : succeeded + terminal outbox
end
@enduml
```

### 5.3 崩溃恢复与接管

```plantuml
@startuml
' UML 2.0 sequence diagram
title 进程视图 C：崩溃恢复需要持久事实与外部执行器退出证明
hide footbox
skinparam shadowing false

participant "New Forge Host" as Host
participant "OperationStore" as Store
participant "F-PROVENANCE\nRecovery Projection" as Provenance
participant "BuildExecutor" as Executor
participant "F-PIPELINE" as Pipeline
participant "Candidate / Staging Stores" as Artifacts

Host -> Store : ListNonTerminalAsync
Store --> Host : durable operations
Host -> Provenance : recover Plan / execution / candidate facts
Provenance --> Host : fail-closed recovery projection

alt stage < build
  Host -> Store : TryTakeoverExpiredOwner\n(PreBuildNoExecutor attestation)
else stage >= build
  Host -> Executor : ConfirmExited(execution_id + process_identity)
  alt 无法确认退出
    Executor --> Host : not confirmed
    Host --> Host : 保持非终态；等待证据
  else 已确认精确进程树退出
    Executor --> Host : confirmed + evidence reference
    Host -> Store : TryTakeoverExpiredOwner\n(ExecutorConfirmedExited attestation)
  end
end

Store --> Host : new owner token + monotonically increased epoch
Host -> Pipeline : resume from durable facts
alt finalized succeeded Record exists
  Pipeline -> Store : only complete Operation succeeded
else finalize_record still has draft Record
  Pipeline -> Artifacts : quarantine candidate + staging
  Pipeline -> Provenance : finalize failed/process_lost
  Pipeline -> Store : failed + terminal outbox
else earlier recoverable stage
  Pipeline -> Pipeline : continue from next unclosed stage
end
@enduml
```

时序图中的消息表示契约级先后和可观察边界。只有明确写出 `CAS + outbox`、writer fence 或 append-once 的位置具有对应原子/不可变语义；普通箭头不自动形成分布式事务。

## 6. 物理视图

```plantuml
@startuml
' UML 2.0 deployment diagram
title 物理视图：内部产品工程环境与客户现场严格隔离
skinparam shadowing false

node "QiVision 内部产品工程工作站 / 构建节点" as Internal {
  artifact "PEP Workbench" as WB
  artifact "F-CLI" as CLI
  artifact "Forge Host\nApplication + F-* modules" as Forge
  node "受控构建子进程" as Build {
    artifact "编译 / 测试 / 打包工具" as Tools
  }
  database "受管目录形态（第一阶段）\nDefinitions · Assets · Operations · Plans\nRecords · Candidates · Events · Releases" as Repositories
}

node "源代码与审查环境" as Source {
  artifact "Git repositories\nDefinitions / Extensions / platform sources" as Git
}

node "客户现场" as Customer {
  artifact "Product Distribution" as Distribution
  artifact "Signed Distribution Manifest" as Manifest
  artifact "子产品 Studio + Runtime + selected payloads" as Product
}

WB --> Forge : in-process Application API（第一阶段）
CLI --> Forge : same Application API
Forge --> Repositories : Ports
Forge --> Tools : fixed BuildExecutor protocol
Source --> Forge : reviewed source + exact identities
Repositories --> Distribution : explicit publish output
Distribution *-- Manifest
Distribution *-- Product

Customer ..> Forge : <<forbidden>>
Customer ..> Repositories : <<forbidden>>
Product ..> WB : <<forbidden>>

note right of Customer
  PEP/Forge 停止且内部资产库不可访问时，
  已安装子产品仍必须独立启动并完成离线冒烟。
end note
@enduml
```

第一阶段同进程 API 和受管目录是已批准实施取值，不是长期网络或数据库承诺。未来把 Forge 宿主化为本地/远程服务或替换制品库时，必须保持 Application Contract、身份投影和客户现场零依赖边界。

## 7. 用例—接口—模块—证据追踪

| 用例 | 公共 Application 操作 | 主要 Owner | 权威动态/状态 | 必需验证方向 |
|---|---|---|---|---|
| 浏览 Release/Capability/Extension | `GetCatalogSnapshot`、`ListAssets` | F-CATALOG | Catalog Snapshot 精确绑定 | 排序确定、重启稳定、stale 拒绝 |
| 查看精确 Release 能力成员 | `GetReleaseCapabilityIndex` | F-CATALOG | Snapshot + Release 身份绑定的能力投影 | 成员漂移改变摘要；损坏/stale 整体拒绝 |
| 管理 Product Definition | `List/Open/Create/SaveDefinition` | F-CATALOG / Definition Repository | source revision 条件写入 | 同 revision 双写只有一个成功；原文不被覆盖 |
| 校验与解析 | `ValidateDefinition`、`ResolveDefinition` | F-VALIDATOR / F-RESOLVER | input semantic digest、Plan Core | 全量 Finding；最小冲突集；Golden plan digest |
| 派生候选 | `StartDerivation`、`GetOperation`、`GetOperationEvents`、`CancelDerivation` | F-PIPELINE | 九阶段、owner fence、durable outbox、成功/取消线性化 | 崩溃注入、取消竞态、终态 Record、事件去重 |
| 找回历史派生与 Plan | `ListDerivationOperations`、`GetResolvedPlanView` | F-PIPELINE / F-PROVENANCE / F-RESOLVER | Operation→Record→Plan Blob 与显式选择元数据 | 重启稳定分页；Plan/Record/Definition 交叉绑定；损坏失败关闭 |
| 检查候选与证据 | `GetCandidate`、`PreviewManifest`、`GetBuildRecord`、`ListOperationArtifacts` | F-PACKAGE / F-PROVENANCE | sealed Candidate、四终态 Record、Manifest 投影 | 字节篡改拒绝；Record hash；Candidate 交叉绑定 |
| 显式发布 | `PublishCandidate`、`GetPublishOperation`、`ListDistributions` | F-PUBLISH | binding 原子可见、Receipt 确定性重建 | 同 key 幂等；release key 不可改绑；binding 后不得 failed |
| 找回发布过程 | `ListPublishOperations` | F-PUBLISH | Publication/Candidate/release/state 精确过滤 | Publication 至多一项；多 Operation 完整且 Ordinal 稳定 |
| 现场版本反查 | `LookupProvenance` | PEP Application + F-PROVENANCE | Manifest locator → Record → Plan/inputs | 五类定位符；未知/歧义/损坏失败关闭 |

## 8. 完整性与后续维护规则

1. 新增用户目标时，必须先在用例视图和追踪表登记，再判断是否需要新增公共 API；不得从某个页面私自长出业务规则；
2. 新增领域对象或身份关系时，必须先修改其权威对象表、身份投影和 Schema，再更新逻辑视图；
3. 新增 F-* 直接依赖时，必须同步 Forge 直接依赖矩阵、开发视图与架构依赖检查；
4. 新增 Operation 状态、阶段或恢复分支时，必须同步 Application Contract、状态机/时序和 Conformance；
5. 改变进程、机器或客户安装边界时，必须先取得相应架构决定，不得只修改部署图；
6. 本文不要求使用 UML 2.0 的全部图种。图种只在能回答独立架构问题时增加，避免为形式完整而制造重复模型。

## 变更记录

| 版本 | 变更 |
|---|---|
| v1.0 | 建立 PEP UML 2.0 4+1 导航：正式用例视图、核心领域逻辑视图、开发组件视图、正常/取消/恢复三条进程时序、物理部署视图，以及用例到 API、Owner 和验证的追踪表 |
| PEP6-A | 同步 26 项 Application API，并把历史派生/发布、类型化 Plan 与 Release Capability 索引纳入用例追踪 |
