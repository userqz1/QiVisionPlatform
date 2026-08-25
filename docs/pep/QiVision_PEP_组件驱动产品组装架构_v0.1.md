# QiVision PEP 组件驱动产品组装架构 v0.1

| 项目 | 内容 |
|---|---|
| 状态 | **APPROVED BY DR-PEP-015 · PEP8-S AND PEP8-A AUTHORIZED** |
| 日期 | 2026-08-25 |
| 目标 | 把 PEP 从“确定性产品工程与发布平台”扩展为“组件驱动的软件产品组装平台”，并保留 PEP、子产品 Studio 与 Runtime 的既有进程和契约边界 |
| 当前基线 | `49eb8a181437770504de5812b221e3344b4f359c`；PEP-7 外部审查修复分支，尚未据本文件自动合并或推送 |
| 审批状态 | [DR-PEP-015](../../decisions/DR-PEP-015.md) 已批准精确规范候选 `3e3953a2aa17ee923efb18486eeba47ff8f32834`；当前只解锁 PEP8-S 隔离 Spike 与 PEP8-A 单一 Contract Editor |
| 非范围 | Camera Viewer、2D、DNN、3D 正式产品代码；C-WORKFLOW/C-PLUGIN 的批准；Runtime 算法执行；商业 UI 组件采购；任意脚本/XAML 注入 |

## 1. 结论

QiVision PEP 下一阶段采用**组件驱动的产品组装**，但必须区分两个容易混淆的“组件图”：

1. **PEP Product Composition**：内部 Product Engineer 选择产品 Shell、Studio 功能、Runtime 能力、Viewer、设备管理、模板、品牌和 Product Extension，产出可安装 Product Distribution；
2. **子产品 Workflow**：SI/客户工程师在派生出的 Studio 中连接相机、算法、ROI、结果和设备节点，由独立 Runtime 执行。

PEP 不编辑、调度或执行第二类 Workflow。PEP 可以把 Workflow Editor、Node Catalog、Parameter Schema Renderer 与 Runtime 能力作为产品组件装入子产品，但其运行语义仍归 Platform Core 的 Workflow、Project/Recipe、Plugin 与 Data Contract。

因此，本轮不是把 PEP Workbench 改造成 MERLIC Creator 的复制品，而是让 PEP 能**生产带有这类工程能力的独立子产品**。

## 2. 三层产品关系

```plantuml
@startuml
' UML 2.0 component diagram
title PEP-8 三层产品关系
skinparam componentStyle uml2
skinparam shadowing false
left to right direction

component "PEP Workbench\n产品组件选择 · 产品界面组装\n派生 · 发布 · 追溯" as PEP
component "Derived Product Studio\nProject · Workflow · Recipe\n节点参数自动编辑" as STUDIO
component "Derived Product Runtime\nC++ 实时执行 · 设备 · 算法" as RUNTIME
component "QiVision Forge Engine\n校验 · 求解 · 构建 · 测试 · 打包" as FORGE

PEP --> FORGE : Product Definition + Product Composition
FORGE --> STUDIO : Product Distribution 中的 Studio/Shell
FORGE --> RUNTIME : Product Distribution 中的 Runtime 能力闭包
STUDIO <--> RUNTIME : Platform Protocol
note bottom of PEP
不得直接执行客户 Workflow
不得装载 Runtime Plugin/厂商 SDK
end note
@enduml
```

| 层 | 用户 | 编辑对象 | 自动生成控件的含义 | 执行所有者 |
|---|---|---|---|---|
| PEP Workbench | 内部产品团队 | Product Definition、Product Composition、Product UI Composition | 产品名称、品牌、模块选择、Shell 页面、产品级选项 | Forge 只执行产品工程流水线 |
| 派生子产品 Studio | SI、客户工程师 | Project、Workflow、Recipe、Node Parameters | 节点参数、设备引用、ROI、配方字段 | Studio 只编辑；Runtime 执行 |
| 派生子产品 Runtime | 生产系统 | 已部署不可变配置 | 无 WPF；只消费经验证的机器配置 | C++ Runtime |

## 3. 行业机制如何吸收

| 参照 | 吸收 | 不照搬 |
|---|---|---|
| [Cognex VisionPro Application Wizard](https://docs.cognex.com/vpro_950/web/en/help/html/5bf1ebd6-d023-425c-9d5d-0c5b2e1d7a8c.htm) | 参数类型映射为文本框、复选框、下拉框；从工程生成部署应用；允许逐级进入自定义代码 | 不把 VisionPro 工程或生成代码作为 QiVision 产品身份真相 |
| [MVTec MERLIC Creator](https://www.mvtec.com/doc/merlic/26.03/manual/en-us/Content/Creator/merlic_creator.html) | Tool Library、类型化连接、参数/结果描述、运行调试与自定义 Tool | PEP Workbench 不直接成为客户 Workflow Creator；Runtime 语义不由 UI 定义 |
| [MERLIC Custom Tool execute](https://www.mvtec.com/doc/merlic/5.7/tool_development/Content/Procedure_reference/Tool_procedures/execute_procedure.html) | 实现接口声明参数/结果，工具面板自动投影；复杂类型使用专用交互 | 不允许第三方把任意 WPF 程序集加载进 PEP/Studio |
| [NI Vision Builder AI](https://www.ni.com/en-us/shop/product/vision-builder-for-automated-inspection.html?partNumber=779799-35WP) | 配置界面与生产运行界面分离；标准步骤无代码、特殊步骤可扩展 | 不把“平台 Runtime + 检测工程”冒充完全独立产品；PEP 仍产出独立 Distribution |

QiVision 的差异化不在于重写画布，而在于：产品组件有稳定身份、精确依赖和信任边界；派生结果有 Plan、Build Record、签名、安装、升级、回滚和可恢复追溯。

## 4. 组件类型必须分开

### 4.1 Product Component（PEP 域）

Product Component 是**构建期产品组成单元**，例如：

- Product Shell；
- Studio Workflow Editor；
- Device Manager；
- 2D Viewer / 3D Viewer Host；
- Recipe Manager；
- Runtime 能力集合引用；
- Operator UI Template；
- Product Extension；
- Documentation / Branding / Localization Pack。

它声明“该软件产品包含什么”，不声明某次检测的 Camera→Threshold→Result 数据流。

### 4.2 Runtime Node Descriptor（Platform Core 域）

Runtime Node Descriptor 描述相机、算法、控制和结果节点的端口、参数与执行能力。PEP 只把相应 Capability/Plugin 载荷装入子产品；子产品 Studio 经批准的 Platform Protocol 获取或加载受控描述并生成节点参数编辑器。

PEP 不复制 Runtime Node Schema，不建立第二套端口兼容规则，不在 Forge 中调度节点线程。

### 4.3 Operator Widget（子产品表现层）

Operator Widget 是客户产品 Shell 中的受控展示或操作单元，例如图像视图、运行按钮、结果灯、配方选择和报警列表。它只能绑定公开的产品应用模型或 Platform Protocol 投影，不得直接访问 Runtime 私有对象、Store、厂商 SDK 或算法 ABI。

## 5. PEP-8 候选机器对象

以下名称和职责是开工候选，不是已批准 Schema：

| 候选对象 | 建议机器标识 | 规范性职责 |
|---|---|---|
| Product Component Manifest | `pep.product-component-manifest/v1` | 组件 ID/版本、Owner、精确载荷、依赖/冲突、目标、信任与 Conformance 引用 |
| Product Parameter Schema | `pep.product-parameter-schema/v1` | 产品级参数类型、范围、单位、默认值、敏感性和是否可暴露给 Operator UI |
| Product Composition | `pep.product-composition/v1` | 组件实例、精确版本、参数值、产品能力关系和组合约束 |
| Product UI Composition | `pep.product-ui-composition/v1` | Shell 模板、页面/区域、受控 Widget、公开绑定和权限；不含任意 XAML/代码 |
| Editor Hints | `pep.editor-hints/v1` | 分组、排序、帮助、建议编辑器；只影响呈现，不进入运行语义 |
| Product Definition 新版本 | 候选 `pep.product-definition/v0.2` | 以内容摘要精确引用 Composition/UI Composition；v0.1 保持可读且不得原地改变 |

若采用 Product Definition v0.2，必须使用新的身份投影版本和 Golden；不得改写 `pep.definition-semantic/v1` 或重算既有 v0.1 Golden。v0.1→v0.2 迁移必须生成新源 Revision，并保留原输入。

## 6. 参数到控件的自动投影

第一阶段只承诺安全、可判定的受控子集：

| 参数语义 | 默认编辑器 | 关键约束 |
|---|---|---|
| `boolean` | Switch / CheckBox | 不用字符串 `true/false` |
| `integer` / `number` | Numeric Editor | 范围、步长、单位独立；存储使用规范机器单位 |
| `string` | Text Editor | 长度、模式和本地化帮助；不得暗含宿主路径 |
| `enum` | ComboBox / Radio Group | 值使用稳定机器 ID；显示名可本地化 |
| `resource-reference` | 受管资源选择器 | 只保存稳定引用和摘要，不保存任意绝对路径 |
| `secret-reference` | Secret Slot Selector | 只保存槽位引用；密钥值永不进入 Definition/Plan/日志 |

复杂类型使用平台白名单编辑器：ROI、标定、设备发现、坐标系、模型训练和 3D 操作不由万能表单伪装完成。首版只定义扩展点和安全边界，不一次实现所有专用编辑器。

### 6.1 Schema 与 UI Hint 分离

- Parameter Schema 定义类型、约束、默认值和语义；Forge/Runtime 必须再次验证；
- Editor Hint 只建议控件、分组、顺序和帮助；忽略 Hint 不得改变产品行为；
- 第三方不得提供任意 XAML、程序集限定类型、反射类型名、脚本或命令；
- 未知必需参数或未知专用编辑器必须失败关闭；未知非必需 Hint 可以安全忽略；
- 默认值必须在 Resolved Product Plan 中展开为明确值，并绑定 Manifest 精确版本，防止升级后默认值漂移。

## 7. 产品界面组装不是属性表复制

工程参数面板与客户操作界面必须是两个对象：

```plantuml
@startuml
' UML 2.0 class diagram
title Parameter Schema 与两类 UI 投影
skinparam shadowing false
class "Product Parameter Schema" as Schema
class "Editor Hints" as Hints
class "Workbench Property Editor" as Editor
class "Product UI Composition" as UiComposition
class "Operator Widget" as Widget
class "Resolved Product Plan" as Plan

Schema --> Editor : 生成工程编辑器
Hints ..> Editor : 仅影响呈现
Schema --> Plan : 规范化并展开默认值
UiComposition --> Widget : 选择和绑定
Schema ..> UiComposition : 只允许显式暴露字段
note right of UiComposition
不得默认暴露所有工程参数
不得生成任意 XAML/代码
end note
@enduml
```

第一版 Product UI Composition 采用封闭模板：主窗口、导航区、内容区、状态区和诊断页；Widget 采用封闭清单。复杂 UI 通过未来独立批准的 Product UI Extension 实现，而不是在 Definition 中嵌入代码。

## 8. 本地运行与调试边界

PEP 的“本地运行”是启动由当前 Resolved Product Plan 派生的开发产品实例，并通过已批准的 Product Launch、Development Run 和 Platform Protocol 观察它；PEP Workbench 不在自身进程内执行子产品 Runtime。

```plantuml
@startuml
' UML 2.0 sequence diagram
title PEP 组件产品的本地运行
skinparam shadowing false
actor "Product Engineer" as User
participant "PEP Workbench" as WB
participant "Forge Application" as Forge
participant "Development Product Host" as Host
participant "Derived Studio" as Studio
participant "Derived Runtime" as Runtime

User -> WB : Resolve / Build Development Distribution
WB -> Forge : Product Definition + Composition refs
Forge --> WB : exact Plan + Distribution identity
User -> WB : Run locally
WB -> Host : signed Development Run request
Host -> Studio : start Product Shell
Host -> Runtime : start isolated Runtime
Studio <-> Runtime : Platform Protocol
Host --> WB : Run Session / readiness / diagnostics
User -> WB : Stop
WB -> Host : explicit stop request
Host --> WB : durable terminal session
@enduml
```

参数热更新分三类：`design_time_only`、`restart_required`、`hot_reloadable`。只有对应 Owner 的机器契约和 Conformance 明确允许时，才可在运行中应用；UI 不得自行推断。

## 9. 第三方基础设施候选

本轮不添加任何包，只定义评估入口：

| 候选 | 可能承担 | 不得承担 | 采用前证据 |
|---|---|---|---|
| CommunityToolkit.Mvvm | 新增 ViewModel 的通知、命令、异步命令 | Domain/Contract、产品状态机 | 许可证、固定版本、离线还原、现有 Workbench 兼容 |
| Nodify | PEP Product Composition 画布适配器 | Product Composition Schema、Resolver、序列化、Undo 真相 | WPF/.NET 兼容、1000 节点测量、键盘/高 DPI、替换性 |
| JsonSchema.Net | JSON Schema 2020-12 校验实现 | QiVision 受控子集和错误语义 Owner | Draft 支持、格式/引用策略、AOT/性能、离线还原 |
| AvalonDock | 可选 Workbench 停靠壳 | Workspace 语义、Product Definition、持久化格式 | 许可证法务、.NET/WPF 兼容、恢复/替换验证 |

所有候选必须记录 package/version/license/source hash/transitive closure/SBOM。第三方类型不得进入公共 DTO、Schema、Product Definition、Runtime Protocol 或 Build Record。采用失败时只替换 Adapter，不迁移产品语义。

## 10. 实施波次

| 波次 | 内容 | 进入条件 | 退出条件 |
|---|---|---|---|
| PEP8-S | 四项第三方候选隔离 Spike | DR-PEP-015 批准 | 可替换性、许可证、离线还原、键盘/虚拟化与负向证据；不进入生产项目 |
| PEP8-A | 六类机器对象、Product Definition 新版本/迁移与 Golden | DR-PEP-015 批准；单一 Contract Editor | 正负向向量、身份稳定、v0.1 零变化、禁止注入 |
| PEP8-B | Product Component Catalog、Validator、Resolver、Plan 投影 | A 完成并审查 | 精确依赖闭包、冲突集、默认值展开、签名/Conformance 绑定 |
| PEP8-C | Workbench Product Composer、自动属性编辑器、Canvas Adapter | A 完成；S 有采用结论 | 新增普通参数零 Workbench 代码；连接/参数错误不复制 Resolver |
| PEP8-D | Development Product Host 与本地运行观察 | B+C 完成 | 独立进程启动/停止/崩溃恢复；PEP 不执行 Runtime 工作流 |
| PEP8-E | Product UI Composition 与 Forge Materialization | D 完成 | 封闭模板/Widget、无任意代码、产物身份绑定 |
| PEP8-F | 零业务 Reference Product 纵向验收 | E 完成 | 无代码组装→本地运行→MSI→PEP 离线独立启动→升级/回滚 |
| PEP8-G | 外部 Pro 里程碑审查 | F 完成 | 审精确 commit、Evidence Archive 和剩余 P0/P1；不反复审格式 |

PEP8-F 使用零业务参考组件，只证明母产品机制，不把 Camera Viewer 冒充已完成。正式 Camera Viewer 继续保持单独批准。

## 11. 快速审查规则

1. 完整架构审查只在 A（契约）、D（本地运行）和 F（独立产品）三个里程碑进行；
2. 中间模块只审精确写集、直接契约、可复现 P0/P1 和敏感回归；
3. P2、视觉偏好和文档排版进入待办，不阻断主线；
4. 同一 Schema/公共 DTO 只有一个 Contract Editor；
5. 第三方 Spike 结束于选/不选结论，不通过反复润色变成产品代码；
6. 外部 ChatGPT Pro 只审 A 与 F 的固定提交，不审每个修复提交；
7. Builder 自验证不得称为独立 Reviewer PASS；角色 Waiver 必须另获 Human Approval。

## 12. 验收用例

1. 新增一个普通 Product Parameter 后，不修改 Workbench 代码即可显示、编辑、校验、保存和重开；
2. Editor Hint 改变控件布局但不改变 Plan/Distribution 身份；Parameter Schema 或值变化必须改变对应身份；
3. 未知必需字段、任意 XAML/脚本/命令、绝对路径和 secret literal 全部拒绝；
4. 更换 Canvas/Schema 库不改变 Product Composition 字节、Resolver 结果和 Distribution；
5. PEP 只组装产品能力；Runtime Node 的端口兼容性仍由 Platform Core Owner 裁决；
6. Product UI 只暴露明确授权的参数/结果，不能自动泄露工程参数或秘密；
7. 本地运行启动独立 Studio/Runtime 进程，PEP 崩溃不让运行状态冒充成功；
8. Reference Product 安装后在 PEP/Forge 离线时独立运行；同 Product Definition 重放身份稳定；
9. 组件升级不自动改绑，迁移产生新 Revision、Plan、Build Record 和 Distribution；
10. 缺失组件或专用编辑器时可只读保留，但不得构建可运行产品。

## 13. 不批准项

- 修改或批准 C-WORKFLOW、C-PLUGIN、Project/Recipe、Platform Protocol 或 Data Contract；
- 在 PEP Workbench 内执行 Camera/Algorithm Runtime 节点；
- Camera Viewer、2D、DNN、3D 正式产品代码；
- 任意 XAML、脚本、命令、反射类型名或未签程序集注入；
- 远程低代码云、多人实时协作、通用 SAT、通用脚本 IDE；
- 正式 Product UI Extension SDK、第三方 Studio Extension ABI；
- 自动更新、正式 License、商业签名/HSM、长期数据库/制品库；
- 采购或锁定任何商业 UI 组件；
- 把 PEP8-S Spike、零业务 Reference Product 或 Builder 自验证称为商业产品证据。

## 14. 开放项

| ID | 开放项 | 关闭证据 | 阻塞点 |
|---|---|---|---|
| OD-PEP8-01 | Product Composition 独立资产与 Product Definition v0.2 的精确引用方式 | Schema/identity 方案与迁移向量 | PEP8-A |
| OD-PEP8-02 | JSON Schema 受控子集与 Editor Hint 表达 | 正负向向量和两实现交叉复算 | PEP8-A/C |
| OD-PEP8-03 | Nodify/替代画布是否采用 | 隔离 Spike、许可证、可替换性、性能/可访问性 | PEP8-C |
| OD-PEP8-04 | Product UI 封闭模板与 Widget 最小集 | Reference Product 行为和安全威胁测试 | PEP8-E |
| OD-PEP8-05 | Development Product Host 与既有 Product Run Profile 的复用边界 | 启停、恢复、身份和进程隔离 Conformance | PEP8-D |
| OD-PEP8-06 | 子产品 Studio 的 Node Parameter Renderer 是否与 PEP Product Parameter Renderer 共享无 WPF Core | 依赖图与同向量测试；不得共享业务 Owner | PEP8-C/E |

## 15. 与既有文档的关系

- 本候选不原地修改已批准 PEP v1.0 正文；批准后以新的 Decision Record 和精确章节修订取代“完整低代码 UI 设计器不是第一版前置”的阶段性限制；
- [PEP Workbench 文档](./QiVision_PEP_产品功能与Workbench设计_v0.1.md) 的“不是低代码设计器”继续描述 PEP-0～7 的已交付第一阶段，不能用来否定 PEP-8 候选；
- [Studio UI 节点编辑器工作项](../work-items/WI-STUDIO-UI-ARCH-001_Studio_UI_Node_Editor_Architecture.md) 仍负责子产品 Studio 的 Workflow 编辑；PEP-8 不吞并它；
- [第三方插件体系](../architecture/QiVision第三方插件体系设计_v0.1.md) 的 NodeDescriptor/Parameter Schema 仍属于 Runtime Plugin/Studio 投影，不升级为 PEP Product Component Schema；
- [PEP 产品完成度](./QiVision_PEP_产品完成度与用户旅程_v0.1.md) 继续如实记录 PEP-7 已实现与 Mock/未验证项；本候选存在不改变其完成度事实。

## 16. 变更记录

| 版本 | 日期 | 变化 |
|---|---|---|
| v0.1 | 2026-08-25 | 首次候选：区分 PEP 产品组件与子产品 Runtime 节点；定义参数自动控件、Product UI Composition、第三方采用边界、PEP8-S～G 波次与快速审查规则 |
