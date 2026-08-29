# WI-PEP8-BC0-CONTRACT-001 — Product Assembly 公共契约桥

| 项目 | 内容 |
|---|---|
| 状态 | **IMPLEMENTED · BUILDER VERIFIED · AWAITING INDEPENDENT REVIEW** |
| Builder | Codex（本卡单一 Contract Editor） |
| Reviewer | 待独立指派；Builder 自验证不得称为 Reviewer PASS |
| 输入基线 | `main@cd1c6dd4df391d14c439272e64743155d23cb176` |
| 批准依据 | [DR-PEP-016](../../decisions/DR-PEP-016.md)、[WI-PEP8-BC-START-CLOSURE-001](./WI-PEP8-BC-START-CLOSURE-001.md) |
| 目标 | 冻结 Catalog Snapshot v2、完整 Component Bundle、原子 Product Assembly Revision Bundle 的 DTO/Schema/Port；保持 `IForgeApplication` 方法集不变 |

## 1. 写集

```yaml
write_set:
  - docs/work-items/WI-PEP8-BC0-CONTRACT-001.md
  - pep-dotnet/contracts/application/**
  - pep-dotnet/contracts/catalog-snapshot/v2/**
  - pep-dotnet/contracts/registries/projection-registry.json
  - pep-dotnet/src/QiVision.Pep.Contracts/Application/**
  - pep-dotnet/src/QiVision.Pep.Contracts/Ports/ProductAssemblyPorts.cs
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/ProjectionVersions.cs
  - pep-dotnet/tests/QiVision.Pep.Conformance/Program.cs
protected:
  - pep-dotnet/contracts/product-definition/v0.1/**
  - pep-dotnet/contracts/product-definition/v0.2/**
  - pep-dotnet/contracts/product-*/v1/**
  - pep-dotnet/src/QiVision.Pep.Domain/ProductComposition/**
  - pep-dotnet/src/QiVision.Pep.Application/**
  - pep-dotnet/src/QiVision.Pep.Workbench/**
  - QiVisionPlatform.sln
  - product-dotnet/**
```

## 2. 交付语义

### 2.1 Catalog Snapshot v2

- `pep.catalog-snapshot/v2` 在 v1 原五类资产上只增加 `product-component-manifest` 与 `product-parameter-schema`；
- `(kind,id,version,digest)` 使用 Ordinal 全序；重复 `(kind,id,version)` 即使摘要不同也失败关闭；
- Product Composition、Product UI Composition 与 Editor Hint 均不得进入 v2；
- Snapshot ID 为 `catalog-sha256-<SHA-256(canonical projection)>`；输入枚举顺序不影响结果；
- 固定 Golden：`sha256:c4c91fe338c24474af3859005f38947ed05f5e0031e8c9f2916e025b09fbf948`。

### 2.2 Component Bundle

`ProductComponentReadBundle` 经唯一公共 DTO 同时返回：

- 完整 Component Manifest 规范字节与精确身份；
- 完整 Parameter Schema 规范字节与精确身份；
- 可选 Editor Hint 规范字节与摘要。

构造器重算全部摘要并验证 Manifest→Schema 的 ID/版本/摘要、Schema Owner、Hint→Schema 的精确引用。Hint 不进入 Catalog Snapshot 身份。Workbench 因此可直接取得 `value_type + constraints + defaults + exposure`，无需访问 Catalog/Store 或复制 Parser。

### 2.3 原子 Product Assembly Revision Bundle

`ProductAssemblyRevisionBundle` 单信封承载：

- Definition v0.2 的规范 source、source revision 与 semantic projection；
- 被 Definition 精确引用的 Composition/UI 规范字节与身份；
- 可选 Editor Hint；
- actor 与 UTC 审计时间。

`pep.product-assembly-revision/v1` 只投影 Definition source/semantic digest、Composition/UI/Hint 精确身份；审计字段不进入身份。Hint-only 变化仍改变 Assembly Revision，从而不能绕过 CAS。固定 Golden：`sha256:0c339ab64437cce05e2e63e645e06aae0e9c4083d8f8cff417729afc40807815`。

`IProductAssemblyRepository` 只声明 Open、create-if-absent 和三态 conditional-save。文件原子替换、崩溃注入与真实 CAS 实现属于 PEP8-B1；本卡没有 Store、临时 stub 或跨 Port 事务。

### 2.4 未来六项操作的消息

BC-0 为以下操作冻结 DTO 和 Application Schema discriminator，但不修改 `IForgeApplication`：

1. `GetProductCatalogSnapshot`；
2. `ListProductComponents`；
3. `OpenProductAssembly`；
4. `ValidateProductAssembly`；
5. `ResolveProductAssembly`；
6. `SaveProductAssembly`。

B4 必须在同一可构建提交中同时增加六项接口方法与真实实现。当前 `IForgeApplication` 保持基线的 26 项方法，零新增、零删除。

## 3. 可执行 Conformance

新增四个场景：

| 场景 | 证明 |
|---|---|
| `pep8_bc0_catalog_snapshot_v2_is_deterministic_and_semantic` | 顺序无关、Golden 固定、Hint/Assembly 资产拒绝、重复身份与乱序拒绝 |
| `pep8_bc0_component_bundle_carries_full_parameter_schema` | Manifest/Schema/Hint 完整互证；摘要漂移与错误 Hint 目标拒绝 |
| `pep8_bc0_assembly_revision_binds_the_atomic_bundle` | Bundle round-trip、Hint-only Revision 变化、Outcome/Payload 不变量、命令身份互证 |
| `pep8_bc0_application_messages_are_additive_without_api_stubs` | 12 个消息 DTO/Schema 绑定；正负向向量；`IForgeApplication` 仍为 26 项且无六项 stub |

既有 `projection_registry_matches_code` 同时锁定两个新投影；六个 PEP8-A Golden 逐字节稳定。

## 4. Builder 验证

| 验证 | 结果 |
|---|---|
| 根解决方案 Release 构建 | `0 warning / 0 error` |
| 全部 Conformance/Integration 程序 | `25/25` 程序、合计 `300/300 PASS` |
| PEP-0/契约 Conformance | `68/68 PASS`（原 64 + BC-0 4） |
| Application 回归 | `11/11 PASS`；BC-0 向量隔离在 `bc0-valid/bc0-invalid`，不冒充尚未安装的六项 API |
| Application Schema discriminator↔definition | PASS |
| Projection Registry↔代码常量 | PASS |
| PEP8-A 六个 Golden | 逐字节不变 |
| JSON 机器制品解析 | `23/23 PASS` |
| `dotnet format --verify-no-changes` | Contracts 与 PEP-0 Conformance 均 PASS |
| 保护面审计 | `IForgeApplication`、Application 实现、Error Registry、PEP8-A 契约、Workbench、根解决方案均零差异 |

以上是 Builder 自验证，不是独立 Reviewer PASS。

### 4.1 独立首审修复记录

独立首审对象 `cd1c6dd..eb9880d` 的 Verdict 为 `BLOCK`，两项 P1 已在后继修复中处理，等待原 Reviewer 有限复审：

| Finding | 处置 |
|---|---|
| `RV-PEP8-BC0-P1-01` | Catalog Snapshot v2 入口现在拒绝 `default(Sha256Digest)` 与任何非 64 位小写机器摘要；新增直接构造负向场景，旧实现会接受并生成非法 `sha256:` 投影。 |
| `RV-PEP8-BC0-P1-02` | Revision Projection、Save Result、Validation/Resolution Result 与 Save Command 全部改为验证构造器，拒绝 default 摘要、null 与字段专属 kind 失配；新增错误 kind 向量与直接构造负向场景。 |
| 首审 P2 | 补齐 `opened_product_assembly`、validate/resolve query、save command，使 12 类新消息全部执行正向反序列化或 round-trip；并机械断言 Application Schema 的字段专属 kind。 |

## 5. 明确未实施

- `IForgeApplication` 六项方法及任何实现；
- Component Catalog、Validator、Resolver、Application Adapter；
- 文件型 Product Assembly Repository；
- Workbench Product Composer；
- Error Registry 新码、第三方包、Runtime Workflow、Camera Viewer、PEP8-D～G；
- 合并或远程推送。
