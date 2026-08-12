# QiVision Project / Recipe Contract Minimal Candidate

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.1 |
| 状态 | **A-103 Gate A最小范围已批准：DR-PROJECT-GATEA-001；不是完整Project/Recipe Contract v1.0** |
| 日期 | 2026-08-12 |
| 契约位置 | 五项长期契约之一 `C-PROJECT` 的语义骨架；不是已冻结 Schema |
| 上游主干 | [总体架构设计 v0.4](./QiVision通用视觉平台_总体架构设计_v0.4.md) §13～§15 |
| 直接约束 | [数据模型与数据管理架构](./QiVision_数据模型与数据管理架构_v0.1.md) · [模块边界与依赖规则](./QiVision_模块边界与依赖规则_v0.1.md) |
| 预期后续工作项 | `A-103 Minimal Project Schema` |
| 机器候选 | [`contracts/project-schema`](../../contracts/project-schema/README.md) · [Conformance向量](../../tests/contract/project-schema/conformance-vectors.json) |

> **性质声明**：本文与`contracts/project-schema/**`共同构成由[DR-PROJECT-GATEA-001](./decisions/DR-PROJECT-GATEA-001.md)批准的A-103 Gate A最小范围快照。它不是完整`C-PROJECT v1.0`；批准范围、输入哈希和排除项以Decision Record为准。
>
> **边界声明**：本文描述逻辑身份、不可变 Revision、资源引用、策略选择、迁移与部署快照语义；不选择 JSON 的最终字段布局、归档容器、签名算法、数据库、文件目录或 UI 私有状态。示例字段只表达最低语义，不承诺物理编码。

---

## 1. 权威范围与非范围

### 1.1 本契约拥有的语义

| 条款 | 候选规则 |
|---|---|
| **PRJ-001** | `C-PROJECT` 必须定义 Project、Recipe、Deployment 及其不可变 Revision/Snapshot 的身份、引用和兼容语义。 |
| **PRJ-002** | `C-PROJECT` 必须定义 Project 如何引用 Workflow Revision、资源、插件需求、平台能力需求和产品策略；不得复制这些下游契约所拥有的执行或数据语义。 |
| **PRJ-003** | 客户、设备和产线差异必须进入 Project、Recipe、插件、模板或上层应用配置；不得通过 Project 字段改变 Runtime Core、Platform Protocol、Data Contract 或 Workflow 的长期语义。 |

### 1.2 明确不属于本契约

| 非范围 | 权威归属或处理方式 |
|---|---|
| 节点、端口、DAG、取消、超时、重试、数据边与 `ExternalEffectRecord` 状态机 | Workflow Contract；Sink 确认能力还受 Plugin Contract 约束 |
| 图像、点云、坐标、单位、时间、lineage、`DataRef` | Data Contract |
| `ArtifactRef` 的持久化完整性、Recording、Catalog、Retention、ReplayOrigin | 数据管理规格及其下游 Recording/Storage 规格 |
| 插件装载、SPI、信任、隔离和能力注册 | Plugin Contract |
| Studio Dock、窗口、选中项、临时 Undo/Redo 栈等 UI 私有状态 | Studio Workspace 私有数据；不得进入生产 Project/Deployment 契约 |
| 包的 ZIP/TAR/自定义容器、数据库表、目录布局、压缩、加密与签名算法 | 后续 Packaging/Storage/Security 规格 |
| 厂商 SDK 对象、本机绝对 DLL 路径和 Runtime 私有 C++ 类型 | 禁止进入本契约 |

---

## 2. 身份、Revision 与 Snapshot 骨架

### 2.1 通用身份规则

| 条款 | 候选规则 |
|---|---|
| **PRJ-004** | Project、Workflow、Recipe 与 Deployment 的逻辑身份必须使用稳定、不透明、不可由显示名称推导的 ID；ID 的字节编码与生成算法由后续 Schema 选择，本候选不冻结。 |
| **PRJ-005** | 显示名称、目录名、文件名和“当前选中项”不得作为持久身份。重命名不得改变逻辑身份。 |
| **PRJ-006** | 已发布 Revision 必须不可变；内容或依赖变化必须产生新 Revision。不得原地覆盖仍被 Deployment、RunRecord、Recording 或 Audit 引用的 Revision。 |
| **PRJ-007** | 持久引用必须指向明确 Revision/Snapshot；“latest”“current”或同名查找只能用于编辑器导航，不得进入 Run 或 Deployment 的可复现输入。 |

### 2.2 四类对象

以下结构只列出最低逻辑信息；字段名和物理嵌套仍待 A-103 冻结。

| 对象 | 最低身份与关系 |
|---|---|
| **Project** | `project_id` 标识长期项目；`project_revision_id` 标识不可变发布 Revision；Revision 引用 Workflow Revision、Recipe Revision 集、资源绑定和 Project/Job Policy。 |
| **Workflow** | `workflow_id` 标识逻辑流程；`workflow_revision_id` 标识不可变定义。流程内容、节点与执行语义完全由 C-WORKFLOW 定义；本契约只保存带版本引用和 Project 内绑定关系。 |
| **Recipe** | `recipe_id` 标识可切换配方；`recipe_revision_id` 标识不可变参数集合。Recipe 必须声明适用的 Workflow Revision 或兼容范围，并以稳定参数目标 ID 绑定值。 |
| **Deployment** | `deployment_id` 标识部署定义；`deployment_revision_id` 标识经依赖解析后的不可变发布快照。它绑定精确 Project/Workflow/Recipe/资源 Revision、插件与平台要求以及完整性/信任声明。 |

| 条款 | 候选规则 |
|---|---|
| **PRJ-008** | Project Revision 必须能唯一列出其直接 Workflow、Recipe、资源和策略引用；引用闭包不得依赖打开时的工作站状态。 |
| **PRJ-009** | Recipe 只能覆盖 Parameter Schema 明确声明为可配方化的参数；不得覆盖节点类型、端口拓扑、插件权限或长期数据语义。结构变化必须产生新的 Workflow/Project Revision。 |
| **PRJ-010** | Run 启动时必须将 Project Revision、Workflow Revision、Recipe Revision、资源 Revision 和已解析策略冻结为不可变 `snapshot_id`；Run 期间编辑工作副本不得影响该 Run。`snapshot_id` 的通用语义仍以 Data/Data Management 的批准结果为准。 |
| **PRJ-011** | Deployment Revision 必须是已解析依赖闭包的发布快照，而不是 Studio 工作目录的简单复制；激活后不得通过修改外部文件静默改变其行为。 |

---

## 3. 资源引用与依赖闭包

### 3.1 资源绑定

| 条款 | 候选规则 |
|---|---|
| **PRJ-012** | 模型、标定、模板及其他外部资源必须通过稳定资源身份、明确 Revision 和 `ArtifactRef` 绑定；`ArtifactRef` 的字段与完整性语义不在本契约重复定义。 |
| **PRJ-013** | 资源绑定必须声明逻辑类型、用途/绑定目标和必要的兼容能力；更新载荷、标定关系或模型兼容要求必须产生新资源 Revision，并使引用它的新 Project/Deployment 形成新 Revision。 |
| **PRJ-014** | Project、Recipe 与 Deployment 不得持久化本机绝对路径、盘符、共享目录、插件二进制路径或数据库主键作为可移植身份。导入不得隐式解析未声明的外部引用。 |
| **PRJ-015** | 物理内容相同不等于逻辑资源相同；物理去重由 Artifact/content hash 层完成，不得把内容哈希直接冒充 Project/Recipe/Calibration Revision 身份。 |

### 3.2 Deployment 解析与能力验证

| 条款 | 候选规则 |
|---|---|
| **PRJ-016** | Deployment Revision 必须列出精确资源哈希/引用、插件稳定 ID 与版本要求、目标 OS/CPU 架构及所需授权 Feature、设备/驱动与加速器能力；不得记录本机 DLL 路径。 |
| **PRJ-017** | 部署前和 Runtime 加载时都必须执行依赖闭包与 Capability 校验；缺少必需能力、完整性验证失败或存在未知必需字段时必须拒绝，禁止静默降级。 |
| **PRJ-018** | Deployment 必须具有表达完整性和签名/信任状态的语义位置，但本候选不选择签名算法、证书体系或包容器。未签名或未验证的包不得被标记为已信任。 |

---

## 4. Schema 版本、迁移与兼容

| 条款 | 候选规则 |
|---|---|
| **PRJ-019** | 每个规范对象必须携带明确的契约/Schema 版本；Major 表示不兼容语义边界，Minor 只允许同 Major 内的向后兼容扩展。具体编码待 A-103 冻结。 |
| **PRJ-020** | Studio 可以读取同 Major 的旧 Project Schema 并把**副本**迁移为新 Revision；必须保留原始输入，不得原地覆盖。迁移后保存不承诺旧 Studio 可再次打开。 |
| **PRJ-021** | 新 Major、未知必需字段、无法证明安全的语义转换或依赖解析失败必须拒绝打开/部署，并返回可定位诊断；不得猜测默认值后继续。 |
| **PRJ-022** | 迁移必须是版本化、确定性的显式步骤，输出迁移来源、目标版本、已应用步骤、警告和失败原因；不得在普通加载过程中静默改写资源、插件版本或策略。 |
| **PRJ-023** | Runtime 对 Deployment Package 的兼容窗口继承总体架构：同 Major 的当前 Minor 及前两个 Minor；超出窗口必须明确拒绝。产品文件扩展名不构成对物理归档格式的承诺。 |

---

## 5. Project / Job Policy 映射

Project/Recipe 只声明“发生某事实时采取哪项已知策略”；它不重新定义事实状态机，也不把磁盘、PLC 或安全控制逻辑塞入 Workflow Engine。

### 5.1 策略引用骨架

一个已解析 Policy Binding 至少在语义上包含：稳定 `policy_id`、不可变 `policy_revision_id`、适用范围、触发事实、动作/模式、参数、所需 Runtime/Plugin Capability 和不支持时的失败行为。字段布局待 A-103 冻结。

| 条款 | 候选规则 |
|---|---|
| **PRJ-024** | Project Revision 必须显式引用 Job/Recording/Actuation/Retention/Replay 相关 Policy Revision；Recipe 只能覆盖对应 Policy Schema 明确允许的值。 |
| **PRJ-025** | Required 与 Best-effort Recording 必须是可区分的策略语义；Required 数据无法保证时必须拒绝启动、使 Run/Job 明确失败或执行预先批准动作，禁止静默退化为 Best-effort。 |
| **PRJ-026** | 默认 Actuation Result 必须走内存内有界、带 Deadline 的路径，不等待 RunRecord、Recording、Artifact 或 Durable Outbox 落盘。Project 不得通过普通参数让存储实现隐式进入控制关键路径。 |
| **PRJ-027** | `persist-before-actuate` 只能由显式、版本化且经批准的 Actuation Policy 启用，并必须声明 Deadline、持久化失败动作和 Runtime 所需 Capability；它不是默认行为。 |
| **PRJ-028** | Project/Job Policy 必须为 `RequiredEvidenceGapAfterActuation` 预先映射可执行处置，例如停止新 Run、请求停线、隔离批次、要求人工确认或调用已声明的 Integration Action；不得只映射为日志。 |
| **PRJ-029** | “请求停线”只表示通过已声明 Integration Plugin/Platform 能力发出并记录请求；QiVision 不因此承担急停、安全联锁或硬实时控制保证。 |
| **PRJ-030** | `ExternalEffectRecord` 的 delivery/acknowledgement/unknown 语义不得由 Project 自定义。Project 只能选择已由 Workflow/Plugin Contract 定义并由 Capability 声明支持的恢复、查询、抑制重复与处置策略。 |
| **PRJ-031** | Retention Policy 必须引用显式 Retention Class，而不是散落的删除布尔值；Project/Deployment、Required Recording、RunRecord 和资源的引用均可能阻止物理清理。具体 GC 算法仍由开放项 `OD-1` 决定。 |
| **PRJ-032** | Replay Policy 必须区分 Data Replay 与 Execution Reproduction。宣称 Execution Reproduction 前必须绑定精确 Project/Recipe、Workflow、插件/算法、模型、标定和 Runtime 构建；缺项必须明确降级声明，不得伪装为完全复现。 |

### 5.2 最小事件到策略映射

| 事实/条件 | Project/Job Policy 必须能表达的结果 |
|---|---|
| Actuation Deadline 超时或资源耗尽 | Run/Job 明确失败、阻止后续 Run 或请求已声明的产线动作 |
| `ExternalEffectRecord.delivery_state = unknown` | 查询/对账、抑制盲目重发、人工确认或已批准失败动作 |
| `RequiredEvidenceGapAfterActuation` | 停止新 Run/请求停线、隔离范围、人工确认或其他明确且可审计动作 |
| Required Recording 无法保证 | 拒绝启动、明确失败或预先批准的停机动作 |
| Critical Watermark / Required Data 无空间 | 对 Best-effort 显式降级；对 Required 明确拒绝或失败 |
| Replay 条件不完整 | 只允许声明 Data Replay 或带缺失条件的有限复现 |

---

## 6. 上游决策的显式依赖

本文必须区分已批准与候选上游。A-103起草者必须绑定Data Contract v1.0及未来DM批准快照，并回看受影响条款；上游获批不等于本Project/Recipe候选已批准。

| 上游来源 | 本文受影响条款 | 依赖内容 | 当前状态 |
|---|---|---|---|
| DC-1 ~ DC-12 | PRJ-009、PRJ-010、PRJ-012、PRJ-032 | Parameter/资源的单位、坐标、时间、精度和 Snapshot 引用语义 | **已批准：Data Contract v1.0；A-103机器投影待落地** |
| DC-13 | PRJ-010、PRJ-032 | lineage 与多输入实际来源；Replay/复现的来源可追溯 | **已批准：Data Contract v1.0；A-103机器投影待落地** |
| DC-14 | PRJ-032 | Execution Reproduction 的版本化 `ComparisonProfile` | **已批准：Data Contract v1.0；A-103引用位置与测试待落地** |
| DM-6、DM-9、DM-10、DM-15 | PRJ-024 ~ PRJ-030 | `ExternalEffectRecord`、确认/unknown、Required Evidence Gap 与崩溃边界 | **已批准：[DR-DM-E-001](./decisions/DR-DM-E-001.md)** |
| DM-7、DM-8、DM-11、DM-12 | PRJ-012 ~ PRJ-018、PRJ-025、PRJ-031 | `ArtifactRef`、不可变 Artifact、Catalog/Retention 与不可达才可删除 | **已批准：[DR-DM-S-001](./decisions/DR-DM-S-001.md)；OD-1仍开放** |
| DM-13 | PRJ-032 | ReplayOrigin、新身份/新时钟域、Replay 分级 | **已批准：[DR-DM-S-001](./decisions/DR-DM-S-001.md)** |
| OD-1 | PRJ-031 | 自动物理删除的权威根集合与 GC 算法 | **开放；不得由 A-103 代选** |

若上游 Decision Record 改变上述语义，Contract Editor 必须重新评审相应 `PRJ-*` 条款；不得以“Project Schema 已写好”为由维持冲突定义。

---

## 7. 待定项的Gate A处置

机器Schema已冻结Gate A必须使用的稳定ID、Revision引用、参数目标引用、Capability和策略位置；下列物理/产品问题继续留给后续专门规格，不得由第一个实现者顺手决定：

1. 机器可读 Schema 的具体字段名、枚举编码、ID 编码和规范化规则；
2. Project、Workflow、Recipe 与 Deployment 是否共用一种 Revision Envelope，以及 Envelope 的物理布局；
3. Recipe 参数目标的稳定寻址格式和 Parameter Schema 组合规则；
4. Deployment 包的物理归档容器、分块、压缩、加密、签名算法、证书和信任根；
5. Artifact/Project/Run 元数据使用何种数据库或对象存储；
6. Workflow Schema 与 Project Schema 的物理拆分、内嵌或外部引用编码；
7. 细粒度权限、秘密值、凭据引用和部署环境覆盖层；
8. `OD-1` 的引用图清理算法；
9. 跨 Major 迁移工具与长期兼容窗口；
10. UI Workspace 私有状态的独立格式和生命周期。

这些待定项不阻塞Replay→Mock→Sink纵向链路，但任何实现若需固化其中一项，必须先提出对应ADR/RFC或目标规格修订。特别是OD-1未关闭前，不得对生产Artifact启用自动物理删除。

---

## 8. 最小 Conformance 场景

以下场景定义A-103 Schema/迁移测试的最低入口；机器Schema与语言无关向量已经建立，但尚未连接产品实现，故只能宣称候选覆盖完整，不能宣称Runtime/Studio Conformance已经通过。

| ID | 场景 | 可判定结果 |
|---|---|---|
| **PRJ-CT-001** | 重命名 Project、Workflow、Recipe 和资源显示名 | 所有逻辑 ID 与 Revision 引用保持不变；Deployment/Run 可解析同一对象 |
| **PRJ-CT-002** | 编辑已发布 Recipe 参数 | 原 Revision 不变，产生新 `recipe_revision_id`；已启动 Run 仍引用旧 Snapshot |
| **PRJ-CT-003** | 在 Run 执行期间修改 Studio 工作副本 | RunRecord 中 Project/Workflow/Recipe/资源 Snapshot 不变 |
| **PRJ-CT-004** | 导入同 Major 旧 Project Schema | 只迁移副本；原输入哈希不变；生成含步骤与警告的 Migration Report |
| **PRJ-CT-005** | 打开新 Major或包含未知必需字段的 Project | 明确拒绝并给出字段/版本诊断；不生成猜测后的可部署结果 |
| **PRJ-CT-006** | Project/Deployment 包含绝对路径或未声明外部引用 | 校验拒绝；不得从本机环境隐式补齐 |
| **PRJ-CT-007** | 目标 Runtime 缺少必需插件版本、授权 Feature、驱动或加速器能力 | 部署前和加载时均拒绝；不静默选择替代实现 |
| **PRJ-CT-008** | Required Recording 失败但 Actuation 可能已生效 | 产生正式 Evidence Gap 事实，并命中测试 Project 登记的停线/隔离/人工处置策略，而非只写普通失败日志 |
| **PRJ-CT-009** | Actuation 确认丢失 | 状态保持 `unknown`；策略不盲目重发，并选择已登记的查询/人工/失败路径 |
| **PRJ-CT-010** | Recording、RunRecord 或 Deployment 仍引用资源 Artifact | Retention dry-run 判定不可物理删除；Project 删除不等于 Artifact 立即删除 |
| **PRJ-CT-011** | 用不完整版本闭包请求 Execution Reproduction | 系统明确降级为 Data Replay 或列出缺失条件，不声称结果完全可复现 |
| **PRJ-CT-012** | 未签名或签名状态无法验证的 Deployment | 信任状态不能为 trusted；是否拒绝由显式部署信任策略决定，不由包解析器猜测 |

---

## 9. A-103 提升条件

以下是`A-103 Minimal Project Schema`进入Human批准前的条件；这些条件已经由收口包证据与[DR-PROJECT-GATEA-001](./decisions/DR-PROJECT-GATEA-001.md)闭合，保留本节作为批准依据与后续回归检查：

1. DC-S/DC-T、DM-L/DM-E/DM-S 按 Gate 规则完成批准，本文 §6 绑定确切 Decision Record 与不可变快照；D8-A与C-PROJECT正交，不作为本契约提升条件；
2. C-WORKFLOW 最小预候选已给出可引用的 Workflow/Parameter/Policy 条款 ID，本契约不自行定义节点执行语义；
3. C-PROTOCOL 最小预候选已给出 Capability、错误和部署校验诊断的可引用条款 ID；这里只要求预候选可定位，不建立A-103对A-104产出的隐藏依赖；
4. 单一 Contract Editor 被授予 `contracts/project-schema/**` 写集，其他分析者与 Reviewer 保持只读和独立；
5. 产出机器可读的最小 Schema、至少一个当前样本、一个同 Major 旧样本、一个未知必需字段拒绝样本和一个绝对路径拒绝样本；
6. 每个 `PRJ-*` 条款映射到 Schema 路径、验证规则或明确的“仅语义、无物理字段”说明；
7. 迁移只作用于副本，产生可比较 Migration Report，并由自动化测试证明原输入未覆盖；
8. 最小 Conformance 至少覆盖 PRJ-CT-001 ～ PRJ-CT-012，未实现项必须以显式 Gate/Waiver 记录，不得默认为通过；
9. 物理归档格式、签名算法、数据库和 UI 私有状态仍保持在本契约非范围，除非另有已批准 ADR/RFC；
10. Reviewer 能仅依据契约快照、样本和测试输出判定 PASS/BLOCK，不需要询问 Editor 的私有意图。

本工作项已形成机器Schema、当前/旧版/负向样本及PRJ-CT-001～012向量，并由[DR-PROJECT-GATEA-001](./decisions/DR-PROJECT-GATEA-001.md)批准Gate A最小范围。该批准不等于完整v1.0兼容承诺，也不单独授权尚未满足自身依赖的A-2xx实现。

## 9.1 已批准的Gate A范围

经[DR-PROJECT-GATEA-001](./decisions/DR-PROJECT-GATEA-001.md)批准的范围为PRJ-001～PRJ-032及`contracts/project-schema/**`的机器投影，限于稳定身份、不可变Revision、显式引用闭包、Run Snapshot、资源ArtifactRef绑定、Capability校验、同Major副本迁移、未知必需语义/绝对路径拒绝和Policy引用位置。明确排除归档容器、签名/证书算法、数据库、秘密、UI Workspace、跨Major迁移和OD-1自动删除算法；不等于完整Project/Recipe Contract v1.0。

---

## 10. 变更记录

| 版本 | 主要变更 |
|---|---|
| v0.1 Gate A批准状态同步 | DR-PROJECT-GATEA-001限范围批准PRJ-001～PRJ-032及机器投影；绑定DM-E/DM-S批准状态，保留物理包、安全、数据库、UI和OD-1排除项 |
| v0.1 A-103候选提升 | 增加Project JSON Schema、Migration Report Schema、当前/旧版/未知字段/绝对路径样本与PRJ-CT-001～012向量；登记Gate A范围与后续ADR边界；保持未批准 |
| v0.1 | 建立 C-PROJECT 最小预候选：稳定 PRJ 条款、四类身份/Revision、资源引用、迁移兼容、Project/Job Policy 映射、上游候选依赖、Conformance 场景与 A-103 提升条件；不选择归档、签名算法、数据库或 UI 私有格式 |
