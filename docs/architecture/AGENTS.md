# AGENTS.md — QiVision 软件平台设计仓库

## 仓库性质

本目录是 **QiVision Platform代码仓库中的`docs/architecture`设计与契约子树**。平台源码和构建入口位于仓库根及其他顶层目录；本子树只维护架构、契约、工程治理和调研资料，不在这里放产品源码。

本子树的任务是维护架构、契约、工程治理和调研资料。除非工作项明确授权，不在此目录创建平台源码、下载依赖或写入构建产物；产品构建从代码仓库根执行。

## 权威文档层级

1. `QiVision通用视觉平台_总体架构设计_v0.4.md`：唯一产品/架构主干。
2. 五项长期契约规格：Data、Platform Protocol、Workflow、Plugin、Project/Recipe；当前Data Contract v1.0已批准发布，Platform Protocol、Workflow、Project/Recipe已形成并批准带机器Schema与Conformance向量的Gate A最小范围快照（不是完整v1.0），Plugin尚无正式契约草案。
3. 专题子文档：WPF/Runtime 技术方案、第三方插件体系、模块边界、AI 协作规范。
4. Gate 实施准备和模板：执行层，不覆盖长期架构决定。
5. 行业调研：决策证据，不是 QiVision 的规范来源。

发生冲突时必须报告并修正文档，不得在不同文件保留两套“都算对”的规则。

## 当前文档地图

| 文档 | 角色 |
|---|---|
| `QiVision通用视觉平台_总体架构设计_v0.4.md` | 唯一架构主干、产品边界、Gate 与决策登记 |
| `QiVision_Data_Contract_Specification_v1.0.md` | **已发布Data Contract v1.0**；DC-1～DC-14分别由DR-DC-S-001与DR-DC-T-001批准 |
| `QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md` | C-WORKFLOW A-102 Gate A最小范围由DR-WORKFLOW-GATEA-001批准；不是完整v1.0 |
| `QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md` | C-PROJECT A-103 Gate A最小范围由DR-PROJECT-GATEA-001批准；不是完整v1.0 |
| `QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md` | C-PROTOCOL A-104 Gate A最小范围由DR-PROTOCOL-GATEA-001批准；未选择Transport/Codec且不是完整v1.0 |
| `QiVision_数据模型与数据管理架构_v0.1.md` | DM-1～DM-16由DR-DM-L-001、DR-DM-E-001、DR-DM-S-001批准；GC算法OD-1开放 |
| `QiVisionStudio_WPF与CPlusPlusRuntime技术方案_v0.1.md` | Studio/Runtime 实施专题 |
| `QiVision_3D_Viewer架构与验证方案_v0.1.md` | D8 候选：WPF Host、原生 Core、Transport 与性能验证 |
| `QiVision第三方插件体系设计_v0.1.md` | 插件类型、隔离、ABI 与开放策略专题 |
| `QiVision_模块边界与依赖规则_v0.1.md` | 工程模块、允许依赖、写入所有权和架构检查 |
| `QiVision_AI协作开发与审查规范_v0.1.md` | 多 Agent 角色、Duo 模式、证据和审查门 |
| `QiVision_Gate_A_实施准备与任务依赖_v0.1.md` | Gate A 入口/退出、任务 DAG 和制品清单；不代表已开工 |
| `商业工业视觉平台_跨平台策略调研_v0.1.md` | 外部行业参照，资料截至 2026-08，立项前复核 |
| `templates/*.md` | MODULE、WORK ITEM、REVIEW REPORT、DECISION RECORD 模板 |
| `README.md` | 用户入口和当前状态索引 |

历史版本已清理。除非用户明确要求，不创建 `_v0.2`、`_v0.3` 等并存副本；直接修订当前文件，在元信息和变更记录中登记。

## 已冻结架构约束

- Studio：Windows、C#/.NET/WPF。
- Runtime：C++，Windows/Linux，后续 Linux ARM64。
- Studio 与 Runtime 始终独立进程；Debug Runtime 是会话子进程，Production Runtime 是独立服务。
- WPF 只属于 Studio 表现层，不进入 Runtime、算法库、插件、项目格式和协议。
- 现有 QiVision 算法 C ABI 只由 Runtime Algorithm Adapter 调用；Studio 不 P/Invoke 算法 ABI。
- 三层接口必须区分：Algorithm C ABI、Platform Protocol、语言 SDK/绑定。
- Platform SDK、Plugin SDK、Algorithm SDK 是三个不同产品。
- 控制流与数据流分开；Job Orchestration 与 Inspection Pipeline 分开。
- 插件是装载/版本/授权单元，节点是执行角色，二者正交。
- WPF、Viewer、画布、算法、相机和通信实现可替换；五项长期契约不可随意变化。
- 客户差异进入 Project、Recipe、插件、模板和上层应用，不进入 Runtime Core、Platform Protocol 与长期 Data Contract。

## 3D Viewer 当前状态

- D8-A 已由[`DR-D8-A-001`](./decisions/DR-D8-A-001.md)批准：WPF 只做 Viewer Host，重型点云由原生 `Viewer3D.Core` 渲染，数据经独立、宿主中立、可替换的 `Viewer3D.Transport`。
- D8-B 尚待 Gate A：使用相同 Native Core 比较 `HwndHost`、`D3DImage`/合成和必要时的独立 Viewer 进程。
- D8-A批准只包含Host/Core/Transport责任边界；不包含D3D11等GPU后端、宿主形态、第三方渲染库、性能预算、隔离等级、具体Transport机制或物理部署形态。
- D8-B不能因第一条路径通过提前结案；HwndHost与合成路径必须有可比较证据，或缺失路径有经人类批准的Waiver。
- 静态点云旋转不能代替动态更新性能；必须分别测试 1/5/10/30 Hz、本机共享内存和远程 LOD。
- 不得将“厂商提供 WPF/.NET 控件”写成“厂商完整 Studio 使用 WPF”，除非有官方明确证据。

## Gate A 开工边界

- Data Contract DC-1～DC-14已批准并形成v1.0语义快照；DM与三份Gate A契约范围也已批准，消费者生产实现仍须等待其余环境、数据、硬件和任务入口。
- 数据管理DM-1～DM-16已形成批准的Gate A依赖快照；OD-1仍开放且生产Artifact自动物理删除未获授权。
- Workflow、Project/Recipe、Platform Protocol已由A-102～A-104补全机器定义和Conformance入口，并获Human Contract Owner限范围批准；Gate A范围批准不等于完整契约v1.0发布。
- Gate A生产开工采用“基础治理门 + 按工作项局部门”：G-01（入口#4仓库与Bootstrap）和G-02（入口#5治理机制）是每个生产Work Item必须满足的开工门。G-03（入口#12 Review Eval）用于校准Reviewer模型与推理强度，并在Gate A退出前关闭；它不作为A-2xx编写、构建和测试的全局前置。
- 入口#1～#3、#5的任务实例、#6～#8和#11只约束实际消费对应契约、模块、环境、数据或Viewer边界的工作项；依赖链必须传播上游适用门。工作项只有在G-01/G-02、全部直接或继承适用的局部门以及直接依赖均有可恢复证据时才可标记`READY`，否则为`BLOCKED`；经消费关系证明不适用的入口标记`NOT_APPLICABLE`。G-03未关闭必须如实登记，但不得单独把实现工作项改成`BLOCKED`。
- 入口#9只阻塞A-302及明确作出性能承诺的工作项；入口#10只阻塞A-303/D8-B。二者不得阻塞不依赖目标机、GPU、3D样本或性能事实的A-2xx。
- 具体A-201～A-212依赖闭包、状态和证据判定由Gate A实施准备与入口状态页维护；本节同步治理边界，不改变任何已批准契约、Decision Record或长期模块边界，也不代表Human Approval。

## Data Contract 当前状态

[`QiVision_Data_Contract_Specification_v1.0.md`](./QiVision_Data_Contract_Specification_v1.0.md)的DC-S（DC-1～8、DC-11～12）已由[`DR-DC-S-001`](./decisions/DR-DC-S-001.md)批准，DC-T（DC-9、DC-10、DC-13、DC-14）已由[`DR-DC-T-001`](./decisions/DR-DC-T-001.md)批准。14项共同构成Data Contract v1.0语义快照；不得因本契约完成而宣称DM、其他契约或Gate A全部满足。

修订稿的关键边界：

- 逻辑语义与 C ABI/内存布局分开；
- frame 使用有根森林，`world` 可选；
- `T_target_source` + 列向量；
- 时间携带 clock domain、质量和可选设备原始时间；
- 派生/融合数据使用 data_id、stream_id、producer 和 lineage；
- Pixel/Metric 2D 类型分开，几何/标定为 float64；
- DepthMap 不强制与其他图像同分辨率，映射必须显式；
- 跨平台结构等价严格判定；数值等价只能引用版本化ComparisonProfile，不得使用平台全局隐式容差。

SDK Interface、Platform Protocol Payload、Plugin ABI和Recording Format现在必须绑定Data Contract v1.0起草其机器投影，但各自仍须独立评审、批准和Conformance，不能把C-DATA批准当作自身批准。

## 数据模型与管理当前状态

[`QiVision_数据模型与数据管理架构_v0.1.md`](./QiVision_数据模型与数据管理架构_v0.1.md)的DM-L、DM-E与DM-S已分别由[`DR-DM-L-001`](./decisions/DR-DM-L-001.md)、[`DR-DM-E-001`](./decisions/DR-DM-E-001.md)、[`DR-DM-S-001`](./decisions/DR-DM-S-001.md)批准，DM-1～DM-16全部形成Gate A快照；引用图GC算法OD-1仍开放。实现者不得自行创建全局万能`DataManager`，也不得让数据库、文件格式或第三方存储产品反向定义公共数据语义。

候选规则：

- DataObject发布后不可变；data_id、buffer_handle、artifact_id/content_hash分离；
- 热路径沿有界Workflow Edge传受控引用，不经过数据库和全局注册表；
- Production、Preview、Recording Staging及按需Plugin/Export Session资源池的预算、队列和指标隔离；
- Preview非阻塞短租约，复制/LOD后释放生产租约，后续压缩/IPC不得钉住Production Buffer；
- RunRecord/Catalog存摘要和DataRef/ArtifactRef，不嵌入图像/点云大BLOB；
- Required与Best-effort Recording的失败语义分开，缺失不得静默；
- generation检测已安全释放后的陈旧引用；跨进程心跳超时只能隔离，确认持有进程死亡/映射关闭后才可复用；
- Actuation关键路径不等待磁盘；Artifact身份排除创建时间、存储位置和物理分块布局；
- `DataPublicationPort`的存在、职责与非阻塞发布不变量已由DM-16批准；Profile取值已由DM-6批准，Gate A机器定义已由DR-WORKFLOW-GATEA-001批准；IDL/ABI与具体线程/Transport实现仍开放。

## AI 开发准备规则

- 本目录只准备设计和执行规范；`QiVision_Gate_A_实施准备与任务依赖_v0.1.md` 明确标记为“未开工”。
- 后续代码仓库创建后，一个工作项只有一个 Builder；Reviewer 第一轮只读。
- 工作项必须列出 write_set/read_only/protected、契约快照、测试命令、验收和 Evidence Pack。
- 多 Agent 只并行独立工作流；同一契约、公共 IDL、根构建文件不得并行写。
- GPT-5.6 Sol High 是普通审查基线，XHigh 用于契约、ABI/Protocol、并发、内存、安全与发布 Gate；最终以 QiVision Review Eval 决定。
- 长期架构正文不记录执行负责人和计划日期；执行任务系统记录这些管理信息。**契约/架构批准记录是例外**：批准人、批准时间、被批准版本哈希和证据必须进入长期Decision Record。

## 契约与架构批准记录

- 人类对DC、DM、D8-A等契约级/架构级决策的批准，必须使用`templates/QiVision_DECISION_RECORD_TEMPLATE.md`，保存为`decisions/DR-<scope>-<NN>.md`；首次批准时再创建`decisions/`目录，不为尚未发生的批准伪造记录。
- Decision Record至少包含：逐项结果、Human Approver及角色、UTC时间、源文档路径/版本/SHA-256或commit、**可恢复的不可变源快照**、审查与证据引用、生效版本、条件和取代关系。
- 本子树进入Git后，批准记录优先引用可恢复的不可变commit/tag；若批准发生在提交前或外部系统不能保证历史可恢复，仍必须把精确源文件复制到`decisions/snapshots/<sha256>/`。仅记录哈希而没有可恢复内容不够。
- AI/Reviewer可以准备Decision Record草稿，但不得自行填写“APPROVED”或冒充人类批准。Reviewer的`PASS`不是批准。
- 规格清单中的`☐`只作索引。批准后写成指向Decision Record的`☑ DR-...`；没有记录、不可变快照或源哈希不匹配时不得标记已批准。
- 哈希对象是**批准前的候选源快照**；批准后仅更新清单索引/状态元信息会改变当前文件字节，不要求它与旧快照逐字节相同。但任何规范性正文、推荐值或决策范围变化，都必须把受影响项重新标为候选并创建新的Decision Record，不能沿用旧批准。
- Decision Record发布后追加保持不变；纠正或撤销通过新的记录`supersedes`旧记录，不原地改写历史结论。
- 一个批次可以使用一份Decision Record，但必须逐项列出每个DC/DM/架构决策的结果，禁止“整份文档默认全批”。

## 下游约束落地台账

目标规格起草者必须读取本表和来源条款。状态只有在目标规格出现可定位条款ID及相应测试/证据入口后，才能从“待落地”改为“已落地”。来源的批准状态逐行登记；未批准来源和未批准目标都不能被描述为已冻结事实。

| 来源约束 | 必须落入的目标 | 必须体现的内容 | 当前状态 |
|---|---|---|---|
| DC-1～DC-8、DC-11～DC-12 | SDK Interface、Platform Protocol、Plugin ABI、Recording Format | 单位/坐标/无效值/精度的字段、转换和Conformance | **来源已批准：DR-DC-S-001；目标待落地与独立批准** |
| DC-9～DC-10 | SDK Interface、Platform Protocol、Plugin ABI、Recording Format | 时钟域、时间质量、事件语义、ClockMapping、TemporalModel与Conformance | **来源已批准：DR-DC-T-001；目标待落地与独立批准** |
| DC-13 | DataHeader/lineage编码、Workflow Contract、RunRecord Schema | producer、直接输入角色、多输入实际来源、流实例与序号边界 | **来源已批准：DR-DC-T-001；Workflow/Protocol预候选已登记依赖，机器定义与RunRecord待落地** |
| DC-14 | Algorithm/Node Manifest、Conformance向量、Gate验收规格 | `ComparisonProfile` ID/版本/哈希、用途、字段规则、NaN/旋转/集合/非确定性与not_comparable判定 | **来源已批准：DR-DC-T-001；Workflow/Protocol已有测试入口，Manifest与向量待落地** |
| DM-4 | SDK Interface、Plugin ABI、隔离Plugin Protocol | View/Lease作用域、holder/session、超时隔离、确认死亡/解绑后回收 | **来源已批准：DR-DM-L-001；目标待起草与独立批准** |
| DM-6、DM-9、DM-10、DM-15 | Workflow Contract、Sink/Plugin Contract、RunRecord Schema、Platform Protocol事件、Project/Recipe Contract | `ExternalEffectRecord`、确认语义、unknown/幂等、`RequiredEvidenceGapAfterActuation`及处置策略映射 | **来源已批准：DR-DM-E-001；Workflow/Protocol/Project Gate A投影已批准，Plugin/RunRecord物理机器定义待起草** |
| DM-16 | Workflow Contract | `DataPublicationPort`、受控获取能力、调度线程有界非阻塞且不内联订阅者 | **来源已批准：DR-DM-L-001；Workflow Gate A机器定义与测试已由DR-WORKFLOW-GATEA-001批准，Profile由DR-DM-E-001中的DM-6冻结；IDL/ABI待后续规格** |
| DM-7~DM-8、DM-11~DM-13 | Recording Format、Storage MODULE、Project/Recipe Contract | Artifact引用、Catalog、Retention、Replay与持久化边界 | **来源已批准：DR-DM-S-001；Project/Protocol Gate A投影已批准，Recording/Storage目标待起草，OD-1开放** |
| D8-A | Viewer3D Core/Host/Transport MODULE | WPF Host与原生渲染责任边界，不夹带GPU API或宿主选择 | **来源已批准：DR-D8-A-001；目标MODULE待落地** |
| OD-1 | Retention ADR/RFC | 根集合、并发一致性、资源预算、恢复、Legal Hold与误删防护 | 开放；生产自动删除前必须关闭 |

## 编辑规则

### 架构语义优先

- 人工审查优先判断架构含义、公共契约、模块边界、可观察正确性、内存/并发安全、数据完整性、兼容性、跨平台、安全和有明确预算时的性能。
- 只有具备适用条款和可复现影响的 P0/P1 实质缺陷可以阻塞实现或合并。P2 进入待办；纯格式、措辞、排版和个人偏好不得升级为 Finding。
- Markdown 排版、链接展示、文件命名、标题顺序、Base64/编码表示、哈希清单和 Evidence 封装只用于自动化防损坏，不是架构优先事项，也不得因为“更完整”而反复扩写文档。
- 上述机械问题只有在已经造成内容丢失/损坏、必需机器制品不可解析或歧义、构建/测试链路中断、安全问题，或者批准源无法恢复时才可阻塞；否则自动修复或登记非阻塞待办。
- 证据缺失只使对应主张保持 `NOT_VERIFIED`，不得连带阻塞与该证据无依赖关系的实现。隔离 Spike 回答既定技术问题后即收口，未解决的生产要求进入正式 Work Item。

- 先读目标文件、上游主干和直接关联文档，再修改。
- 主干只保留产品/架构事实；专题细节使用链接，不复制整节。
- 每份正式文档头部使用元信息表；实质变化更新状态/日期/变更记录。
- 规范性文字优先使用“必须/不得/可以/建议”，避免模糊的“尽量/一般”。
- 规格中的示例不能暗中升级为唯一实现；逻辑语义和物理编码必须标明边界。
- 不编造性能阈值、硬件支持或兼容承诺。没有测量就登记为待测 Gate。
- 商业厂商和 OpenAI 能力等可能变化的事实需要当前官方来源和日期；调研引用不升级为架构事实。
- 新增/重命名文档后同步 `README.md`、本文件和直接引用者。
- 新增或实质重绘的图必须遵守[`QiVision_UML2_图示规范_v1.0.md`](./QiVision_UML2_图示规范_v1.0.md)：
  使用与语义一致的 UML 2.0 图种和 PlantUML 源，不得用 Component `<<activity>>` 伪装活动图。
- 不删除用户资料；本目录无 Git，删除前必须获得明确授权。

## 验证要求

每次编辑后至少执行：

1. UTF-8 读取检查，确认没有乱码；
2. Markdown 本地链接连通性检查，包括子目录；
3. UML 2.0/PlantUML 围栏与 `@startuml`/`@enduml` 成对检查，并在可用时执行真实解析器；
4. 用 `rg` 搜索旧术语和冲突结论；
5. 检查 README 的事实状态是否与权威文档一致；展示性排序和措辞不作为阻塞项。

PowerShell 本地链接检查示例：

```powershell
Get-ChildItem -Recurse -Filter *.md | ForEach-Object {
  $source = $_.FullName
  $directory = $_.DirectoryName
  $text = Get-Content -LiteralPath $source -Raw -Encoding utf8
  [regex]::Matches($text, '\]\((?!https?://|#)([^)#]+\.md)(?:#[^)]+)?\)') | ForEach-Object {
    $target = [System.IO.Path]::GetFullPath((Join-Path $directory $_.Groups[1].Value))
    if (-not (Test-Path -LiteralPath $target)) { "MISS $source -> $target" }
  }
}
```

若验证脚本本身失败，不得宣称对应检查已经通过；仅当它暴露实际损坏或阻断本工作项必需链路时才阻塞，否则记录为机械检查未验证。

## 相关代码库

`C:\Users\zqfly\Desktop\QiVision` 是现有算法库，包含成熟 2D 算法、`qivision_c` C API 和 Python 绑定。它不属于本设计目录。平台文档只通过 Algorithm Adapter 和公开 C ABI 描述接入，不引用算法库私有 C++ 类型。
