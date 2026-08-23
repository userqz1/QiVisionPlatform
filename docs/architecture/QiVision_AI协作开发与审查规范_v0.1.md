# QiVision AI 协作开发与审查规范

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.1 |
| 状态 | 开工准备基线 |
| 日期 | 2026-08-23 |
| 适用范围 | QiVisionPlatform 的设计、实现、测试、审查与集成 |
| 上游文档 | [总体架构设计 v0.4](./QiVision通用视觉平台_总体架构设计_v0.4.md) · [模块边界与依赖规则](./QiVision_模块边界与依赖规则_v0.1.md) |
| 外部依据 | [OpenAI GPT-5.6 模型指南](https://developers.openai.com/api/docs/guides/latest-model) · [GPT-5.6 Sol](https://developers.openai.com/api/docs/models/gpt-5.6-sol) |

---

## 1. 目标与原则

本规范的目标不是“让更多 Agent 同时工作”，而是让多个 Agent 在不破坏长期契约的情况下产生可验证、可审查、可回退的工程成果。

核心原则：

1. **契约先于并行**：公共语义未冻结时，只并行调研，不并行实现消费者。
2. **一个任务一个 Builder**：同一写集不安排多个 Agent 竞争修改。
3. **实现与审查分离**：Reviewer 使用干净上下文，第一轮不替实现者重写。
4. **证据先于叙述**：构建、测试、基准、Diff 和契约条款是完成证据。
5. **Agent 不拥有产品决策**：AI 可以提出和审查方案，人类批准不可逆契约、发布和外部承诺。
6. **上下文按需装载**：大上下文不是把全部资料一次塞入任务的理由。
7. **主干架构不承载临时管理信息**：执行负责人、计划日期、重试过程进入工作项和项目系统；契约批准人、批准时间、源版本哈希属于长期Decision Record，不在此排除范围内。

---

## 2. 权限与最终责任

| 事项 | AI 可执行 | 必须由人类批准 |
|---|---|---|
| 读取、分析、生成候选方案 | 是 | 否 |
| 已批准模块内实现与非破坏性测试 | 是 | 否 |
| 修复审查确认的问题 | 是 | 否 |
| 修改草案契约并提交评审 | 是 | 批准冻结前必须 |
| 冻结/升 Major、承诺兼容周期 | 提建议 | **是** |
| 新增商业依赖或许可证义务 | 调研 | **是** |
| 外部发布、签名、部署生产环境 | 准备材料 | **是** |
| 删除不可恢复资料、密钥和供应链变更 | 不得自行决定 | **是** |

Agent 的“PASS”代表满足当前任务和证据门，不代替产品负责人对商业、发布和安全责任的批准。

---

## 3. 标准角色

### 3.1 Orchestrator（主 Agent）

负责：

- 把 Gate 转换为任务依赖 DAG；
- 为每项任务选择唯一 Builder、Reviewer 和写集；
- 只向 Agent 提供相关契约和上下文包；
- 管理共享文件、集成顺序和停止条件；
- 汇总证据，不替失败任务宣布完成。

Orchestrator 不应长期兼任所有模块 Builder，否则会重新形成一个巨大上下文和隐藏耦合中心。

### 3.2 Builder

负责在任务包授权范围内实现、测试和提交证据。Builder 不得：

- 为通过测试而私自修改契约；
- 修改未列入写集的公共文件；
- 用 Mock 掩盖任务要求的真实边界；
- 把未运行的测试描述成已通过；
- 把“代码已写”当成“任务完成”。

### 3.3 Reviewer

负责验证契约、故障模式、兼容、并发、资源和测试充分性。Reviewer 第一轮保持只读，只返回可定位问题。它不能因风格偏好阻塞任务，也不能仅复述 Diff。

### 3.4 Integrator

负责 P-002 Bootstrap、组合根、跨模块集成测试、版本矩阵和 Gate 证据。从仓库建立之日起，根 CMake、.NET solution/workspace、CI 入口和共享构建/版本清单由 Integrator 唯一写入；模块 Builder 通过明确的集成请求提交依赖需求，不直接修改这些文件。

Integrator 不拥有模块内部设计；集成失败优先返回责任模块，而不是在组合层打补丁。其独占的是组合与受保护入口的写权限，不是绕过契约修改所有代码的权限。

### 3.5 Human Contract Owner

负责批准长期契约、公共兼容承诺、架构例外、商业依赖与版本发布。一个人可以承担多个契约的最终批准，但每项批准必须明确记录。

### 3.6 Contract Editor

Contract Editor 是某一份契约或某一评审批次的唯一规范写者，可以由 AI 或人类承担。它接收只读分析者的方案、证据和已授权范围，消解重复表述并生成候选规范；不得把编辑便利当作架构决定。

Contract Editor 的输出永远是**待批准草案**。即使 Editor 是 Human Contract Owner 本人，草案也必须经过独立 Review Report，并通过绑定源版本/哈希的 Decision Record 才能生效；编辑行为本身不等于批准。Contract Editor 不得担任同一批次的独立 Reviewer。

---

## 4. Duo Agent 标准模式

QiVision 的默认双 Agent 组合是 **Builder + Independent Reviewer**，不是两个 Builder 同时写一个模块。

```plantuml
@startuml
' UML 2.0 sequence diagram
title 4. Duo Agent 标准模式
hide footbox
skinparam shadowing false
participant "Orchestrator" as O
participant "Builder" as B
participant "CI/Test" as C
participant "Reviewer" as R
participant "Human Gate" as H
O->>B: 契约快照 + 工作项 + 写集
B->>C: 实现并执行验证
C-->>B: 日志/报告
B->>R: Diff + Evidence Pack
R-->>B: PASS 或带证据的 BLOCK
B->>C: 修复并回归
C-->>R: 新证据
R-->>O: 最终审查结果
O->>H: Gate 证据（仅长期契约/发布）
@enduml
```

### 4.1 何时允许“双方案”

仅对以下不可逆或高不确定事项，允许两个 Agent 独立提出方案：

- Data Contract/Protocol/Plugin ABI 的关键语义；
- WPF 3D 宿主路线；
- 跨进程 Buffer 和崩溃隔离；
- 兼容迁移策略；
- 安全边界。

两个方案 Agent 均为只读分析者，不同时编辑规范。第三个 Judge/Contract Reviewer 综合证据，最后由人类冻结。这个过程是限时设计竞赛，不是日常编码方式。

---

## 5. 任务依赖与并行规则

### 5.1 可以并行

- 已冻结契约的不同消费者；
- 不同目录且无公共文件写冲突的模块；
- 实现与独立测试数据/故障注入工具；
- Windows 与 Linux 的同一公开行为验证；
- 只读调研和候选方案比较。

### 5.2 禁止并行

- 同一契约的多个写者；
- Contract、ABI 和 Protocol Payload 在语义未定时各自猜测；
- 两个 Agent 同时修改根构建文件、公共 IDL 或相同测试夹具；
- 上游任务尚未冻结，消费者 Agent 却按草稿大规模实现；
- Builder 和 Reviewer 在共享上下文中共同“证明自己是对的”。

### 5.3 任务大小

理想工作项应满足：

- 一个主目标；
- 一个主要模块；
- 预计数天到两周内形成可运行证据；
- 主要写集不超过一个模块加对应测试；
- Reviewer 可在一次完整上下文中审完；
- 失败后可以回退，不留下半冻结公共接口。

若任务标题含有多个“以及/同时/顺便”，通常需要继续拆分。

---

## 6. Agent Context Pack

每个 Agent 只接收完成任务所需的上下文：

```text
1. 任务目标与非目标
2. 适用的契约版本和具体条款 ID
3. 目标模块 MODULE.md
4. 允许/禁止依赖
5. 允许写入的文件或目录
6. 构建、测试与基准命令
7. 验收条件和停止条件
8. 相关已有代码/测试/Golden Data
9. 必须返回的 Evidence Pack 格式
```

默认不提供：全部行业调研、无关阶段设计、其他模块内部实现、历史讨论全文。需要新增上下文时，由 Agent 说明它与验收条件的关系。

OpenAI 当前模型指南建议使用更精炼、去重的提示，只暴露任务相关工具，并在代表性任务上验证效果；QiVision 采用同样原则，但以本平台 Eval 结果为最终依据。

---

## 7. 仓库与写集隔离

- 每个 Builder 使用独立分支或 worktree；不在同一工作目录并发修改。
- 工作项列出 `write_set`、`read_only`、`protected` 三类范围。
- 默认受保护：`contracts/**`、公共头/IDL/Schema、根构建文件、版本清单、打包签名和 Golden 基线。
- 需要修改受保护文件时，拆成独立任务并先完成影响分析。
- 根构建文件、.NET solution/workspace、CI入口和共享构建/版本清单自P-002起由Integrator连续拥有；Bootstrap之后不存在默认移交。模块工作项只能提出带依赖理由和验证命令的集成请求，由Integrator按DAG处理。
- Agent 开始前记录工作区状态；发现用户或其他 Agent 的未提交变化，不得覆盖。
- 禁止使用破坏性 reset/checkout 清理未知改动。

即使工具能够同时写同一工作区，也不得把“技术上可并发”理解为“工程上可合并”。

---

## 8. 工作项的完成证据

Builder 必须提交 Evidence Pack：

| 字段 | 必需内容 |
|---|---|
| Scope | 实际完成与未完成范围 |
| Contract | 遵守的版本和条款 ID |
| Changes | 修改文件和公共行为变化 |
| Commands | 实际执行的构建、测试、分析命令 |
| Results | 成功/失败/跳过及原始报告位置 |
| Tests | 新增测试与覆盖的故障模式 |
| Performance | 有预算时给基线、变化、环境 |
| Compatibility | 对协议、Schema、ABI、旧样本的影响 |
| Assumptions | 尚未验证的假设，不能为空时不得隐藏 |
| Risks | 已知风险和回退方式 |

截图、口头描述和“看起来正常”不能替代自动化结果；测试因环境不能运行时必须明确标为 `NOT VERIFIED`。

---

## 9. 分层审查门

| Gate | 执行者 | 内容 | 默认结果 |
|---|---|---|---|
| L0 自动检查 | CI | 编译、单测、静态分析、依赖规则；格式仅作防损坏检查 | 实质失败 BLOCK；纯格式问题非阻塞 |
| L1 Builder 自检 | Builder | 任务清单、Diff、错误路径、Evidence Pack | 未完成不得送审 |
| L2 模块审查 | Sol High Reviewer | 正确性、模块边界、测试、维护性 | PASS/BLOCK |
| L3 契约/系统审查 | Sol XHigh Reviewer | ABI、Protocol、并发、内存、版本、安全、跨平台 | PASS/BLOCK |
| L4 人类 Gate | Contract Owner/产品负责人 | 冻结、Major、商业依赖、发布承诺 | APPROVE/REJECT |

普通模块变更通常止于 L2；触及受保护边界必须进入 L3；L4 不应成为每次小修改的形式审批。

### 9.1 差异分级快速审查（Fast Review）

快速审查的目标是**继承已经成立的证据，只审新增风险**，不是降低正确性标准。一次 `PASS` 只绑定精确的已审提交、审查范围和契约快照；后续候选若以该提交为直接或可证明等价的基线，可以按下表确定最小审查层级。

| 等级 | 适用变化 | 必需检查 | 允许的结论 |
|---|---|---|---|
| `F0 · 自动复核` | 生成证据、截图、状态索引或机械防损坏修订；不改变规范正文、生产代码或机器输入 | 写集、解析、链接/编码、生成器与基线内容对账 | 自动门通过即可；不得宣称架构语义已重新审查 |
| `F1 · 有限差异复审` | 已审基线上的单一 Finding 修复、局部非公共实现、测试补强，或有守恒证据的纯表达迁移 | 只读审候选差异、Finding 复现路径、直接调用者、相关回归和保护面零变化 | `PASS/BLOCK` 只覆盖该精确差异；继承基线其余 PASS |
| `F2 · 模块完整审查` | 新模块、未审生产行为、跨多个私有模块的协作变化、缺少可继承基线 | 模块全文、直接依赖、适用契约、错误路径和模块 Conformance | 模块级 `PASS/BLOCK` |
| `F3 · 契约/系统审查` | 公共 DTO/Port/API、Schema/IDL/ABI、身份/规范化、状态机、并发/租约/outbox、持久化原子性、签名/授权、安全、发布可见性、跨平台边界、Decision Record 或阶段解锁 | L3 系统审查；适用时再进入 L4 Human Approval | 系统级 `PASS/BLOCK`；Reviewer 不得代替人类批准 |

#### 9.1.1 F1 准入条件

有限复审必须同时满足：

1. 明确给出 `reviewed_base`、`candidate_head` 和精确差异范围；
2. 基线已经有可恢复的 Reviewer PASS 或人类批准记录；
3. 差异只关闭列出的 Finding 或完成列出的局部目标，不夹带新功能；
4. 受保护文件和非目标文件保持逐字节不变，或其变化属于同一修复不可分割的机器投影；
5. 原复现路径必须由旧代码失败、新代码通过的回归测试锁定；
6. 相关模块测试与直接受影响回归通过；未运行的检查标记 `NOT_VERIFIED`；
7. 不触发 F3 任一升级条件。

任一条件不满足即升级 F2/F3，不得靠 Reviewer 主观声明“改动很小”留在快速通道。

#### 9.1.2 审查继承与停止重复审核

- F1 Reviewer 只审 `reviewed_base..candidate_head`、原 Finding、直接调用者和相关回归；不得重新审查基线已通过且 blob 未变化的文件；
- 合并提交的树与已审分支尖端逐字节一致时，只做合并身份、双亲、冲突、保护面和回归核实，不重新做模块语义审查；
- P2、风格、排版、标题顺序、截图美观和 Evidence 包装不得触发 Builder/Reviewer 循环；自动修复或进入 backlog；
- 修复引入新的公共语义、扩大写集、改变依赖方向或使旧 Golden 变化时，原有限复审资格立即失效；
- 同一根因连续两次修复后仍 BLOCK，按停止条件升级 Owner 裁定，不开启无限审查回合。

#### 9.1.3 最小交接封套

每次快速审查只需要下面八项，禁止重复粘贴整份项目历史：

```text
reviewed_base: <commit>
candidate_head: <commit>
diff_scope: <base..head + file count>
finding_or_goal: <IDs / one sentence>
semantic_change: none | additive | corrective
protected_surface: unchanged | exact listed projection changes
tests: <new sensitive regression + affected suites>
unverified: <none or explicit list>
```

`tools/governance/Test-ReviewFastPath.ps1` 只提供保守的路径风险分类，不产生 PASS。脚本判断与实际语义冲突时只能向更高等级升级，不能向下降级。

---

## 10. 模型与推理强度路由

| 任务 | 建议配置 | 说明 |
|---|---|---|
| 机械性修改、生成样例、局部测试 | Terra Medium/High 或等效经济模型 | 依赖明确、自动验收强 |
| 普通模块实现 | Terra High 或 Sol Medium/High | 以测试结果决定，不按名气决定 |
| 普通代码审查 | **GPT-5.6 Sol High** | 默认 Reviewer 基线 |
| Data Contract、数据模型/持久化、Protocol、Plugin ABI | **GPT-5.6 Sol XHigh** | 破坏性成本高，需要跨文档推理 |
| 并发、内存生命周期、崩溃隔离、安全 | **GPT-5.6 Sol XHigh** | 故障隐蔽、跨层影响大 |
| 发布前系统审查 | XHigh；必要时对比 Max/Pro | 仅当 Eval 证明增益值得延迟和成本 |

规则：

- High 是日常高质量审查默认值，XHigh 用于高风险边界，不默认覆盖全部任务。
- 不能用更高推理强度补偿含糊需求、缺失测试和冲突契约。
- Max/Pro 不是荣誉等级。必须在同一代表性任务集上与 XHigh 比较发现率、误报、完整性、延迟和成本。
- 模型版本升级后重新运行 Review Eval，不因模型名称变化自动降低 Gate。

OpenAI 官方说明 GPT-5.6 支持 `high`、`xhigh`、`max` 等推理强度，建议只有在测得质量增益时使用 High/XHigh，并为最困难质量优先任务保留 Max；多 Agent 更适合能清楚拆成独立工作流的任务。本规范将这些建议具体化为 QiVision 的风险路由。

---

## 11. Reviewer 输出契约

Reviewer 必须使用以下结构：

```text
Verdict: PASS | BLOCK | NOT_REVIEWABLE
Reviewed scope:
Contract versions:

Findings:
- ID: RV-001
  Severity: P0 | P1 | P2
  Contract/requirement:
  Evidence: file:line + observable behavior
  Impact:
  Required correction:
  Required regression test:

Missing evidence:
Compatibility assessment:
Concurrency/memory assessment:
Unverified assumptions:
Non-blocking notes:
```

严重度：

- **P0**：数据损坏、安全风险、不可恢复、生产进程系统性退出或契约根本错误；
- **P1**：功能错误、兼容破坏、竞态、资源泄漏、关键测试缺失；
- **P2**：局部可维护性或诊断问题，不立即导致错误；登记待办但默认不阻塞合并。

纯风格、排版、链接展示、命名、Base64/编码形式、哈希清单和 Evidence 包装默认不列 Finding。只有它们已经造成数据损坏、必需机器输入不可解析、构建/测试中断、安全风险或不可恢复审计源时，才按实际影响定级。没有条款与可观察行为证据的问题不得 BLOCK；自动检查的 `BLOCK/NOT_VERIFIED` 也不自动等同于 Reviewer 的产品语义 Verdict。

---

## 12. QiVision Review Eval

在扩大 AI 审查前，建立固定的带种子缺陷样本集。至少覆盖：

1. Buffer 释放/复用后的旧引用；
2. C ABI 结构大小或对齐破坏；
3. 图像坐标半像素偏差；
4. fast-math 破坏 NaN；
5. 单调时间跨时钟域误比较；
6. 多输入融合丢失 lineage；
7. Protocol Minor 能力未协商；
8. 取消与完成同时发生的竞态；
9. 第三方插件异常穿过 ABI 或带崩 Host；
10. Linux 大小写、路径、动态库差异；
11. DepthMap 与图像错误假设同分辨率；
12. float64 标定数据静默降为 float32。
13. Preview慢消费者通过生产Buffer租约反压Workflow；
14. RunRecord保存不可解析DataRef却未标记not-retained；
15. Artifact临时写入/Manifest失败后仍返回成功引用；
16. `on-ng`录制在终态后访问已复用的Buffer；
17. 不同stream用sequence_id相等错误配对；
18. 隔离消费者心跳超时后仍存活，Host却推进generation复用内存；
19. Result Sink先等待RunRecord/Artifact落盘再向PLC输出；
20. `artifact_id`派生包含created_time或物理chunk布局，导致相同身份无法稳定去重；
21. 跨平台浮点结果使用未登记的全局epsilon或逐位相等；
22. PLC命令只因Socket写成功就记录为物理动作已完成；
23. Actuation可能已生效且Required Recording失败，却只留下普通`run_state=failed`；
24. 发送后确认丢失时无幂等/回查依据仍自动重发。

每次模型/提示/审查模板发生重要变化时，记录：

- 缺陷发现率和 P0/P1 漏报率；
- 误报率；
- 是否引用正确契约和代码证据；
- 审查耗时、token 和成本；
- 修复建议能否转化为回归测试。

High 与 XHigh 的选择以这组 Eval 为依据。覆盖率不是唯一质量指标；种子缺陷发现和契约一致性更加重要。

---

## 13. 前沿工程实践在 QiVision 的落地

### 13.1 Executable Contract

Markdown 解释，Schema/IDL/公共头表达，Conformance Test 判定。三者不一致时先 BLOCK，不让 Agent 自选一个解释。

### 13.2 Architecture Fitness Functions

把“Studio 不加载厂商 DLL”“Runtime Core 不依赖 WPF”“插件不引用私有头”等原则做成 CI 检查，避免每次依赖人工/模型记忆。

### 13.3 Clean-room Consumer

Plugin SDK、Platform SDK 和部署包必须由拿不到私有源码的测试工程使用。内部实现能编译，不代表公共契约可用。

### 13.4 Deterministic Replay 与 Golden Data

保存输入、项目包、版本、随机种子、输出摘要、ComparisonProfile和 RunRecord。Agent 修复调度或序列化时必须证明结构仍严格等价，数值字段按该证据集登记的Profile等价；不得事后放宽容差使测试通过。

### 13.5 Property/Fuzz/Mutation Testing

对 Schema、Protocol、图结构、取消状态机、Buffer 生命周期采用性质测试与模糊测试；对审查流程使用种子缺陷或 mutation 验证“测试真的会失败”。

### 13.6 Failure Injection

主动注入断线、超时、插件崩溃、磁盘满、共享内存失效、时钟质量下降。通用工业平台的价值在故障路径，不只在正常 Demo。

---

## 14. 停止和升级条件

Agent 必须停止当前实现并报告，而不是自行扩大范围：

- 两份权威文档给出冲突语义；
- 验收需要修改未授权的长期契约；
- 必须新增外部商业依赖或改变许可证义务；
- 发现可能的数据损坏、安全或不可恢复操作；
- 写集与其他活动任务重叠；
- 目标平台/构建命令不存在，无法提供真实验证；
- 同一 Finding ID 或可证明为同一根因的问题，在 Reviewer 第 1 轮给出 `BLOCK`、Builder 完成一次修复后，第 2 轮仍为 `BLOCK`。

命中最后一条时，禁止第 3 次自动修复：Builder 停止写入并把两轮 Review Report、Diff、测试证据和未解决根因交给 Orchestrator。Reviewer 必须沿用 Finding ID 或明确记录根因映射；换标题、拆分 Finding 或更换 Reviewer 不会重置轮次。

Orchestrator 只能做两类处置：若是任务包/证据/局部实现问题，重写工作项和验收条件后显式授权新一轮；若涉及契约歧义、设计分歧、受保护边界或范围扩张，升级给 Human Contract Owner/架构 Owner 决定。升级是正常治理路径，不记为 Builder 失败。

报告必须包含已确认事实、阻塞点、最小决策选项和各自影响，不只说“需要更多信息”。

---

## 15. 文档与过程数据的存放

| 内容 | 位置 | 是否长期 |
|---|---|---|
| 总体架构、契约、模块边界 | `docs/architecture`、`docs/contracts`、`docs/modules` | 是 |
| ADR/RFC | `docs/adr` | 是 |
| 契约/架构Decision Record | `decisions/DR-*.md` | 是、追加不改写 |
| Gate 定义和最终证据索引 | `docs/gates` | 是 |
| 工作项、负责人、日期、当前状态 | 项目系统或 `docs/work-items` | 否/归档 |
| Builder/Reviewer 原始长日志 | CI Artifact/任务附件 | 否 |
| 可复现测试、Golden Data、Benchmark | `tests/**` 或制品仓库 | 是 |

长期主干只引用结论和证据位置，不复制 Agent 的完整对话与思维过程。

### 15.1 Decision Record与Review Report分离

Review Report回答“Reviewer认为证据是否足够”，Decision Record回答“人类是否批准并让决定生效”。二者不得合并为同一个`PASS`：

- 使用`templates/QiVision_DECISION_RECORD_TEMPLATE.md`记录契约/架构批准；
- 每项结果绑定源文档版本与SHA-256/commit，并引用可恢复的不可变源快照、对应Review Report和Evidence；当前无Git时快照保存到`decisions/snapshots/<sha256>/`；
- AI只能生成待签草稿；Human Contract Owner明确批准后才能登记`APPROVED`；
- 规格中的勾选框只链接Decision Record，不作为唯一审计事实；
- 撤销、条件变化和替代使用新记录，不覆盖旧记录。

---

## 16. 采用门槛

开始第一个生产代码工作项前，必须具备：

- 根 `AGENTS.md`；
- 至少一个模块 `MODULE.md`；
- 一个完整工作项；
- 一个 Reviewer 报告模板；
- 自动构建和最小测试入口；
- 写集隔离方式；
- Data Contract 评审快照；
- 数据管理DM-1~DM-16评审快照与GC开放设计OD-1状态；
- Gate A 的依赖 DAG 和集成责任人；
- 至少一组 Review Eval 种子样本或明确的建立任务。

这些条件是“AI 可以受控开工”的门，不要求开工前写完阶段 B～D 的所有模块文档。

---

## 变更记录

| 版本 | 主要变更 |
|---|---|
| v0.1 | 定义 AI/人类权限、Orchestrator/Builder/Reviewer/Integrator 角色、Duo Agent 模式、写集隔离、Evidence Pack、分层审查门、GPT-5.6 Sol High/XHigh 路由、Review Eval 与停止条件 |
| v0.1 数据管理修订 | 数据模型/持久化纳入Sol XHigh和开工快照；Review Eval新增Preview反压、悬空DataRef、虚假Artifact成功、延迟on-ng录制与跨stream错误配对种子 |
| v0.1 数据管理审查补充 | 接入DC-14/DM-16；Review Eval增加跨进程Lease超时误回收、Actuation等待磁盘、ExternalEffect确认等级/Evidence Gap/盲目重发、Artifact身份不稳定和未登记浮点容差种子 |
| v0.1 AI并行治理修订 | 明确Contract Editor可由人或AI承担但只产出待批准草案；P-002起根构建由Integrator持续独占；同一根因两轮BLOCK后禁止第三次自动试错并升级 |
| v0.1 快速审查修订 | 增加 F0～F3 风险分级、精确基线审查继承、Finding-only 有限复审、byte-identical merge 快速核实、最小交接封套与自动升级条件；禁止重复审查未变化 blob |
