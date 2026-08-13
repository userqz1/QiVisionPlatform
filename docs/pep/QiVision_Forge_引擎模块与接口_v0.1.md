# QiVision Forge 引擎模块与接口

| 项目 | 内容 |
|---|---|
| 文档 | `QiVision_Forge_引擎模块与接口_v0.1` |
| 状态 | Proposed；模块边界候选，不冻结函数签名与存储实现 |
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

规则：依赖只允许沿箭头方向；**F-MODEL 零依赖**；任何模块不依赖 Workbench/CLI；任何模块不依赖 Runtime/Studio 私有类型；Platform Protocol 不出现在任何模块（资产模型 §3.3）。

## 2. 模块规格（11 模块 × 10 要素）

### F-MODEL — 对象模型与规范化

| 要素 | 内容 |
|---|---|
| 职责 | 九对象（资产模型 §1）的内存模型、解析/序列化、**规范化与摘要计算**（canonicalize + digest；`variant_id` 的唯一计算处） |
| 非职责 | 不做 I/O、不做校验策略、不做求解、不持有存储 |
| 输入 | 文本/字节形式的对象表示 |
| 输出 | 类型化对象、规范化字节串、内容摘要 |
| 允许依赖 | 无（标准库级） |
| 禁止依赖 | 其余全部 F-\*、任何 I/O、Workbench/CLI、平台运行库 |
| 数据所有权 | 对象形状与规范化规则的唯一权威 |
| 错误语义 | 解析错误=结构化定位（文件/路径/原因）；摘要计算不可失败（输入已类型化） |
| 最小测试 | 规范化幂等；同内容异格式→同摘要；同版本异内容→异摘要；逐对象 round-trip |
| AI 可独立实现 | **是**（纯函数域，验收=测试向量） |

### F-CATALOG — 资产库访问

| 要素 | 内容 |
|---|---|
| 职责 | Platform Releases、Capability Catalog、Extensions、Templates 的存取与查询；内容寻址取物；列举与按 ID+版本解析 |
| 非职责 | 不解释 requires/excludes（归 F-RESOLVER）、不写 Distribution（归发布库） |
| 输入 | 资产查询（ID、版本、范围）；入库请求（平台 CI/产品团队） |
| 输出 | 类型化资产对象 + 内容哈希；查询结果 |
| 允许依赖 | F-MODEL |
| 禁止依赖 | F-RESOLVER 及以上；网络服务（第一阶段为文件系资产库，OD-PEP-02） |
| 数据所有权 | 资产库物理布局与索引 |
| 错误语义 | 未找到/哈希不符/损坏=显式错误码，绝不静默降级到"最近似资产" |
| 最小测试 | 入库→取回哈希一致；篡改检测；范围查询确定性排序 |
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
| 输出 | Resolved Product Plan；或**最小冲突集**（无解时） |
| 允许依赖 | F-MODEL、F-CATALOG |
| 禁止依赖 | F-PIPELINE 及以上 |
| 数据所有权 | Plan 的产生（唯一生产者） |
| 错误语义 | 无解=最小冲突集+人类可读解释，**绝不自动放宽约束** |
| 最小测试 | 同输入→同 Plan 摘要（确定性）；requires 传递；excludes 冲突报最小集；范围解析取最高满足版本且确定 |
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
| 错误语义 | 任一阶段失败→流水线 FAILED、后续阶段不执行、Record 草稿记失败事实；失败可重跑=新派生（新 Record），**无就地续跑**（第一阶段简化，开放项） |
| 最小测试 | 阶段顺序不变式；失败短路；每阶段事实入 Record；Mock 执行器全链路 |
| AI 可独立实现 | **是** |

### F-CONFORMANCE — 一致性检查

| 要素 | 内容 |
|---|---|
| 职责 | 调度三层检查：契约向量（复用 `tests/contract/**` 机制）、Extension 封套完整性/签名/兼容 + 各载荷 Owner 的专用 Conformance、按声明能力集裁剪的产品冒烟 |
| 非职责 | 不定义各载荷的 Conformance 判据（归各 Owner：C-PLUGIN/Studio/Template Schema/Service Profile） |
| 输入 | 构建产物 + Plan（能力集决定检查裁剪） |
| 输出 | 分层判定报告（逐项 PASS/FAIL/SKIPPED+原因） |
| 允许依赖 | F-MODEL；被 F-PIPELINE 调用 |
| 禁止依赖 | F-PACKAGE 及以上 |
| 数据所有权 | 检查调度矩阵（哪些能力触发哪些检查） |
| 错误语义 | 任一 FAIL→不得进入打包；SKIPPED 必须带原因（如"载荷 Owner 契约缺口 OD-PEP-05"），**SKIPPED 不聚合为 PASS** |
| 最小测试 | 能力集→检查集映射确定；FAIL 阻断；SKIPPED 原因必填；第一阶段 Mock 检查器可插拔 |
| AI 可独立实现 | **是** |

### F-PACKAGE — 打包与 Distribution Manifest

| 要素 | 内容 |
|---|---|
| 职责 | 按目标平台组装 Distribution；生成并签名 Distribution Manifest（最小非敏感集 + Build Record 内部定位符）；产品签名挂钩 |
| 非职责 | 不决定签名身份体系（OD-PEP-03；第一阶段 Mock 签名并显式标注）；不发布 |
| 输入 | 构建产物、组合物、Plan、Record 定位符 |
| 输出 | Distribution（逐产物哈希）+ 签名 Manifest |
| 允许依赖 | F-MODEL；被 F-PIPELINE 调用 |
| 禁止依赖 | F-PUBLISH（打包≠发布） |
| 数据所有权 | 包布局与 Manifest 内容规则 |
| 错误语义 | Manifest 生成失败=打包失败；敏感字段进入 Manifest=打包失败（负向清单校验） |
| 最小测试 | Manifest 最小集不多不少（负向：Definition 原文/Plan/内部路径注入被拒）；包内产物哈希与 Record 一致 |
| AI 可独立实现 | **是** |

### F-PROVENANCE — Build Record

| 要素 | 内容 |
|---|---|
| 职责 | Record 生命周期：**派生开始建草稿**→各阶段累积事实（含环境 `registry_id`/`machine_id` 引用、逐产物哈希、UTC、操作者）→**签名后定稿**（不可变）；定稿哈希 |
| 非职责 | 不发布（归 F-PUBLISH）；不产生 Plan（归 F-RESOLVER，Record 只存） |
| 输入 | 各阶段事实追加；定稿指令 |
| 输出 | 草稿句柄；定稿 Record + 整体哈希 |
| 允许依赖 | F-MODEL |
| 禁止依赖 | 其余业务模块（事实由调用方推入，Record 不反向拉取） |
| 数据所有权 | Record 结构与生命周期状态 |
| 错误语义 | 定稿后任何追加=错误；无草稿即派生=拒绝启动（"记录先于过程"） |
| 最小测试 | 草稿→定稿→追加被拒；定稿哈希稳定；缺草稿启动被拒 |
| AI 可独立实现 | **是** |

### F-PUBLISH — 原子发布

| 要素 | 内容 |
|---|---|
| 职责 | **原子可见性**：Record 持久化闭合后，Distribution 才对外可见；发布指针/事务/屏障任选实现；发布列表查询 |
| 非职责 | 不重算内容（只发布 F-PACKAGE/F-PROVENANCE 的定稿产物）；不做分发 CDN |
| 输入 | 定稿 Record + Distribution |
| 输出 | 发布凭据（发布时刻、指针版本）；可见性状态 |
| 允许依赖 | F-MODEL、F-PACKAGE/F-PROVENANCE 的产物契约 |
| 禁止依赖 | F-PIPELINE（发布是独立显式动作） |
| 数据所有权 | 发布库可见性状态 |
| 错误语义 | 事务失败=整体不可见（无半发布）；重复发布同 distribution_id=幂等拒绝 |
| 最小测试 | 断点注入：Record 写失败→Distribution 不可见；发布前查询不可见；幂等 |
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
    PIPE->>PIPE: 短路：后续阶段不执行，流水线 FAILED
    Note over PROV: Record 草稿保留失败全貌（可审计）
    Note over PUB: 从未到达发布——无需回滚可见性：<br/>失败派生对外零痕迹
    PIPE-->>PIPE: 重试=全新派生(新草稿新 Record)，无就地续跑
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

## 7. 错误语义总则

- 所有错误结构化：`{module, rule_id, location, message, evidence}`；
- **不静默**：无降级、无自动放宽、SKIPPED 必带原因且不聚合为 PASS；
- **不半途**：失败短路 + Record 留痕 + 发布原子性 ⇒ 系统只有"成功发布"与"对外无痕的失败"两种终态。

## 8. 第一阶段实现范围

全部 11 模块都实现，但两处为 Mock 并显式标注：构建节点=Mock 执行器（按 Plan 产出占位产物+确定哈希）；签名=Mock 签名（格式真实、密钥体系待 OD-PEP-03）。资产库/发布库=仓库内目录形态（OD-PEP-02）。验收=examples/ 的 Mock Camera Viewer 闭环从 Workbench 与 F-CLI 各跑通一次。

## 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 | 首版：11 模块 × 10 要素规格；依赖 DAG；四时序图 + 单一 API 关系图；错误语义总则；第一阶段 Mock 范围 |
