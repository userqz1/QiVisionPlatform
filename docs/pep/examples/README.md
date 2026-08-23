# PEP 示例集 — Mock Camera Viewer 闭环

> 本目录是非商业 Mock 测试夹具。业务字段仍为 v0 Mock Schema；身份/摘要字段必须遵守 [PEP 身份与规范化契约](../QiVision_PEP_Identity_Canonicalization_Contract_v0.1.md)。前缀为 `mock-sha256-*` 的能力制品哈希仍是占位测试数据；`variant_id`、Plan/Payload/Distribution 摘要和 canonicalization Golden 是按实际字节计算的基线。

## 1. 输入、派生与终态证据

```plantuml
@startuml
' UML 2.0 component diagram
title 1. 输入、派生与终态证据
skinparam shadowing false
skinparam componentStyle uml2
left to right direction
component "Product Definition" as DEF
component "Resolved Plan Core" as PLAN
DEF --> PLAN
component "Capability Catalog" as CAT
CAT --> PLAN
component "Asset Library\nTemplate + Brand subtype" as ASSET
ASSET --> PLAN
component "Product Extension" as EXT
EXT --> PLAN
component "Distribution Manifest\n单一 target" as MAN
PLAN --> MAN
component "Build Record\nsucceeded" as OK
PLAN --> OK
component "Build Record\nfailed" as FAIL
PLAN --> FAIL
component "Build Record\ncanceled" as CANCEL
PLAN --> CANCEL
component "Build Record\nfailed/process_lost" as LOST
PLAN --> LOST
component "Expected Distribution Tree" as TREE
MAN --> TREE
@enduml
```

关键文件：

- 输入：`product-definition.example.yaml`、`capability-catalog.example.yaml`、`asset-library.example.yaml`、`product-extension.example.yaml`；
- 确定性计划：`resolved-product-plan.example.json` 与 `canonicalization/plan-core.canonical.json`；
- 交付：`distribution-manifest.example.json`、`expected-distribution-tree.md`；
- Operation 终态 Golden：`build-record.example.json`（succeeded）、`build-record.failed.example.json`、`build-record.canceled.example.json`、`build-record.process-lost.example.json`。

## 2. 当前真实身份基线

| 对象 | 值 |
|---|---|
| Definition semantic SHA-256 | `db7efd712325f379f31788938feb3ab161eb80dab27a1b0029660cc0a53fd595` |
| Definition source revision SHA-256 | `40576c68543c67effdc928832969c7439eb5d74ca0e6d0167bc3524be46968aa` |
| Plan/Variant SHA-256 | `070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e` |
| Payload Manifest SHA-256 | `beeae586aff669f8aaa364adde3b2f3da7832414b1fcd6fbbdf26363f3889959` |
| Distribution SHA-256 | `cdfdad8045a8401c421d1ff98cbdd7c3f3faecf67d23480008f9c574dcf7431c` |
| Mock Manifest signature projection SHA-256 | `f21c6d7c71155fea712ce3e7cdb682dadb082c25304982db8e9d5a6351cb681d` |
| Candidate SHA-256 | `75531d37a5b34987195b6c49476a6565ff7ba33ad93adbe5b6c93e8b4c42f153` |
| succeeded Record SHA-256 | `6972cb99f97a93bae54302081fec91fb1004ce7563c42aad23abd1a8f363b709` |
| failed Record SHA-256 | `7d25be5ad04280e324bc6f1d0c0f3daf1b002f97a54f43dd256bb2703742b195` |
| canceled Record SHA-256 | `5ca853841e8da65ba64e6b23ea9463dc58fc16e33ba8f4228c9a8b66ccb2e184` |
| process_lost Record SHA-256 | `fdb0fb0459c5be2e84284160ddb31253c90f480637828b5b7b4760ab0272b01e` |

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
