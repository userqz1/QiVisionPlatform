# QiVision Forge 引擎模块与接口

| 项目 | 内容 |
|---|---|
| 文档 | `QiVision_Forge_引擎模块与接口_v0.1` |
| 状态 | [DR-PEP-001](../../decisions/DR-PEP-001.md) 批准模块责任、依赖、Owner 与 Ports 语义；语言级签名由 PEP-0 单写者产出，长期存储实现未冻结 |
| 定位 | **QiVision Forge Engine 是 PEP 的软件生成核心引擎**——不是独立母产品，不是 Runtime 层组件，只在内部构建期运行。Workbench、F-CLI、PEP SDK 都经**同一个 Forge Engine API** 操作同一份模型 |
| 上游 | [PEP 总体架构](./QiVision_PEP_总体架构_v1.0.md) §4/§5；[资产模型](./QiVision_PEP_资产模型与产品派生_v0.1.md) |

---

## 1. 模块清单与依赖 DAG

```plantuml
@startuml
' UML 2.0 component diagram
title 1. 模块清单与依赖 DAG
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "F-MODEL\n对象模型与规范化" as FMODEL
component "F-CATALOG\n资产库访问" as FCATALOG
FCATALOG --> FMODEL
component "F-VALIDATOR\n定义校验" as FVALID
FVALID --> FMODEL
FVALID --> FCATALOG
component "F-RESOLVER\n求解与 Plan" as FRESOLVE
FRESOLVE --> FMODEL
FRESOLVE --> FCATALOG
component "F-MATERIALIZER\n有限组合物生成" as FMAT
FMAT --> FMODEL
component "F-CONFORMANCE\n一致性检查" as FCONF
FCONF --> FMODEL
component "F-PACKAGE\n打包与 Manifest" as FPKG
FPKG --> FMODEL
component "F-PROVENANCE\nBuild Record" as FPROV
FPROV --> FMODEL
component "F-PIPELINE\n流水线编排" as FPIPE
FPIPE --> FVALID
FPIPE --> FRESOLVE
FPIPE --> FMAT
FPIPE --> FCONF
FPIPE --> FPKG
FPIPE --> FPROV
component "F-PUBLISH\n原子发布" as FPUB
FPUB --> FPKG
FPUB --> FPROV
component "F-CLI\n命令行前端" as FCLI
component "Forge Engine API（门面）" as API
FCLI --> API
API --> FVALID
API --> FRESOLVE
API --> FPIPE
API --> FPROV
API --> FPKG
API --> FPUB
API --> FCATALOG
@enduml
```

规则：依赖只允许沿箭头方向；**F-MODEL 零 Forge 内部模块依赖**（序列化 Codec 属边界适配器，不把第三方表示类型泄漏进 Domain）；任何模块不依赖 Workbench/CLI；任何模块不依赖 Runtime/Studio 私有类型；Platform Protocol 不出现在任何模块（资产模型 §3.3）。这 11 项是**逻辑模块**，不要求第一版拆成 11 个程序集或进程。

### 1.1 直接依赖矩阵（权威）

| 模块 | 允许的 Forge 直接依赖 | 允许持有的 Ports |
|---|---|---|
| F-MODEL | 无 | 无 |
| F-CATALOG | F-MODEL | DefinitionRepo、AssetRepo |
| F-VALIDATOR | F-MODEL、F-CATALOG | 无 |
| F-RESOLVER | F-MODEL、F-CATALOG | 无 |
| F-MATERIALIZER | F-MODEL；资产字节由 Coordinator 读取后传入 | 无 |
| F-CONFORMANCE | F-MODEL | 无；Provider 由 Coordinator 调用并把结果传入 |
| F-PACKAGE | F-MODEL | Signer |
| F-PROVENANCE | F-MODEL | RecordStore |
| F-PIPELINE | F-VALIDATOR、F-RESOLVER、F-MATERIALIZER、F-CONFORMANCE、F-PACKAGE、F-PROVENANCE | OperationStore、PlanBlobStore、CandidateStore、AssetRepo、BuildExecutor、ConformanceProvider、IdempotencyStore、Clock、Id、EventStore；Record 只经 F-PROVENANCE，不直持 RecordStore |
| F-PUBLISH | F-MODEL、F-PACKAGE/F-PROVENANCE 产物契约 | CandidateStore、ReleaseRepo、PublishOperationStore、IdempotencyStore、Clock、Id、EventStore |
| F-CLI | Forge Engine API | 无 |

DAG、此表与模块规格必须一致；实现只能以本表声明直接依赖，不得因类库方便新增跨模块引用。

## 2. 模块规格（11 模块 × 10 要素）

### F-MODEL — 对象模型与规范化

| 要素 | 内容 |
|---|---|
| 职责 | 十对象（资产模型 §1）的内存模型，以及[身份与规范化契约](./QiVision_PEP_Identity_Canonicalization_Contract_v0.1.md)规定的投影、JCS 与摘要计算（`variant_id` 的唯一计算处）；文本 Codec 经边界端口转换为该模型 |
| 非职责 | 不做 I/O、不做校验策略、不做求解、不持有存储 |
| 输入 | 文本/字节形式的对象表示 |
| 输出 | 类型化对象、规范化字节串、内容摘要 |
| 允许依赖 | 无其他 Forge 模块；只允许平台标准库与经工作项批准的纯 Codec 依赖 |
| 禁止依赖 | 其余全部 F-\*、任何 I/O、Workbench/CLI、平台运行库；Codec 私有类型不得进入公共 Domain 接口 |
| 数据所有权 | 对象形状与规范化规则的唯一权威 |
| 错误语义 | 解析错误=结构化定位（文件/路径/原因）；摘要计算不可失败（输入已类型化） |
| 最小测试 | Golden Vector 逐字节一致；规范化幂等；Definition 语义摘要/源修订分离；Plan Core 不自引用；逐对象 round-trip |
| AI 可独立实现 | **是**（纯函数域，验收=测试向量） |

### F-CATALOG — 资产与 Definition Repository 访问

| 要素 | 内容 |
|---|---|
| 职责 | 通过两个显式 Port 访问受管输入：① Platform Releases、Capability Catalog、Extensions、Templates 的不可变资产库；② Product Definition Git 工作区的列举、打开与条件保存；内容寻址取物；按 ID+版本解析 |
| 非职责 | 不解释 requires/excludes（归 F-RESOLVER）、不写 Distribution（归发布库） |
| 输入 | 资产查询（ID、版本、范围）；入库请求（平台 CI/产品团队） |
| 输出 | 类型化资产/Definition + 内容摘要；查询结果；保存后的 Definition Revision |
| 允许依赖 | F-MODEL；持有 DefinitionRepo、AssetRepo Ports |
| 禁止依赖 | F-RESOLVER 及以上；网络服务（第一阶段为文件系资产库，OD-PEP-02） |
| 数据所有权 | 资产库物理布局与索引；Definition Repository Port 的并发写入规则（Definition 原文仍以 Git 工作区为唯一权威） |
| 错误语义 | 未找到/哈希不符/损坏=显式错误码，绝不静默降级到"最近似资产"；保存 Definition 必须携带 `expected_source_revision`，原始字节已被他人修改时返回冲突而非覆盖 |
| 最小测试 | 入库→取回哈希一致；篡改检测；范围查询确定性排序；Definition 打开→条件保存；仅注释变化也使旧 `expected_source_revision` 被拒绝且原文件不变 |
| AI 可独立实现 | **是** |

### F-VALIDATOR — 定义校验

| 要素 | 内容 |
|---|---|
| 职责 | Product Definition 的结构与语义校验：必填/未知字段、**禁止字段**（设备地址/阈值/密钥/客户数据/绝对路径/仓库 commit）、引用可解析（capability/extension/template/feature 存在于目录） |
| 非职责 | 不求解依赖（引用存在≠组合可行）；不定义对象形状（归 F-MODEL） |
| 输入 | 类型化 Definition + F-CATALOG 查询能力 |
| 输出 | 通过（校验凭据）或**完整错误清单**（不止报第一个） |
| 允许依赖 | F-MODEL、F-CATALOG |
| 禁止依赖 | F-RESOLVER 及以上 |
| 数据所有权 | 校验规则集 |
| 错误语义 | 每条错误含 JSONPath 级定位与规则 ID；未知字段=拒绝而非忽略 |
| 最小测试 | 每条禁止字段一条负向；未知字段拒绝；引用缺失定位准确；合法定义零告警 |
| AI 可独立实现 | **是** |

### F-RESOLVER — 求解与 Resolved Product Plan

| 要素 | 内容 |
|---|---|
| 职责 | 把 Definition 中显式 Capability 当作**根集合**，自动计算 requires 传递闭包；解析 Release/Extension 兼容范围为精确版本；检查 excludes；产出目标中立 Plan Core 并经 F-MODEL 计算 `variant_id` |
| 非职责 | 不生成文件（归 F-MATERIALIZER）；不建设通用 SAT 生态（规模按数十能力设计） |
| 输入 | 校验通过的 Definition；Capability Catalog；Constraint Model；Extension 制品清单 |
| 输出 | Resolved Product Plan；或一个按稳定规则选择的**包含关系最小冲突集**（subset-minimal，不承诺基数全局最小）。多解排序固定为：SemVer 优先级降序→完整版本字符串升序→资产摘要升序；多个最小冲突集按其规范化 `constraint_id` 序列字典序取首个 |
| 允许依赖 | F-MODEL、F-CATALOG |
| 禁止依赖 | F-PIPELINE 及以上 |
| 数据所有权 | Plan 的产生（唯一生产者） |
| 错误语义 | 无解=最小冲突集+人类可读解释，**绝不自动放宽约束** |
| 最小测试 | 同 Definition+Catalog 快照→同 Plan 摘要（确定性）；根集合自动补齐 requires 闭包；excludes 冲突报稳定的 subset-minimal 集；多版本与多冲突集稳定 tie-break |
| AI 可独立实现 | **是**（核心算法域，验收=确定性向量） |

### F-MATERIALIZER — 有限组合物生成

| 要素 | 内容 |
|---|---|
| 职责 | 从 Plan 生成**封闭清单**内的声明式制品：组合清单、DI/注册表登记、品牌资源索引、安装描述、默认工作区布局 |
| 非职责 | **不生成业务逻辑代码、节点实现、UI 控件代码**或任何需人工维护的源文件；清单收窄需评审 |
| 输入 | Resolved Product Plan + Coordinator 通过 AssetRepo 取得并完成摘要校验的模板/品牌资产字节 |
| 输出 | 组合物文件集（每件可 diff、可评审）+ 逐件哈希 |
| 允许依赖 | F-MODEL；不直连 F-CATALOG |
| 禁止依赖 | F-PIPELINE 及以上 |
| 数据所有权 | 生成物清单定义 |
| 错误语义 | 引用的贡献 ID/模板不存在=失败（Plan 阶段应已挡住，此处为纵深防御） |
| 最小测试 | 同 Plan→逐字节相同产物；产物类型全部在封闭清单内（负向：清单外类型拒绝） |
| AI 可独立实现 | **是** |

### F-PIPELINE — Operation Coordinator / 流水线编排

| 要素 | 内容 |
|---|---|
| 职责 | 是**唯一 Transaction/Operation Coordinator**：获取 Operation 所有权租约，并按 Application Contract 的可恢复顺序建立 Operation + Record 草稿，在双对象可读前不返回 accepted；Resolver 成功后先持久化 Plan Blob、校验摘要、再追加草稿引用，引用可读后才进入组合/构建；按阶段机驱动模块/Ports；成功路径必须先封存 Candidate 并把不可变 Candidate 引用写入 Record，再命令 F-PROVENANCE 定稿；失败、取消与进程丢失同样由它唯一收口 |
| 非职责 | 不实现各阶段业务；不拥有 Record Schema/存储（归 F-PROVENANCE）；不发布（发布是成功候选上的独立显式 Operation） |
| 输入 | 派生请求（product_id@version + **单一**目标平台） |
| 输出 | 流水线运行状态（可查询/可订阅）；各阶段产物引用 |
| 允许依赖 | F-VALIDATOR、F-RESOLVER、F-MATERIALIZER、F-CONFORMANCE、F-PACKAGE、F-PROVENANCE；持有 OperationStore、PlanBlobStore、CandidateStore、AssetRepo、BuildExecutor、ConformanceProvider、IdempotencyStore、Clock、Id、EventStore Ports；Record 只经 F-PROVENANCE，不直持 RecordStore |
| 禁止依赖 | F-PUBLISH（发布由 API 层显式触发，避免"构建完自动可见"）；Workbench/CLI |
| 数据所有权 | Operation 状态机与 Coordinator owner lease；不拥有 Record 内容 |
| 错误语义 | 核心不变量：`Operation 终态 ⇔ 对应 Build Record 已以匹配 outcome 定稿`；其中 `succeeded` 还要求 Record 引用一个已 sealed、身份匹配的 Candidate。任一阶段失败先定稿 failed Record 再置 Operation failed；取消同理。Candidate 已 sealed 但 Record 尚未成功定稿时发生崩溃，该 Candidate 必须进入 quarantine，恢复器以 `failed/process_lost` 收口，不得补写假成功。第一阶段不原地续跑；重试创建新 Operation/Record |
| 最小测试 | 成功/失败/取消/process_lost 四条终态；阶段顺序与失败短路；成功终态前 Candidate 已 sealed 且 Record 已引用它并定稿；在 seal 后、Record 定稿前注入崩溃时 Candidate 被隔离且无假成功；Mock 执行器全链路 |
| AI 可独立实现 | **是** |

### F-CONFORMANCE — 一致性检查

| 要素 | 内容 |
|---|---|
| 职责 | 调度三层检查：契约向量（复用 `tests/contract/**` 机制）、Extension 封套完整性/签名/兼容 + 各载荷 Owner 的专用 Conformance、按声明能力集裁剪的产品冒烟 |
| 非职责 | 不定义各载荷的 Conformance 判据（归各 Owner：C-PLUGIN/Studio/Template Schema/Service Profile） |
| 输入 | 构建产物 + Plan（能力集决定检查裁剪） |
| 输出 | 分层判定报告（逐项 PASS/FAIL/SKIPPED/NOT_APPLICABLE；后两者必须带机器可读原因） |
| 允许依赖 | F-MODEL；被 F-PIPELINE 调用；不直接持有 ConformanceProvider |
| 禁止依赖 | F-PACKAGE 及以上 |
| 数据所有权 | 检查调度矩阵（哪些能力触发哪些检查） |
| 错误语义 | 不适用于当前载荷/目标的检查记 NOT_APPLICABLE，不属于缺证据。第一阶段所有适用检查均为 required；任一 FAIL 或 SKIPPED 都阻断，不提供 Waiver/PASS_WITH_WAIVER 路径。Waiver 对象、权限和审计契约完成后才可另行引入 |
| 最小测试 | 能力集→检查集映射确定；NOT_APPLICABLE 与 SKIPPED 不混用；任一适用 FAIL/SKIPPED 阻断；第一阶段不存在可绕过的 Waiver 输入；Mock 检查器可插拔 |
| AI 可独立实现 | **是** |

### F-PACKAGE — 打包与 Distribution Manifest

| 要素 | 内容 |
|---|---|
| 职责 | 按目标平台组装 Distribution；先生成不含 Manifest 自身/签名的规范化 Payload Manifest 并计算摘要，再据此产生 `distribution_id`；生成并签名 Distribution Manifest（最小非敏感集 + Build Record 内部定位符）；产品签名挂钩 |
| 非职责 | 不决定签名身份体系（OD-PEP-03；第一阶段 Mock 签名并显式标注）；不发布 |
| 输入 | 构建产物、组合物、Plan、Record 定位符 |
| 输出 | Distribution（逐有效载荷哈希 + `payload_manifest_digest`）+ 签名 Manifest |
| 允许依赖 | F-MODEL；持有 Signer Port；被 F-PIPELINE 调用 |
| 禁止依赖 | F-PUBLISH（打包≠发布） |
| 数据所有权 | 包布局与 Manifest 内容规则 |
| 错误语义 | Manifest 生成失败=打包失败；敏感字段进入 Manifest=打包失败（负向清单校验） |
| 最小测试 | Manifest 最小集不多不少（负向：Definition 原文/Plan/内部路径注入被拒）；Manifest `payloads`、包内有效载荷与 Record 三方路径/哈希一致；更改任一载荷必改变 `payload_manifest_digest` 与 `distribution_id` |
| AI 可独立实现 | **是** |

### F-PROVENANCE — Build Record

| 要素 | 内容 |
|---|---|
| 职责 | Record Schema 与 Store Port：创建草稿、追加阶段事实、按 Coordinator 的唯一终态命令定稿；`record_state=draft|finalized` 与 `outcome=succeeded|failed|canceled` 分离；成功记录仅在 Manifest/产物签名事实齐备、Candidate 已 sealed 且其不可变引用已写入 Record 后定稿，失败/取消在原因齐备后定稿 |
| 非职责 | 不发布（归 F-PUBLISH）；不产生 Plan（归 F-RESOLVER，Record 只存） |
| 输入 | 各阶段事实追加；定稿指令 |
| 输出 | 草稿句柄；不可变定稿 Record 引用 + 整体哈希 |
| 允许依赖 | F-MODEL；持有 RecordStore Port |
| 禁止依赖 | 其余业务模块（事实由调用方推入，Record 不反向拉取） |
| 数据所有权 | Record 结构、生命周期状态与 Store Port；发布库只绑定成功 Record，不拥有失败事实 |
| 错误语义 | 定稿后任何追加=错误；无草稿即 Operation 不启动；Resolver 已成功但 Plan Blob/Record 引用未按可恢复协议闭合时不得进入下游；成功 Record 没有 sealed Candidate 引用或引用身份不匹配时必须拒绝定稿。F-PROVENANCE 不自行猜测 outcome。Coordinator owner lease 过期后，恢复器须确认执行器不存在，再以 `failed/process_lost` 定稿并隔离 staging/Candidate；不得把孤儿草稿只报告后永久悬挂 |
| 最小测试 | 成功/失败/取消/process_lost 四个 Golden；定稿后追加拒绝；定稿哈希稳定；Plan Blob/Record 引用各断点可恢复；成功 Record 的 Candidate 引用校验；活跃 owner 不被误收口；孤儿 staging/Candidate 被隔离并可清理 |
| AI 可独立实现 | **是** |

### F-PUBLISH — 原子发布

| 要素 | 内容 |
|---|---|
| 职责 | **原子可见性**：只从 CandidateStore 读取 sealed Distribution；成功 Record 持久化闭合后才写 ReleaseRepo 可见指针；维护可恢复 PublishOperation、正式发布键不可覆写与持久化幂等台账 |
| 非职责 | 不重算内容（只发布 F-PACKAGE/F-PROVENANCE 的定稿产物）；不做分发 CDN |
| 输入 | 精确 `candidate_id`；由 CandidateStore 读取 sealed Candidate，并校验其 succeeded Record 引用、`distribution_id` 与 Manifest 摘要一致 |
| 输出 | `publish_operation_id`；终态 Publication Receipt（publication_id、发布时刻、binding version）；可见性状态 |
| 允许依赖 | F-MODEL、F-PACKAGE/F-PROVENANCE 的产物契约；持有 CandidateStore、ReleaseRepo、PublishOperationStore、IdempotencyStore、Clock、Id、EventStore Ports |
| 禁止依赖 | F-PIPELINE（发布是独立显式动作） |
| 数据所有权 | PublishOperation 状态机与发布库可见性状态 |
| 错误语义 | 第一阶段 ReleaseRepo 使用**跨进程单写者租约**；第二个 Forge Host 的写请求明确拒绝，查询不受影响。binding 可见前失败=整体不可见并持久化 failed Operation；binding 可见后必须恢复为 succeeded 与同一 Receipt，不得报告 failed。失败/取消 Record 不可发布；正式发布键已绑定不同 `candidate_id` 时拒绝，即使两者 `distribution_id` 相同；同 `idempotency_key` 配不同 request digest 返回 `IdempotencyConflict`；同 key+digest 重试返回原结果 |
| 最小测试 | 双进程竞争只有一个写者；各提交断点注入无半发布；binding 后崩溃恢复为同一 succeeded/Receipt；失败 Record 拒绝；同一发布键绑定不同 Candidate 时拒绝（包括同 Distribution、不同 Candidate）；相同 key+digest 幂等、相同 key+不同 digest 冲突 |
| AI 可独立实现 | **是** |

### F-CLI — 命令行前端

| 要素 | 内容 |
|---|---|
| 职责 | `forge validate/resolve/build/publish/list/inspect` 等命令映射到 **Forge Engine API**；CI 的入口 |
| 非职责 | **零业务逻辑、零私有状态**——CLI 能做的 Workbench 都能做，反之亦然（单一模型规则） |
| 输入 | 命令行参数 + 工作目录 |
| 输出 | 人类可读输出 + 机器可读（`--json`）+ 进程退出码 |
| 允许依赖 | Forge Engine API（门面） |
| 禁止依赖 | 任何 F-\* 内部模块直连 |
| 数据所有权 | 无（纯前端） |
| 错误语义 | 退出码分类（0 成功/1 业务失败/2 用法错误）；错误信息与 API 错误一一对应 |
| 最小测试 | 每命令一条冒烟；`--json` 与 API 返回等价；退出码矩阵 |
| AI 可独立实现 | **是** |

## 3. 时序：Definition → Distribution

```plantuml
@startuml
' UML 2.0 sequence diagram
title 3. 时序：Definition → Distribution
hide footbox
skinparam shadowing false
autonumber
participant "Workbench / F-CLI" as UI
participant "Forge Engine API" as API
participant "F-PIPELINE / Coordinator" as PIPE
participant "F-PROVENANCE" as PROV
participant "CandidateStore" as CAND
UI->>API: derive(product_id@version, target)
API->>PIPE: 启动 Operation（单一 target）
PIPE->>PROV: 可恢复建立 Record 草稿与 Operation，双对象可读后 accepted
PIPE->>PIPE: F-VALIDATOR → F-RESOLVER(Plan+variant_id)
PIPE->>PROV: 先写并校验 Plan Blob，再追加 Record 引用；引用可读后推进
PIPE->>PIPE: F-MATERIALIZER → 构建节点(Mock) → F-CONFORMANCE → F-PACKAGE(签名 Manifest)
PIPE->>PROV: 各阶段事实累积
PIPE->>CAND: Seal candidate Distribution
CAND-->>PIPE: 不可变 candidate_id + candidate_ref + distribution_id
PIPE->>PROV: 追加 candidate identity 并 FinalizeSucceeded(产物/签名事实)
PIPE-->>API: Operation=succeeded（Candidate 已封存，Record 已引用并匹配定稿）
UI->>API: publish(candidate_id) ' 显式动作
API->>API: F-PUBLISH 从 CandidateStore 原子提交可见指针
API-->>UI: 发布凭据(此刻起对外可见)
@enduml
```

## 4. 时序：构建失败与回滚

```plantuml
@startuml
' UML 2.0 sequence diagram
title 4. 时序：构建失败与回滚
hide footbox
skinparam shadowing false
autonumber
participant "F-PIPELINE" as PIPE
participant "构建节点(Mock)" as BN
participant "F-PROVENANCE" as PROV
participant "F-PUBLISH" as PUB
PIPE->>BN: 阶段6 构建
BN-->>PIPE: 失败(错误详情)
PIPE->>PROV: 记录失败事实(阶段/原因/日志哈希)
PIPE->>PIPE: 短路：后续阶段不执行，进入 finalizing_failure
PIPE->>PROV: FinalizeFailed(终态事实) → 不可变失败 Record
note over PROV: 失败记录同样定稿并保留全貌（内部可审计）
note over PUB: 从未到达发布——无需回滚可见性：\n失败派生对外零痕迹
PIPE-->>PIPE: 终态 FAILED；重试=全新派生(新草稿新 Record)，无就地续跑
@enduml
```

进程丢失恢复使用相同收口顺序：恢复器发现 Coordinator owner lease 过期后，必须先确认对应 Build Executor 进程树不存在，再把 staging 移入 quarantine、写入 `failure.code=process_lost`、定稿 failed Record，最后把 Operation 置为 failed。第一阶段不恢复到中间阶段；仍存活或无法确认的执行器保持非终态并告警，禁止复用其 staging。

## 5. 时序：发布原子可见性

```plantuml
@startuml
' UML 2.0 sequence diagram
title 5. 时序：发布原子可见性
hide footbox
skinparam shadowing false
autonumber
participant "Forge Engine API" as API
participant "CandidateStore" as CAND
participant "发布库" as REL
participant "任意查询方" as Q
API->>CAND: 读取 sealed Distribution + succeeded Record 引用
API->>REL: 取得跨进程单写者租约，准备不可变对象与发布指针
Q->>REL: 查询 distribution_id
REL-->>Q: 不可见（事务未提交）
API->>REL: 提交（发布指针前移）
Q->>REL: 再查询
REL-->>Q: 可见：Distribution + Manifest（Record 定位符有效）
note over REL: 提交失败 ⇒ 指针不动 ⇒ 新 Distribution 不可见；\n持久化幂等台账阻止同 key 不同请求
@enduml
```

## 6. Workbench / CLI / CI 与同一 Forge API

```plantuml
@startuml
' UML 2.0 component diagram
title 6. Workbench / CLI / CI 与同一 Forge API
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "PEP Workbench\n(图形界面)" as WB
component "Forge Engine API\n同一模型 · 同一错误语义 · 同一权限" as API
WB --> API
component "F-CLI" as CLI
CLI --> API
component "CI 任务\n(经 F-CLI 或 PEP SDK)" as CI
CI --> API
component "PEP SDK" as SDK
SDK --> API
component "F-* 模块 DAG" as ENG
API --> ENG
' Presentation-only Mermaid style removed during UML migration
@enduml
```

规则：三入口零私有状态、零旁路；任何"只有某入口能做"的操作都是架构违规（禁止事项五的机械化）。

## 7. Forge Engine API 第一阶段能力面

这是应用层能力面，不是网络协议或公开 ABI。第一阶段可以是同进程 `.NET` 接口；以后改为本地服务时必须保持命令、查询、身份和错误语义，不得让 Workbench 直接依赖 F-* 实现类。命令封套、过程对象、状态、事件、Port 最小操作和崩溃恢复顺序以 [PEP Application Contract 最小候选](./QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md)为唯一候选来源；本节只保留模块导航。

| 类别 | 最小操作 | 关键输入/输出 |
|---|---|---|
| Definition | `List/Open/Create/SaveDefinition` | 打开返回 semantic digest + source revision；保存必须携带 `expected_source_revision`，成功返回新 Revision；冲突不覆盖 |
| Catalog | `List/GetPlatformRelease/Capability/Extension/Template`、`GetCatalogSnapshot` | 返回精确身份、版本、摘要和兼容信息；snapshot 通过唯一公共查询取得且可复算 |
| Analysis | `ValidateDefinition`、`ResolveDefinition` | 完整错误清单；Plan 或稳定的 subset-minimal 冲突集 |
| Derivation | `StartDerivation`、`GetOperation`、`CancelOperation` | 第一阶段只接受单一 target；立即返回 `operation_id/build_record_id`；长操作异步执行 |
| Observation | `GetOperationEvents`、`GetArtifacts`、`GetBuildRecord` | 以游标查询进度；断线重连不丢终态 |
| Release | `PreviewManifest`、`PublishCandidate`、`GetPublishOperation`、`ListDistributions` | 以精确 `candidate_id` 显式发布；`idempotency_key`；立即返回 Operation，终态返回发布键与凭据 |

所有改变状态的请求必须有 `request_id`；可重试操作还必须有 `idempotency_key`。API 返回的对象使用 F-MODEL 类型或只读 DTO，不返回文件句柄、数据库实体、WPF 类型或构建工具私有对象。

### 7.1 第一阶段 Ports 语义契约

下表冻结语义责任，不冻结 C# 方法名或存储实现；每个 Port 必须有内存测试替身和文件系适配器 Conformance。

| Port | 唯一责任 | 必需语义 |
|---|---|---|
| `DefinitionRepo` | Definition 原文 | list/open/create/conditional-save；返回 semantic digest 与 source revision |
| `AssetRepo` | Release/Capability/Extension/Template 不可变对象 | 精确身份读取、范围枚举、内容摘要校验、确定性排序 |
| `PlanBlobStore` | 规范 Plan Core 字节 | put-if-absent、按 digest 读取、不可覆写；Resolver 成功后按 Application Contract `Attach Plan` 可恢复顺序与 Record 引用闭合，下游开始前必须存在 |
| `OperationStore` | Coordinator 状态、owner lease 与事件 outbox | compare-and-swap 状态时原子写确定 event_id/sequence/payload 到 durable outbox；owner identity/lease/heartbeat；终态不可逆；outbox 可读取/确认 |
| `PublishOperationStore` | 发布 Operation 状态与事件 outbox | create-if-absent；compare-and-swap 状态时原子写 outbox；终态不可逆；binding 可见后只可收口为 succeeded；outbox 可读取/确认 |
| `RecordStore` | Build Record 草稿与定稿 | append fact、finalize once、按 ID/hash 读；不决定 outcome |
| `CandidateStore` | 未发布 sealed Distribution 与 staging quarantine | 以 `candidate_id` 为不可变键执行 seal/read/quarantine/cleanup；同一 `distribution_id` 可有多个不同 Manifest 的 Candidate；Candidate 不等于 Published |
| `ReleaseRepo` | 已发布对象与正式发布键 | 跨进程 single-writer lease、原子可见指针；正式发布键不可覆写地绑定精确 `candidate_id`，并在同一 binding 中记录 `distribution_id`、`publication_id`、`published_utc`、`binding_version`；Publication Receipt 只能由这些不可变字段投影；只读查询 |
| `IdempotencyStore` | 可重试写请求结果 | `(operation_kind, key)` + request digest + final response；同命令域同 key 异 digest 冲突；F-PIPELINE/F-PUBLISH 只能写各自命令域 |
| `BuildExecutor` | 外部构建/测试进程 | start/cancel/confirm-exited、stdout/stderr/exit code、process identity |
| `Signer` | Distribution Manifest 签名 | 输入精确签名投影字节；返回算法、key ID、signature；第一阶段 Mock |
| `ConformanceProvider` | 专用检查执行 | 检查 ID/版本、输入摘要、PASS/FAIL/SKIPPED/NOT_APPLICABLE 与理由 |
| `Clock/Id/EventStore` | 时间、唯一身份、Derivation/Publish Operation 事件 | UTC+单调时序；不可碰撞 ID；EventStore 按 event_id append-if-absent，游标断线续读且终态不丢；Operation outbox 恢复重放；写入按 operation_kind 分区并由对应模块负责 |

## 8. 并发、取消与进程责任

PEP 的并发模型与子产品 Runtime 的实时线程模型完全分离。PEP 只调度产品工程任务；它不生成或配置子产品内部算法线程。

| 执行域 | 责任 | 硬规则 |
|---|---|---|
| Workbench UI | 页面与用户交互 | UI 线程不得执行解析、求解、哈希、文件扫描或构建；只消费 API 快照与进度事件 |
| Forge Application | 短命令、查询、状态转换 | 不在调用线程执行外部工具；每个命令有 request/operation 身份 |
| Pipeline Scheduler | 派生 DAG | 使用有界队列和有界并行度；只并行无依赖阶段/目标；不得为每个任务创建永久线程 |
| Build Executor | 编译、测试、打包工具 | 默认子进程隔离；捕获 stdout/stderr/exit code；取消先协作终止，超时后才结束进程树 |
| Repository I/O | Definition、资产、Plan/Operation/Record、Candidate、发布库 | 条件写入/临时文件+原子替换；第一阶段写发布库前取得仓库级跨进程单写者租约，查询无需该锁 |

状态机至少包含 `queued/running/cancel_requested/succeeded/failed/canceled`。取消是请求而不是成功事实：只有执行器停止、阶段终态写入且 Build Record 以 `outcome=canceled` 定稿后，Operation 才成为 `canceled`。Workbench 关闭不得使已开始的操作被记录为成功或失去终态；第一阶段同进程形态必须请求取消并等待收口。Coordinator 以 owner identity + lease + heartbeat 表明存活，恢复规则见 §3；不能仅凭时间到期宣告子进程死亡。

第一阶段资源预算写在 Forge 配置/运行环境，不进入 Product Definition：最大并发派生数、每类构建执行器并行数、日志/临时目录上限。具体默认数值由实现基线测试给出，本文不编造。

## 9. AI 实现波次与写集

“AI 可独立实现”表示模块边界和验收可以单独形成 Work Item，**不表示 11 个模块可以同时从空白开工**。生产实现必须按依赖波次推进：

| 波次 | 工作内容 | 解锁条件 | 可并行范围 |
|---|---|---|---|
| PEP-0 | 身份/规范化契约与 Golden、F-MODEL、Product Definition v0.1 Schema、Application DTO/API/Ports/Error Registry/状态与恢复向量 | OD-PEP-01/02/06 的第一阶段取值确认 | 单一公共模型写者；公共契约不得由模块 Builder 分叉；完成定义见 Application Contract §10 |
| PEP-1 | F-CATALOG 两个 Repository Port；F-VALIDATOR；F-RESOLVER | PEP-0 合并 | 三项可分支实现，但公共类型只由 PEP-0 Owner 修改 |
| PEP-2 | F-MATERIALIZER；F-PROVENANCE；Plan/Operation/Record/Candidate Store 适配器 | PEP-1 的只读接口稳定 | 模块可并行，Port Contract 只由 PEP-0 Owner 修改 |
| PEP-3 | F-PIPELINE Coordinator；Mock Build Executor；F-CONFORMANCE；F-PACKAGE；F-PUBLISH | PEP-1/2 合并 | 执行器/Conformance/Package/Publish 可并行，Coordinator 最后集成 |
| PEP-4 | F-CLI 与最小 Workbench | Forge Engine API 纵向闭环通过 | CLI 与 Workbench 可并行，均不得直连 F-* 内部模块 |
| PEP-5 | 端到端验收 | PEP-4 合并 | Workbench/CLI 各跑一次；PEP 停止后 Mock Distribution 独立启动 |

根 solution、共享 DTO/Schema、Forge Engine API 和示例 Golden 只能有一个写者；模块 Builder 不得为迁就实现修改这些公共边界。

### 9.1 推荐代码映射（OD-PEP-01 批准后生效）

```text
pep-dotnet/
├─ src/
│  ├─ QiVision.Pep.Domain/          # F-MODEL；零 I/O、零 WPF
│  ├─ QiVision.Pep.Application/     # Forge Engine API + VALIDATOR/RESOLVER/PIPELINE 等用例
│  └─ QiVision.Pep.Infrastructure/  # Catalog/Definition/Build/Record/Publish 文件系适配器
├─ apps/
│  ├─ QiVision.Pep.Cli/             # F-CLI
│  └─ QiVision.Pep.Workbench/       # WPF；只依赖 Application API/DTO
├─ tests/
│  ├─ QiVision.Pep.Domain.Tests/
│  ├─ QiVision.Pep.Application.Tests/
│  ├─ QiVision.Pep.Infrastructure.Tests/
│  └─ QiVision.Pep.EndToEnd.Tests/
└─ fixtures/                        # 从 docs/pep/examples 固化的机器测试输入
```

逻辑 F-* 模块以命名空间/内部边界存在，只有出现独立发布、隔离或明显构建收益时才拆程序集。公共 API/DTO 不放进 Workbench 项目；Infrastructure 不反向定义 Domain 身份和状态。

## 10. 错误语义总则

- 所有错误结构化：`{module, rule_id, location, message, evidence}`；
- **不静默**：无降级、无自动放宽、SKIPPED 必带原因且第一阶段一律阻断适用检查；
- **不半途**：失败短路 + 成功/失败/取消 Record 均定稿 + 发布原子性 ⇒ 对客户只有“成功发布”或“不可见”，对内部则保留每次尝试的不可变终态事实。

## 11. 第一阶段实现范围

全部 11 个逻辑模块覆盖最小能力，但按 §9 波次实现，不要求 11 个程序集。第一阶段一次派生仅一个 target，不提供 Waiver。两处为 Mock 并显式标注：构建节点=Mock 执行器（按 Plan 生成可启动夹具、占位能力制品和确定哈希）；签名=Mock Signer（对真实投影字节签名，密钥体系待 OD-PEP-03）。资产库/CandidateStore/发布库=仓库内目录形态；ReleaseRepo 写入采用跨进程单写者租约。验收=examples/ 的 Mock Camera Viewer 闭环从 Workbench 与 F-CLI 各跑通一次，并在 PEP/Forge 停止后独立启动生成夹具。

## 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 | 首版并经独立语义收口：11 个逻辑模块规格；补齐 Definition Repository、第一阶段 API、并发/取消/子进程责任、失败 Record 定稿、Conformance Required 语义、发布不可覆写与 AI 依赖波次；第一阶段 Mock 范围 |
