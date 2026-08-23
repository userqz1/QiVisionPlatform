# QiVision 产品平台与产品派生架构

| 项目 | 内容 |
|---|---|
| 文档 | `QiVision_产品平台与产品派生架构_v0.1` |
| 层级 | **L2 子系统架构候选**（产品平台与产品派生领域） |
| 状态 | **SUPERSEDED**；已由 [QiVision PEP 资产模型与产品派生](../pep/QiVision_PEP_资产模型与产品派生_v0.1.md) 取代；本文仅作历史输入，不再作为实现来源 |
| 权威依据 | [总体架构 v0.4](./QiVision通用视觉平台_总体架构设计_v0.4.md)（§13 项目/配方/部署包、§15 五项契约、§17 仓库结构、§18 分阶段）、[模块边界 v0.1](./QiVision_模块边界与依赖规则_v0.1.md)、已批准 Decision Record |
| 输入草案 | 旧目录未入库草案《架构文档体系与设计交付规范_v0.1》§3 的产品平台定位与对象区分被本文吸收并扩展；该草案不在 main，冲突已在[《现有设计文档整合盘点》](./drafts/QiVision_现有设计文档整合盘点.md)登记 |
| 命名冲突 | 本历史文档中 `PEP` 曾表示 Product Extension Package；新权威命名中 `PEP` 只表示 Product Engineering Platform，Product Extension 不得缩写为 PEP |

---

## 0. 一句话定位

QiVision 是一个**内部产品平台**（软件产品线）：Domain Engineering 维护共享的 Platform Core 资产，Product Engineering 用声明式 Product Definition 从**版本化 Platform Release** 派生出各个官方产品；派生工具（Internal Product Factory）只在内部构建期运行，**客户产品只依赖 Platform Release 的产物，不依赖在线运行的 Product Factory**。

产品平台不是 Runtime 的第七层，而是**利用现有 Studio、Runtime、插件、UI 贡献和授权能力组装官方产品的组合机制**。它组合已有能力，不发明新的运行期语义。

---

## 1. 定位与角色

### 1.1 两类工程活动

| 活动 | 名称 | 产出 | 归属 |
|---|---|---|---|
| 领域工程 | Domain Engineering | Platform Core：契约、Runtime/Studio 模块、SDK、官方插件、模板、Conformance | 平台团队；受五项契约与模块边界治理 |
| 产品工程 | Product Engineering | Product Definition、Product Variant、Product Distribution、产品测试与支持矩阵 | 产品团队；只消费版本化平台资产 |

两者的边界规则（RV-PP-001 修订）：产品侧**允许**拥有自己的能力资产 —— **Product Extension Package**（产品扩展包），但它只能依赖公开契约与 SDK、必须通过 Conformance、不得修改 Runtime Core；**不允许**的是以私有补丁、fork 或 clone-and-own 的方式在产品侧复制或改动平台代码。产品扩展被证明真正通用后，经**显式晋升**成为共享的 Platform Capability 进入 Platform Release（§7）。这一"扩展合法、分叉非法、通用即晋升"的机制是防止产品线退化为多套分叉代码库的核心。

### 1.2 三个层

| 层 | 内容 | 交付边界 |
|---|---|---|
| **QiVision Platform Core** | 五项契约、Runtime（R-\*）、Studio（S-\*）、V3D-\*、D-\*、SDK、官方插件（PLUG-\*）、模板库、Conformance 向量 | 以 **Platform Release** 形式版本化交付给产品工程；部分随产品交付给客户 |
| **Internal Product Factory** | Product Definition 校验器、约束求解、组合器、有限胶水生成、构建/签名/发布流水线、Build Record 存储 | **只在内部运行，永不交付客户**；客户产品安装物中不存在任何 Factory 引用 |
| **QiVision Products** | General Studio、Device Manager、Operator Console、后续 2D/3D 专业产品；各产品可自有 **Product Extension Package**（签名插件/UI 扩展/模板包） | 以 **Product Distribution** 交付客户；运行期不知道 Factory 存在 |

### 1.3 上下文图

```plantuml
@startuml
' UML 2.0 component diagram
title 1.3 上下文图
skinparam shadowing false
skinparam componentStyle uml2
package "Domain Engineering（平台团队）" as DE {
  component "Platform Core 源码\n契约 · R-* · S-* · 插件 · SDK · 模板" as CORE
  component "Platform Release\n版本化 · 签名 · 不可变" as REL
  CORE --> REL : 构建 · Conformance · 签名
}

package "Product Engineering（产品团队）" as PE {
  component "Product Definitions\n声明式 · 单一权威 · 入库版本化" as DEF
  component "Product Extension Packages\n产品自有 · 签名 · 仅依赖公开契约/SDK" as PEP
  component "Internal Product Factory\n校验 · 求解 · 组合 · 构建 · 签名 · 发布" as FACTORY
  DEF --> FACTORY
  PEP --> FACTORY
  REL --> FACTORY
  component "Product Distribution\n含签名 Distribution Manifest" as DIST
  FACTORY --> DIST
  component "Product Build Record\n草稿起建 · 签名后定稿 · 随发布原子提交" as BR
  FACTORY --> BR
}

component "客户现场\n产品运行期不依赖 Factory" as CUST
DIST --> CUST : 安装物 · 发布说明 · 支持矩阵
CUST ..> PE : 需求反馈
PE ..> DE : 扩展证明通用 → 显式晋升为 Platform Capability
@enduml
```

### 1.4 客户依赖边界

- 客户产品在**构建期**由 Factory 从某个精确 `platform_release_id` 派生；
- 客户产品在**运行期**只包含 Platform Release 的产物子集 + 产品扩展包 + 组合物 + 品牌资源 + 签名的 **Distribution Manifest**（§2.3，RV-PP-003）；
- Factory、Product Definition 原文、Build Record 正文、内部支持矩阵**均不出现在客户安装物中**；Distribution Manifest 只携带 Build Record 的**内部定位符**，记录本体留在内部；
- 客户可见的是：Product Distribution、其签名、Distribution Manifest、版本号、发布说明和公开支持范围。

---

## 2. 产品派生对象模型

### 2.1 对象身份与关系表

沿用平台已批准的身份纪律（DM-2：身份与内容哈希严格分离；P-004：稳定 ID 与快照 ID 分离）：**ID 表达身份，哈希表达内容，二者不得互相替代**。

各对象标注生命周期阶段（设计期＝人编辑资产 / 构建期＝Factory 派生与构建 / 安装期＝随 Distribution 到达现场 / 运行期＝装载与执行参与）：

| 对象 | 稳定身份 | 版本化 | 生产者 | 消费者 | 生命周期 | 一句话定义 |
|---|---|---|---|---|---|---|
| Product Definition | `product_id`（如 `qivision.studio.general`） | `product_version`（semver） | 产品团队 | Factory | 设计期编辑，构建期消费；不随产品交付 | 一个官方产品的声明式定义：身份、能力与扩展选择、组合、品牌、授权映射 |
| **Platform Capability**（RV-PP-001） | `capability_id`（命名空间化） | 随 Platform Release | 平台团队 | Product Definition 引用 | 设计期定义，构建期解析，运行期以模块/插件形态存在 | **共享平台**登记的可选能力单元，映射到模块/插件/UI 贡献/节点目录/模板/License Feature |
| **Product Extension Package**（RV-PP-001） | `extension_id`（产品命名空间下） | 独立 semver | **产品团队** | Product Definition 引用 | 设计期开发，构建期过封套检查与各 Payload 专用 Conformance，安装期分发，运行期各 Payload 由其语义 Owner 裁决（插件→C-PLUGIN，UI 贡献→Studio，模板→模板 Owner） | **产品域通用包封套**，载荷分三类：Runtime Plugin / Studio UI Contribution / Template（语义各归其 Owner，见 §2.3） |
| Platform Release | `platform_release_id` | 平台版本 + 构建号 | 平台 CI | Factory | 构建期输入（不可变） | 不可变、已签名、已过 Conformance 的平台资产快照 |
| **Resolved Product Plan**（RV-PP-002） | 其规范化内容摘要 | 每次派生唯一 | Factory 求解阶段 | 构建/记录阶段 | 构建期制品 | 一次派生的完整解析结果：绑定定义内容摘要、精确 Release、精确制品、求解能力/贡献、资源摘要与 Constraint Model 版本 |
| Product Variant | `variant_id` ＝ 规范化 Resolved Product Plan 的摘要派生 | 隐含 | Factory | 构建阶段 | 构建期身份 | 具体可构建组合的确定性身份 |
| Product Distribution | `distribution_id`（variant × 目标平台） | 随产品版本 | Factory | 客户 | 构建期产出，安装期交付 | 已构建、已签名的可安装产物集，内含 Distribution Manifest |
| **Distribution Manifest**（RV-PP-003） | 随 `distribution_id` | 随 Distribution | Factory | 现场诊断/部署检查/支持 | 构建期生成并签名，安装期随产品存在，运行期只读 | 随产品交付的签名清单：最小非敏感产品身份与内容摘要集（§2.3） |
| Product Build Record | `build_record_id` | 每次派生唯一 | Factory | 审计/支持（内部） | 构建期草稿起建、签名后定稿，永不交付客户 | 从输入哈希到输出哈希的完整追溯记录（RV-PP-004 生命周期见 §4） |
| Compatibility/Constraint Model | 随 Platform Release 发布 | 随 Release（版本号计入 Resolved Product Plan） | 平台团队 | Factory 求解器 | 构建期规则 | requires/excludes 与版本区间规则 |

### 2.2 对象关系

```plantuml
@startuml
' UML 2.0 class diagram
title 2.2 对象关系
skinparam shadowing false
left to right direction
class "Product Definition\nproduct_id@version" as PD
class "Platform Capability\ncapability_id" as CAP
class "Product Extension Package\nextension_id" as PEP
class "Platform Release\nplatform_release_id" as PR
class "Constraint Model\n(版本计入 Plan)" as CCM
class "Resolved Product Plan\n规范化摘要" as RPP
class "Product Variant\nvariant_id = digest(Plan)" as PV
class "Product Distribution\ndistribution_id" as DIST
class "Distribution Manifest\n签名 · 随产品交付" as DM
class "Product Build Record\n草稿→定稿" as BR

PD --> CAP : 按 ID+兼容范围引用
PD --> PEP : 按 ID+版本引用
PR --> CAP : 提供并版本化
PR --> CCM
PD --> RPP
PR --> RPP : 解析为精确 Release
PEP --> RPP : 精确制品哈希
CCM --> RPP : 求解
RPP --> PV
PV --> DIST : 按目标平台构建
DIST --> DM
RPP --> BR
DIST --> BR : 定稿后原子提交
@enduml
```

### 2.3 各对象的关键不变量

**Product Definition**
- 是产品的**唯一权威**：四种开发方式（§5）都读写同一份定义；
- 只**引用**平台对象（`capability_id`、`platform_release_id` 版本区间、模板 ID、License Feature ID），不内嵌其内容；
- 不含现场设备地址、工艺阈值、密钥或任何客户数据（§10）；
- 入 Git 仓库、按产品版本化、走正常评审。

**Platform Capability**（原"Capability Package"，RV-PP-001 更名）
- **共享平台**的选择词汇，不是新的装载单位：运行期装载单位仍是模块与插件，信任与签名仍由 C-PLUGIN 体系裁决（候选，见 §11）；
- 每个能力声明 `requires` / `excludes` / 平台版本区间，进入 Constraint Model；
- 内容映射（含哪些模块、插件、UI 贡献、节点目录、模板、License Feature）由 Platform Release 携带，产品定义不复制。

**Product Extension Package**（RV-PP-001，第二轮修订）
- 定性：产品域的**通用包封套（envelope）**，**不是一种统一的运行期插件类型**。封套层只统一五件事：
  1. `extension_id` 与版本；
  2. 目标产品 / Platform Release 兼容约束；
  3. 内容摘要与包完整性；
  4. Product Extension 发布者签名；
  5. 在 Resolved Product Plan 中的精确制品绑定。
- 封套内载荷（Payload）分三类，**各归其语义 Owner**，封套不重定义任何载荷语义：

  | Payload | 语义 Owner | 边界规则 |
  |---|---|---|
  | Runtime Plugin Payload | **C-PLUGIN** | Manifest、信任、隔离、装载生命周期与 Plugin Conformance 全归 C-PLUGIN；产品身份不带来任何豁免；仅依赖公开契约与 SDK，不得修改 Runtime Core |
  | Studio UI Contribution Payload | **Studio Contribution API 与 Studio 扩展加载器** | 可依赖 Studio 公开 UI SDK；不得进入 Runtime，也不得进入 C-PLUGIN 的 Runtime ABI |
  | Template Payload | **Template Schema 及 Project/Recipe 兼容校验** | 声明式资产；默认不具备代码执行能力，不经 Plugin Host 装载 |

- Conformance 分两层：所有扩展包先通过**通用封套完整性/签名/兼容检查**；每种 Payload 还必须通过其语义 Owner 定义的**专用 Conformance**；
- 装载与信任裁决按 Payload 收窄：**只有 Runtime Plugin Payload** 的装载、信任与隔离归 C-PLUGIN；UI Contribution 归 Studio，Template 归模板 Owner；
- 独立版本化并以精确制品哈希进入派生（见 Resolved Product Plan）；
- 被证明真正通用后，经**显式晋升流程**移交所有权成为 Platform Capability 进入 Platform Release（晋升准入标准为 OD-PP-08）；晋升是唯一从产品资产变为平台资产的通道。

**Platform Release**
- 不可变：发布后任何修改都产生新 `platform_release_id`；
- 自带 Conformance 通过证据与签名；
- **范围声明与精确解析分离**（RV-PP-002）：Product Definition 可以声明 Release **兼容范围**；派生时 Factory 必须把范围**解析为一个精确 `platform_release_id`** 并记入 Resolved Product Plan。禁止引用平台仓库任意 commit 或未发布构建；构建物中不存在"范围"，只存在精确 Release。

**Resolved Product Plan**（RV-PP-002）
- 一次派生的完整解析结果，其规范化摘要**至少绑定**：
  1. Product Definition **内容摘要**（不以 `product_version` 代替——同版本号改内容必须产生不同摘要）；
  2. 解析出的精确 `platform_release_id`；
  3. 全部平台制品与产品扩展制品的精确身份与内容哈希；
  4. 求解得到的能力集与贡献集；
  5. 模板、品牌等资源的内容摘要；
  6. Constraint Model 版本。
- `variant_id` 从规范化 Resolved Product Plan 的摘要**确定性派生**——上述任何一项变化都必然产生新 `variant_id`；
- Plan 本体存入 Build Record，是"给定现场产品→反查全部输入"的锚点。

**Product Distribution 与 Distribution Manifest**（RV-PP-003）
- Distribution 按目标平台（Windows x64 / Linux x64，遵循总体架构 §5 平台矩阵）分别产出并分别签名；
- 每份 Distribution 内含一份**签名的 Distribution Manifest**（也称 Product Runtime Manifest），随产品交付，内容限于**最小非敏感集**：产品身份与版本、`distribution_id`、精确 `platform_release_id`、能力集、模块/插件（含扩展包）内容摘要、UI 贡献集、License Feature 集、Build Record **内部定位符**；
- Manifest **不是** Product Definition：不含定义原文、比较范围、求解过程或任何内部路径；
- Manifest **不构成对 Factory 的运行期依赖**：它是静态签名文件，供现场诊断、部署前检查（呼应总体架构 §13 部署检查）与支持定位使用；Factory 不在线也完全可用。

**Product Build Record**（RV-PP-004 生命周期）
- **派生开始即建草稿**，流水线各阶段向其累积事实（校验结论、Plan、构建环境引用——沿用 P-004 `registry_id`/`machine_id` 引用方式、各阶段产物哈希、操作者与 UTC 时间）；
- Distribution 签名完成后**先定稿（Finalize）**：定稿后不可变；
- 发布采用**原子可见性语义**：Build Record 持久化闭合后，Distribution 才能转为公开可见——不存在"已发布但记录缺失"的窗口。具体实现可用同库事务、提交屏障或发布指针切换，**L2 不锁定存储实现**；
- 与 Evidence Manifest v2 同族但属于产品域，**不复用也不修改**治理域的 Evidence 机制。

---

## 3. 产品定义与既有对象的边界

Product Definition 最容易与七类既有对象混淆。逐项区分（前六行吸收自旧目录草案 §3.1，按当前 main 契约状态修订并扩展）：

| 对象 | 谁定义 | 表达什么 | 何时变化 | Product Definition 与它的关系 | 绝不允许 |
|---|---|---|---|---|---|
| **Project** | 客户工程师/SI | 一个视觉工程的结构、资源与 Workflow Revision（C-PROJECT） | 工程开发时 | 产品可内置**模板**引导新建 Project；不包含任何具体 Project | 产品定义保存客户工程内容 |
| **Recipe** | 工艺/生产人员 | 已有 Workflow 允许变化的生产参数（C-PROJECT） | 换型/生产时 | 同上，只经模板引用 | 产品定义保存工艺阈值 |
| **Deployment** | 工程师/运维 | Project Revision 在目标 Runtime 的设备/资源/环境绑定（`project.qvpkg`，总体架构 §13） | 部署时 | 完全无关：Deployment 是客户运行期对象；产品定义只决定装出来的产品**支持**哪些部署能力 | 产品定义记录现场设备地址 |
| **Plugin** | 平台/伙伴/客户开发者 | 可装载、版本化、授权、隔离的能力包（C-PLUGIN 候选） | 安装/升级时 | 产品定义**选择**随产品分发的插件集——来源可以是 Platform Capability（共享）或本产品的 Product Extension Package（自有）；插件信任、签名、隔离裁决权全在插件体系 | 通过产品配置绕过插件信任等级 |
| **Workflow Node** | 插件作者 | 执行角色（C-WORKFLOW INode），经插件提供 | 插件版本变化时 | 产品定义选择**节点目录的默认可见子集**；不定义节点、不改节点语义 | 产品定义修改节点行为或注入私有节点语义 |
| **Template** | 平台或方案团队 | 新建 Project/Recipe/Operator 页面的起始内容 | 资产创建时 | 产品定义按 ID 引用随产品内置的模板集 | 把模板内容内嵌进产品定义 |
| **License Feature** | 商务 + 平台 | 商业授权的最小计费/开关单元 | 商务策略变化时 | 产品定义声明 **Capability → License Feature 映射**；授权的校验与执行是平台机制（L6 License，机制未设计，OD-PP-01） | 通过产品配置绕过授权检查 |

总的边界感来自生命周期而非一刀切：各对象所处阶段见 §2.1 生命周期列（复审修订：原"Product Definition 之外全部是运行期对象"的断言不成立——如 Template 是设计期资产、Deployment 横跨部署与运行、Plugin 横跨设计/安装/运行——已删除）。不变的硬规则只有一条：**Product Definition 及派生过程的一切构建期制品（Plan、Build Record）永远不进入客户现场的变更循环。**

---

## 4. 产品派生流水线（构建期）

```plantuml
@startuml
' UML 2.0 activity diagram
title 4. 产品派生流水线（构建期）
skinparam shadowing false
start
:读取 Product Definition\n(product_id@version);
:派生开始即建立 Product Build Record 草稿;
note right
  草稿贯穿累积各阶段事实（RV-PP-004）
end note
:1 Schema / 语义校验\n字段合法 · 引用可解析 · 禁止字段不存在;
:2 功能依赖与互斥求解\nrequires/excludes · Release 范围解析到精确版本;
note left
  输入：Platform Release
end note
:3 组件 / 插件 / 扩展解析\n得到精确制品集;
note left
  输入：Platform Release、Product Extension Packages
end note
:4 组合 UI / 节点 / 模板 / 授权贡献;
:生成 Resolved Product Plan\nvariant_id = digest(规范化 Plan);
:5 生成有限胶水与资源;
:6 按目标平台构建安装物;
note left
  构建输入绑定精确 Platform Release
end note
:7 执行 Contract / Extension / Product Conformance;
:8 签名 Distribution 与 Distribution Manifest;
:9 Finalize Build Record\n定稿后不可变;
:10 原子公开 Distribution;
note right
  Record 持久化闭合后 Distribution 才可见；
  L2 不锁定同库事务、提交屏障或发布指针实现。
end note
stop
@enduml
```

各阶段的裁决规则：

| # | 阶段 | 失败处理 | 关键约束 |
|---|---|---|---|
| 0 | Build Record 草稿创建 | 无法建稿则派生不启动 | RV-PP-004：记录先于过程，草稿贯穿累积各阶段事实 |
| 1 | Schema/语义校验 | 显式报错清单，拒绝进入求解 | 禁止字段（§10）在此挡下；未知字段拒绝而非忽略 |
| 2 | 依赖/互斥求解 | 无解时输出**最小冲突集**，不自动放宽 | 规模按数十个 Capability 设计，**不建设通用 SAT 生态**（防过度工程）；Release 兼容范围在此解析为**精确 Release**（RV-PP-002） |
| 3 | 组件/插件/扩展解析 | 缺失/版本不满足即失败 | 平台制品只从解析出的精确 Release 取；产品扩展制品按精确哈希取；不取仓库任意 commit |
| 4 | 组合 → **Resolved Product Plan** | 贡献 ID 不存在即失败 | 只操作稳定 ID；不触碰 WPF 类型（§6）；Plan 定稿并派生 `variant_id`（RV-PP-002） |
| 5 | 有限胶水生成 | — | 产物枚举见 §5.1；全部是可 diff 的声明式制品 |
| 6 | 构建 | 标准构建失败语义 | 复用平台构建链；Factory 不 patch 平台二进制 |
| 7 | Conformance | 任一失败则不进入签名 | 契约向量（`tests/contract/**` 机制）+ **扩展包封套检查与各 Payload 专用 Conformance**（RV-PP-001）+ 按声明能力集选择的产品冒烟 |
| 8 | 签名 | 无签名不发布 | Distribution 与 **Distribution Manifest**（RV-PP-003）一并签名；平台/产品/插件分层签名，插件签名归 C-PLUGIN |
| 9 | **Finalize Build Record** | 定稿失败则不发布 | RV-PP-004：签名之后、发布之前定稿；定稿后不可变 |
| 10 | **原子可见性发布** | 可见性切换失败则整体不可见 | RV-PP-004：**原子可见性语义**——Record 持久化闭合后 Distribution 才公开可见；同库事务、提交屏障或发布指针均可实现，L2 不锁定存储实现 |

---

## 5. 四种内部开发方式

| 方式 | 适用 | 与权威的关系 |
|---|---|---|
| ① 声明式 Product Definition | 一切产品；阶段一唯一方式 | **即权威本身** |
| ② CLI / 脚本 | CI、批量派生、diff、校验 | 读写①，无私有状态 |
| ③ 代码扩展 | 产品确需的新能力 | 两条合法路径（RV-PP-001）：**产品自有** → 开发为 Product Extension Package（封套签名 + 各 Payload 过其 Owner 专用 Conformance），被①按 `extension_id` 选择；**确属通用** → 经显式晋升成为 Platform Capability 进入 Platform Release 后被①选择。两条路径都不产生第二种产品格式 |
| ④ 图形化 Product Configurator | 阶段二起的内部编辑体验 | **只是①的编辑器**：打开、校验、保存同一份定义 |

三条硬规则：

1. **四者共用同一份 Product Definition，不存在第二种产品格式。** Configurator 的保存产物就是①的文件；CLI 的输入输出就是①的文件。
2. **Configurator 不是运行时。** 它不参与构建、不持有独立数据库、不产生只有它能理解的状态；删掉 Configurator，产品线照常运转。
3. **代码扩展不绕过平台机制。** 产品扩展包与平台能力走同一套契约、SDK、Conformance 与签名要求，产品定义只做选择；扩展不得修改 Runtime Core，通用后经显式晋升移交平台（RV-PP-001）。这是 §1.1 边界规则在开发方式上的投影。

### 5.1 "有限胶水生成"的封闭清单

生成器只允许产出以下**声明式、可 diff、可评审**的制品，本清单收窄需评审：

- 组合清单（模块/插件/贡献的最终集合，供装载器消费）；
- DI/注册表登记列表；
- 品牌资源索引（图标、名称、主题引用）;
- 安装器描述与快捷方式定义；
- 默认工作区布局声明。

**明确不生成**：业务逻辑代码、节点实现、UI 控件代码、任何需要人工后续维护的源文件（§10 失败模式七）。

---

## 6. UI 与功能组合

### 6.1 组合词汇

产品定义通过**稳定贡献 ID**选择，全部 ID 由平台侧（Studio 模块与插件）定义并随 Platform Release 发布：

| 组合面 | 提供方 | 产品定义做什么 |
|---|---|---|
| 菜单、命令、Dock 面板 | S-SHELL/S-EDITOR 等 Studio 模块暴露的贡献点 | 选择贡献集合与默认布局 |
| Viewer 工具 | S-VIEW2D、S-VIEW3D-HOST（+V3D-\*） | 选择启用的 Viewer 能力包 |
| Workflow Node Catalog | 插件（经 C-WORKFLOW registry 机制） | 选择默认可见的目录子集 |
| 设备/算法能力包 | 官方插件（R-DEVICE 词汇、算法 Adapter） | 选择随产品分发的插件集 |
| Project/Recipe/Operator 模板 | 平台/方案团队模板库 | 按 ID 引用内置模板集 |
| 品牌 | 产品自有资源 | 提供名称、图标、主题、发布渠道 |
| 授权映射 | 商务定义的 License Feature | 声明 Capability → Feature 映射 |

### 6.2 WPF 隔离

**WPF 类型不进入 Product Definition，也不进入任何 Runtime 契约。** 产品定义只写抽象贡献 ID；Studio 内部把 ID 映射到 WPF 实现。这是模块边界既有规则（"WPF 只属于 Studio 表现层"）在产品域的延伸——它保证：

- 产品定义可以描述**不含 Studio 的产品**（如 Operator Console：Runtime + HMI Service + 浏览器）；
- 未来更换 Studio 技术栈（D1 的 §16 重评触发条件）不会波及任何产品定义。

### 6.3 运行期产品结构

```plantuml
@startuml
' UML 2.0 deployment diagram
title 6.3 运行期产品结构
skinparam shadowing false
skinparam componentStyle uml2
node "某产品在客户现场的安装物（Distribution 展开）" as INSTALL {
  component "品牌资源 + 产品身份" as BRAND
  node "Studio（若该产品含工程端）" as STUDIO {
    component "S-SHELL + 选定 Studio 模块" as SHELL
    component "组合清单：菜单/面板/Viewer/节点目录" as CONTRIB
  }
  node "Runtime（按产品选择）" as RT {
    component "R-* 模块（来自 Platform Release）" as RCORE
    component "选定插件集：平台能力插件 + 扩展包 Runtime Plugin 载荷\n（各自签名，C-PLUGIN 裁决装载；UI 贡献载荷归 Studio 装载）" as PLUGS
  }
  component "内置模板集（含扩展包模板）" as TPL
  component "License Feature 映射（校验机制归平台 L6）" as LIC
  component "签名 Distribution Manifest\n身份 · 精确 Release · 摘要集 · Record 定位符\n（非 Definition，运行期只读，不依赖 Factory）" as DMAN
}
STUDIO --> RT : Platform Protocol
@enduml
```

运行期没有 Factory；产品不知道自己是被派生出来的。装载、信任、授权检查全部走平台既有机制——产品组合物只是这些机制的**输入**，不是旁路。

---

## 7. 变化管理

| 关切 | 机制 | 归属 |
|---|---|---|
| 依赖/互斥 | Capability 的 requires/excludes，Constraint Model 随 Release 发布，派生期求解 | 平台声明，Factory 执行 |
| 版本兼容 | 定义声明 Release 兼容范围，派生解析为精确 `platform_release_id`（RV-PP-002）；**通用封套兼容归产品平台 Extension Package 规范；各 Payload 的 API 兼容归对应 Owner**（Runtime Plugin→C-PLUGIN，UI 贡献→Studio Contribution API，模板→Template Schema）；契约版本语义归各契约 §版本条款 | 分层，产品域不重定义 |
| 能力晋升 | Product Extension 证明通用 → 显式晋升为 Platform Capability：所有权移交平台、进入 Release 与 Constraint Model、原扩展 ID 弃用并在下个产品版本改选平台能力（RV-PP-001；准入标准 OD-PP-08） | 平台裁决，产品提请 |
| 产品升级 | 产品新版本 = 新 Definition 版本 × 新 Release 重新派生；客户 Project/Recipe 迁移完全走 C-PROJECT migration 机制，产品域**零私有迁移逻辑** | C-PROJECT |
| 安全/签名 | Release 签名（平台）、Distribution 签名（产品）、插件签名（C-PLUGIN）三层；配置不能豁免任何一层 | 分层 |
| 授权 | 映射在产品定义，执行在平台 License 机制（OD-PP-01） | 平台 |
| 构建来源追溯 | Build Record 全哈希绑定；支持"给定现场产品版本 → 反查全部输入" | Factory |
| 支持与测试矩阵 | 每个发布的 Variant 进入支持矩阵；测试选择按声明能力集裁剪，矩阵爆炸由"产品数 × pinned Release 数"自然约束（不承诺任意组合可支持） | 产品工程 |
| 单向依赖 | 产品专属代码以 Product Extension Package 存在（仅公开契约+SDK）或经晋升进入平台；**Runtime Core 不出现任何 `#if PRODUCT_X`**，扩展不得修改 Runtime Core；Factory 不 patch 平台二进制 | 架构不变量 |

---

## 8. 首批参考产品

以下只说明**组合差异**，全部使用现有架构词汇，不虚构未批准的功能：

| 产品 | 组合（能力选择的差异） | 共享 |
|---|---|---|
| **QiVision General Studio** | 完整工程端：S-SHELL/S-EDITOR/S-VIEW2D/S-VIEW3D-HOST + Debug Runtime + 全部官方节点目录与模板 | 同一 Platform Release、同一五项契约、同一插件信任体系、同一 Conformance |
| **QiVision Device Manager** | 以设备能力包与诊断面板为中心的工程端子集：S-SHELL + 设备相关面板/插件 + `qivision-devicectl` 能力；无（或最小化）Workflow 编辑面 | 同上 |
| **QiVision Operator Console** | 不含 Studio：Production Runtime + HMI Service（Operator Gateway）+ Operator 模板 + 品牌；浏览器交付（总体架构 §5：Operator = Web） | 同上 |
| **后续 2D/3D 专业产品** | 差异集中在 Viewer 能力包（S-VIEW2D vs V3D 栈）与节点目录子集 | 同上 |

判据（RV-PP-001 修订）：**任何两个产品的差异都必须能表达为 Product Definition 的差异**——差异的载体或者是平台能力选择，或者是该产品自有的 Product Extension Package 引用。两条都做不到时，说明缺的是平台机制（公开契约/SDK/贡献点不够用），应回流 Domain Engineering 补机制，而不是给某个产品开后门或改平台代码。

---

## 9. 分阶段建设

与总体架构 §18 阶段对齐；**完整图形化 Product Designer 不是平台代码开工的前置条件**：

| 阶段 | 内容 | 进入条件 |
|---|---|---|
| **一** | 手写 Product Definition + CLI/CI 组合；General Studio 是第一个（也可能唯一的）定义 | 平台阶段 A/B 产出可组合资产后即可；文档与定义先行 |
| **二** | 有 ≥2 个真实产品后建设内部表单/图形化 Configurator（只是编辑器，§5） | 真实产品暴露出编辑痛点，而非预测 |
| **三** | 只对**重复且稳定**的内容做有限代码生成（§5.1 清单内） | 同类胶水手写 ≥3 次且格式已稳定 |

反向约束：阶段一没有 Factory 服务，"Factory"就是仓库里的校验脚本 + CI 任务；不先建平台性基础设施再等产品。

---

## 10. 非目标与失败模式

| # | 不做/不允许 | 为什么是失败模式 |
|---|---|---|
| 1 | 任意应用生成器 | 产品平台的词汇封闭于平台能力；开放词汇=失去契约保护 |
| 2 | 面向客户的万能低代码平台 | 客户差异走 Project/Recipe/插件/模板（README 已定原则）；产品派生是**内部**机制 |
| 3 | Product Definition 保存现场设备地址、工艺阈值、密钥 | 混淆构建期与运行期对象；泄漏客户数据进产品仓库 |
| 4 | 通过配置绕过插件信任与授权 | 组合物只是平台安全机制的输入，永远不是旁路 |
| 5 | 为每个产品 fork Runtime Core | 产品线退化为 N 套代码库；修复无法一次性传播 |
| 6 | clone-and-own | 同上；共性需求必须回流平台 |
| 7 | 生成大量难以维护的业务代码 | 生成物限定于 §5.1 封闭清单；生成的"代码"只有声明式制品 |
| 8 | Configurator 演化为第二运行时/第二格式 | §5 硬规则 2；一旦发生即为架构违规 |
| 9 | Factory 成为客户依赖 | §1.4 边界；客户产物中出现 Factory 引用即为发布阻断缺陷 |
| 10 | 产品定义直接引用平台仓库 commit | 绕过 Release 的不可变性与 Conformance 证据 |

---

## 11. 与五项契约和现有模块的依赖

| 契约 | 产品平台如何消费 | 现状与风险 |
|---|---|---|
| C-DATA（v1.0 已批准） | 不直接消费；经模块/插件间接 | 无 |
| C-WORKFLOW（Gate A 范围批准） | 节点目录选择依赖其 registry 机制 | 完整 v1.0 未发布，目录字段不冻结 |
| C-PROJECT（Gate A 范围批准） | 模板引用其 Project/Recipe 结构；产品升级依赖其 migration | 同上 |
| C-PROTOCOL（Gate A 范围批准） | 产品结构中 Studio↔Runtime 通信的既有边界 | 无新增要求 |
| **C-PLUGIN（契约目录为空）** | **最重依赖**：插件选择、信任、签名、License Feature 载体，以及 **Product Extension Package 的插件形态与其 Conformance 判据**，都在其 Manifest 语义上 | **本文最大外部风险**：`contracts/plugin/` 仅有 `.gitkeep`，仅有候选文档（插件体系设计、Device Profile）。产品域字段凡触及插件 Manifest 者一律标注"待 C-PLUGIN"（OD-PP-02） |

模块依赖：产品定义的选择词汇来自模块边界 v0.1 定义的 26 个模块与插件类型；本文不新增模块，仅在 L3 阶段可能提出 `S-SHELL` 贡献点机制与 Factory 工具的归属建议（见 §12）。

## 12. 产品定义字段分类示例（不冻结编码）

仅示意**字段的类别与纪律**，具体 JSON/YAML 编码、字段名与 Schema 属 L4（OD-PP-03）：

| 类别 | 示例字段 | 纪律 |
|---|---|---|
| 身份 | product_id、product_version、显示名、发布渠道 | 稳定 ID，semver |
| 派生输入 | platform_release **兼容范围**声明、目标平台集 | 范围仅是声明；派生必须解析为精确 Release 并记入 Resolved Product Plan（RV-PP-002） |
| 能力选择 | Platform Capability 引用列表（含版本区间）、Product Extension 引用列表（`extension_id`+版本） | 只写 ID，不内嵌内容；扩展制品按精确哈希进入 Plan |
| UI 组合 | 贡献 ID 集、默认布局、节点目录子集、Viewer 能力 | 无 WPF 类型 |
| 内容 | 模板 ID 集 | 引用，不内嵌 |
| 品牌 | 图标/主题/名称资源引用 | 产品自有资源 |
| 授权 | capability→license feature 映射 | 只有映射，无执行逻辑 |
| 元数据 | 维护者、支持声明、变更说明 | — |
| **禁止** | 设备地址、工艺阈值、密钥、客户数据、绝对路径、平台仓库 commit | 校验阶段 1 直接拒绝 |

## 13. 需要后续形成的 L3/L4 文档

| 层 | 文档 | 前置 |
|---|---|---|
| L3 | Studio 贡献点机制设计（贡献 ID 词汇的定义方） | Studio UI 架构（已有候选 WI-STUDIO-UI-ARCH-001） |
| L3 | Capability Registry 与 Constraint Model 设计 | 本文批准 |
| L3 | Product Factory 流水线与 Build Record 设计（含草稿→定稿→原子发布机制与 Resolved Product Plan 规范化规则） | 本文批准；Evidence v2 经验可借鉴但不复用 |
| L3 | Product Extension Package **envelope** 规范（封套五要素 + 晋升流程） | 本文批准 |
| L4 | Studio UI Contribution API（UI Contribution Payload 的 Owner 规格） | 本文批准 + Studio 技术方案 |
| L4 | Template Package 格式（Template Payload 的 Schema 与 Project/Recipe 兼容校验） | 本文批准 + C-PROJECT |
| — | Runtime Plugin Payload 不新增文档，继续依赖 **C-PLUGIN**（其缺口即 OD-PP-02） | — |
| L4 | Distribution Manifest 信息模型与签名规格 | envelope 规范 + OD-PP-04 |
| L4 | Product Definition 信息模型与机器 Schema | 上述 L3 + C-PLUGIN Manifest 可依赖 |
| L4 | 产品签名与发布库规范 | 签名身份体系决策（OD-PP-04） |
| L4 | Configurator 设计 | 阶段二进入条件满足 |

## 14. 开放项

| ID | 开放项 | 阻塞什么 |
|---|---|---|
| OD-PP-01 | License 执行机制归属与设计（总体架构 L6 仅一行"License"） | 授权映射只能停留在声明层 |
| OD-PP-02 | C-PLUGIN 契约为空；插件 Manifest 语义未冻结 | 能力包→插件映射、信任与 Feature 载体字段 |
| OD-PP-03 | Product Definition 机器 Schema 的时机与位置（L4） | 阶段一用文档+校验脚本约定 |
| OD-PP-04 | 产品/平台/插件三层签名身份与证书体系 | 流水线阶段 8 |
| OD-PP-05 | Operator Console 的分发形态（Runtime+Web 的打包与升级边界） | 参考产品三 |
| OD-PP-06 | 支持矩阵的测试选择策略（按能力集裁剪的规则） | 流水线阶段 7 的产品冒烟范围 |
| OD-PP-07 | Factory 工具在仓库结构（总体架构 §17）中的目录归属 | L3 Factory 设计 |
| OD-PP-08 | Product Extension 晋升为 Platform Capability 的准入标准与所有权移交细则 | §7 能力晋升行的执行 |

## 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 二轮修订 | RV-PP-001 封套化：Product Extension Package 定性为产品域通用包封套（统一五要素），载荷分 Runtime Plugin / Studio UI Contribution / Template 三类并各归其语义 Owner；Conformance 分封套层+Payload 层；装载/信任裁决按 Payload 收窄；封套兼容归产品平台规范、Payload API 兼容归各 Owner；§13 按 Payload 拆分登记后续文档。另将"原子发布一次事务"澄清为**原子可见性语义**（Record 闭合后 Distribution 才公开可见；同库事务/提交屏障/发布指针均可，L2 不锁存储实现） |
| v0.1 审查修订 | 关闭 RV-PP-001～004：新增 Platform Capability / Product Extension Package 两类资产与显式晋升机制（001）；Release 范围声明与精确解析分离，新增 Resolved Product Plan，`variant_id` 改由规范化 Plan 摘要派生（002）；新增签名 Distribution Manifest 随产品交付（003）；Build Record 改为草稿起建→签名后定稿→与 Distribution 原子发布（004）。删除"定义之外全部是运行期对象"总断言，对象表增加生命周期列。新增 OD-PP-08 与三项 L3/L4 |
| v0.1 | 首版 L2 候选。定位（Domain/Product Engineering、三层、客户边界）；七对象模型与身份纪律；与七类既有对象的边界；十阶段派生流水线；四种开发方式单一权威规则；UI 组合与 WPF 隔离；变化管理；四个参考产品的组合差异；三阶段建设；十条失败模式；契约/模块依赖与 C-PLUGIN 风险；字段分类示例；L3/L4 清单与 7 项开放项。吸收旧目录未入库草案 §3 并登记其冲突 |
