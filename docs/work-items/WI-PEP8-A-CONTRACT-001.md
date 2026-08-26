# WI-PEP8-A-CONTRACT-001 — Product Component 与 Composition 机器契约

| 项目 | 内容 |
|---|---|
| 状态 | **INDEPENDENT LIMITED REVIEW PASS · MERGED LOCALLY AT `main@2496ee4`** |
| Builder | Codex（PEP8-A 单一 Contract Editor） |
| Reviewer | 独立只读 Reviewer；累计复审范围 `a40f16a..afecf4d` |
| 输入基线 | `0bc4f72b97b6e897b6616a8b03663ac5f4e5cb54`（DR-PEP-015 批准记录） |
| 授权 | [DR-PEP-015](../../decisions/DR-PEP-015.md) 只解锁 PEP8-A 机器契约；不解锁 PEP8-B～G |
| 目标 | 冻结 Product Component、参数、Composition、Product UI、Editor Hint、Product Definition v0.2、迁移和身份投影的最小机器语义 |
| 风险等级 | F3-Contract：公共 Schema、身份投影、迁移、安全输入与下游单一语义源 |

## 1. 写集与保护面

```yaml
write_set:
  - docs/work-items/WI-PEP8-A-CONTRACT-001.md
  - docs/work-items/README.md
  - pep-dotnet/contracts/product-component-manifest/v1/**
  - pep-dotnet/contracts/product-parameter-schema/v1/**
  - pep-dotnet/contracts/product-composition/v1/**
  - pep-dotnet/contracts/product-ui-composition/v1/**
  - pep-dotnet/contracts/editor-hints/v1/**
  - pep-dotnet/contracts/product-definition/v0.2/**
  - pep-dotnet/contracts/product-composition-resolution/v1/**
  - pep-dotnet/contracts/registries/projection-registry.json
  - pep-dotnet/src/QiVision.Pep.Domain/ProductComposition/**
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/ProjectionVersions.cs
  - pep-dotnet/tests/QiVision.Pep.Conformance/Program.cs
read_only:
  - AGENTS.md
  - decisions/DR-PEP-015.md
  - docs/pep/QiVision_PEP_组件驱动产品组装架构_v0.1.md
  - pep-dotnet/contracts/product-definition/v0.1/**
  - pep-dotnet/src/QiVision.Pep.Domain/Definitions/**
  - docs/pep/examples/**
protected:
  - QiVisionPlatform.sln
  - Directory.Build.props
  - global.json
  - pep-dotnet/contracts/application/**
  - pep-dotnet/contracts/plan-core/**
  - pep-dotnet/contracts/product-definition/v0.1/**
  - pep-dotnet/fixtures/**
  - docs/pep/examples/**
  - pep-dotnet/src/QiVision.Pep.Application/**
  - pep-dotnet/src/QiVision.Pep.Validator/**
  - pep-dotnet/src/QiVision.Pep.Resolver/**
  - pep-dotnet/src/QiVision.Pep.Workbench/**
  - product-dotnet/**
  - decisions/**
```

本卡不新增包、不选择 Schema/UI 第三方实现，也不把新对象接入 Catalog、Validator、Resolver、Workbench 或 Forge 流水线。

## 2. 机器对象与身份

| 对象 | Schema | 身份/摘要规则 |
|---|---|---|
| Product Component Manifest | `pep.product-component-manifest/v1` | 规范化完整 Manifest；精确版本、载荷摘要、依赖、参数 Schema 和 Conformance 引用均参与 |
| Product Parameter Schema | `pep.product-parameter-schema/v1` | 参数语义参与；Editor Hint 不在对象内 |
| Product Composition | `pep.product-composition/v1` | 实例、精确 Manifest/Schema 摘要、参数覆盖和产品关系参与 |
| Product UI Composition | `pep.product-ui-composition/v1` | Shell、页面、区域、封闭 Widget 和公开绑定参与 |
| Editor Hints | `pep.editor-hints/v1` | 无产品语义身份；只作独立呈现资产 |
| Product Definition | `pep.product-definition/v0.2` | 新 `pep.definition-semantic/v2` 精确绑定 Composition/UI Composition 内容摘要；v0.1/v1 投影不变 |
| Composition Resolution | `pep.product-composition-resolution/v1` | 解析后的精确 Manifest/Schema 版本与全部默认值显式展开 |

## 3. 必需语义

1. Product Component 只描述构建期产品组成；出现 Runtime 节点端口、执行线程或 Workflow 字段必须失败关闭。
2. 所有组件和资产引用使用稳定 ID、精确版本与 `sha256:` 摘要；载荷只用规范相对路径。
3. 参数值使用封闭的 tagged union；Secret 只能是槽位引用，Resource 只能是稳定 ID+摘要。
4. Product UI 只接受封闭 Shell/Widget/Binding；任意 XAML、脚本、命令、CLR/程序集类型字段失败关闭。
5. Editor Hint 只含分组、排序、帮助键和受控编辑器建议；改变它不得改变任何产品语义摘要。
6. Composition Resolution 必须携带每个参数的最终显式值；组件 Manifest/Schema 版本或摘要变化必须改变解析摘要。
7. v0.1→v0.2 迁移接受调用方提供的精确 Composition/UI 引用，生成新对象和新 Revision；不得修改原字节或旧 Golden。
8. 未知字段、重复身份、非规范顺序、未知必需语义、绝对路径和摘要错误均可判定拒绝。

## 4. Conformance

- 六类对象及 Resolution 的 Schema 全部 `additionalProperties:false`，含正负向量；
- Domain Parser 执行同一向量，不依赖第三方 Schema 库；PEP8-B/C 后续必须直接链接这些向量；
- Component 依赖范围直接链接 `pep.version-range/v1` 的共享正负向量，不建第二套 SemVer 语法；
- v0.1 Schema、向量、Parser、ProjectionVersions v1 常量与既有 Golden 逐字节回归；
- Definition v0.2、Component、Parameter Schema、Composition、UI 与 Resolution 产生固定 canonical Golden 和 SHA-256；
- Hint-only 变化摘要不变；Schema、参数、Manifest 精确版本变化摘要必须变化；
- 注入负向向量覆盖 Runtime Node 冒充、Secret literal、绝对路径、命令、XAML、脚本与 CLR 类型；
- 根解决方案 Release 构建与全套既有测试通过。

## 5. 停止条件

- 需要修改 v0.1、现有 Golden、Plan Core、Application API 或 Error Registry 既有条目；
- 需要引入第三方包或在公共类型中出现第三方命名空间；
- 需要定义 Runtime Workflow/Node 端口兼容、执行或线程语义；
- 需要接入 PEP8-B～G 生产实现、Camera Viewer 或正式 Product UI Extension。

## 6. Builder 自验记录

| 检查 | 结果 |
|---|---|
| 目标 Conformance | `QiVision.Pep.Conformance` **64/64 PASS**；PEP-8 正负向量、旧 PEP-0/PEP-7 Golden 与 Registry 联动全部通过 |
| 全解决方案构建 | Release、串行无复用构建服务器；**0 warning / 0 error** |
| 全仓回归 | 24 个非 Workbench 套件 **264/264 PASS**；Workbench 前 **31/32** 场景 PASS，最后的既有离屏渲染门在有限时间内未返回，已终止并标记 `NOT_VERIFIED`，不影响本卡无 UI 依赖的机器契约结论 |
| 格式与机械完整性 | `dotnet format --verify-no-changes` PASS；UTF-8 44 文件、JSON 36 份、Markdown 链接与图围栏 PASS |
| 冻结面 | Product Definition v0.1、旧 Golden/examples/fixtures、Application/Validator/Resolver/Workbench、Error Registry、根解决方案均零差异 |

固定身份哈希：

| 投影 | SHA-256 |
|---|---|
| Product Parameter Schema | `83f271e79ec8437746c92cf2910b0381281203eddd5b37bd2dff5b714d32d781` |
| Product Component Manifest | `4e56efb7c46135e478576edb3fc5e16be1007dd063c2bdf62080a1796f04f3dd` |
| Product Composition | `1e0ce21c9207988aab3e4b2d4c005eea55d986dcd36a69f457c77b38ac078941` |
| Product UI Composition | `bd2ebc023e189ad9670fb7550b2b95ed17b36cf033325167f0856638763c2a54` |
| Product Definition v0.2 semantic | `c238b01380e2fac4001b95657851172e5bc5527191317470cd70cd51a1f28548` |
| Product Composition Resolution | `2c25d183c23ca5d5d01061e38b4443fcff5114c7223c243f05261a8d1cbd8e3f` |

## 7. 独立审查修复记录

| Finding | 修复 |
|---|---|
| `PEP8A-R1-P1-001` | 默认值与 Resolution 值必须通过所属参数的类型、数值范围、Unicode 长度、受限正则与枚举约束；规范小数拒绝 `-0`、`0.0`、尾随零等身份别名；增加范围越界和非规范数字负向向量 |
| `PEP8A-R1-P1-002` | Resolution 改为必须绑定已验证 Parameter Schema 摘要的跨对象入口；必须与 Schema 的参数 ID 集合逐项等于且每个值通过约束后才能得到 `VerifiedProductCompositionResolution` 并计算身份；身份固定到验证时的规范字节，事后修改公开对象集合不能换绑摘要；“只展开部分参数”负向向量精确绑定真实 Schema 摘要 |
| `PEP8A-R1-P1-003` | 七份 JSON Schema 的 SemVer 收紧到 Domain 同一语法；Component/Definition 使用共享 Version Range 正负向向量验证 Schema pattern 与 Domain 同构；规范小数 pattern 同步收紧 |
| `PEP8A-R1-P2-001` | 新增迁移负向场景：v0.1 可解析但不属于 `pep.version-range/v1` 的 `*` 必须安全拒绝，不修改原 v0.1 字节，不暗中改写范围 |

第二次有限复审补强：单独出现的 `min_length`/`max_length` 也必须非负；公开 Resolution `Value` 每次从验证时的规范字节产生防御性快照；Version Range 同时锁定单空格、无首尾空白以及“裸 SemVer 只能单独出现”，并以额外负向探针验证 Schema 与 Domain 同构。

修复后必须对 `a40f16a..<repair-head>` 做有限独立复审；本表是 Builder 修复记录，不是 Reviewer PASS。

## 8. 完成定义

- [x] Schema、DTO、Parser、Projection、Golden 与迁移实现完成；
- [x] 正负向量和身份传播测试通过；
- [x] v0.1 与既有身份 Golden 逐字节稳定；
- [x] Builder 自验记录完成（不得称独立 Reviewer PASS）；
- [x] 独立有限复审 PASS：三个 P1 与一个 P2 全部 CLOSED，新增 P0/P1 为 0；该 PASS 不自动解锁 B～G。
