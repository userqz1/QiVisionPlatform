# QiVision Forge 引擎模块与接口

| 项目 | 内容 |
|---|---|
| 文档 | `QiVision_Forge_引擎模块与接口_v0.1` |
| 状态 | Proposed；模块边界与第一阶段应用接口候选，不冻结语言级函数签名与长期存储实现 |
| 定位 | **QiVision Forge Engine 是 PEP 的软件生成核心引擎**——不是独立母产品，不是 Runtime 层组件，只在内部构建期运行。Workbench、F-CLI、PEP SDK 都经**同一个 Forge Engine API** 操作同一份模型 |
| 上游 | [PEP 总体架构](./QiVision_PEP_总体架构_v1.0_Candidate.md) §4/§5；[资产模型](./QiVision_PEP_资产模型与产品派生_v0.1.md) |

---

## 1. 模块清单与依赖 DAG

```mermaid
flowchart BT
    FMODEL["F-MODEL<br/>对象模型与规范化"]
    FCATALOG["F-CATALOG<br/>资产库访问"] --> FMODEL
    FVALID["F-VALIDATOR<br/>定义校验"] --> FMODEL
    FVALID --> FCATALOG
    FRESOLVE["F-RESOLVER<br/>求解与 Plan"] --> FMODEL
    FRESOLVE --> FCATALOG
    FMAT["F-MATERIALIZER<br/>有限组合物生成"] --> FMODEL
    FCONF["F-CONFORMANCE<br/>一致性检查"] --> FMODEL
    FPKG["F-PACKAGE<br/>打包与 Manifest"] --> FMODEL
    FPROV["F-PROVENANCE<br/>Build Record"] --> FMODEL
    FPIPE["F-PIPELINE<br/>流水线编排"] --> FVALID
    FPIPE --> FRESOLVE
    FPIPE --> FMAT
    FPIPE --> FCONF
    FPIPE --> FPKG
    FPIPE --> FPROV
    FPUB["F-PUBLISH<br/>原子发布"] --> FPKG
    FPUB --> FPROV
    FCLI["F-CLI<br/>命令行前端"] --> API["Forge Engine API（门面）"]
    API --> FPIPE
    API --> FPUB
    API --> FCATALOG
```

规则：依赖只允许沿箭头方向；**F-MODEL 零 Forge 内部模块依赖**（序列化 Codec 属边界适配器，不把第三方表示类型泄漏进 Domain）；任何模块不依赖 Workbench/CLI；任何模块不依赖 Runtime/Studio 私有类型；Platform Protocol 不出现在任何模块（资产模型 §3.3）。这 11 项是**逻辑模块**，不要求第一版拆成 11 个程序集或进程。

## 2. 模块规格（11 模块 × 10 要素）

### F-MODEL — 对象模型与规范化

| 要素 | 内容 |
|---|---|
| 职责 | 十对象（资产模型 §1）的内存模型、规范化与摘要计算（canonicalize + digest；`variant_id` 的唯一计算处）；文本 Codec 经边界端口转换为该模型 |
| 非职责 | 不做 I/O、不做校验策略、不做求解、不持有存储 |
| 输入 | 文本/字节形式的对象表示 |
| 输出 | 类型化对象、规范化字节串、内容摘要 |
| 允许依赖 | 无其他 Forge 模块；只允许平台标准库与经工作项批准的纯 Codec 依赖 |
| 禁止依赖 | 其余全部 F-\*、任何 I/O、Workbench/CLI、平台运行库；Codec 私有类型不得进入公共 Domain 接口 |
| 数据所有权 | 对象形状与规范化规则的唯一权威 |
| 错误语义 | 解析错误=结构化定位（文件/路径/原因）；摘要计算不可失败（输入已类型化） |
| 最小测试 | 规范化幂等；同内容异格式→同摘要；同版本异内容→异摘要；逐对象 round-trip |
| AI 可独立实现 | **是**（纯函数域，验收=测试向量） |

### F-CATALOG — 资产与 Definition Repository 访问

| 要素 | 内容 |
|---|---|
| 职责 | 通过两个显式 Port 访问受管输入：① Platform Releases、Capability Catalog、Extensions、Templates 的不可变资产库；② Product Definition Git 工作区的列举、打开与条件保存；内容寻址取物；按 ID+版本解析 |
| 非职责 | 不解释 requires/excludes（归 F-RESOLVER）、不写 Distribution（归发布库） |
| 输入 | 资产查询（ID、版本、范围）；入库请求（平台 CI/产品团队） |
| 输出 | 类型化资产/Definition + 内容摘要；查询结果；保存后的 Definition Revision |
| 允许依赖 | F-MODEL |
| 禁止依赖 | F-RESOLVER 及以上；网络服务（第一阶段为文件系资产库，OD-PEP-02） |
| 数据所有权 | 资产库物理布局与索引；Definition Repository Port 的并发写入规则（Definition 原文仍以 Git 工作区为唯一权威） |
| 错误语义 | 未找到/哈希不符/损坏=显式错误码，绝不静默降级到"最近似资产"；保存 Definition 必须携带 `expected_digest`，内容已被他人修改时返回冲突而非覆盖 |
| 最小测试 | 入库→取回哈希一致；篡改检测；范围查询确定性排序；Definition 打开→条件保存；陈旧 `expected_digest` 被拒绝且原文件不变 |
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
| 职责 | Release 兼容范围→**精确 Release**；requires/excludes/版本区间求解；产出 Resolved Product Plan（六项绑定）并经 F-MODEL 计算 `variant_id` |
| 非职责 | 不生成文件（归 F-MATERIALIZER）；不建设通用 SAT 生态（规模按数十能力设计） |
| 输入 | 校验通过的 Definition；Capability Catalog；Constraint Model；Extension 制品清单 |
| 输出 | Resolved Product Plan；或一个按稳定规则选择的**包含关系最小冲突集**（subset-minimal，不承诺基数全局最小） |
| 允许依赖 | F-MODEL、F-CATALOG |
| 禁止依赖 | F-PIPELINE 及以上 |
| 数据所有权 | Plan 的产生（唯一生产者） |
| 错误语义 | 无解=最小冲突集+人类可读解释，**绝不自动放宽约束** |
| 最小测试 | 同 Definition+Catalog 快照→同 Plan 摘要（确定性）；requires 传递；excludes 冲突报稳定的 subset-minimal 集；范围解析取最高满足版本且确定 |
| AI 可独立实现 | **是**（核心算法域，验收=确定性向量） |

### F-MATERIALIZER — 有限组合物生成

| 要素 | 内容 |
|---|---|
| 职责 | 从 Plan 生成**封闭清单**内的声明式制品：组合清单、DI/注册表登记、品牌资源索引、安装描述、默认工作区布局 |
| 非职责 | **不生成业务逻辑代码、节点实现、UI 控件代码**或任何需人工维护的源文件；清单收窄需评审 |
| 输入 | Resolved Product Plan + 模板/品牌资产（经 F-CATALOG） |
| 输出 | 组合物文件集（每件可 diff、可评审）+ 逐件哈希 |
| 允许依赖 | F-MODEL、F-CATALOG（读资产） |
| 禁止依赖 | F-PIPELINE 及以上 |
| 数据所有权 | 生成物清单定义 |
| 错误语义 | 引用的贡献 ID/模板不存在=失败（Plan 阶段应已挡住，此处为纵深防御） |
| 最小测试 | 同 Plan→逐字节相同产物；产物类型全部在封闭清单内（负向：清单外类型拒绝） |
| AI 可独立实现 | **是** |

### F-PIPELINE — 流水线编排

| 要素 | 内容 |
|---|---|
| 职责 | 按阶段机（校验→求解→组合→构建→Conformance→打包→定稿→发布交接）驱动各模块与构建节点；阶段事实流入 F-PROVENANCE；失败停止与状态回读 |
| 非职责 | 不实现任何阶段的业务（只编排）；不拥有 Record（归 F-PROVENANCE） |
| 输入 | 派生请求（product_id@version + 目标平台集） |
| 输出 | 流水线运行状态（可查询/可订阅）；各阶段产物引用 |
| 允许依赖 | F-VALIDATOR、F-RESOLVER、F-MATERIALIZER、F-CONFORMANCE、F-PACKAGE、F-PROVENANCE（经接口） |
| 禁止依赖 | F-PUBLISH（发布由 API 层显式触发，避免"构建完自动可见"）；Workbench/CLI |
| 数据所有权 | 流水线状态机 |
| 错误语义 | 任一阶段失败→后续阶段不执行→Record 写入失败事实并 `FinalizeFailed`→流水线才进入 FAILED；失败可重跑=新派生（新 Record），**无就地续跑**（第一阶段简化） |
| 最小测试 | 阶段顺序不变式；失败短路；每阶段事实入 Record；Mock 执行器全链路 |
| AI 可独立实现 | **是** |

### F-CONFORMANCE — 一致性检查

| 要素 | 内容 |
|---|---|
| 职责 | 调度三层检查：契约向量（复用 `tests/contract/**` 机制）、Extension 封套完整性/签名/兼容 + 各载荷 Owner 的专用 Conformance、按声明能力集裁剪的产品冒烟 |
| 非职责 | 不定义各载荷的 Conformance 判据（归各 Owner：C-PLUGIN/Studio/Template Schema/Service Profile） |
| 输入 | 构建产物 + Plan（能力集决定检查裁剪） |
| 输出 | 分层判定报告（逐项 PASS/FAIL/SKIPPED/NOT_APPLICABLE；后两者必须带机器可读原因） |
| 允许依赖 | F-MODEL；被 F-PIPELINE 调用 |
| 禁止依赖 | F-PACKAGE 及以上 |
| 数据所有权 | 检查调度矩阵（哪些能力触发哪些检查） |
| 错误语义 | 不适用于当前载荷/目标的检查记 NOT_APPLICABLE，不属于缺证据；适用检查由 Plan 标为 `required` 或 `optional`。任一 FAIL 或 required SKIPPED→不得打包；optional SKIPPED 只有显式 Waiver 才能继续且聚合为 PASS_WITH_WAIVER，不能伪装成全绿 |
| 最小测试 | 能力集→检查集映射确定；NOT_APPLICABLE 与 SKIPPED 不混用；FAIL/required SKIPPED 阻断；optional SKIPPED 无 Waiver 阻断、有 Waiver 时状态为 PASS_WITH_WAIVER；第一阶段 Mock 检查器可插拔 |
| AI 可独立实现 | **是** |

### F-PACKAGE — 打包与 Distribution Manifest

| 要素 | 内容 |
|---|---|
| 职责 | 按目标平台组装 Distribution；先生成不含 Manifest 自身/签名的规范化 Payload Manifest 并计算摘要，再据此产生 `distribution_id`；生成并签名 Distribution Manifest（最小非敏感集 + Build Record 内部定位符）；产品签名挂钩 |
| 非职责 | 不决定签名身份体系（OD-PEP-03；第一阶段 Mock 签名并显式标注）；不发布 |
| 输入 | 构建产物、组合物、Plan、Record 定位符 |
| 输出 | Distribution（逐有效载荷哈希 + `payload_manifest_digest`）+ 签名 Manifest |
| 允许依赖 | F-MODEL；被 F-PIPELINE 调用 |
| 禁止依赖 | F-PUBLISH（打包≠发布） |
| 数据所有权 | 包布局与 Manifest 内容规则 |
| 错误语义 | Manifest 生成失败=打包失败；敏感字段进入 Manifest=打包失败（负向清单校验） |
| 最小测试 | Manifest 最小集不多不少（负向：Definition 原文/Plan/内部路径注入被拒）；Manifest `payloads`、包内有效载荷与 Record 三方路径/哈希一致；更改任一载荷必改变 `payload_manifest_digest` 与 `distribution_id` |
| AI 可独立实现 | **是** |

### F-PROVENANCE — Build Record

| 要素 | 内容 |
|---|---|
| 职责 | Record 生命周期与 Store Port：**派生开始建草稿**→各阶段累积事实（含环境 `registry_id`/`machine_id` 引用、逐产物哈希、UTC、操作者）→对 `succeeded/failed/canceled` 任一终态执行 Finalize 并持久化不可变记录；成功记录在 Manifest/产物签名事实齐备后定稿，失败/取消记录在终态事实齐备后定稿 |
| 非职责 | 不发布（归 F-PUBLISH）；不产生 Plan（归 F-RESOLVER，Record 只存） |
| 输入 | 各阶段事实追加；定稿指令 |
| 输出 | 草稿句柄；不可变定稿 Record 引用 + 整体哈希 |
| 允许依赖 | F-MODEL |
| 禁止依赖 | 其余业务模块（事实由调用方推入，Record 不反向拉取） |
| 数据所有权 | Record 结构、生命周期状态与 Store Port；发布库只绑定成功 Record，不拥有失败事实 |
| 错误语义 | 定稿后任何追加=错误；无草稿即派生=拒绝启动（"记录先于过程"）；流水线终止但 Record 仍为草稿属于系统错误并由恢复扫描显式报告 |
| 最小测试 | 成功/失败/取消三条草稿→定稿路径；定稿后追加被拒；定稿哈希稳定；缺草稿启动被拒；孤儿草稿可被发现而不被伪装成完成 |
| AI 可独立实现 | **是** |

### F-PUBLISH — 原子发布

| 要素 | 内容 |
|---|---|
| 职责 | **原子可见性**：成功 Record 持久化闭合后，Distribution 才对外可见；发布指针/事务/屏障任选实现；发布列表查询；维护正式发布键的不可覆写绑定 |
| 非职责 | 不重算内容（只发布 F-PACKAGE/F-PROVENANCE 的定稿产物）；不做分发 CDN |
| 输入 | 定稿 Record + Distribution |
| 输出 | 发布凭据（发布时刻、指针版本）；可见性状态 |
| 允许依赖 | F-MODEL、F-PACKAGE/F-PROVENANCE 的产物契约 |
| 禁止依赖 | F-PIPELINE（发布是独立显式动作） |
| 数据所有权 | 发布库可见性状态 |
| 错误语义 | 事务失败=整体不可见（无半发布）；失败/取消 Record 不可发布；同 `product_id+product_version+target+release_channel` 已绑定不同 Distribution 时拒绝覆盖；重复发布同一 Distribution 为幂等成功或明确幂等结果 |
| 最小测试 | 断点注入：Record 写失败→Distribution 不可见；发布前查询不可见；失败 Record 被拒；同版本覆盖被拒；同 Distribution 重试幂等 |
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

```mermaid
sequenceDiagram
    autonumber
    participant UI as Workbench / F-CLI
    participant API as Forge Engine API
    participant PIPE as F-PIPELINE
    participant PROV as F-PROVENANCE
    UI->>API: derive(product_id@version, targets)
    API->>PROV: 建 Build Record 草稿
    API->>PIPE: 启动流水线(草稿句柄)
    PIPE->>PIPE: F-VALIDATOR → F-RESOLVER(Plan+variant_id) → F-MATERIALIZER → 构建节点(Mock) → F-CONFORMANCE → F-PACKAGE(签名 Manifest)
    PIPE->>PROV: 各阶段事实累积
    PIPE-->>API: 流水线完成(产物引用)
    API->>PROV: Finalize Record(定稿)
    UI->>API: publish(distribution_id)   %% 显式动作
    API->>API: F-PUBLISH 原子提交(Record+Distribution)
    API-->>UI: 发布凭据(此刻起对外可见)
```

## 4. 时序：构建失败与回滚

```mermaid
sequenceDiagram
    autonumber
    participant PIPE as F-PIPELINE
    participant BN as 构建节点(Mock)
    participant PROV as F-PROVENANCE
    participant PUB as F-PUBLISH
    PIPE->>BN: 阶段6 构建
    BN-->>PIPE: 失败(错误详情)
    PIPE->>PROV: 记录失败事实(阶段/原因/日志哈希)
    PIPE->>PIPE: 短路：后续阶段不执行，进入 finalizing_failure
    PIPE->>PROV: FinalizeFailed(终态事实) → 不可变失败 Record
    Note over PROV: 失败记录同样定稿并保留全貌（内部可审计）
    Note over PUB: 从未到达发布——无需回滚可见性：<br/>失败派生对外零痕迹
    PIPE-->>PIPE: 终态 FAILED；重试=全新派生(新草稿新 Record)，无就地续跑
```

## 5. 时序：发布原子可见性

```mermaid
sequenceDiagram
    autonumber
    participant API as Forge Engine API
    participant PROV as F-PROVENANCE
    participant REL as 发布库
    participant Q as 任意查询方
    API->>PROV: Finalize Record → 整体哈希
    API->>REL: 事务开始：写入 Distribution + 定稿 Record
    Q->>REL: 查询 distribution_id
    REL-->>Q: 不可见（事务未提交）
    API->>REL: 提交（发布指针前移）
    Q->>REL: 再查询
    REL-->>Q: 可见：Distribution + Manifest（Record 定位符有效）
    Note over REL: 提交失败 ⇒ 指针不动 ⇒ 二者均不可见，无半发布状态
```

## 6. Workbench / CLI / CI 与同一 Forge API

```mermaid
flowchart LR
    WB["PEP Workbench<br/>(图形界面)"] --> API["Forge Engine API<br/>同一模型 · 同一错误语义 · 同一权限"]
    CLI["F-CLI"] --> API
    CI["CI 任务<br/>(经 F-CLI 或 PEP SDK)"] --> API
    SDK["PEP SDK"] --> API
    API --> ENG["F-* 模块 DAG"]
    style API fill:#eef,stroke:#557
```

规则：三入口零私有状态、零旁路；任何"只有某入口能做"的操作都是架构违规（禁止事项五的机械化）。

## 7. Forge Engine API 第一阶段能力面

这是应用层能力面，不是网络协议或公开 ABI。第一阶段可以是同进程 `.NET` 接口；以后改为本地服务时必须保持命令、查询、身份和错误语义，不得让 Workbench 直接依赖 F-* 实现类。

| 类别 | 最小操作 | 关键输入/输出 |
|---|---|---|
| Definition | `List/Open/Create/SaveDefinition` | 保存必须携带 `expected_digest`，成功返回新 Revision；冲突不覆盖 |
| Catalog | `List/GetPlatformRelease/Capability/Extension/Template` | 返回精确身份、版本、摘要和兼容信息 |
| Analysis | `ValidateDefinition`、`ResolveDefinition` | 完整错误清单；Plan 或稳定的 subset-minimal 冲突集 |
| Derivation | `StartDerivation`、`GetOperation`、`CancelOperation` | 立即返回 `operation_id/build_record_id`；长操作异步执行 |
| Observation | `GetOperationEvents`、`GetArtifacts`、`GetBuildRecord` | 以游标查询进度；断线重连不丢终态 |
| Release | `PreviewManifest`、`PublishDistribution`、`ListDistributions` | 发布显式触发；`idempotency_key`；返回发布键与凭据 |

所有改变状态的请求必须有 `request_id`；可重试操作还必须有 `idempotency_key`。API 返回的对象使用 F-MODEL 类型或只读 DTO，不返回文件句柄、数据库实体、WPF 类型或构建工具私有对象。

## 8. 并发、取消与进程责任

PEP 的并发模型与子产品 Runtime 的实时线程模型完全分离。PEP 只调度产品工程任务；它不生成或配置子产品内部算法线程。

| 执行域 | 责任 | 硬规则 |
|---|---|---|
| Workbench UI | 页面与用户交互 | UI 线程不得执行解析、求解、哈希、文件扫描或构建；只消费 API 快照与进度事件 |
| Forge Application | 短命令、查询、状态转换 | 不在调用线程执行外部工具；每个命令有 request/operation 身份 |
| Pipeline Scheduler | 派生 DAG | 使用有界队列和有界并行度；只并行无依赖阶段/目标；不得为每个任务创建永久线程 |
| Build Executor | 编译、测试、打包工具 | 默认子进程隔离；捕获 stdout/stderr/exit code；取消先协作终止，超时后才结束进程树 |
| Repository I/O | Definition、资产、Record、发布库 | 条件写入/临时文件+原子替换；发布键使用细粒度互斥，不能用一个全局锁串行所有查询 |

状态机至少包含 `queued/running/cancel_requested/succeeded/failed/canceled`。取消是请求而不是成功事实：只有执行器停止、阶段终态写入且 Build Record 定稿后，操作才成为 `canceled`。Workbench 关闭不得使已开始的操作被记录为成功或失去终态；第一阶段同进程形态可以明确取消并等待收口，后续服务化则允许 Workbench 重新连接 `operation_id`。

第一阶段资源预算写在 Forge 配置/运行环境，不进入 Product Definition：最大并发派生数、每类构建执行器并行数、日志/临时目录上限。具体默认数值由实现基线测试给出，本文不编造。

## 9. AI 实现波次与写集

“AI 可独立实现”表示模块边界和验收可以单独形成 Work Item，**不表示 11 个模块可以同时从空白开工**。生产实现必须按依赖波次推进：

| 波次 | 工作内容 | 解锁条件 | 可并行范围 |
|---|---|---|---|
| PEP-0 | F-MODEL、第一阶段 DTO/API、示例向量固化 | OD-PEP-01/02/06 的第一阶段取值确认 | 单一公共模型写者 |
| PEP-1 | F-CATALOG 两个 Repository Port；F-VALIDATOR；F-RESOLVER | PEP-0 合并 | 三项可分支实现，但公共类型只由 PEP-0 Owner 修改 |
| PEP-2 | F-MATERIALIZER；F-PROVENANCE | PEP-1 的只读接口稳定 | 两项可并行 |
| PEP-3 | F-PIPELINE；Mock Build Executor；F-CONFORMANCE；F-PACKAGE；F-PUBLISH | PEP-1/2 合并 | 执行器/Conformance/Package 可并行，Pipeline 最后集成 |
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
- **不静默**：无降级、无自动放宽、SKIPPED 必带原因且不聚合为 PASS；
- **不半途**：失败短路 + 成功/失败/取消 Record 均定稿 + 发布原子性 ⇒ 对客户只有“成功发布”或“不可见”，对内部则保留每次尝试的不可变终态事实。

## 11. 第一阶段实现范围

全部 11 个逻辑模块覆盖最小能力，但按 §9 波次实现，不要求 11 个程序集。两处为 Mock 并显式标注：构建节点=Mock 执行器（按 Plan 生成可启动夹具、占位能力制品和确定哈希）；签名=Mock 签名（格式真实、密钥体系待 OD-PEP-03）。资产库/发布库=仓库内目录形态（OD-PEP-02）。验收=examples/ 的 Mock Camera Viewer 闭环从 Workbench 与 F-CLI 各跑通一次，并在 PEP/Forge 停止后独立启动生成夹具。

## 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 | 首版并经独立语义收口：11 个逻辑模块规格；补齐 Definition Repository、第一阶段 API、并发/取消/子进程责任、失败 Record 定稿、Conformance Required 语义、发布不可覆写与 AI 依赖波次；第一阶段 Mock 范围 |
