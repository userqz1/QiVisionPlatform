# QiVision PEP 资产模型与产品派生

| 项目 | 内容 |
|---|---|
| 文档 | `QiVision_PEP_资产模型与产品派生_v0.1` |
| 状态 | Proposed；对象语义候选；身份投影与规范化由[身份与规范化契约](./QiVision_PEP_Identity_Canonicalization_Contract_v0.1.md)冻结，业务 Schema 仍待 OD-PEP-06 |
| 上游 | [PEP 总体架构 v1.0 Candidate](./QiVision_PEP_总体架构_v1.0_Candidate.md)；吸收 `fd9dbb6` 平台候选的对象模型与四轮审查结论（RV-PP-001~004 与第四轮语义修订） |
| 身份纪律 | 沿用已批准 DM-2：**ID 表达身份，内容哈希表达内容，二者不得互相替代**；快照身份与稳定身份分离（P-004 模式） |

---

## 1. 十对象总表

| 对象 | 稳定身份 | 版本 | 内容哈希 | 谁创建 | 谁消费 | 生命周期 | 进入客户现场？ | 唯一权威 |
|---|---|---|---|---|---|---|---|---|
| **Platform Release** | `platform_release_id` | 平台版本+构建号 | 逐制品哈希 + Release 摘要 | 平台 CI | F-RESOLVER/F-PIPELINE | 构建期输入，不可变 | **产物子集**随产品进入 | 资产库 Release 区 |
| **Capability Package** | `capability_id` | 随 Release | 内容映射由 Release 携带 | 平台团队 | Product Definition 引用；F-RESOLVER 解析 | 设计期定义→构建期解析→运行期以模块/插件形态存在 | 以模块/插件形态间接进入 | Release 内 Capability Catalog |
| **Product Extension** | `extension_id`（产品命名空间） | 独立 semver | 封套内容摘要 + 载荷哈希 | 产品团队 | Product Definition 引用；载荷由各 Owner 装载 | 设计期开发→构建期封套检查+载荷 Conformance→安装期分发→运行期各 Owner 裁决 | **载荷进入**（签名） | 资产库 Extension 区 |
| **Template** | `template_id` | semver | 内容摘要 | 平台/方案团队 | Definition 按 ID 引用 | 设计期资产→随产品内置；`template_kind=brand` 表达品牌资源 | 进入（作为起始内容/品牌物化内容） | 资产库 Template 区 |
| **Product Definition** | `product_id` | `product_version`（semver） | `definition_semantic_digest`；另有原文字节 `definition_source_revision` | 产品团队 | Forge Engine | 草稿可编辑→按源修订形成 Revision→构建期消费；入 Git | **否**（原文永不出厂） | Git 中该产品目录 |
| **Resolved Product Plan** | `plan_digest` | 每次解析制品唯一 | `sha256(jcs(plan_core))` | F-RESOLVER | F-MATERIALIZER/F-PIPELINE/F-PROVENANCE | 构建期制品；确定性 Core 存入不可变 Plan Blob，Envelope 可含解析时间 | 否 | Plan Blob Store；Build Record 按可恢复协议引用 |
| **Product Variant** | `variant_id` = digest(`plan_core`) | 隐含 | 同一 Plan Core 摘要 | F-RESOLVER | F-PACKAGE/支持矩阵 | 构建期、目标中立身份 | 以 Manifest 字段形式出现 | 由 Plan Core 派生，无独立存储 |
| **Product Distribution** | `distribution_id` = digest(`variant_id` + target + `payload_manifest_digest` + packaging profile) | 随产品版本 | 逐有效载荷哈希 + `payload_manifest_digest` | F-PACKAGE | 客户 | 构建期产出→安装期交付 | **是**（即交付物本体） | 发布库 |
| **Distribution Manifest** | 随 `distribution_id` | 随 Distribution | 自身签名覆盖 | F-PACKAGE | 现场诊断/部署检查/支持反查 | 构建期生成签名→安装期随产品→运行期只读 | **是**（最小非敏感集） | Distribution 内嵌 |
| **Build Record** | `build_record_id` | 每次派生尝试唯一 | 定稿后整体哈希 | F-PROVENANCE | 审计/支持（内部） | 草稿起建→累积→成功/失败/取消均定稿；只有成功记录可随 Distribution 发布 | **否**（Manifest 仅携带内部定位符） | 内部 Record Store；成功记录随发布库原子绑定 |

Plan Core 绑定六项：Definition 身份与语义摘要、精确 `platform_release_id`、全部平台/扩展制品精确哈希、求解后的完整 Capability 闭包与贡献集、Template（含 Brand subtype）摘要、Constraint Model 版本。目标、解析时间、操作者、Operation/Record 身份不进入 Plan Core；任何 Core 项变化必然产生新 `variant_id`。字段投影见身份与规范化契约 §3。

## 2. 关键不变量（对象级）

- **Definition** 只引用（capability/extension/template/feature ID + Release 兼容**范围**），不内嵌内容；禁止字段（设备地址、工艺阈值、密钥、客户数据、绝对路径、平台仓库 commit）在 F-VALIDATOR 阶段拒绝。
- **Definition 草稿与正式发布分离**：保存草稿必须使用前一 `definition_source_revision` 做条件写入；语义摘要只供求解与产品身份，不能充当并发令牌。正式发布键 `product_id + product_version + target + release_channel` 一旦绑定精确 `candidate_id` 就不可覆写，并同时记录其 `distribution_id`；同一发布键不得改绑另一个 Candidate，即使两者的 `distribution_id` 相同。同一版本修改内容可以继续作为未发布草稿存在，但再次正式发布必须提升产品版本或使用新的合法发布键。
- **Release 范围声明与精确解析分离**：范围只存在于 Definition；构建物中只存在精确 Release。
- **Extension 封套五要素**（RV-PP-001 二轮结论）：`extension_id`+版本、目标产品/Release 兼容约束、内容摘要与完整性、发布者签名、Plan 中的精确制品绑定。封套统一这五件事，**不统一载荷语义**。
- **载荷四类各归其 Owner**：Runtime Plugin→C-PLUGIN；Studio UI Contribution→Studio Contribution API；Template→Template Schema；Standalone Service→候选 Service Payload Profile + 其领域契约。
- **Build Record 生命周期**（RV-PP-004 结论并补齐失败路径）：F-PIPELINE 是唯一 Operation Coordinator；它在 Operation 开始前按可恢复顺序建立 Record 草稿；Resolver 成功后、任何下游阶段前，先持久化并校验不可变 Plan Blob，再追加 Record 引用，引用完整可读后才推进，具体断点恢复见 Application Contract；随后累积事实，并在成功、失败、取消或进程丢失时唯一负责定稿。`record_state=draft|finalized` 与 `outcome=succeeded|failed|canceled` 正交；Operation 只有在对应 Record 已以匹配 outcome 定稿后才可进入终态。成功路径必须先封存 Candidate，再把不可变 `candidate_id`、`candidate_ref` 与 `distribution_id` 写入 Record 后定稿；seal 后、成功定稿前崩溃产生的 Candidate 只能进入 quarantine，并以 `failed/process_lost` 收口。成功 Record 是唯一可发布依据，其他终态只留内部审计。
- **Variant 与 Distribution 不同一**：同一 Plan Core 必得同一目标中立 `variant_id`；第一阶段一次 Operation 仅有一个 target，target 只进入 Distribution。真实构建环境或工具链可能产生不同产物，因此 Distribution 身份必须额外绑定 target、`payload_manifest_digest` 与 packaging profile。Payload Manifest 是路径/类型/SHA-256/长度的规范化清单并排除 Distribution Manifest 自身与签名。第一阶段 Mock 可以证明字节确定性，不能把它外推为真实工具链已经可重复。
- **晋升唯一通道**：产品资产变平台资产只能经显式晋升（多产品验证后；准入标准沿袭 OD-PP-08）；共享不是默认。

## 3. 六条边界澄清（规范）

| # | 澄清 | 规则 |
|---|---|---|
| 1 | **Product Definition 不是 Project/Recipe** | Definition 是构建期产品声明，归产品团队；Project/Recipe 是客户现场工程与工艺数据，归 C-PROJECT。两者零交集：Definition 永不保存客户工程内容，Project 永不决定产品组成 |
| 2 | **DNN 领域不得扩张 C-PROJECT** | Dataset、Annotation、Training Job、Model Package 是**独立 DNN 领域模型**（未定义，缺口）；DNN 平台对平台契约的唯一复用面是 **Artifact 身份/存储/谱系** |
| 3 | **Platform Protocol 不是 Forge 服务总线** | Platform Protocol 是 Studio↔Runtime 契约。Forge Engine API 是 PEP 自己的内部接口（Workbench/CLI/SDK 共用），与 Platform Protocol 无关，也不得复用其语义 |
| 4 | **C-PLUGIN 不管理所有 Extension 载荷** | C-PLUGIN 只裁决 Runtime Plugin 载荷的 Manifest/信任/隔离/装载；UI 贡献归 Studio、模板归 Template Schema、独立服务归 Service Payload Profile |
| 5 | **Standalone Service 需要独立 Profile** | 部署/运维面（安装、启停、监督、健康、配置/密钥、权限、网络、资源预算、日志、升级、回滚）归候选 Service Payload Profile；业务 API 归领域契约；Profile 批准前相关产品形态仅为目标形态 |
| 6 | **共享能力先作为 Extension 验证，再显式晋升** | Platform Core 既有底座（已批准契约、Shell、签名/授权机制）为已共享资产；其余新能力先留产品 Extension，多产品验证后经显式晋升进入 Capability Package |

## 4. 子产品演进与扩展规则

| 变化 | PEP 中的动作 | 结果 |
|---|---|---|
| 产品启用已有能力 | 修改 Definition 的 Capability 选择，重新校验/求解 | 新 Plan、Record 与 Distribution |
| 产品新增专属代码 | 在常规 IDE 中开发 Product Extension，经封套/载荷 Conformance、签名和入库后由 Definition 引用 | 扩展代码不复制 Platform Core，也不人工拼入安装目录 |
| 专属能力被多个产品复用 | 提交晋升；去除产品私有假设，补公共契约和跨产品测试，纳入新 Platform Release | Product Extension → Capability Package；旧记录不改写 |
| 平台底座升级 | Definition 的 Release 范围解析到新精确 Release，执行兼容与客户 Project migration 测试 | 新 Distribution；旧版本仍可反查/回滚 |
| 客户现场安装升级 | PEP 生成签名完整包/升级包；子产品 Updater 离线验签、安装、健康检查与回滚 | 现场不连接 PEP，不重新求解产品组成 |

所有正式变化都重新派生；已经发布的 Distribution 永不原地修改。客户现场是否允许后装插件是子产品 Definition 中的显式能力，后装仍受签名、C-PLUGIN/对应载荷 Owner、授权与回滚规则约束，不等于安装 PEP。

## 5. 派生数据流（对象视角）

```mermaid
flowchart LR
    DEF["Product Definition<br/>(semantic digest + source revision)"] --> VAL["校验"]
    CAT["Capability Catalog<br/>(随精确 Release)"] --> RES["求解"]
    EXT["Product Extension<br/>(精确制品哈希)"] --> RES
    VAL --> RES
    RES --> PLAN["Resolved Product Plan<br/>variant_id = digest(plan_core)<br/>目标中立"]
    PLAN --> MAT["组合物生成"] --> BUILD["构建(阶段一 Mock)"] --> CONF["Conformance"] --> PKG["Distribution + Manifest(签名)"]
    PLAN --> REC["Build Record 草稿→定稿"]
    PKG --> PUB["原子发布"]
    REC --> PUB
```

## 6. 与已批准契约的关系

| 契约/决策 | PEP 的消费方式 | 不动声明 |
|---|---|---|
| C-DATA v1.0、DM-1~16（已批准） | 经平台模块/插件间接消费；Artifact 身份/谱系语义被 Build Record/DNN 目标形态复用 | 逐字不动 |
| C-WORKFLOW / C-PROJECT / C-PROTOCOL（Gate A 范围批准） | 节点目录选择、模板兼容校验、产品内 Studio↔Runtime 通信 | 逐字不动 |
| C-PLUGIN（契约制品为空，三份候选） | Runtime Plugin 载荷的全部裁决权预留给它 | 不动；缺口沿袭 OD-PEP-05 |
| 九份 Decision Record + DR-RDEV-001 | 只读引用 | 逐字不动 |

## 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 | 首版并经独立语义收口：十对象总表；补齐 Definition Revision/发布不可覆写、Variant/Distribution 身份、失败/取消 Record 定稿与子产品演进/扩展规则；六条边界澄清；派生数据流；契约不动声明 |
