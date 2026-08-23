# QiVision PEP 产品功能与 Workbench 设计

| 项目 | 内容 |
|---|---|
| 文档 | `QiVision_PEP_产品功能与Workbench设计_v0.1` |
| 状态 | [DR-PEP-001](../../decisions/DR-PEP-001.md) 批准第一版产品功能与工作面边界；不冻结控件与视觉规范 |
| 定位 | **QiVision PEP Workbench 是母产品的图形界面本体**——不是可选配置器，不是低代码设计器，不是 CI 面板。它与 CLI/SDK 经同一 Forge Engine API 操作同一份 Product Definition |
| 上游 | [PEP 总体架构](./QiVision_PEP_总体架构_v1.0.md)；[Forge 引擎](./QiVision_Forge_引擎模块与接口_v0.1.md)（API 与错误语义） |

---

## 1. 用户角色

| 角色 | 用 Workbench 做什么 | 主要功能区 |
|---|---|---|
| Platform Engineer | 登记/巡检 Platform Release 与 Capability Catalog；处理晋升提请 | Capability Browser、Release Center |
| Capability Developer | 提交能力包/扩展；查看其被哪些产品消费、Conformance 结果 | Capability Browser、Extension 管理 |
| Product Engineer | 建立/编辑 Product Definition；解决冲突；发起派生 | Product Designer、Dependency Viewer |
| Build/Release Engineer | 监控流水线；签名与发布；管理发布库 | Build/Test Pipeline、Packaging/Signing/Publishing、Release Center |
| QA Engineer | 查看 Conformance 分层报告；按能力集核对测试裁剪 | Build/Test Pipeline、Build Record |
| Support Engineer | 由现场 Manifest 反查 Build Record 与全部输入 | Build Record 与现场版本反查 |

## 2. 信息架构

```plantuml
@startuml
' UML 2.0 component diagram
title 2. 信息架构
skinparam shadowing false
skinparam componentStyle uml2
component "Home / Dashboard" as HOME
component "Product Family 与 Product Catalog" as CAT
HOME --> CAT
component "Product Designer\n(编辑一份 Product Definition)" as PD
CAT --> PD
component "Capability Browser" as CB
HOME --> CB
component "Product Extension 管理" as EXT
HOME --> EXT
component "Dependency / Conflict Viewer" as DEP
PD --> DEP
component "Build / Test Pipeline" as PIPE
PD --> PIPE
component "Packaging / Signing / Publishing" as PKG
PIPE --> PKG
component "Release Center" as RC
PKG --> RC
component "Build Record 与现场版本反查" as BR
RC --> BR
component "Settings / Security" as SET
HOME --> SET
@enduml
```

### 2.1 十一个功能区域

| 区域 | 内容 | 阶段 |
|---|---|---|
| Home/Dashboard | 最近产品、进行中流水线、失败告警、资产库健康 | 一（最小） |
| Product Family 与 Product Catalog | 产品线（P1~P4 未来位）与产品定义清单；OEM 派生以"基产品 + 差异"视图呈现 | 一（列表级） |
| Product Designer | 打开/编辑 Definition：身份、Release 兼容范围、能力选择、扩展引用、模板/品牌、授权映射 | 一（核心） |
| Capability Browser | 按精确 Release 浏览 Capability Catalog；能力详情（映射、requires/excludes、消费产品） | 一（只读） |
| Product Extension 管理 | 扩展封套登记、载荷类型、签名状态、被引用处；晋升提请入口 | 二（一期只读列表） |
| Dependency/Conflict Viewer | 求解结果可视化；无解时呈现**最小冲突集**与逐条解释 | 一（核心） |
| Build/Test Pipeline | 流水线阶段视图（校验→求解→组合→构建→Conformance→打包→定稿）；逐阶段日志与产物 | 一（核心） |
| Packaging/Signing/Publishing | Manifest 预览、签名状态（一期 Mock 签名显式标注）、显式发布动作 | 一（最小） |
| Release Center | 已发布 Distribution 列表、版本、目标平台、支持状态；选择精确 binding 后显式导出安装目录 | 一（列表级 + 显式导出） |
| Build Record 与现场版本反查 | 输入 Manifest 定位符 → Record → Plan → 全部输入哈希 | 一（查询级） |
| Settings/Security | 资产库/发布库路径、身份与权限占位（体系待 OD-PEP-03） | 一（占位） |

## 3. 页面导航

```plantuml
@startuml
' UML 2.0 state machine
title 3. 页面导航
skinparam shadowing false
hide empty description
left to right direction
state "Dashboard" as A
state "Product Catalog" as B
A --> B : 选产品
state "Product Designer" as C
B --> C : 打开定义
state "Dependency/Conflict Viewer" as D
C --> D : 求解
state "Build/Test Pipeline" as E
D --> E : 无冲突 → 派生
D --> C : 有冲突
state "Packaging/Signing/Publishing" as F
E --> F : 全绿
state "Release Center" as G
F --> G : 显式发布
state "Build Record 反查" as H
G --> H : 任一版本
state "Capability Browser" as I
A --> I : 浏览能力
I --> C : 从能力加入定义
@enduml
```

## 4. Product Designer 线框（第一版）

```text
┌─────────────────────────────────────────────────────────────────────┐
│ mock.camera-viewer @ 0.1.0            [校验] [求解] [派生] [保存]    │
├──────────────┬──────────────────────────────────────────────────────┤
│ 定义结构      │  能力选择                                            │
│  ▸ 身份       │  Release 兼容范围: >=1.0 <2.0   解析: (求解后显示)   │
│  ▾ 能力选择   │  ┌────────────────────────────────────────────────┐ │
│  ▸ 扩展引用   │  │ ☑ cap.studio.shell            1.0.0            │ │
│  ▸ 模板/品牌  │  │ ☑ cap.viewer.2d.basic         1.0.0            │ │
│  ▸ 授权映射   │  │ ☑ cap.device.acquisition.core 1.0.0            │ │
│              │  │ ☐ cap.workflow.engine   (选择后自动补 runtime.core)│ │
│              │  └────────────────────────────────────────────────┘ │
│              │  求解说明: cap.workflow.engine 自动引入               │
│              │           cap.runtime.core（requires 闭包，不是冲突）│
├──────────────┴──────────────────────────────────────────────────────┤
│ 校验输出: 0 错误 0 警告        定义文件: products/mock.camera-viewer │
└─────────────────────────────────────────────────────────────────────┘
```

编辑的**保存产物就是 Definition 文件本身**（Git 内），不存在 Workbench 私有格式。打开时同时记录 `definition_semantic_digest` 与原文字节 `definition_source_revision`；保存时只把后者作为 `expected_source_revision` 交给 Forge Engine API。即使他人只改了注释/排版，旧源修订也必须冲突并拒绝静默覆盖；语义摘要只供求解与 Variant 身份。

## 5. Build Pipeline 线框（第一版）

```text
┌─────────────────────────────────────────────────────────────────────┐
│ 派生 mock.camera-viewer@0.1.0 → windows-x64        Record: br-…0001 │
├─────────────────────────────────────────────────────────────────────┤
│ [✓] 1 校验          0 错误                                          │
│ [✓] 2 求解          variant: plan-0001   (查看 Plan)                │
│ [✓] 3 组合物生成     5 件 (逐件可 diff)                              │
│ [▶] 4 构建(Mock)    进行中…                                         │
│ [ ] 5 Conformance                                                   │
│ [ ] 6 打包+Manifest                                                 │
│ [ ] 7 Record 定稿                                                   │
├─────────────────────────────────────────────────────────────────────┤
│ 阶段日志(选中阶段) │ 产物列表+哈希 │ [取消派生]     发布=另行显式动作 │
└─────────────────────────────────────────────────────────────────────┘
```

## 6. 用户旅程：新建产品 → 发布

```plantuml
@startuml
' UML 2.0 sequence diagram
title 6. 用户旅程：新建产品 → 发布
hide footbox
skinparam shadowing false
autonumber
actor "Product Engineer" as PE
participant "Workbench" as WB
participant "Forge Engine API" as API
actor "Build/Release Engineer" as BE
PE->>WB: Catalog 中新建产品（从 Template 起步）
WB->>API: 生成初始 Definition（文件入 Git）
PE->>WB: Designer 中选能力/扩展/品牌/授权映射
WB->>API: validate → 错误清单实时回显
PE->>WB: 求解
WB->>API: resolve → Plan 或最小冲突集
PE->>WB: 处理冲突后再求解 → 通过
PE->>WB: 发起派生
WB->>API: derive(流水线, Record 草稿起建)
BE->>WB: Pipeline 页监控至全绿（Mock 构建+Conformance）
BE->>WB: Packaging 页核对 Manifest → 显式发布
WB->>API: publish → 原子可见
BE->>WB: Release Center 确认可见；QA/Support 可反查 Record
@enduml
```

## 7. UI / CLI / SDK 单一模型规则

1. 三入口经 Definition Repository Port 读写**同一份 Product Definition 文件**并使用同一 Forge Engine API；无任何入口私有业务状态或私有持久化格式。UI 的临时选择/布局不属于 Product Definition。
2. 领域能力等价：所有会改变 Definition、派生状态或发布状态的操作，以及所有领域查询，Workbench、`forge` CLI 与 PEP SDK 必须有等价 API；页面导航、图形布局和可视化交互不要求在 CLI 中复刻。
3. 错误一致：三入口呈现同一结构化错误（module/rule_id/location）；Workbench 只做可视化，不改写语义。
4. Definition 在 Git 中，Git 负责历史；运行期并发由 `expected_source_revision` 条件保存防覆盖。Workbench 不建独立数据库存放定义，也不自动替用户提交 Git。
5. 判定方式：任何只有某个入口才能完成的**领域状态变化**属于架构违规；纯表现能力不适用本条。

### 7.1 UI 响应与长任务

- Workbench、F-CLI 与 PEP SDK 的命令、查询、过程状态、事件和错误只消费 [PEP Application Contract 最小候选](./QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md)的 PEP-0 机器投影，不自行定义 UI 专用业务状态；
- Workbench UI 线程只渲染快照、提交命令和消费进度，不执行校验、求解、哈希、目录扫描、构建或签名；
- `derive/publish` 等长任务立即返回 `operation_id`，Pipeline 页面按游标读取事件，页面切换不取消任务；
- 用户关闭 Workbench 时若存在运行任务，必须明确选择“请求取消并等待收口”或“保持后台运行”（后者仅在 Forge 服务化后可用），不得把关闭窗口当作构建成功；
- 取消按钮进入 `cancel_requested`，只有执行器停止且失败/取消 Build Record 已定稿后才显示 `canceled`；
- UI 不直接持有构建子进程、文件锁或仓库事务。

## 8. 第一版范围（必须）与非第一版

**第一版四个工作面**：① Definition/Catalog（打开、条件保存、选择 Capability）；② Validate/Resolve（错误、自动依赖闭包与真实冲突集）；③ Derivation Pipeline（单目标、进度、取消与四类恢复终态）；④ Distribution/Manifest/Record（候选、显式发布与反查）。这四面覆盖打开定义、选择能力、显示冲突、执行 Forge、显示流水线、查看输出六项验收。

其余七个导航区域保留产品路线图，但第一版只提供只读列表或“后续阶段”占位，不得把十一块页面同时做成实现前置。

**明确非第一版**：完整低代码 UI 设计器（**不得作为第一版前置**）、拖拽式流程编排、Extension 图形化打包向导、多用户实时协同编辑、Web 化远程 Workbench、权限体系完整实现（占位即可）。

## 9. 开放项

| ID | 开放项 |
|---|---|
| OD-PEP-01 | Workbench 技术栈与桌面壳形态（候选 .NET 单栈；与 Forge Engine 同栈优先） |
| （沿袭） | 签名/权限（OD-PEP-03）、资产库形态（OD-PEP-02）落地影响 Settings/Security 与 Packaging 页 |

## 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 | 首版并经独立语义收口：六角色；十一功能区；信息架构与导航图；Designer/Pipeline 线框；新建→发布旅程；条件保存、领域能力等价和 UI/长任务线程边界；第一版范围与非第一版清单 |
