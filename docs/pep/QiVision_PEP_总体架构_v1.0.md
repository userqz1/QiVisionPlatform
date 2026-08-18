# QiVision PEP 总体架构

| 项目 | 内容 |
|---|---|
| 文档 | `QiVision_PEP_总体架构_v1.0` |
| 层级 | **最高产品/架构主干**：由 [DR-PEP-001](../../decisions/DR-PEP-001.md) 批准；《总体架构设计 v0.4》定位为 Platform Core 架构（见[迁移方案](../architecture/drafts/QiVision_PEP_文档迁移执行方案_v0.1.md)） |
| 状态 | v1.0 Candidate；未批准前不改变任何现行权威顺序 |
| 输入 | 裁定者唯一产品关系十条；`claude/docs-product-platform-001@fd9dbb6` 三份候选（冻结输入）；main 上契约/DR/模块索引/实现架构（只读） |
| 本文不是什么 | 不是接口规格（见 Forge 文档与 PEP Application Contract）、不是 UI 规格（见 Workbench 文档）、不是 Schema（见资产模型与示例）；不修改任何已批准契约与 Decision Record |

---

## 0. 一句话定义

**QiVision PEP（QiVision Product Engineering Platform，产品工程平台）是本公司的母产品：一个带图形界面（QiVision PEP Workbench）的内部软件产品开发平台，内部团队用它管理平台资产（Platform Releases、Capability Packages、Product Extensions、Templates、Product Definitions），并经生成核心引擎（QiVision Forge Engine）派生出可交付客户的子产品（Product Distributions）。**

## 1. 命名与唯一产品关系（规范）

| # | 关系 | 内容 |
|---|---|---|
| 1 | 母产品 | **QiVision Product Engineering Platform（QiVision PEP）** |
| 2 | PEP 的图形化界面 | **QiVision PEP Workbench** |
| 3 | PEP 内部的软件生成核心引擎 | **QiVision Forge Engine** |
| 4 | PEP 管理 | Platform Releases、Capability Packages、Product Extensions、Templates、Product Definitions |
| 5 | PEP 输出 | Product Distributions |
| 6 | 未来子产品 | 2D 视觉平台、相机查看器、DNN 平台、3D 视觉平台——由 PEP 生成，**不是第一阶段开发主体** |
| 7 | OEM/行业定制 | 任意产品族上的**派生维度**，不是独立产品族 |
| 8 | 第一阶段闭环 | Workbench → Product Definition → Forge → Resolved Plan → Mock Build/Test → Distribution → Manifest/Build Record |
| 9 | 第一阶段界面 | **必须有最小 Workbench**；CLI/CI 同时存在但不是母产品的全部 |
| 10 | Mock 资产 | Mock Product Definition 与 Mock Capability 仅是测试数据，不代表开发正式子产品 |

三条反命名（禁止事项的正面表述）：**Platform Core 不是母产品**（它是 PEP 管理的最重要资产）；**Forge 不是独立母产品**（它是 PEP 的引擎子系统）；**PEP 不是无界面的 CI 脚本集合**（Workbench 是母产品的界面本体）。

### 1.1 PEP Workbench 与子产品 Studio 不是同一层

| 对象 | 内部使用者 | 编辑/管理的对象 | 输出 |
|---|---|---|---|
| **PEP Workbench** | QiVision 产品、平台、构建与发布团队 | Product Definition、Capability、Extension、派生和发布 | 可独立安装运行的 Product Distribution |
| **子产品 Studio** | SI、设备厂与客户工程师 | 视觉 Project、Workflow、Recipe 和部署参数 | 客户工程包/部署包 |
| **子产品 Runtime** | 生产系统 | 已部署工程与实时数据 | 检测结果、记录与设备动作 |

因此 PEP 可以派生出名为“QiVision 2D Studio”或“QiVision 3D Studio”的软件，但这些 Studio 只生产视觉工程；它们不包含 Forge、不能改变自身产品组成，也不能重新签名发布软件产品。

## 2. 为什么 PEP 是母产品

**内部用户是谁**：Platform Engineer（维护 Platform Core 与 Release）、Capability Developer（开发能力包与扩展）、Product Engineer（定义与派生产品）、Build/Release Engineer（流水线与发布）、QA Engineer（Conformance 与产品测试）、Support Engineer（现场版本反查）。六类角色详见 [Workbench 文档](./QiVision_PEP_产品功能与Workbench设计_v0.1.md) §2。

**PEP 解决什么问题**：没有 PEP，"多一个视觉产品"意味着多一套代码库、多一条构建脚本链、多一份口头版本对应关系——共性修复无法一次传播，现场版本无法反查输入，产品差异散落在人脑与脚本里。PEP 把这些变成**受管资产 + 声明式定义 + 确定性派生**：产品差异只存在于 Product Definition 与 Product Extension，任何现场版本可经 Distribution Manifest 反查到全部输入。

**为什么它是母产品而不是工具**：子产品是 PEP 的**输出物**——2D/相机/DNN/3D 平台的每一个可交付版本都由 PEP 生成、签名、记录。先有母产品，才有可复制的子产品生产能力；因此第一阶段的开发主体是 PEP 本身（含最小 Workbench），而不是任何一个子产品。

### 2.1 母产品与子产品关系（图 1）

```plantuml
@startuml
' UML 2.0 component diagram
title 2.1 母产品与子产品关系（图 1）
skinparam shadowing false
skinparam componentStyle uml2
package "母产品：QiVision PEP（内部）" as MOTHER {
  component "PEP Workbench（图形界面）" as WB
  component "Forge Engine（生成核心）" as FE
  component "受管资产：Platform Releases · Capability Packages\nProduct Extensions · Templates · Product Definitions" as ASSETS
  WB --> FE
  ASSETS --> FE
}
component "子产品：2D 视觉平台\n（未来）" as D1
FE --> D1 : 派生 · 签名 · 记录
component "子产品：相机查看器\n（未来）" as D2
FE --> D2
component "子产品：DNN 平台\n（未来·目标形态）" as D3
FE --> D3
component "子产品：3D 视觉平台\n（未来）" as D4
FE --> D4
component "OEM 发行版" as OEM
D1 ..> OEM : OEM/行业定制 = 每条子产品线上的派生维度
' Presentation-only Mermaid style removed during UML migration
@enduml
```

第一阶段四条子产品线全部**不开发**；PEP 用 Mock 资产验证自身闭环（§9）。

## 3. 系统上下文（图 2）

```plantuml
@startuml
' UML 2.0 component diagram
title 3. 系统上下文（图 2）
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "Platform Engineer" as PE1
PE1 --> PEP
component "Capability Developer" as PE2
PE2 --> PEP
component "Product Engineer" as PE3
PE3 --> PEP
component "Build/Release Engineer" as PE4
PE4 --> PEP
component "QA Engineer" as PE5
PE5 --> PEP
component "Support Engineer" as PE6
PE6 --> PEP

package "QiVision PEP（内部系统）" as PEP {
  component "Workbench · Forge Engine · 资产库 · 发布库" as X
}

component "平台 CI\n（构建 Platform Release）" as CI
CI --> PEP : 入库 Release
component "Git 仓库\n（Definitions/Extensions 源）" as GIT
GIT <--> PEP
component "客户现场\n（只见产品，不见 PEP）" as CUST
PEP --> CUST : Product Distribution + 发布说明
CUST ..> PE6 : 支持请求 + Manifest 信息
@enduml
```

## 4. 容器/子系统（图 3）

```plantuml
@startuml
' UML 2.0 deployment diagram
title 4. 容器/子系统（图 3）
skinparam shadowing false
skinparam componentStyle uml2
node "QiVision PEP" as PEP {
  component "PEP Workbench\n图形界面：目录/设计器/流水线/发布/反查" as WB
  component "PEP SDK\n程序化访问同一引擎 API（脚本/CI 用）" as SDK
  component "Forge CLI（F-CLI）\n命令行前端" as CLI
  node "QiVision Forge Engine" as ENGINE {
    component "Forge Engine API（唯一模型入口）" as API
    component "F-MODEL · F-CATALOG · F-VALIDATOR · F-RESOLVER\nF-MATERIALIZER · F-PIPELINE · F-CONFORMANCE\nF-PACKAGE · F-PROVENANCE · F-PUBLISH" as MODS
    API --> MODS
  }
  component "资产库（Asset Library）\nPlatform Releases · Capability Catalog\nExtensions · Templates（内容寻址）" as LIB
  component "Product Definition Repository\nGit 工作区 + 内容摘要并发检查" as DEFREP
  component "构建节点（Build Nodes）\n执行构建/测试；第一阶段为 Mock 执行器" as BN
  component "Build Record Store\n成功/失败/取消尝试的不可变事实" as RECORDS
  component "Candidate Distribution Store\nsealed 未发布产物 · staging/quarantine" as CAND
  component "发布库（Release Repository）\nPublished Distributions + 成功 Record 绑定\n原子可见性发布" as REL
}
WB --> API
CLI --> API
SDK --> API
MODS <--> LIB
API <--> DEFREP
MODS --> BN
MODS --> RECORDS
MODS --> CAND
MODS --> REL
@enduml
```

关系规则：**Workbench、CLI、SDK 都只经同一个 Forge Engine API 操作同一份模型**——不存在三套模型（禁止事项五）。四类不可变构建资产由资产库保存；Product Definition 原文由受管 Git 工作区保存并经 Repository Port 访问；发布库是 Distribution 的唯一出口；构建节点无状态、可替换。

### 4.1 自研与复用边界

| 必须由 QiVision 自研 | 必须优先复用成熟工具 |
|---|---|
| Product/Capability/Extension 模型、规则与 Schema | Git 与现有代码托管/审查流程 |
| Validator/Resolver、Resolved Plan 与 Variant 身份 | `.NET`/WPF 基础框架与成熟 UI 控件 |
| Forge Pipeline 的领域状态、错误和可观察事实 | CMake/MSBuild/`dotnet`、编译器与测试运行器 |
| Distribution Manifest、Build Record、发布键和追溯 | 安装包、代码签名和制品库的成熟实现（真实接入在后续决策） |
| Workbench 的产品工程体验 | 现有算法/设备/DNN SDK 与独立 IDE；PEP 只经公开扩展边界消费 |

第一阶段不把 pure::variants、Backstage、Theia 或通用低代码平台设为 PEP 核心依赖。它们解决相邻问题，可在以后通过 Resolver、Repository 或 Workbench Adapter 评估；QiVision 的 Product Definition 与 Resolved Plan 始终是自身权威，不能被第三方专有模型取代。Forge 编排成熟工具，不重写编译器、Git、CI、安装器或算法开发环境。

## 5. PEP 如何生成子产品

```
Product Definition ──F-VALIDATOR──► 合法定义
    ──F-RESOLVER──► Resolved Product Plan Core（精确 Release/制品/完整能力闭包 + 目标中立 variant_id）
    ──F-MATERIALIZER──► 有限组合物（声明式，可 diff）
    ──F-PIPELINE Coordinator + 构建节点──► 单目标构建产物（第一阶段 Mock）
    ──F-CONFORMANCE──► 契约向量 + 载荷 Conformance + 产品冒烟
    ──F-PACKAGE──► Distribution + 签名 Distribution Manifest
    ──F-PROVENANCE──► Build Record（草稿起建→成功/失败/取消/process_lost 均由 Coordinator 定稿）
    ──F-PUBLISH──► 发布库原子提交（Record 闭合后 Distribution 才可见）
```

模块细节与时序见 [Forge 引擎文档](./QiVision_Forge_引擎模块与接口_v0.1.md)；跨入口命令/查询、过程状态、事件、错误、Port 与恢复顺序见 [PEP Application Contract 最小候选](./QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md)；对象不变量见[资产模型文档](./QiVision_PEP_资产模型与产品派生_v0.1.md)；一条可核对的 Mock 闭环见 [examples/](./examples/README.md)。

## 6. 部署边界（图 4）：什么进客户安装包，什么永不进入

```plantuml
@startuml
' UML 2.0 deployment diagram
title 6. 部署边界（图 4）：什么进客户安装包，什么永不进入
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
node "内部环境（PEP 的全部）" as INT {
  component "Workbench / CLI / SDK" as WB2
  component "Forge Engine + 构建节点" as FE2
  component "资产库：Releases · Capabilities · Extensions 源 · Templates · Definitions" as LIB2
  component "Build Record Store（成功/失败/取消全部）" as REC
  component "发布库" as REL2
}
node "客户现场（只有子产品）" as SITE {
  component "Product Distribution 安装物：\nPlatform Release 产物子集 · 选定插件/扩展载荷\n模板 · 品牌 · License 映射" as DIST
  component "签名 Distribution Manifest\n（含 Build Record 内部定位符，不含正文）" as MAN
}
REL2 --> DIST : 唯一出口
REL2 --> MAN
@enduml
```

| 进入客户安装包 | 永不进入客户现场 |
|---|---|
| Platform Release 产物的**选定子集**（模块、插件） | QiVision PEP 整体：Workbench、Forge Engine、CLI、SDK |
| 产品自有 Product Extension 的**载荷**（签名） | 资产库与 Capability Catalog 本体 |
| 模板、品牌资源、License Feature 映射 | Product Definition 原文与其 Git 历史 |
| **签名 Distribution Manifest**（最小非敏感集） | Resolved Product Plan、Build Record 正文、内部支持矩阵 |
| 产品自身签名与发布说明 | 构建节点、发布库、任何 Forge API 端点 |

Manifest 携带 Build Record 的**内部定位符**供支持反查；子产品运行期对 PEP **零依赖、零感知**。

子产品独立性的验收规则：PEP/Forge 进程全部停止且内部资产库不可访问时，已安装子产品仍必须能够启动、加载其随包配置并完成该产品声明的离线冒烟；客户现场升级只消费 PEP 生成的签名完整包或升级包，不连接 Forge Engine API。第一阶段 Mock Distribution 也必须包含一个可启动夹具并通过这条负向验收，不能只生成一组 DLL 和清单。

## 7. 三类对象，三个变化轴

| 对象类 | 谁拥有 | 何时变化 | 例 |
|---|---|---|---|
| **产品**（PEP 域） | 内部产品团队 | 产品定义/派生/发布时 | Product Definition、Distribution |
| **平台资产**（Platform Core 域） | 平台团队 | 平台开发与 Release 时 | 契约、R-\*/S-\* 模块、官方插件、Capability Package |
| **客户工程数据**（客户域） | 客户工程师/工艺员 | 客户现场工程与生产时 | Project、Recipe、Deployment、RunRecord |

三轴严格分离：产品定义永不保存客户 Project/Recipe 内容、现场设备地址、工艺阈值或密钥；平台资产经 Release 版本化后才被产品消费；客户数据永不回流进 PEP 资产库。

## 8. 安全、签名、可重复构建、来源追溯、升级兼容

- **签名分层**：Platform Release（平台签名）→ Product Extension（发布者签名）→ Distribution + Manifest（产品签名）；插件载荷装载信任归 C-PLUGIN（候选）。配置不能豁免任何一层。
- **可重复身份**：同一 Plan Core（Definition 语义摘要、精确 Release、精确制品哈希、完整能力闭包/贡献集、Template/Brand 摘要、Constraint Model 版本）必然产生同一目标中立 `variant_id`；Definition 原文字节另有 source revision。唯一字段投影、路径/集合排序和真实 Golden 见[身份与规范化契约](./QiVision_PEP_Identity_Canonicalization_Contract_v0.1.md)。
- **身份分层**：`variant_id` 只标识解析后的产品语义；`distribution_id` 还绑定单一目标平台、`payload_manifest_digest` 与 packaging profile。真实工具链或产物字节变化时不得复用旧 `distribution_id`，即使 `variant_id` 相同。
- **来源追溯**：给定现场产品 → Manifest → Build Record 定位符 → Plan → 全部输入哈希；反向：给定平台缺陷 → 受影响 Release → 受影响 Variant/Distribution 清单。
- **终态与原子可见性**：F-PIPELINE 是 Operation 唯一 Coordinator；Operation 终态当且仅当匹配 outcome 的 Build Record 已定稿。成功路径先把 Distribution 封存进 CandidateStore，再把不可变 Candidate 引用写入并定稿 succeeded Record，最后才允许 Operation 进入 succeeded；两步之间崩溃只会留下不可见、可隔离的 Candidate，不会留下假成功。只有该 succeeded Record 闭合后 F-PUBLISH 才使 Distribution 对外可见。第一阶段文件库使用跨进程单写者租约与发布指针，查询不被写锁阻塞。
- **升级兼容**：产品升级 = 新 Definition × 新 Release 重新派生；客户 Project/Recipe 迁移完全走 C-PROJECT migration，PEP 域零私有迁移逻辑；Definition 声明 Release 兼容**范围**，派生解析为**精确** Release。
- **发布不可覆写**：Definition 草稿可以修改；某个 `product_id + product_version + target + release_channel` 首次发布后即绑定精确 `candidate_id`，并同时记录该 Candidate 的 `distribution_id`。同一发布键不得改绑另一个 Candidate，即使两者的 `distribution_id` 相同。任何输入、Manifest、Build Record 或产物变化必须使用新产品版本或新的正式发布键，不得用同版本覆盖现场已经可见的内容。

### 8.1 新功能、扩展与产品升级

```plantuml
@startuml
' UML 2.0 activity diagram
title 8.1 新功能、扩展与产品升级
skinparam shadowing false
start
:接收新功能需求;
if (已有 Capability？) then (是)
  :更新 Product Definition;
else (否，仅一个产品需要)
  :在正常 IDE 中开发 Product Extension;
  :登记 · 测试 · 签名 · 入库;
  if (已由多个产品验证？) then (是)
    :显式晋升为 Capability Package;
    :发布新的 Platform Release;
  endif
  :更新 Product Definition;
endif
:重新 Resolve / Build / Test / Package;
:产生新的签名 Product Distribution;
stop
@enduml
```

PEP 不要求扩展代码必须在 Workbench 内编写。工程师继续使用 Visual Studio、CMake、Python/DNN 工具和厂商 SDK；PEP 负责生成扩展骨架、登记公开依赖、执行 Conformance、绑定精确制品并统一发布。任何正式产品升级都产生新的 Plan、Build Record 和 Distribution，禁止人工修改旧 Distribution 目录充当新版本。

## 9. 分阶段（图 5：第一阶段范围）

```plantuml
@startuml
' UML 2.0 component diagram
title 9. 分阶段（图 5：第一阶段范围）
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
package "第一阶段（DR-PEP-001 批准的开发主体）" as P1 {
  component "最小 Workbench\n打开定义 · 选能力 · 显冲突\n执行 Forge · 看流水线 · 看输出" as A
  component "Forge Engine 全 DAG\n（构建/测试为 Mock 执行器）" as B
  component "文件系资产库 + 本地发布库" as C
  component "Mock Camera Viewer 示例闭环\n含可独立启动夹具（测试数据，非正式子产品）" as D
  A --> B
  B --> C
  B --> D
}
component "任何正式子产品开发" as X1
P1 ..> X1 : 不包含
component "完整低代码 UI 设计器" as X2
P1 ..> X2 : 不包含
component "分布式构建农场 · 在线服务化" as X3
P1 ..> X3 : 不包含
@enduml
```

| 阶段 | 内容 | 完成判定 |
|---|---|---|
| **第一阶段** | 最小纵向闭环：Workbench→Definition→Forge→Plan→Mock Build/Test→Distribution→Manifest/Record；CLI/CI 并存 | Mock 示例可从 Workbench 与 CLI 各跑通一次；关闭 PEP/Forge 后生成的 Mock 应用仍可独立启动并读取自身 Manifest；**不开发正式子产品** |
| **第二阶段** | 接入真实 Platform Release（Platform Core 阶段性产出后）；真实构建节点替换 Mock 执行器；首个真实子产品（预期 P1 2D 平台）进入派生 | 首个真实 Distribution 发布并可反查 |
| **长期阶段** | Capability 晋升流程运转、多产品并行派生、Release Center/支持矩阵完备、按需扩展 Workbench | 产品族多线运行 |

**取代声明**：`fd9dbb6` 平台候选曾把图形化配置器排在"2～3 个真实产品之后"（其 §5/§9）。母产品定位反转了这一点：**Workbench 不是可有可无的配置器，而是母产品的界面本体，第一阶段即最小交付**。迁移方案登记此取代。

## 10. 与既有文档的关系

- [《总体架构设计 v0.4》](../architecture/QiVision通用视觉平台_总体架构设计_v0.4.md)是 **Platform Core（运行平台）** 的权威；其已批准决策登记表**逐字不动**；
- 五项契约与全部 Decision Record **完全不动**；PEP 是它们的消费者；
- [实现架构与接口总览](../architecture/QiVision_平台实现架构与接口总览_v0.1.md)描述六层**运行平台**；PEP 位于其上、Forge 只属构建期（该文已有对应段落）；
- `fd9dbb6` 三份候选是本文的输入资料：其对象模型与边界结论被[资产模型文档](./QiVision_PEP_资产模型与产品派生_v0.1.md)吸收，其余处置见[迁移方案](../architecture/drafts/QiVision_PEP_文档迁移执行方案_v0.1.md)。

## 11. 开放项

| ID | 开放项 | 阻塞什么 |
|---|---|---|
| OD-PEP-01 | Workbench 与 Forge Engine 的实现技术栈（推荐：第一阶段 `.NET` 单栈，Workbench=WPF；Forge Domain/Application 保持无 WPF 依赖；当前 `net10.0` 仅为仓库开发基线） | 第一阶段开工前由 Architecture Owner 确认；不构成子产品 Runtime 技术栈决定 |
| OD-PEP-02 | 资产库/发布库的第一阶段物理形态（候选：仓库内目录 + 内容寻址文件库） | F-CATALOG/F-PUBLISH 实现 |
| OD-PEP-03 | 产品/平台/扩展三层签名身份与证书体系（沿袭 OD-PP-04） | F-PACKAGE 真实签名（第一阶段可 Mock） |
| OD-PEP-04 | License 执行机制（沿袭 OD-PP-01） | 授权映射停留声明层 |
| OD-PEP-05 | C-PLUGIN 契约（沿袭 OD-PP-02）；Standalone Service Payload Profile（沿袭 OD-PP-10） | 真实插件/服务载荷装载与 Conformance |
| OD-PEP-06 | Product Definition 机器 Schema 冻结时机（示例仅示意；沿袭 OD-PP-03） | F-MODEL 的 Schema 校验从约定转正式 |

### 11.1 第一阶段已批准取值

| 开放项 | 第一阶段取值 | 长期边界 |
|---|---|---|
| OD-PEP-01 | `.NET` 单栈；Domain/Application/Infrastructure 使用当前仓库 `net10.0` 开发基线，Workbench 使用 WPF `net10.0-windows`；Forge 第一阶段为同进程应用服务，外部构建工具仍是子进程 | 不批准子产品 Runtime 使用 .NET；不形成 Windows/.NET 长期支持承诺；以后可把同一 API 宿主为本地服务 |
| OD-PEP-02 | 仓库内受管目录 + 内容寻址文件区；Definition 使用 Git 工作区；Plan/Operation/Record/Candidate 分区；ReleaseRepo 使用跨进程单写者租约 + 原子发布指针 | Ports 隔离物理形态，后续可换服务/制品库 |
| OD-PEP-03 | 只实现明确标记的 Mock Signer，不能产生 Production/Trusted 状态 | 真实密钥、证书、轮换和离线签名另立安全决策 |
| OD-PEP-04 | 只保存/校验 License Feature 声明映射，不实现真实 License 服务 | 真实授权执行不阻塞 Mock 闭环，也不得被 Mock 宣称覆盖 |
| OD-PEP-05 | 第一阶段夹具只使用 Mock Studio UI Contribution，不装载 Runtime Plugin 或 Standalone Service | C-PLUGIN 与 Service Payload Profile 批准后才能接真实对应载荷 |
| OD-PEP-06 | PEP-0 先冻结身份与规范化契约/Golden，再冻结**内部 v0.1 Schema**；作者格式允许 YAML Codec，语义摘要基于 JCS Plan/Identity 投影；这是内部开发契约，不是长期客户格式 | Schema 消费者开工后变更必须带版本与迁移；YAML 库需在代码 Work Item 中显式批准 |

这六个取值足以启动第一阶段，不关闭长期开放问题。若 Human Architecture Owner 不批准其中任一项，只阻塞其直接消费者，不回退已经明确的母产品层级。

## 变更记录

| 版本 | 变更 |
|---|---|
| v1.0 Candidate | 首版并经独立语义收口：确立 PEP 母产品十条唯一产品关系；区分 PEP Workbench、子产品 Studio 与 Runtime；补齐 Definition Repository、子产品离线独立性、Variant/Distribution 身份、新功能/扩展/升级和发布不可覆写规则；六项开放项 |
