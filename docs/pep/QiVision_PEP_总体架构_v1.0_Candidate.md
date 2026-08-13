# QiVision PEP 总体架构

| 项目 | 内容 |
|---|---|
| 文档 | `QiVision_PEP_总体架构_v1.0_Candidate` |
| 层级 | **最高架构候选**：经 Codex 审核与迁移方案执行后成为最高架构文档；现行《总体架构设计 v0.4》届时降为 Platform Core 架构（见[迁移方案](../architecture/drafts/QiVision_PEP_文档迁移执行方案_v0.1.md)） |
| 状态 | v1.0 Candidate；未批准前不改变任何现行权威顺序 |
| 输入 | 裁定者唯一产品关系十条；`claude/docs-product-platform-001@fd9dbb6` 三份候选（冻结输入）；main 上契约/DR/模块索引/实现架构（只读） |
| 本文不是什么 | 不是接口规格（见 Forge 文档）、不是 UI 规格（见 Workbench 文档）、不是 Schema（见资产模型与示例）；不修改任何已批准契约与 Decision Record |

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

## 2. 为什么 PEP 是母产品

**内部用户是谁**：Platform Engineer（维护 Platform Core 与 Release）、Capability Developer（开发能力包与扩展）、Product Engineer（定义与派生产品）、Build/Release Engineer（流水线与发布）、QA Engineer（Conformance 与产品测试）、Support Engineer（现场版本反查）。六类角色详见 [Workbench 文档](./QiVision_PEP_产品功能与Workbench设计_v0.1.md) §2。

**PEP 解决什么问题**：没有 PEP，"多一个视觉产品"意味着多一套代码库、多一条构建脚本链、多一份口头版本对应关系——共性修复无法一次传播，现场版本无法反查输入，产品差异散落在人脑与脚本里。PEP 把这些变成**受管资产 + 声明式定义 + 确定性派生**：产品差异只存在于 Product Definition 与 Product Extension，任何现场版本可经 Distribution Manifest 反查到全部输入。

**为什么它是母产品而不是工具**：子产品是 PEP 的**输出物**——2D/相机/DNN/3D 平台的每一个可交付版本都由 PEP 生成、签名、记录。先有母产品，才有可复制的子产品生产能力；因此第一阶段的开发主体是 PEP 本身（含最小 Workbench），而不是任何一个子产品。

### 2.1 母产品与子产品关系（图 1）

```mermaid
flowchart TB
    subgraph MOTHER["母产品：QiVision PEP（内部）"]
        WB["PEP Workbench（图形界面）"]
        FE["Forge Engine（生成核心）"]
        ASSETS["受管资产：Platform Releases · Capability Packages<br/>Product Extensions · Templates · Product Definitions"]
        WB --> FE
        ASSETS --> FE
    end
    FE -->|派生 · 签名 · 记录| D1["子产品：2D 视觉平台<br/>（未来）"]
    FE --> D2["子产品：相机查看器<br/>（未来）"]
    FE --> D3["子产品：DNN 平台<br/>（未来·目标形态）"]
    FE --> D4["子产品：3D 视觉平台<br/>（未来）"]
    D1 -.->|"OEM/行业定制 = 每条子产品线上的派生维度"| OEM["OEM 发行版"]
    style MOTHER fill:#eef6ee,stroke:#3a7d3a
```

第一阶段四条子产品线全部**不开发**；PEP 用 Mock 资产验证自身闭环（§9）。

## 3. 系统上下文（图 2）

```mermaid
flowchart LR
    PE1["Platform Engineer"] --> PEP
    PE2["Capability Developer"] --> PEP
    PE3["Product Engineer"] --> PEP
    PE4["Build/Release Engineer"] --> PEP
    PE5["QA Engineer"] --> PEP
    PE6["Support Engineer"] --> PEP

    subgraph PEP["QiVision PEP（内部系统）"]
        direction TB
        X["Workbench · Forge Engine · 资产库 · 发布库"]
    end

    CI["平台 CI<br/>（构建 Platform Release）"] -->|入库 Release| PEP
    GIT["Git 仓库<br/>（Definitions/Extensions 源）"] <--> PEP
    PEP -->|Product Distribution + 发布说明| CUST["客户现场<br/>（只见产品，不见 PEP）"]
    CUST -.->|支持请求 + Manifest 信息| PE6
```

## 4. 容器/子系统（图 3）

```mermaid
flowchart TB
    subgraph PEP["QiVision PEP"]
        WB["**PEP Workbench**<br/>图形界面：目录/设计器/流水线/发布/反查"]
        SDK["**PEP SDK**<br/>程序化访问同一引擎 API（脚本/CI 用）"]
        CLI["**Forge CLI（F-CLI）**<br/>命令行前端"]
        subgraph ENGINE["**QiVision Forge Engine**"]
            API["Forge Engine API（唯一模型入口）"]
            MODS["F-MODEL · F-CATALOG · F-VALIDATOR · F-RESOLVER<br/>F-MATERIALIZER · F-PIPELINE · F-CONFORMANCE<br/>F-PACKAGE · F-PROVENANCE · F-PUBLISH"]
            API --> MODS
        end
        LIB["**资产库（Asset Library）**<br/>Platform Releases · Capability Catalog<br/>Extensions · Templates（内容寻址）"]
        BN["**构建节点（Build Nodes）**<br/>执行构建/测试；第一阶段为 Mock 执行器"]
        REL["**发布库（Release Repository）**<br/>Distributions + Build Records<br/>原子可见性发布"]
    end
    WB --> API
    CLI --> API
    SDK --> API
    MODS <--> LIB
    MODS --> BN
    MODS --> REL
```

关系规则：**Workbench、CLI、SDK 都只经同一个 Forge Engine API 操作同一份模型**——不存在三套模型（禁止事项五）；资产库是资产的唯一存放处；发布库是 Distribution 的唯一出口；构建节点无状态、可替换。

## 5. PEP 如何生成子产品

```
Product Definition ──F-VALIDATOR──► 合法定义
    ──F-RESOLVER──► Resolved Product Plan（精确 Release/制品/能力集 + variant_id）
    ──F-MATERIALIZER──► 有限组合物（声明式，可 diff）
    ──F-PIPELINE + 构建节点──► 构建产物（第一阶段 Mock）
    ──F-CONFORMANCE──► 契约向量 + 载荷 Conformance + 产品冒烟
    ──F-PACKAGE──► Distribution + 签名 Distribution Manifest
    ──F-PROVENANCE──► Build Record（草稿起建→签名后定稿）
    ──F-PUBLISH──► 发布库原子提交（Record 闭合后 Distribution 才可见）
```

模块细节与时序见 [Forge 引擎文档](./QiVision_Forge_引擎模块与接口_v0.1.md)；对象不变量见[资产模型文档](./QiVision_PEP_资产模型与产品派生_v0.1.md)；一条可核对的 Mock 闭环见 [examples/](./examples/README.md)。

## 6. 部署边界（图 4）：什么进客户安装包，什么永不进入

```mermaid
flowchart LR
    subgraph INT["内部环境（PEP 的全部）"]
        WB2["Workbench / CLI / SDK"]
        FE2["Forge Engine + 构建节点"]
        LIB2["资产库：Releases · Capabilities · Extensions 源 · Templates · Definitions"]
        REC["Build Records（全部）"]
        REL2["发布库"]
    end
    subgraph SITE["客户现场（只有子产品）"]
        DIST["Product Distribution 安装物：<br/>Platform Release 产物子集 · 选定插件/扩展载荷<br/>模板 · 品牌 · License 映射"]
        MAN["签名 Distribution Manifest<br/>（含 Build Record 内部定位符，不含正文）"]
    end
    REL2 -->|唯一出口| DIST
    REL2 --> MAN
```

| 进入客户安装包 | 永不进入客户现场 |
|---|---|
| Platform Release 产物的**选定子集**（模块、插件） | QiVision PEP 整体：Workbench、Forge Engine、CLI、SDK |
| 产品自有 Product Extension 的**载荷**（签名） | 资产库与 Capability Catalog 本体 |
| 模板、品牌资源、License Feature 映射 | Product Definition 原文与其 Git 历史 |
| **签名 Distribution Manifest**（最小非敏感集） | Resolved Product Plan、Build Record 正文、内部支持矩阵 |
| 产品自身签名与发布说明 | 构建节点、发布库、任何 Forge API 端点 |

Manifest 携带 Build Record 的**内部定位符**供支持反查；子产品运行期对 PEP **零依赖、零感知**。

## 7. 三类对象，三个变化轴

| 对象类 | 谁拥有 | 何时变化 | 例 |
|---|---|---|---|
| **产品**（PEP 域） | 内部产品团队 | 产品定义/派生/发布时 | Product Definition、Distribution |
| **平台资产**（Platform Core 域） | 平台团队 | 平台开发与 Release 时 | 契约、R-\*/S-\* 模块、官方插件、Capability Package |
| **客户工程数据**（客户域） | 客户工程师/工艺员 | 客户现场工程与生产时 | Project、Recipe、Deployment、RunRecord |

三轴严格分离：产品定义永不保存客户 Project/Recipe 内容、现场设备地址、工艺阈值或密钥；平台资产经 Release 版本化后才被产品消费；客户数据永不回流进 PEP 资产库。

## 8. 安全、签名、可重复构建、来源追溯、升级兼容

- **签名分层**：Platform Release（平台签名）→ Product Extension（发布者签名）→ Distribution + Manifest（产品签名）；插件载荷装载信任归 C-PLUGIN（候选）。配置不能豁免任何一层。
- **可重复构建**：同一 Resolved Product Plan（绑定定义内容摘要、精确 Release、精确制品哈希、能力/贡献集、资源摘要、Constraint Model 版本）必然产生同一 `variant_id`；构建环境按 P-004 的 `registry_id`/`machine_id` 方式引用入 Build Record。
- **来源追溯**：给定现场产品 → Manifest → Build Record 定位符 → Plan → 全部输入哈希；反向：给定平台缺陷 → 受影响 Release → 受影响 Variant/Distribution 清单。
- **原子可见性**：Build Record 持久化闭合后 Distribution 才对外可见；实现可用同库事务/提交屏障/发布指针，本文不锁存储。
- **升级兼容**：产品升级 = 新 Definition × 新 Release 重新派生；客户 Project/Recipe 迁移完全走 C-PROJECT migration，PEP 域零私有迁移逻辑；Definition 声明 Release 兼容**范围**，派生解析为**精确** Release。

## 9. 分阶段（图 5：第一阶段范围）

```mermaid
flowchart LR
    subgraph P1["第一阶段（本候选批准后的开发主体）"]
        A["最小 Workbench<br/>打开定义 · 选能力 · 显冲突<br/>执行 Forge · 看流水线 · 看输出"]
        B["Forge Engine 全 DAG<br/>（构建/测试为 Mock 执行器）"]
        C["文件系资产库 + 本地发布库"]
        D["Mock Camera Viewer 示例闭环<br/>（测试夹具，非子产品）"]
        A --> B --> C
        B --> D
    end
    P1 -.->|不包含| X1["任何正式子产品开发"]
    P1 -.->|不包含| X2["完整低代码 UI 设计器"]
    P1 -.->|不包含| X3["分布式构建农场 · 在线服务化"]
```

| 阶段 | 内容 | 完成判定 |
|---|---|---|
| **第一阶段** | 最小纵向闭环：Workbench→Definition→Forge→Plan→Mock Build/Test→Distribution→Manifest/Record；CLI/CI 并存 | Mock 示例可从 Workbench 与 CLI 各跑通一次，产物与 examples/ 预期一致；**不开发正式子产品** |
| **第二阶段** | 接入真实 Platform Release（Platform Core 阶段性产出后）；真实构建节点替换 Mock 执行器；首个真实子产品（预期 P1 2D 平台）进入派生 | 首个真实 Distribution 发布并可反查 |
| **长期阶段** | Capability 晋升流程运转、多产品并行派生、Release Center/支持矩阵完备、按需扩展 Workbench | 产品族多线运行 |

**取代声明**：`fd9dbb6` 平台候选曾把图形化配置器排在"2～3 个真实产品之后"（其 §5/§9）。母产品定位反转了这一点：**Workbench 不是可有可无的配置器，而是母产品的界面本体，第一阶段即最小交付**。迁移方案登记此取代。

## 10. 与既有文档的关系

- 现行[《总体架构设计 v0.4》](../architecture/QiVision通用视觉平台_总体架构设计_v0.4.md)继续是 **Platform Core（运行平台）** 的权威；本候选批准后按迁移方案降级更名为 Platform Core 架构，其已批准决策登记表**逐字不动**；
- 五项契约与全部 Decision Record **完全不动**；PEP 是它们的消费者；
- [实现架构与接口总览](../architecture/QiVision_平台实现架构与接口总览_v0.1.md)描述六层**运行平台**；PEP 位于其上、Forge 只属构建期（该文已有对应段落）；
- `fd9dbb6` 三份候选是本文的输入资料：其对象模型与边界结论被[资产模型文档](./QiVision_PEP_资产模型与产品派生_v0.1.md)吸收，其余处置见[迁移方案](../architecture/drafts/QiVision_PEP_文档迁移执行方案_v0.1.md)。

## 11. 开放项

| ID | 开放项 | 阻塞什么 |
|---|---|---|
| OD-PEP-01 | Workbench 与 Forge Engine 的实现技术栈（候选：.NET 单栈；Workbench 桌面壳形态） | 第一阶段开工的第一个实现决定 |
| OD-PEP-02 | 资产库/发布库的第一阶段物理形态（候选：仓库内目录 + 内容寻址文件库） | F-CATALOG/F-PUBLISH 实现 |
| OD-PEP-03 | 产品/平台/扩展三层签名身份与证书体系（沿袭 OD-PP-04） | F-PACKAGE 真实签名（第一阶段可 Mock） |
| OD-PEP-04 | License 执行机制（沿袭 OD-PP-01） | 授权映射停留声明层 |
| OD-PEP-05 | C-PLUGIN 契约（沿袭 OD-PP-02）；Standalone Service Payload Profile（沿袭 OD-PP-10） | 真实插件/服务载荷装载与 Conformance |
| OD-PEP-06 | Product Definition 机器 Schema 冻结时机（示例仅示意；沿袭 OD-PP-03） | F-MODEL 的 Schema 校验从约定转正式 |

## 变更记录

| 版本 | 变更 |
|---|---|
| v1.0 Candidate | 首版：确立 PEP 母产品十条唯一产品关系；五图（母子关系/上下文/容器/部署边界/第一阶段范围）；三类对象三轴分离；安全与追溯纪律；三阶段与取代声明；六项开放项 |
