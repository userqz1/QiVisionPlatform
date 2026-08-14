# PEP 示例集 — Mock Camera Viewer 闭环

> 本目录是非商业 Mock 测试夹具。业务字段仍为 v0 Mock Schema；身份/摘要字段必须遵守 [PEP 身份与规范化契约](../QiVision_PEP_Identity_Canonicalization_Contract_v0.1.md)。前缀为 `mock-sha256-*` 的能力制品哈希仍是占位测试数据；`variant_id`、Plan/Payload/Distribution 摘要和 canonicalization Golden 是按实际字节计算的基线。

## 1. 输入、派生与终态证据

```mermaid
flowchart LR
    DEF["Product Definition"] --> PLAN["Resolved Plan Core"]
    CAT["Capability Catalog"] --> PLAN
    ASSET["Asset Library<br/>Template + Brand subtype"] --> PLAN
    EXT["Product Extension"] --> PLAN
    PLAN --> MAN["Distribution Manifest<br/>单一 target"]
    PLAN --> OK["Build Record<br/>succeeded"]
    PLAN --> FAIL["Build Record<br/>failed"]
    PLAN --> CANCEL["Build Record<br/>canceled"]
    PLAN --> LOST["Build Record<br/>failed/process_lost"]
    MAN --> TREE["Expected Distribution Tree"]
```

关键文件：

- 输入：`product-definition.example.yaml`、`capability-catalog.example.yaml`、`asset-library.example.yaml`、`product-extension.example.yaml`；
- 确定性计划：`resolved-product-plan.example.json` 与 `canonicalization/plan-core.canonical.json`；
- 交付：`distribution-manifest.example.json`、`expected-distribution-tree.md`；
- Operation 终态 Golden：`build-record.example.json`（succeeded）、`build-record.failed.example.json`、`build-record.canceled.example.json`、`build-record.process-lost.example.json`。

## 2. 当前真实身份基线

| 对象 | 值 |
|---|---|
| Definition semantic SHA-256 | `90384dcbb8f8e5188bf27a4321da53bfbbe4ce8d643548d7fa040e652a5eb5fe` |
| Definition source revision SHA-256 | `4d4b9fda52bf5087fcec12f7debffca7b82d5367909ff02f09fc549f91ac7bed` |
| Plan/Variant SHA-256 | `9ac24ffa5c66a60e007a8ab2fa415cfb83977ea6f3f0f9fedd333f59f3c365d0` |
| Payload Manifest SHA-256 | `beeae586aff669f8aaa364adde3b2f3da7832414b1fcd6fbbdf26363f3889959` |
| Distribution SHA-256 | `df9a4dcd113dc7d4731cba28e81f61cad3507f302cb9ef9b921b5c06236eff0a` |
| Mock Manifest signature projection SHA-256 | `40f0ee45b7110c04d68031e47ba54da5687e8a5e2b42b1c81b1f1f9050a2949a` |
| succeeded Record SHA-256 | `969921ac4097410a6c5a8c34ae881e284bc2d6e86e3f2ad274fbf725be9bb132` |
| failed Record SHA-256 | `5411f59630cbe8ab1fc44b908c20147f2e74b21b2e7c96d194ac2e9ea0f86c1a` |
| canceled Record SHA-256 | `5ca853841e8da65ba64e6b23ea9463dc58fc16e33ba8f4228c9a8b66ccb2e184` |
| process_lost Record SHA-256 | `a3a81dc36930bcbdc4469aca0ab229587a3309dac4df9f7a6aad42c2696ac897` |

这些值必须由测试重新计算，不得只做文本比对。Build Record 哈希删除其 `record_hash` 字段后按 JCS 计算；Manifest Mock 签名只删除 `signature` 后按 JCS 计算，`signature_algorithm` 与 `signer_key_id` 受签名保护。

## 3. 必须验证的架构断言

1. Definition 选择项是 Capability 根集合；requires 自动补齐闭包，不把“未显式选择依赖”当冲突。
2. `variant_id` 不含 target、解析时间或自身字段；一次 Operation 只接受一个 target。
3. Manifest payload 每项都有 `path/type/sha256/size_bytes`，路径排序与跨平台碰撞检查符合身份契约。
4. Operation 只有在匹配 outcome 的 Record 已定稿后才进入 succeeded/failed/canceled；process_lost 走 failed。
5. 第一阶段没有 Waiver：任何适用检查的 FAIL 或 SKIPPED 都阻断 Candidate。
6. Publish 只消费 sealed Candidate + succeeded Record；PEP/Forge 停止后 Distribution 仍可独立自检。

## 4. 自动核验入口

PEP-0 必须把本目录固化为可执行测试向量：JSON/YAML 解析、JCS/哈希重算、Payload 与输出树对账、四种 Record 终态、Resolver 闭包/冲突以及发布幂等。Markdown 展示完整性不代替这些语义测试。
