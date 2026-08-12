# WI-STUDIO-UI-ARCH-001 — Studio UI 组件与节点编辑器架构候选

| 项目 | 内容 |
|---|---|
| Work Item | `WI-STUDIO-UI-ARCH-001` |
| 标题 | 形成可长期演进且不拥有 Runtime/Workflow 语义的 Studio UI 与图形化节点编辑器架构候选 |
| 状态 | Ready |
| Builder | Claude（唯一 Builder） |
| Reviewer | Codex（独立语义 Reviewer；第一轮只读） |
| 依赖 | 初始基线`main@13c266f`；Data Contract现已发布v1.0，其余契约仍为未批准候选；本任务不得把上游批准外推为Studio生产实现授权 |
| 风险等级 | Architecture / Contract-adjacent |

## 1. 目标

新增 `docs/architecture/QiVision_Studio_UI组件与节点编辑器架构_v0.1.md`，明确 QiVision Studio 的 UI 模块、状态所有权、图形化工作流编辑、节点目录、Schema 属性编辑、Undo/Redo、Viewer 联动和第三方 UI 扩展边界。完成后，新的 WPF Builder 能只依据该文档判断控件应放入哪个模块、哪些能力自研、哪些可采购，以及任何 UI 实现不得反向定义 Workflow、Project/Recipe、Data 或 Platform Protocol 语义。

本产出是**专题架构候选，不是第六项长期契约，不是 D9 选型决定，也不授权 Studio 生产实现**。

## 2. 非目标

- 不修改或批准 Data、Workflow、Project/Recipe、Platform Protocol、Plugin Contract。
- 不选择 yFiles、Syncfusion、DevExpress、自研 Canvas 或任何 Dock/属性表/Viewer 产品；D9 保持待验证。
- 不提交 WPF/XAML、C#、C++、IDL、Schema、项目样本或构建依赖。
- 不定义 Runtime 调度、节点执行、Buffer、Preview Transport、3D 渲染后端或进程隔离实现。
- 不把画布布局、Dock、选中项、展开状态、临时调试状态写入生产 Project/Deployment 契约。
- 首版不允许第三方 Runtime Plugin 注入任意 WPF `UserControl`、程序集或代码到 Studio 进程。
- 不发明全局 `UIComponentManager`、Service Locator 或持有全部 UI/文档状态的万能单例。
- 不为商业控件写未经当前官方资料复核的价格、许可或平台支持结论。

## 3. 输入与权威依据

| 输入 | 使用范围 |
|---|---|
| `AGENTS.md`、`docs/architecture/AGENTS.md` | 权威顺序、候选状态、Gate A 与编辑规则 |
| `QiVision通用视觉平台_总体架构设计_v0.4.md` §3/§4/§8/§9/§15/§16/§19 | Studio 产品职责、控制/数据面、Job 与 Inspection Pipeline、D9、不可替换契约 |
| `QiVision_模块边界与依赖规则_v0.1.md` §4/§7/§9/§10/§17 | `S-CLIENT/S-DOMAIN/S-SHELL/S-EDITOR/S-VIEW2D/S-VIEW3D-HOST`、依赖方向和绘图约定 |
| `QiVisionStudio_WPF与CPlusPlusRuntime技术方案_v0.1.md` §3～§7/§16 | 现有 WPF 分层、Documents/WorkflowEditor/PropertyEditor、500节点原型场景和 D9 候选；不得复制整节 |
| `QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md` WF-001～WF-091 | 节点、端口、DAG、状态、取消、超时和发布事实的候选语义；文件未批准且明确排除 UI |
| `QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md` §2～§5 | Draft/Revision/Deployment、参数与Artifact引用候选；Studio Workspace 私有状态明确非范围 |
| `QiVision_Data_Contract_Specification_v1.0.md` DC-1～DC-14 | Viewer、端口和属性必须投影的已批准数据语义；不得复制或重定义，也不因该上游获批而宣称Studio或其他契约已批准 |
| `QiVision_3D_Viewer架构与验证方案_v0.1.md` | `S-VIEW3D-HOST` 与 Native Core/Transport 边界；D8-A已批准责任边界，D8-B宿主与性能路线仍待实测 |
| `QiVision第三方插件体系设计_v0.1.md` | Runtime Plugin 与未来 Studio Extension 的边界；不得混成一个 SDK |

发生冲突时停止并形成 Finding，不自行选择一份“更方便实现”的解释。候选条款只能写成“消费/投影的候选语义”，不得描述为冻结事实。

## 4. 写入范围

```yaml
write_set:
  - docs/architecture/QiVision_Studio_UI组件与节点编辑器架构_v0.1.md
  - docs/architecture/README.md
  - docs/architecture/AGENTS.md
  - docs/work-items/WI-STUDIO-UI-ARCH-001_Studio_UI_Node_Editor_Architecture.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-STUDIO-UI-ARCH-001/**
read_only:
  - AGENTS.md
  - docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md
  - docs/architecture/QiVision_模块边界与依赖规则_v0.1.md
  - docs/architecture/QiVisionStudio_WPF与CPlusPlusRuntime技术方案_v0.1.md
  - docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Data_Contract_Specification_v1.0.md
  - docs/architecture/QiVision_3D_Viewer架构与验证方案_v0.1.md
  - docs/architecture/QiVision第三方插件体系设计_v0.1.md
protected:
  - contracts/**
  - decisions/**
  - docs/modules/**
  - docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md
  - docs/architecture/QiVision_模块边界与依赖规则_v0.1.md
  - docs/architecture/QiVisionStudio_WPF与CPlusPlusRuntime技术方案_v0.1.md
  - docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Data_Contract_Specification_v1.0.md
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - Directory.Build.props
  - global.json
  - studio-dotnet/**
  - runtime-cpp/**
```

任何新增写路径必须由 Orchestrator 先更新本任务包。不得通过编辑上游文档消除本任务发现的矛盾。

## 5. 必须形成的设计内容

### 5.1 定位与模块所有权

文档必须区分并给出允许依赖：

- `S-CLIENT`：无 WPF 的 Platform Client；
- `S-DOMAIN`：Studio 文档与用例语义，不持有 View；
- `S-SHELL`：窗口、Dock、命令路由、主题和工作区组合；
- `S-EDITOR`：Workflow Editor、Node Catalog、Property Editor、Validation/Diagnostics 投影；
- `S-VIEW2D`：2D 显示、ROI、Overlay 与坐标投影；
- `S-VIEW3D-HOST`：只承载 Native Core，不逐点托管渲染；
- 内部 Design System：主题 Token、图标、本地化、可访问性和通用展示控件。

Node Catalog、Property Editor 等可以作为 `S-EDITOR` 内部组件描述；除非证明具有独立生命周期、发布和依赖集合，不得擅自新增顶层长期模块 ID。

### 5.2 四种状态必须分开

至少给出一张权威所有权矩阵：

1. **Workflow Semantic Model**：节点、端口、连接、参数与候选 Workflow 语义；
2. **Editor Layout Sidecar**：位置、折叠、分组、视口、颜色等非执行布局；
3. **Studio Workspace State**：Dock、选中项、展开状态、搜索、临时 Undo/Redo 与窗口状态；
4. **Runtime Observation Overlay**：节点状态、耗时、错误、断点/探针显示，是运行事实的只读投影。

不得把 2～4 写回 Workflow 运行语义。布局是否进入 Project 包以及其版本方式只能登记为 `SUI-OD-*`，不得替 Project/Recipe Contract 做决定。

### 5.3 图形化/节点式编程

必须明确 QiVision 支持图形化节点编辑，但 Studio **不实现第二套执行引擎**。画布只能编辑和验证候选 Workflow Model，执行始终由 Runtime 完成。

设计至少覆盖：Node Catalog/搜索分类、强类型端口、连线预检查、框选/分组、复制粘贴、子图/子流程的展示边界、错误定位、只读运行态、断线和 Runtime 版本错配。不得从 UI 连线行为反向发明 Workflow Contract 条款。

### 5.4 NodeDescriptor 与属性编辑器

- NodeDescriptor/Manifest 只作为候选公共描述的投影来源；不冻结 JSON/IDL/C# 类型。
- Property Editor 由版本化 Parameter Schema/约束生成；不得要求第三方插件提供任意 WPF 控件才能配置。
- 必须定义缺失插件、未知字段、只读参数、敏感参数、动态可见性、验证错误和多选批量编辑的表现边界。
- 单位、坐标、枚举、范围和 ComparisonProfile 只能引用对应契约/Manifest，不能在 UI 私设第二套真相。

### 5.5 Canvas Adapter 与自研/采购边界

定义内部、可替换的 Canvas Adapter 责任面，例如视口、命中测试、选择、拖拽、连线手势、布局与可视化虚拟化；名称可调整，但不得成为公共 Platform SDK/项目格式。

必须列明：

- QiVision 自研并拥有：Workflow 映射、命令事务、验证、稳定 ID、序列化边界、调试事实映射；
- 可采购/复用：画布呈现、Dock、通用属性表、主题基础、布局算法；
- 第三方控件类型不得泄漏到 `S-DOMAIN`、Project/Recipe、Workflow Contract 或 Runtime Protocol；
- 替换画布实现不得改变项目与工作流语义。

D9 只给出后续 Spike 的比较维度和退出条件，不得在本任务内选择供应商或承诺授权。

### 5.6 命令、Undo/Redo 与保存

- Undo/Redo 必须基于 Studio Domain 命令/事务，而不是某个 Canvas 控件私有栈成为唯一真相；
- 复合编辑必须原子撤销；保存点、脏状态、自动保存和崩溃恢复边界必须明确；
- 已发布 Revision、已部署 Runtime 和已经发生的 PLC/机器人副作用不可通过 UI Undo 撤销；
- 发布/部署是显式用例，不等同于保存编辑工作副本。

### 5.7 Viewer 与编辑器联动

覆盖 2D ROI/Overlay、3D Picking/Selection、节点输出选择、坐标/单位显示和 Preview 丢帧语义。UI 线程不得承担点云解码、逐点对象创建、压缩、磁盘 I/O 或 Runtime 调度。

必须引用 D8 状态，不能把某个 3D Host、GPU API 或 Viewer 库写成已选定事实。

### 5.8 第三方 UI 扩展边界

首版 Runtime Plugin 只可通过受控描述提供图标、分类、本地化资源键、Parameter Schema 和经过白名单的编辑提示；不得把任意 WPF 程序集加载到 Studio。

未来若开放 Studio Extension SDK，必须作为与 Runtime Plugin SDK 不同的产品、信任边界和发布单元，通过独立工作项设计。本文只登记扩展点和威胁，不设计其 ABI。

### 5.9 横切要求与性能

必须覆盖主题/高DPI/键盘/可访问性/多语言、UI线程调度、取消、异常隔离、遥测脱敏、插件描述不可信输入和离线工程机。

500 节点只作为现有 WPF 技术方案给出的 D9 原型场景，不自动成为产品承诺。不得编造帧率、内存或交互延迟；应定义后续 Spike 要测的操作、数据规模、环境登记和比较方式。

## 6. 必须给出的图表与开放项

正文至少包含：

1. Studio UI 模块/允许依赖导航图；
2. Workflow Semantic / Layout Sidecar / Workspace / Runtime Overlay 四态所有权表；
3. 编辑命令到 Draft、发布 Revision、部署 Runtime 的时序或状态导航图；
4. 自研、采购、适配、禁止泄漏矩阵；
5. `SUI-OD-01...N` 开放项表，每项说明谁决定、需要什么证据、是否阻塞 Gate A。

图必须遵守模块边界 §17。已有权威图只引用，不复制成第二份权威图。

## 7. 验收场景

1. **更换 Canvas**：给定另一画布实现，Workflow/Project候选语义、稳定ID和Runtime执行输入不变化。
2. **缺失插件**：Studio 可只读打开并保留未知节点/参数，不伪造可部署状态；发布被明确诊断阻止。
3. **非法连线**：UI 可在交互期预检查，但最终诊断来自同一候选端口语义，不产生第二套类型规则。
4. **Undo 与外部事实**：撤销编辑不会撤销已部署 Revision、已完成 Run 或 PLC 副作用。
5. **运行态更新**：高频节点状态更新被聚合/节流，只更新 Observation Overlay，不污染 Draft，也不阻塞 Runtime。
6. **Preview 慢/断**：Viewer 卡住、关闭或断线不反压生产；UI 显示缺失/陈旧状态而不伪造最新帧。
7. **2D/3D 联动**：ROI/Picking 只生成受控编辑意图或选择事实，不把 WPF/渲染库类型写入契约。
8. **第三方描述不可信**：超长文本、未知字段、恶意图标/本地化资源、无效Schema不会执行插件代码或破坏Studio进程。
9. **大图原型定义**：500节点的缩放、框选、连线、复制粘贴、状态更新和保存/加载均有待测方法，不提前写假阈值。
10. **跨版本**：新Studio打开旧Draft、旧Studio遇到未知UI布局字段、Studio与Runtime能力错配时都有明确保留/拒绝/降级语义。

## 8. 必须运行

```text
UTF-8 strict decode: REQUIRED
Markdown local links and anchors: REQUIRED
Mermaid fence and static syntax checks: REQUIRED
Candidate/approval wording scan: REQUIRED
Third-party type leakage scan across proposed boundaries: REQUIRED
Governance write_set/protected/Evidence Manifest: REQUIRED
Independent semantic review: REQUIRED
Product build: NOT APPLICABLE（文档任务）
Real Mermaid rendering: run if an existing renderer is available; otherwise NOT_VERIFIED with reason, no automatic Waiver
```

## 9. 完成证据

- 章节到上游条款的 Traceability Matrix；
- 每个图/表的权威来源和“未重复权威图”说明；
- 自研/采购/适配边界表；
- 候选与已冻结事实扫描结果；
- 所有 `SUI-OD-*` 的归属、证据和 Gate 影响；
- 原始机械检查输出与最终 commit 绑定的 Evidence Manifest；
- 独立 Review Report。Reviewer PASS 不是 D9 或任何契约批准。

## 10. 停止条件

- 需要修改五项长期契约、总体架构、模块边界或任一 `MODULE.md`；
- 需要新增公共 IDL/Schema/SDK、生产代码或第三方依赖；
- 设计要求 Runtime Plugin 任意加载 WPF UI 才能成立；
- 画布/Dock/Viewer 产品类型开始进入 Project、Workflow 或 Protocol；
- 需要凭空决定 D9、D8-B、D10 或商业授权结论；
- 与其他任务发生写集冲突；
- 同一根因经一轮修复与第二轮审查仍不收敛。

## 11. Done Checklist

- [ ] 新专题文档、架构 README 和 AGENTS 文档地图同步
- [ ] UI 模块与四态所有权可判定
- [ ] 图形化节点编辑、Property Editor、Undo/Redo、Viewer 与扩展边界完整
- [ ] 自研/采购边界不泄漏第三方类型
- [ ] D9、D8、五项契约和 Gate 状态无虚假批准
- [ ] 所有验收场景有对应条款或明确后续 Spike
- [ ] Evidence Pack 完整并绑定最终 commit
- [ ] 独立 Reviewer PASS
