# QiVision PEP 身份与规范化契约

| 项目 | 内容 |
|---|---|
| 文档 | `QiVision_PEP_Identity_Canonicalization_Contract_v0.1` |
| 状态 | **APPROVED for PEP-0**；见 [DR-PEP-001](../../decisions/DR-PEP-001.md) |
| 范围 | Product Definition、Resolved Product Plan、Payload Manifest、Distribution Manifest、Build Record 的身份投影、哈希投影、签名投影与 Golden Vector |
| 非范围 | 正式 Product Definition Schema、真实证书体系、加密算法敏捷策略、子产品运行期数据契约 |

---

## 1. 基础规范化规则

1. 所有身份投影先形成 JSON 数据模型，再按 **RFC 8785 JSON Canonicalization Scheme（JCS）**编码为 UTF-8、无 BOM 的字节串；SHA-256 输入只允许是该字节串或原始源文件字节，禁止对 YAML 文本、缩进、内存对象遍历顺序直接求哈希。
2. 身份模型禁止重复对象键、NaN、Infinity 和二义性数字。具有小数精度语义的值必须在对象 Schema 中定义为整数最小单位或规范字符串，不能依赖不同运行时的浮点格式化。
3. Unicode 字符串进入身份投影前统一为 NFC；标识符、枚举和 SemVer 只接受各自 Schema 允许的 ASCII 子集。SemVer 比较遵循语义版本优先级；构建元数据不改变优先级，但完整版本字符串参与对象身份。
4. 规范相对路径使用 `/`、不得为空、不得以 `/` 或盘符开头、不得包含 `.`/`..` 段、反斜杠或 Unicode 非 NFC 形式。路径身份区分大小写；面向大小写不敏感目标时，若两个路径经目标文件系统大小写折叠后碰撞，校验必须失败。
5. 有业务顺序的数组保持顺序；集合型数组必须由本契约为每一字段指定排序键。第一阶段固定排序：Capability/Extension/Template 按 `(id, version, digest)`；Artifact/Payload 按规范路径；Contribution 按完整规范字符串；错误/约束按 `rule_id` 或 `constraint_id`。排序键相同但内容不同属于输入冲突，不得依赖稳定排序掩盖。
6. 任一 ID、摘要、时间戳或签名字段都不得进入生成它自身的投影。独立传输或独立存储的顶层 DTO 必须携带自身 `*_projection`，不可变 Blob URI 也必须编码投影版本；嵌套摘要不重复携带投影字段，而由下表中外层投影的规范性组合版本唯一固定。实现不得脱离该映射自行推断。投影规则或任一被固定的内层投影变化时，必须提升受影响的外层投影版本且不得复用旧摘要。

| 外层 DTO / 投影 | 固定的内层投影 |
|---|---|
| Product Definition 打开结果 | `definition_semantic_projection=pep.definition-semantic/v1`；`definition_source_projection=pep.definition-source/v1` |
| `pep.plan-core/v1` | `pep.definition-semantic/v1` |
| `pep.payload-manifest/v1` | 每个 payload 的规范路径、类型、SHA-256 与字节长度；不再嵌套其他 PEP 投影 |
| `pep.distribution/v1` | `pep.plan-core/v1` + `pep.payload-manifest/v1` |
| `pep.distribution-manifest/v1` | `pep.distribution/v1` + `pep.plan-core/v1` + `pep.payload-manifest/v1` |
| `pep.candidate/v1` | `pep.distribution/v1` + `pep.distribution-manifest/v1` + Manifest signature bytes |
| `pep.build-record/v1` | `pep.definition-semantic/v1` + `pep.definition-source/v1` + `pep.plan-core/v1`；成功记录再固定 `pep.payload-manifest/v1`、`pep.distribution/v1`、`pep.distribution-manifest/v1` 与 `pep.candidate/v1` |

第一阶段固定的全部投影版本为 `pep.definition-semantic/v1`、`pep.definition-source/v1`、`pep.plan-core/v1`、`pep.payload-manifest/v1`、`pep.distribution/v1`、`pep.distribution-manifest/v1`、`pep.candidate/v1`、`pep.build-record/v1`。

## 2. Product Definition：语义摘要与源修订分离

| 字段 | 计算对象 | 用途 |
|---|---|---|
| `definition_semantic_digest` | Definition 解析后的**完整类型化对象**：v0.1 排除注释/排版但不排除任何 Schema 字段；Capability 根集合按 ID 排序、Extension 按 `(id, range)` 排序，再按本契约规范化 | Resolver 与 Plan 身份 |
| `definition_source_revision` | Definition 源文件先移除 UTF-8 BOM、把 CRLF/CR 规范为 LF，其余字节逐字保留，再计算 SHA-256；Git 适配器还可以同时返回 Git blob ID | 跨平台条件保存、防覆盖、审计原文 |

Workbench/CLI/SDK 打开 Definition 时必须同时取得二者；`SaveDefinition` 的并发条件使用 `expected_source_revision`，不能使用语义摘要。仅修改注释或格式不会改变产品语义，但会改变源修订并阻止覆盖别人的编辑。若未来某字段要成为非语义展示字段，必须在本契约中点名后方可从投影排除。

## 3. Resolved Product Plan

Resolved Product Plan 分为确定性的 `plan_core` 与非身份元数据：

- `plan_core` 只含 Definition 身份与 `definition_semantic_digest`、精确 Platform Release、求解后的完整 Capability 闭包、精确 Extension/Template/Brand 制品身份与摘要、License 映射、Constraint Model 版本；
- `plan_core` **不含** `variant_id`、`plan_digest`、`resolved_utc`、操作者、Operation/Build Record 身份和构建目标；
- `plan_digest = sha256(jcs(plan_core))`；`variant_id = "variant-sha256-" + plan_digest`，两者必须伴随 `plan_projection="pep.plan-core/v1"`；Plan Blob URI 采用 `pep://plan-blobs/pep.plan-core/v1/sha256/<digest>`。任何实现不得把含自身 ID 的整个 Plan 再哈希；
- 构建目标是 Distribution 维度。第一阶段一次派生只允许一个 `target`，该值进入 Operation、Payload/Distribution 与 Build Record，不进入 `plan_core` 或 `variant_id`；
- `resolved_utc` 只属于 Plan envelope 的审计元数据，不影响同输入解析的确定性身份。

## 4. Payload 与 Distribution

1. Payload Manifest 是按规范路径排序的数组；每项至少含 `path`、`type`、`sha256`、`size_bytes`。`payload_manifest_digest = sha256(jcs(payload_items))`，不包含 Distribution Manifest 自身。
2. Distribution 身份投影为：`{variant_id, target, payload_manifest_digest, packaging_profile_id, packaging_profile_version}`。`distribution_id = "distribution-sha256-" + sha256(jcs(distribution_identity_projection))`。
3. Distribution Manifest 的签名投影为完整 Manifest **只删除 `signature`** 后的 JCS 字节；`signature_algorithm`、`signer_key_id`、`created_utc` 与 `identity_projection="pep.distribution-manifest/v1"` 均受签名保护，但不参与 `distribution_id`。
4. 第一阶段允许 `signature_algorithm = "mock"`，但 Mock Signer 必须签署上述真实字节并记录输入摘要；不得把常量字符串冒充对任意 Manifest 均有效的签名。
5. Distribution Manifest 中 `capabilities` 与 `extensions` 是 `id@version` 规范字符串集合，必须分别按完整规范字符串升序排列；它们不是 §1 中携带摘要的结构化资产集合，不使用 `(id, version, digest)` 三元排序。
6. `distribution_id` 只标识目标平台上的 Payload。具体 sealed Candidate 另有 `candidate_id = "candidate-sha256-" + sha256(jcs({candidate_projection, distribution_id, unsigned_manifest_digest, manifest_signature}))`；其中 `unsigned_manifest_digest` 是上述签名投影摘要。CandidateStore 以 `candidate_id` 为不可变键，正式发布键绑定精确 Candidate，不能只用 `distribution_id` 选择候选。

## 5. Build Record

1. Build Record 在 Resolver 已成功产生 Plan 时，必须包含完整 `plan_core`，或包含不可变 `plan_blob_ref + plan_digest`。第一阶段采用后者：Plan Blob 写入与把引用追加到 Record 草稿按 [PEP Application Contract](./QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md) `Attach Plan` 的可恢复顺序执行，使观察者只能判定为“尚未闭合”或“引用完整可读”，且在 Materialize/Build 前完成；不要求跨 Store 分布式事务。校验/求解阶段已失败或取消的 Record 可以没有 Plan，但必须记录终止阶段与原因。
2. `outcome=succeeded` 的 Build Record 必须包含已 sealed Candidate 的不可变 `candidate_id`、`candidate_ref`、`distribution_id`、`unsigned_manifest_digest` 与 `payload_manifest_digest`；Candidate 必须先封存，Record 后定稿。seal 后、成功定稿前发生崩溃时不得补写 succeeded，Candidate 必须隔离并由恢复流程以 `failed/process_lost` 收口。
3. `record_state` 只有 `draft | finalized`；`outcome` 在草稿中为空，在定稿中只能为 `succeeded | failed | canceled`。进程丢失以 `outcome=failed` 与 `failure.code=process_lost` 表达，不增加伪终态。
4. Build Record 哈希投影为定稿 Record 删除 `record_hash` 后的完整内容；第一阶段 **不签名 Build Record**。未来若引入 Record 签名，签名 Owner、Key 与签名投影必须先扩展本契约。
5. `record_hash = sha256(jcs(record_hash_projection))`。时间戳参与 Record 哈希，因为 Record 标识一次实际 Operation 的不可变事实，但不参与 Variant/Distribution 身份。

## 6. 第一阶段 Golden Vector

机器基线位于 [examples/canonicalization/](./examples/canonicalization/README.md)。Golden 必须至少证明：

- 两种不同排版/键顺序的等价输入产生相同 JCS 字节和 SHA-256；
- Definition 只改注释时 `definition_semantic_digest` 不变、`definition_source_revision` 改变；
- Plan 的 `resolved_utc` 或构建 `target` 改变时 `variant_id` 不变；
- Payload 字节、目标或 packaging profile 改变时 `distribution_id` 改变；
- 四种 Build Record 终态（成功、失败、取消、进程丢失）均可计算稳定 `record_hash`。

示例中的真实 SHA-256 是规范化算法的测试向量，不是商业产品摘要或真实签名。

## 7. 实现停止条件

若某个字段是否进入投影、某数组是否有序、某路径是否合法或某签名覆盖哪些字节不能由本文唯一回答，实现者必须停止并提出本契约修订；不得在模块内部新增“临时规范化”或全局默认排序。

## 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 Candidate | 首版：分离语义摘要与源修订；定义 Plan Core、Variant/Distribution/Record 投影、路径/集合规则和 Golden Vector 入口 |
