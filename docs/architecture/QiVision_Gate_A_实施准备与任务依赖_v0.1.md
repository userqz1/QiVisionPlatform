# QiVision Gate A 实施准备与任务依赖

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.1 |
| 状态 | **准备计划，不代表已开始实现** |
| 日期 | 2026-08-12 |
| Gate 目标 | 可执行架构骨架：Replay → Mock → Sink + Studio/Debug Runtime + RunRecord/最小Artifact/Recording Staging + 隔离Preview + 基线证据 |
| 上游文档 | [总体架构设计 v0.4 §18](./QiVision通用视觉平台_总体架构设计_v0.4.md) |
| 工程规则 | [模块边界与依赖规则](./QiVision_模块边界与依赖规则_v0.1.md) · [AI 协作开发与审查规范](./QiVision_AI协作开发与审查规范_v0.1.md) |
| 3D 验证规格 | [3D Viewer 架构与验证方案](./QiVision_3D_Viewer架构与验证方案_v0.1.md) |
| 数据管理规格 | [数据模型与数据管理架构](./QiVision_数据模型与数据管理架构_v0.1.md) |

---

## 1. 本文件的作用

总体架构定义 Gate A 的产品级完成结果；本文件定义开工条件、任务依赖、写集归属、集成顺序和证据清单。负责人和日期在真正启动 Gate A 时进入任务系统，不在本准备稿中假设。

Gate A 不是一次性 MVP。除明确标记为 Spike 的 3D 宿主实验外，所有实现都必须位于长期模块边界内，并能被后续 Gate B～D 增量扩展。

---

## 2. Gate A 入口条件

Gate A生产开工采用“**基础治理门 + 按工作项依赖准入**”。G-01/G-02保护所有A-2xx的仓库与协作治理；局部门只约束实际消费对应契约、环境、数据或架构边界的工作项。G-03用于校准Reviewer路由并约束Gate A退出，不作为A-2xx编写、构建和测试的统一前置。任何局部准入都不改变已批准DC/DM/Workflow/Project/Protocol语义，也不降低第10节Gate A退出强度。

状态只有三种：`READY`表示G-01/G-02和本项全部适用的局部门均已有可恢复证据，且直接依赖已达到可消费状态；`BLOCKED`表示至少一项适用条件未关闭；`NOT_APPLICABLE`表示该入口不属于本项依赖，不能被用作阻塞理由。状态必须在Work Item中逐项登记并由独立Reviewer复核；不得用“整体大致就绪”替代可判定证据。G-03单独记录为审查校准状态，不参与A-2xx开工状态聚合。

### 2.1 全局治理门

| 全局门 | 来源入口 | 当前要求 | 对A-2xx的作用 |
|---|---:|---|---|
| G-01 仓库与Bootstrap | #4 | 代码仓库、根`AGENTS.md`、CMake preset、.NET solution和CI骨架已有可恢复证据 | 所有A-2xx必须满足；证据见[P-002 Bootstrap](../gates/P-002/P-002_BOOTSTRAP_EVIDENCE.md) |
| G-02 治理机制 | #5（机制部分） | 独立分支/worktree、唯一Builder、Reviewer默认只读、写集和治理器机制已经建立 | 所有A-2xx必须服从；具体任务角色、写集和Evidence属于该任务的局部门 |
| G-03 Review Eval | #12 | 首批种子缺陷和至少一次干净Reviewer dry-run形成可恢复证据，用于校准Sol High/XHigh | 不阻塞A-2xx编写、构建和测试；Gate A退出前必须关闭。未关闭时不得把未经校准的AI Reviewer结论冒充发布级质量证明 |

### 2.2 工作项局部门

| 入口 | 局部依赖规则 | 不适用时的处理 |
|---:|---|---|
| #1 Data Contract | 仅阻塞直接编码、转换或验证C-DATA语义的消费者；必须引用已批准DC快照，机器投影还须由A-101提供 | 不消费C-DATA语义的工作项记`NOT_APPLICABLE` |
| #2 数据管理DM-1～DM-16 | 仅阻塞Buffer生命周期、资源池、Workflow交付、Preview隔离、RunRecord、Artifact或Recording消费者；OD-1开放不授权生产自动删除 | 不消费上述语义的工作项记`NOT_APPLICABLE` |
| #3 Workflow / Project / Protocol Gate A范围 | 按三份已批准范围分别绑定实际消费者，不把三份契约捆成一个无差别门 | 未消费的契约分项记`NOT_APPLICABLE` |
| #5 任务实例 | 启动的Work Item必须登记唯一Builder、独立Reviewer、精确写集和Evidence路径 | 对其他Work Item的角色登记记`NOT_APPLICABLE` |
| #6 MODULE / Work Item | 本项必须有可审查`MODULE.md`或明确挂靠已有模块，并有完整Work Item | 不得借用其他模块或其他分支候选关闭本项条件 |
| #7 目标环境 | 本项声明的平台必须登记并实际验证；Windows-only项不等待Linux，跨平台Runtime项必须有Windows x64与Linux x64证据 | 未声明的平台记`NOT_APPLICABLE`，不得外推支持事实 |
| #8 Replay数据 | 仅阻塞消费标准Replay输入、摘要、许可或内容哈希的A-208及其下游集成消费者 | 不读取该Registry的工作项记`NOT_APPLICABLE` |
| #9 性能目标机 | 只阻塞A-302及任何明确作出性能承诺的Work Item | A-201～A-212若不作性能承诺均记`NOT_APPLICABLE`；不得用未测硬件事实替代基线 |
| #10 3D数据/目标机 | 只阻塞A-303/D8-B | A-201～A-212均记`NOT_APPLICABLE`；不得用合成或开发机事实冒充目标机证据 |
| #11 D8-A | 仅阻塞A-211中涉及Viewer/Preview边界的部分及A-303/D8-B | 其他A-2xx记`NOT_APPLICABLE` |

#1、#2及#3对应的批准事实保持不变：Data Contract DC-1～DC-14已由[DR-DC-S-001](./decisions/DR-DC-S-001.md)与[DR-DC-T-001](./decisions/DR-DC-T-001.md)批准；DM-1～DM-16已由[DR-DM-L-001](./decisions/DR-DM-L-001.md)、[DR-DM-E-001](./decisions/DR-DM-E-001.md)与[DR-DM-S-001](./decisions/DR-DM-S-001.md)批准；Workflow、Project/Recipe、Platform Protocol Gate A范围已由[DR-WORKFLOW-GATEA-001](./decisions/DR-WORKFLOW-GATEA-001.md)、[DR-PROJECT-GATEA-001](./decisions/DR-PROJECT-GATEA-001.md)、[DR-PROTOCOL-GATEA-001](./decisions/DR-PROTOCOL-GATEA-001.md)批准。这些有限范围批准不等于三份完整契约v1.0发布。

本节是**A-2xx生产代码实现入口**，不是P波次、A-1xx契约工作或获准隔离Spike的入口。未满足局部门时，只阻塞实际依赖它的工作项；G-01/G-02未满足时不得启动A-2xx实现，G-03未满足不阻塞实现但必须在Gate A退出前关闭。范围内条款一旦被生产代码消费，仍必须按长期契约变更规则治理。

### 2.3 契约分批评审顺序

不得把30项DC/DM决策和后续产品决策一次性打包批准。推荐按语义耦合分五个正式批次，每批产生独立Decision Record：

| 批次 | 决策 | 为什么这样分 |
|---|---|---|
| DC-S 空间/数值基础 | DC-1~DC-8、DC-11~DC-12 | **已批准：[DR-DC-S-001](./decisions/DR-DC-S-001.md)**；单位、坐标、深度、无效值、精度和旋转/变换已冻结，但不单独解锁生产实现 |
| DC-T 时间/来源/等价 | DC-9~DC-10、DC-13~DC-14 | **已批准：[DR-DC-T-001](./decisions/DR-DC-T-001.md)**；时钟、事件语义、lineage与ComparisonProfile已冻结，但不单独解锁生产实现 |
| DM-L 生命周期/观察 | DM-1~DM-5、DM-14、DM-16 | **已批准：[DR-DM-L-001](./decisions/DR-DM-L-001.md)**；Buffer、资源池、Preview与DataPublicationPort责任边界已冻结，但不单独解锁生产实现 |
| DM-E 交付/执行事实 | DM-6、DM-9、DM-10、DM-15 | **已批准：[DR-DM-E-001](./decisions/DR-DM-E-001.md)**；冻结多输入与交付、ExternalEffect、RunRecord、Recording和部分副作用崩溃语义 |
| DM-S 存储/保留/Replay | DM-7~DM-8、DM-11~DM-13 | **已批准：[DR-DM-S-001](./decisions/DR-DM-S-001.md)**；冻结Artifact引用、Catalog、Retention安全边界与Replay，OD-1继续开放 |

**前向依赖 FD-DM16-DM6**：DM-L可以先批准`DataPublicationPort`及其`delivery_profile`字段存在，但DM-L的Decision Record必须把DM-6取值域与语义登记为未决依赖。DM-E若调整Profile分类、交付保证或丢失语义，必须重新检查DM-16的端口形状、兼容性和已批准范围；有规范性影响时重新进入批准，而不是静默沿用DM-L结论。

D8-A可以独立先审；D8-B必须等待Gate A Spike证据。D4、D6、D9、D10、D11按总体架构登记的阶段分别处理，不混入上述契约批次制造评审疲劳。

虽然分批评审，**五个DC/DM批次仍须在Gate A消费者生产实现前全部批准**：Gate A本身已包含RunRecord、Minimal Artifact、Recording Staging和DataPublicationPort，不能把DM-E、DM-S或DM-16推迟到阶段C。每批的`☑`只链接带人类批准人、UTC时间和源文档哈希的Decision Record；Reviewer PASS不能代替批准。

### 2.4 当前启动准备缺口

下表是执行准备状态，不新增架构决策。D8-A清单实际有**7个索引项**（6项责任边界 + 1项明确排除），加上DC 14项和DM 16项，共37个上游决策索引；不能把Transport责任边界或明确排除项漏算成“默认同意”。此外，A-102～A-104各自还要产生一份Gate A范围的契约批准记录，不能只凭Reviewer PASS进入A-2xx。

| 类别 | 当前已有 | 尚缺 / 关闭证据 |
|---|---|---|
| 人类评审 | D8-A、完整Data Contract、DM-1～DM-16及三份Gate A最小契约范围均已批准 | 契约审批缺口已关闭；D8-B、OD-1及各实现型决策仍按各自Gate处理 |
| 长期契约输入 | Data Contract v1.0、完整DM Gate A快照及Workflow/Project/Protocol Gate A范围已批准 | Plugin Contract不属于Gate A首批冻结范围；三份有限批准不等于完整契约v1.0 |
| 仓库与集成 | 平台单仓库Bootstrap、根AGENTS、任务/审查模板和Git历史已建立 | 指定Integrator；完成P-002空构建证据并启用worktree机制。Decision Record仍须引用可恢复commit/tag或SHA-256不可变快照 |
| 目标环境 | 跨平台目标与验证内容已定义 | 登记Windows x64、Linux x64构建环境和代表性目标工控机；3D/性能Gate必须使用被登记环境 |
| 数据 | 类型组合和测试规模已定义 | 登记标准2D Replay的哈希/许可/期望摘要；登记300万/500万点云来源，合成数据必须标为synthetic，不得冒充真实设备数据 |
| AI审查能力 | Reviewer模型路由和种子缺陷类别已定义 | 确认可用模型/推理强度/成本预算，并完成P-003 Review Eval首批基线 |

推荐把有外部周期的目标环境与数据准备，同D8-A和DC/DM人类评审并行推进。未指定真实角色、目标环境或数据来源时，文档不得擅自填写“已完成”。

---

## 3. 交付拓扑

```plantuml
@startuml
' UML 2.0 component diagram
title 3. 交付拓扑
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "WPF Studio Shell" as STUDIO
component "Debug Runtime Host" as DEBUG
STUDIO --> DEBUG : Platform Client
component "Protocol Server" as PROTOCOL
DEBUG --> PROTOCOL
component "Runtime Application Ports" as APP
PROTOCOL --> APP
component "Workflow Engine" as ENGINE
APP --> ENGINE
component "Replay Source" as REPLAY
ENGINE --> REPLAY
component "Mock Process" as MOCK
ENGINE --> MOCK
component "Result Sink" as SINK
ENGINE --> SINK
REPLAY --> MOCK : Buffer/DataRef
MOCK --> SINK : Result + lineage
component "Run/Node Fact Port" as FACTS
component "RunRecord Store" as RECORD
ENGINE --> FACTS
FACTS --> RECORD
component "DataPublicationPort" as PUB
ENGINE --> PUB
component "Preview Service" as PREVIEW
PUB ..> PREVIEW : best-effort
component "Recording Staging" as RECORDING
PUB --> RECORDING : recording policy
component "Minimal Artifact Store" as ARTIFACT
RECORDING --> ARTIFACT
ARTIFACT --> RECORD : ArtifactRef
PREVIEW --> PROTOCOL
PROTOCOL --> STUDIO : status/log/preview descriptor
@enduml
```

控制命令经 Platform Protocol；图像/大数据按数据契约和 Buffer 路径流转。低频预览是协议能力，不代表每帧大数据序列化为 JSON。

---

## 4. 任务波次与依赖

```plantuml
@startuml
' UML 2.0 dependency diagram
title 4. 任务波次与依赖
skinparam shadowing false
skinparam componentStyle uml2
artifact "P-001 Data Contract 批准" as P1 <<work item>>
artifact "P-002 仓库/CI Bootstrap" as P2 <<work item>>
artifact "P-003 Review Eval 基线" as P3 <<work item>>
artifact "P-004 测试数据与基线环境" as P4 <<work item>>
artifact "P-005 数据管理决策批准" as P5 <<work item>>

artifact "A-101 Data/Buffer 候选公开语义" as C1 <<work item>>
artifact "A-102 Minimal Workflow Contract" as C2 <<work item>>
artifact "A-103 Minimal Project Schema" as C3 <<work item>>
artifact "A-104 Minimal Platform Protocol" as C4 <<work item>>

artifact "A-201 Runtime Base" as R1 <<work item>>
artifact "A-202 Buffer Service" as R2 <<work item>>
artifact "A-203 Workflow Engine" as R3 <<work item>>
artifact "A-204 Protocol Server" as R4 <<work item>>
artifact "A-205 Platform Client" as S1 <<work item>>
artifact "A-206 Runtime Host" as RH <<work item>>
artifact "A-207 Studio Shell + Debug lifecycle" as S2 <<work item>>
artifact "A-208 Replay/Mock/Sink" as N1 <<work item>>
artifact "A-209 RunRecord" as RR <<work item>>
artifact "A-210 Minimal Artifact Store" as AR <<work item>>
artifact "A-211 Preview Service" as PV <<work item>>
artifact "A-212 Minimal Recording Staging" as RC <<work item>>

artifact "A-301 E2E Walking Skeleton" as I1 <<work item>>
artifact "A-302 Platform Overhead Baseline" as B1 <<work item>>
artifact "A-303 3D Host Spike" as V1 <<work item>>
artifact "A-304 Gate A Final Review" as F1 <<work item>>

P1 --> C1
P1 --> C2
P1 --> C3
P1 --> C4
P1 --> P5
P5 --> C1
P5 --> C2
P5 --> C3
P5 --> C4
P2 --> R1
P2 --> S2
P3 --> F1
P4 --> N1
P4 --> B1
C1 --> R2
C2 --> R3
C3 --> N1
C4 --> R4
C4 --> S1
R1 --> R2
R1 --> R3
R1 --> R4
R2 --> R3
R2 --> N1
R3 --> N1
R3 --> RR
R1 --> AR
C3 --> AR
AR --> RR
R2 --> PV
C2 --> PV
C4 --> PV
C2 --> RC
R2 --> RC
AR --> RC
RC --> RR
R3 --> RH
R4 --> RH
N1 --> RH
RR --> RH
AR --> RH
PV --> RH
RC --> RH
R4 --> I1
S1 --> S2
RH --> S2
S2 --> I1
N1 --> I1
RR --> I1
AR --> I1
PV --> I1
RC --> I1
I1 --> B1
PV --> B1
RC --> B1
S2 --> V1
P4 --> V1
RH --> V1
PV --> V1
RR --> V1
B1 --> F1
V1 --> F1
@enduml
```

图中的箭头表示“必须先有可依赖快照”，不是要求所有上游实现 100% 产品化才启动下游；第2.1节G-01/G-02适用于所有A-2xx，因此不在每条DAG边上重复绘制。G-03属于Gate A退出校准项，也不绘入实现依赖DAG。`A-101 --> A-202`是硬直接依赖：Data Contract v1.0 Markdown语义快照不能替代A-101产出的机器可消费类型/BufferView投影与Conformance入口。

### 4.1 DAG 合并语义

DAG 只对存在依赖路径的工作项规定先后顺序，不把全仓合并退化为一条全局串行队列。两个工作项之间不存在依赖路径时，只要其写集不重叠、没有绕过受保护文件、消费同一组已批准契约快照且各自 CI 通过，Integrator 可按完成顺序合并。例如 A-202、A-204、A-205、A-210 之间未被依赖边约束的部分，不必等待固定编号顺序。

Integrator 只有在出现真实写集冲突、共享版本/生成物更新或证据不可独立判定时才串行化兄弟项，并在 Work Item 中记录原因。完成得早本身不能越过上游依赖；没有依赖边也不能成为无依据排队的理由。

### 4.2 按波次配置 Agent 容量

并发额度是上限，不是必须填满的编制。Orchestrator 以 Reviewer 待审队列、Integrator 合并吞吐和 Review Eval 结果调节实际并发；当集成或审查开始积压时，暂停领取新 Builder 工作，而不是继续增加半成品。

| 波次 | Builder / Editor 上限 | 独立 Reviewer 容量 | 默认安排 |
|---|---:|---:|---|
| P：准备与决策评审 | 1～2 | 1 × Sol XHigh（契约批次） | D8-A先用于演练Decision Record；分析者可并行，单份规范只有一个Contract Editor |
| A-1xx：四份候选契约 | 4 | **2 × Sol XHigh** | A-101～A-104可各占独立写集；两个Reviewer通道各接不重叠工作项，避免单通道堵塞 |
| A-2xx：模块实现 | 3 | 1 × Sol High；表中L3事项改用Sol XHigh，必要时临时开第二通道 | 仅从依赖已满足且写集不重叠的Ready队列取任务 |
| A-3xx：集成、基线、3D Spike、Final Review | 1～2 | 1 × Sol XHigh | 以Integrator和证据生成吞吐为约束，不用Builder数量掩盖集成瓶颈 |

同一 Agent 不得同时担任同一工作项的 Builder/Contract Editor 与独立 Reviewer。Reviewer 通道表示隔离的审查上下文，不要求永久绑定某个模型会话；分配必须在送审前登记，不能由 Builder 自选“更容易通过”的 Reviewer。

---

## 5. 准备波次 P：开工基础

### P-001 Data Contract 评审与批准

**结果**：DC-1 ~ DC-14 每项批准/修改均有记录；DC-S/DC-T各自产生绑定源文档哈希的人类Decision Record；形成v1.0语义快照和Conformance测试目录。

审查重点：

- mm/rad 与像素/公制类型分离；
- 有根森林、`T_target_source`、列向量和四元数顺序；
- NaN、DepthMap/PointCloud 无效值；
- clock domain、时间质量和设备能力不足时的诚实语义；
- 多输入 lineage、stream/sequence/data_id；
- 逻辑语义与物理 Buffer/ABI 分离；
- float32 载荷与 float64 几何/标定；
- DepthMap 与 Image2D 显式映射；
- 结构等价与版本化ComparisonProfile；不得为所有算法编造平台全局浮点容差。

**模型门**：Builder/编辑者与 Sol XHigh Reviewer 分离；最终由人类 Contract Owner 批准。

### P-002 仓库与 CI Bootstrap（Integrator 唯一写者）

P-002 直接由 Gate A Integrator 承担。Integrator 从 Bootstrap 第一天起持续拥有根 CMake、.NET solution/workspace、CI 入口和共享构建/版本清单，不设置“P-002 Builder 完成后再移交”的隐式所有权切换。

只建立长期目录、构建入口和最小、彼此独立的空目标，不实现平台功能：

- CMake presets：Windows x64、Linux x64、Debug/Release；
- .NET solution 和 Windows Studio 构建入口；
- 基础 test runner、格式、静态分析、依赖审计；
- CI Artifact 位置和 Evidence Pack 约定；
- 根 `AGENTS.md`、模板和受保护写集。

Bootstrap 到“目录 + 空 target/project + Windows/Linux CI 可完成空构建”为止。此阶段不得预写模块间依赖，不得添加 `target_link_libraries`、.NET `ProjectReference`、公共 IDL/头、生成代码或 Runtime 行为。契约批准后，由各模块工作项提出最小依赖需求，涉及根构建文件的修改统一排队交给 Integrator；模块 Builder 不直接写根构建文件。

为了让 Studio 空工程能够编译，P-002可以在 Work Item 中登记一个**开发期 TargetFramework**，但这只是可替换的构建基线，不批准 D10，也不形成支持生命周期、现场兼容或发布形态承诺。TargetFramework 必须集中配置、不得散落在各项目中；D10仍在阶段B前依据LTSC/IoT、离线部署、安全补丁及self-contained/framework-dependent验证单独决定。

### P-003 Review Eval 基线

从 AI 协作规范 §12 选择至少 6 个种子缺陷，分别用 Sol High/XHigh 盲审，记录发现率、误报、时间和成本。开始时不追求规模，先证明 Reviewer 流程可判定。

### P-004 测试数据和环境登记

登记：

- Replay 样本格式、哈希、尺寸、授权和期望结果；
- 3D 点云的 300 万/500 万点样本，覆盖 XYZ、XYZ+RGB、XYZ+Normal+Confidence、organized/unorganized 和无效点；
- Windows/Linux 构建镜像或环境清单；
- 基线工控机 CPU、GPU、内存、驱动、OS、显示器；
- Debug/Release、编译器和关键开关；
- 基准报告 JSON/Markdown Schema。

预 Gate 隔离 Spike 若必须先使用未批准语义，样本必须显式标记候选契约版本（例如 `DC-CANDIDATE-v0.1`）。候选语义变化后必须重测；只有使用已批准 v1.0 重新生成或验证的数据才能成为正式 Gate 证据。

### P-005 数据管理决策评审与批准

逐项评审 DM-1 ~ DM-16，重点确认：发布后不可变、三类引用分离、热路径无全局 DataManager、Production/Preview/Recording资源隔离、跨进程Lease安全回收、Actuation不等待磁盘、Artifact身份派生、DataPublicationPort、Required/Best-effort录制、崩溃一致性和Replay分级。引用图清理算法保持为OD-1，Gate A不得把它描述成已冻结。

**模型门**：最终由人类架构Owner批准，DM-L/DM-E/DM-S各自产生绑定源文档哈希且逐项列出结果的Decision Record；数据库、压缩库、文件格式和云存储产品不在本次决定范围内。

---

## 6. 契约波次 A-1xx

| WI | 输出 | 写集 | Reviewer |
|---|---|---|---|
| A-101 | Data logical types + BufferView 候选公共接口 + conformance vectors | `contracts/data/**`, `tests/contract/data/**` | Sol XHigh |
| A-102 | 基于Workflow最小预候选，冻结Gate A所需的Source/Process/Sink、端口、DAG、状态、取消、超时、ExecutionInputSet、多输入选择与经DM-16批准的DataPublicationPort语义和Conformance入口；独立审查后形成Gate A范围Decision Record | `contracts/workflow/**` | Sol XHigh |
| A-103 | 基于Project/Recipe最小预候选，形成Project/Workflow/Recipe/Deployment最小JSON Schema、资源哈希、迁移规则、旧样本与Conformance入口；独立审查后形成Gate A范围Decision Record | `contracts/project-schema/**`, 旧样本 | Sol XHigh |
| A-104 | 基于Platform Protocol最小预候选，形成handshake、capability、start/stop/status/error/log/preview语义、机器可读定义与Conformance入口；独立审查后形成Gate A范围Decision Record | `contracts/platform-protocol/**` | Sol XHigh |

四个任务的分析可以并行，但共享的 DataTypeId、Error model、Version model 不能各自复制定义。Orchestrator 在启动前指定唯一权威文件和写者。

推荐把 A-101/A-103 分配给 Reviewer 通道 R1，把 A-102/A-104 分配给 R2；这是负载初始分片，不改变“谁先完成谁先送审”。若同一 Reviewer 曾参与某项的方案编辑或 Contract Editor 工作，该项必须换到另一独立 Reviewer。共享 DataTypeId、Error model、Version model 的变更只进入指定权威写者的队列，其他三个工作项只能引用候选快照。

Gate A 的 C-PLUGIN 只需要内置节点注册边界，不在此波次冻结对外 Plugin ABI 1.0；Replay/Mock/Sink 可作为内部参考实现，但必须保持未来可迁移到公开契约的窄边界。

---

## 7. 实现波次 A-2xx

下表同时是按工作项准入矩阵。每项必须先通过G-01/G-02，再检查直接依赖和Applicability闭包。G-03不参与本表的开工状态聚合，但在Gate A退出前必须关闭。闭包对每个局部门均显式取值：`D`表示本项直接消费，`I`表示经列明的直接依赖继承，`NA`表示已按消费关系证明为`NOT_APPLICABLE`。若某项新增性能承诺，#9自动由`NA`转为`D`，并在真实目标机证据形成前保持`BLOCKED`；#10仍只适用于A-303/D8-B。

| WI | 模块 | 可判定输出 | 默认审查 | 直接依赖 | Applicability闭包 | 当前状态 | `READY`必要条件 |
|---|---|---|---|---|---|---|---|
| A-201 | R-BASE | 日志、指标、ID、时钟域、取消原语和基础状态可独立测试 | Sol High | P-002 | #1=NA;#2=NA;#3W=NA;#3J=NA;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | **BLOCKED** | 本项Work Item、可消费MODULE审查和Windows/Linux环境证据全部关闭 |
| A-202 | R-BUFFER | 分配、只读映射、释放、失效检测；无旧引用读新数据；跨进程崩溃/挂起不产生泄漏累积或不安全复用 | Sol XHigh | **A-101、A-201** | #1=D;#2=D;#3W=NA;#3J=NA;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | **BLOCKED** | A-101机器投影、A-201、本项任务包和Windows/Linux证据全部关闭；Data Contract Markdown不得替代A-101 |
| A-203 | R-WORKFLOW | 加载三节点 DAG；正常、失败、取消状态可重放测试 | Sol XHigh | A-102、A-201、A-202 | #1=D;#2=D;#3W=D;#3J=NA;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | **BLOCKED** | A-102已关闭；A-201/A-202、本项任务包和Windows/Linux证据全部关闭 |
| A-204 | R-PROTOCOL | 最小服务面、能力协商和错误映射；无业务负载往返可测 | Sol XHigh | A-104、A-201 | #1=NA;#2=NA;#3W=NA;#3J=NA;#3P=D;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | **BLOCKED** | A-104已关闭；A-201、本项任务包和Windows/Linux证据全部关闭 |
| A-205 | S-CLIENT | 非 WPF 客户端可完成连接、启停、状态和订阅 | Sol High | A-104 | #1=NA;#2=NA;#3W=NA;#3J=NA;#3P=D;#5=D;#6=D;#7=D(W);#8=NA;#9=NA;#10=NA;#11=NA | **BLOCKED** | A-104已关闭；本项任务包和Windows证据全部关闭 |
| A-206 | R-HOST | 组合既有 Runtime 模块，形成 Debug Host；不承载模块内部逻辑 | Sol High | A-203、A-204、A-208、A-209、A-210、A-211、A-212 | #1=I;#2=I;#3W=I;#3J=I;#3P=I;#5=D;#6=D;#7=D(W+L);#8=I;#9=NA;#10=NA;#11=I | **BLOCKED** | 全部直接依赖、本项任务包和Windows/Linux证据全部关闭 |
| A-207 | S-SHELL | WPF 启动/监督 Debug Runtime；会话结束按策略终止 | Sol High | P-002、A-205、A-206 | #1=I;#2=I;#3W=I;#3J=I;#3P=D;#5=D;#6=D;#7=D(W);#8=I;#9=NA;#10=NA;#11=I | **BLOCKED** | P-002已关闭；A-205/A-206、本项任务包和Windows证据全部关闭 |
| A-208 | PLUG-REPLAY/MOCK/SINK | 标准数据经过三节点产生确定结果；Sink的Actuation模拟路径不等待RunRecord/Artifact磁盘I/O；实现不进入 Engine | Sol High | P-004、A-103、A-202、A-203 | #1=D;#2=D;#3W=D;#3J=D;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=D;#9=NA;#10=NA;#11=NA | **BLOCKED** | A-103已关闭；标准Replay权威Registry、A-202/A-203、本项任务包和Windows/Linux证据全部关闭 |
| A-209 | RunRecord | 保存运行版本、输入引用、节点结果、错误和 lineage 索引 | Sol XHigh | A-203、A-210、A-212 | #1=D;#2=D;#3W=D;#3J=D;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | **BLOCKED** | 全部直接依赖、本项任务包和Windows/Linux证据全部关闭 |
| A-210 | Minimal Artifact Store | 不可变本地Artifact、临时写入、checksum、Manifest原子发布和失败清理；不建设完整Recording | Sol XHigh | A-201、A-103 | #1=NA;#2=D;#3W=NA;#3J=D;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | **BLOCKED** | A-103已关闭；A-201、本项任务包和Windows/Linux证据全部关闭；OD-1不授权生产自动删除 |
| A-211 | R-PREVIEW | 非阻塞抽取、独立Preview Pool、有界latest-wins、断开/慢消费统计；不反压Production Pool | Sol XHigh | A-102、A-104、A-202 | #1=D;#2=D;#3W=D;#3J=NA;#3P=D;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=D | **BLOCKED** | A-102/A-104和D8-A已关闭；A-202、本项任务包和Windows/Linux证据全部关闭 |
| A-212 | D-RECORDING最小骨架 | 通过DataPublicationPort进入独立Staging；Best-effort缺失显式、Required拒绝/失败可测；提交给A-210，不冻结正式Recording Format | Sol XHigh | A-102、A-202、A-210 | #1=D;#2=D;#3W=D;#3J=D;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | **BLOCKED** | A-102已关闭；A-202/A-210、本项任务包和Windows/Linux证据全部关闭 |

每项必须有独立`MODULE.md`或明确挂靠已有模块；R-HOST只能做组合根，不得变成“先把所有Runtime都写在host里”。当前main没有任何A-2xx达到`READY`；这是一项可由入口证据变化重新计算的事实，不是永久串行化要求。

### 7.1 写集示例

```yaml
A-202:
  write_set:
    - runtime-cpp/buffer/**
    - tests/contract/buffer/**
  read_only:
    - contracts/data/**
    - runtime-cpp/base/public/**
  protected:
    - contracts/**
    - runtime-cpp/host/**
    - CMakeLists.txt at repository root
```

如果实现证明契约不可行，A-202 必须停止并提出契约问题，不能把修改藏进 Buffer 私有行为。

---

## 8. 集成波次 A-3xx

### A-301 E2E Walking Skeleton

在全新 Windows 环境：

1. Studio 打开标准 Project；
2. Studio 启动 Debug Runtime；
3. 协议完成能力协商；
4. Runtime 加载 `Replay → Mock → Sink`；
5. Studio 发起运行、观察状态/日志/低频预览；
6. 产生包含版本、输入、结果和来源链的 RunRecord；
7. 关闭 Studio 后 Debug Runtime 按会话策略退出；
8. 重启并重复运行，结构按规格严格等价，数值字段按DC-14指定ComparisonProfile判定。

Linux 不要求运行 Studio，但同一 Runtime Core、Project 和 Replay 测试必须在 Linux x64 构建与执行。

### A-302 Platform Overhead Baseline

严格按总体架构 §18 测量：空节点调度、协议往返、预览延迟、复制次数、RunRecord 开销、30 分钟资源稳定性。报告必须记录硬件、OS、编译器、构建模式、数据哈希、样本数和 P50/P95/P99。

Preview 隔离必须做五组重复对照：`off`、正常消费、慢消费、停止消费、Transport断开。每组记录生产吞吐/P50/P95/P99、Production Pool等待事件与租约时长、Preview Pool占用、复制字节、覆盖/丢弃和RunRecord完整性。生产等价区间必须在执行前根据相同硬件/构建的重复测量噪声登记；不得在看到结果后修改阈值。

另做最小持久化故障验证：Run开始后崩溃可恢复为 `aborted/incomplete`；Artifact临时写入失败不产生可查询的成功ArtifactRef；RunRecord不嵌入大BLOB。

另做跨进程Lease故障注入：隔离消费者崩溃时，只有确认进程死亡/映射关闭后才回收；消费者停止心跳但仍存活时进入suspect/quarantined或安全终止Host，不得立即复用同一Production Buffer。重复注入必须证明Production Pool不会永久递减，且无陈旧消费者读到新代次内容。

另做控制结果隔离：分别注入RunRecord正常/变慢/失败、Artifact写入变慢/失败，Actuation模拟Sink的内存Deadline路径不得等待磁盘。若单独测试persist-before-actuate策略，必须预先登记Deadline、失败动作和批准的策略ID。

再注入“命令已发送但确认丢失”和“Actuation可能已生效但Required Recording失败”：前者必须记录`unknown/possibly-missing`且不盲目重发，后者必须产生`RequiredEvidenceGapAfterActuation`并执行测试Project登记的隔离/停机/人工处置策略。

本任务只产出基线，不提前编造 D11 正式预算。

### A-303 3D Host Spike

目标只回答 D8-B 所需未知，不建设正式 Viewer3D 产品功能。三条候选路径复用相同的最小 Native Viewer Core 和测试数据，避免把渲染器差异误算成宿主差异：

- HwndHost 与 D3DImage 候选路径的嵌入与事件行为；
- 300 万点静态驻留后的旋转、选择和 500 万点降级记录；
- 300 万点在 1/5/10/30 Hz 下的全量/分块动态更新，分别记录显示、覆盖和丢弃；
- XYZ、RGB、Normal、Confidence 字段组合对内存、复制和 GPU 上传的影响；
- Preview 生成、CPU 复制、IPC 等待、GPU 上传和 Present 分段耗时；
- Dock、浮动面板、ToolTip、拖拽预览的 airspace；
- 30 分钟显存/内存稳定性；
- WPF 宿主、原生 Viewer 组件或独立渲染进程的建议；
- Preview消费者停止、Transport断开、Surface/GPU设备丢失；独立Viewer进程候选存在时再执行杀进程测试；
- Production Runtime吞吐和RunRecord完整性不受Viewer慢消费/断开影响；Studio整体退出时Debug Runtime仍按D3会话生命周期处理。

本机共享内存与远程 LOD 是不同 Profile。远程测试记录带宽、首屏、LOD 收敛和交互延迟，不把 300万～500万点 30 Hz 全量远程传输设为默认承诺。完整矩阵和 D8 评审表见[3D Viewer 架构与验证方案](./QiVision_3D_Viewer架构与验证方案_v0.1.md)。

D8-B 不得因第一条路径通过就提前结案。`HwndHost` 与 `D3DImage`/等效合成路径必须形成可比较证据；未完整验证的路径必须有书面 Waiver，列出成本、接受的产品约束和撤销条件，并由人类 Gate 批准。独立进程只在隔离收益明确时要求验证。

Spike 代码不自动进入产品主干。可复用部分必须重新经过模块边界和生产审查。

### A-304 Gate A Final Review

由未参与主要实现的 Sol XHigh Reviewer 审查：

- 五项契约是否被实现绕过；
- Windows/Linux 是否运行同一 Runtime Core；
- Studio 是否只经 Platform Client；
- 数据热路径是否文件中转或不必要复制；
- RunRecord 是否真实可追溯；
- Debug Runtime 生命周期是否明确；
- 基线和 3D Spike 是否可重复；
- D8-B 是否同时具有可比较证据或明确的人类Waiver；
- Preview和最小持久化是否以故障注入证明边界，而非只写原则；
- 未验证项是否被诚实登记。

最终人类 Gate 只判断长期架构是否被可执行证据支持，不按代码行数或 Agent 完成数量计分。

---

## 9. Gate A 必备制品

```text
Gate-A-Evidence/
├── manifest.json                 版本、commit、环境和制品哈希
├── project/                      标准 Project/Workflow
├── testdata/                     Replay 数据引用与授权说明
├── runrecords/                   Windows/Linux 代表性运行记录
├── data-management/              Preview五组对照、跨进程Lease、Actuation隔离、Pool指标、Artifact/Run恢复
├── tests/                        单元/契约/集成报告
├── compatibility/               协议与 Schema 候选矩阵
├── performance/                 Platform Overhead Baseline
├── viewer3d-spike/               测试方法、数据、视频/截图、指标
│   ├── static-resident/           静态驻留旋转/Picking
│   ├── dynamic-update/            1/5/10/30 Hz更新与背压
│   ├── local-shared-memory/       复制与GPU上传
│   ├── remote-lod/                带宽与渐进加载
│   ├── host-comparison/            HwndHost与合成路径同表证据
│   └── waivers/                    未测路径的人类批准记录（如有）
├── reviews/                      L2/L3 报告
└── demo.md                       全新环境复现步骤
```

大型二进制数据可位于制品仓库，但 manifest 必须保存内容哈希、版本和获取方式。只保存截图而没有测试配置和原始指标，不构成基线证据。

---

## 10. Gate A 退出判定

必须全部满足：

- [ ] Data Contract v1.0 语义快照被代码和 Conformance Test 使用；
- [ ] 数据管理DM快照被Buffer、Preview、RunRecord和最小Artifact实现共同使用；
- [ ] Replay → Mock → Sink 在 Windows/Linux Runtime 产生结构严格等价、数值按ComparisonProfile判定的可追溯结果；
- [ ] WPF Studio 只通过 S-CLIENT/Platform Protocol 启停和观察 Debug Runtime；
- [ ] Debug Runtime 生命周期、异常退出和重连行为有自动测试；
- [ ] RunRecord 能定位输入、节点版本、直接来源、结果与错误；
- [ ] 平台开销基线可重复执行，并区分平台与 Mock 处理耗时；
- [ ] Preview五组对照证明慢/停/断开不会通过Production Pool反压检测；
- [ ] 隔离消费者崩溃与挂起故障注入证明Lease可恢复且不会在活读者上复用内存；
- [ ] 默认Actuation结果路径在RunRecord/Artifact磁盘故障下注入时仍满足已登记Deadline；
- [ ] ExternalEffect确认丢失不被猜成成功/失败，Actuation后Required Recording失败产生正式Evidence Gap事件；
- [ ] RunRecord incomplete恢复与Artifact原子提交失败路径有自动测试；
- [ ] 3D 宿主 Spike 分别形成静态/动态、本机/远程证据，并完成 D8-B 对比表；
- [ ] D8-B 的HwndHost与合成路径均有可比较证据，或缺失路径有经批准的Waiver；
- [ ] 所有 P0/P1 审查问题关闭，P2 已修复或登记后续任务；
- [ ] 全新环境复现说明由非 Builder 执行成功；
- [ ] 没有为了 Demo 建立绕过长期契约的临时主路径。

未达到任一项时 Gate A 未完成，即使各模块分别报告“90%”。

---

## 11. 开工时需要补录的管理信息

以下在 Gate A 真正启动时填写到项目系统/Work Item，不回写总体架构：

- 每项唯一 Builder、Reviewer、Integrator；
- 计划开始/结束日期；
- 分支/worktree 和写集锁；
- 目标硬件/构建环境负责人；
- 阻塞升级路径；
- Evidence Artifact 位置；
- Gate Review 日期和人类批准者。

---

## 变更记录

| 版本 | 主要变更 |
|---|---|
| v0.1 按工作项准入修订 | 将Gate A生产入口拆为#4/#5治理机制/#12全局门和消费者局部门；登记A-201～A-212直接依赖、READY/BLOCKED/NOT_APPLICABLE规则；明确A-202硬依赖A-101，#9仅约束A-302/性能承诺，#10仅约束A-303/D8-B；不改变已批准契约、模块边界、任务DAG语义或Gate退出标准 |
| v0.1 开工收口候选 | 建立入口证据台账；依据main中P-002制品关闭仓库骨架与worktree治理两项，其他环境/数据/硬件/Review Eval缺口保持未验证；接入A-102～A-104机器候选准备 |
| v0.1 DM-L批准状态同步 | 登记DR-DM-L-001与七项批准边界；DM-E/DM-S及完整DM入口继续未关闭，A-2xx仍未授权 |
| v0.1 | 将总体架构 Gate A 拆为准备、契约、实现和集成四个波次；定义入口/退出条件、任务 DAG、写集示例、模型审查层级和必备证据制品 |
| v0.1 3D 修订 | 接入 3D Viewer 专题；补充 D8-A 入口、字段组合、静态驻留与 1/5/10/30 Hz 动态更新、本机共享内存/远程 LOD 分离，以及复制、GPU 上传和背压证据 |
| v0.1 数据管理与审核修订 | 接入DM-1~DM-16与DC-14；新增五批契约评审与Decision Record；补最小Artifact、隔离Preview、跨进程Lease死亡/挂起、Actuation磁盘隔离、ExternalEffect/Evidence Gap、Artifact/RunRecord崩溃验证、D8-B双路径证据或人类Waiver |
| v0.1 AI并行治理修订 | P-002改由Integrator自始拥有并禁止Bootstrap预写模块依赖；明确DAG只排序依赖对、按波次配置Builder/Reviewer容量及A-1xx双审查通道 |
| v0.1 契约预候选修订 | 澄清入口条件约束A-2xx生产实现而不阻塞A-1xx契约工作；A-102～A-104从最小预候选形成经人类批准的Gate A范围快照；P-002开发期TargetFramework不得形成D10既成事实 |
| v0.1 Gate A契约批准同步 | DM-E、DM-S及C-WORKFLOW/C-PROJECT/C-PROTOCOL Gate A最小范围由五份Decision Record批准；仅关闭入口#2/#3，保留环境、数据、硬件、3D与Review Eval入口 |
| v0.1 G-03准入调整 | 经QiVision Architecture Owner明确批准，Review Eval由所有A-2xx的开工硬门调整为Gate A退出门；G-01/G-02及每项契约、直接依赖、模块、环境和测试门保持不变 |
| v0.1 启动缺口台账 | 登记37个人类评审索引、三份最小预候选、Integrator/Owner、目标环境、数据与Review Eval的当前缺口；Git不替代Decision Record不可变快照 |
| v0.1 D8-A Transport范围修订 | D8-A由5项责任边界扩为6项，显式纳入独立Transport边界并继续排除具体传输机制与部署形态；总评审索引更新为37项 |
