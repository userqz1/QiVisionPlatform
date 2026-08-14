# WI-PEP2-FMATERIALIZER-001 — 确定性有限组合物生成

| 项目 | 内容 |
|---|---|
| 状态 | READY FOR INDEPENDENT REVIEW |
| 授权 | [DR-PEP-003](../../decisions/DR-PEP-003.md) `PEP2-MAT` |
| Builder | Codex（F-MATERIALIZER 唯一写者） |
| Reviewer | 独立只读 Reviewer |
| 基线 | `main@3c5ba4d` |
| 风险 | Contract / deterministic generation |

## 1. 目标与非目标

从已封存的 canonical `pep.plan-core/v1` 与调用方传入的已验证 Template/Brand 字节，纯内存生成五件 canonical JSON，返回规范路径、媒体类型、真实 SHA-256 与字节：

| artifact_type | path |
|---|---|
| `composition_manifest` | `composition/composition-manifest.json` |
| `module_registrations` | `composition/module-registrations.json` |
| `brand_index` | `composition/brand-index.json` |
| `install_descriptor` | `composition/install-descriptor.json` |
| `default_workspace` | `composition/default-workspace.json` |

不写文件系统，不直连 F-CATALOG/AssetRepo/Store，不编排 Operation，不实现 F-PIPELINE/F-PACKAGE/F-PUBLISH，不生成业务代码、节点、UI 控件或需人工维护的源文件。

## 2. 写集

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Materializer/**
  - pep-dotnet/tests/QiVision.Pep.Materializer.Conformance/**
  - docs/work-items/WI-PEP2-FMATERIALIZER-001.md
protected:
  - QiVisionPlatform.sln
  - Directory.Build.props
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/src/QiVision.Pep.Catalog/**
  - pep-dotnet/src/QiVision.Pep.Validator/**
  - pep-dotnet/src/QiVision.Pep.Resolver/**
  - pep-dotnet/contracts/**
  - pep-dotnet/fixtures/**
  - docs/pep/examples/**
  - runtime-cpp/**
  - studio-dotnet/**
```

## 3. 输入边界与不变量

- Plan 必须为逐字节 canonical 的 `CanonicalDocument(pep.plan-core/v1)`，声明摘要必须可重算；对 Plan 的未知字段、非规范/重复路径、非稳定集合排序和不完整身份继续做纵深拒绝。
- 每个 Plan Template 必须有且仅有一个精确 `(id, version, kind, plan_hash)` 输入；多余、缺失或身份不一致失败。字节重算 SHA-256 必须等于调用方 `VerifiedBytesDigest`；Plan hash 为 `sha256:<hex>`/裸 64 hex 时再必须等于实字节摘要。
- Template bytes 使用模块内部严格 JSON `pep.materializer-template/v1`：`workspace` 只能请求 `default_workspace`，`brand` 只能请求 `brand_index`；未知字段或清单外 `artifact_type` 拒绝。Workspace 只接受 `layout_id + panels(panel_id, contribution_id, dock, order)`，Brand 只接受 `display_name + resources(resource_id, path, media_type, sha256)`，因此 Factory 路径/类型、源代码与私有实现字段无法进入输出。
- Workspace 引用的 contribution ID 必须存在于 Plan 完整能力闭包；全局重复 contribution Owner 拒绝。所有输出无时间戳、操作者、绝对路径或 Factory 信息。

### 已登记的公共缺口（本卡不扩大契约）

1. PEP-0/1 没有 Template/Brand asset bytes 机器 Schema；上述严格 JSON 仅为 F-MATERIALIZER 内部输入投影，PEP2-E 由测试装置/Adapter 从 Catalog bytes 显式映射，不新建第二套 Forge API。
2. `plan-core/v1` 的 `template.hash` 只约束为非空字符串，批准 fixture 是 `mock-sha256-*`，不可对字节重算。此 fixture 依赖“Plan hash 与输入身份一致 + `VerifiedBytesDigest` 重算一致”；真实 SHA-256 Plan hash 路径已有独立负向测试。未修改 Plan Schema/Golden。

`MaterializerErrorCodes` 仅是模块内部失败分类；F-PIPELINE 未获批准，本卡不把它们写入公共 Error Registry。未来若需通过 Forge API/Record/Event 暴露，必须由 Contract Owner additive 登记后再映射。

## 4. 验收与证据

```text
dotnet build pep-dotnet/tests/QiVision.Pep.Materializer.Conformance/QiVision.Pep.Materializer.Conformance.csproj -c Release --nologo
dotnet run --project pep-dotnet/tests/QiVision.Pep.Materializer.Conformance/QiVision.Pep.Materializer.Conformance.csproj -c Release --no-build
dotnet run --project pep-dotnet/tests/QiVision.Pep.Conformance/QiVision.Pep.Conformance.csproj -c Release
dotnet run --project pep-dotnet/tests/QiVision.Pep.Catalog.Conformance/QiVision.Pep.Catalog.Conformance.csproj -c Release
dotnet run --project pep-dotnet/tests/QiVision.Pep.Validator.Conformance/QiVision.Pep.Validator.Conformance.csproj -c Release
dotnet run --project pep-dotnet/tests/QiVision.Pep.Resolver.Conformance/QiVision.Pep.Resolver.Conformance.csproj -c Release
dotnet run --project pep-dotnet/tests/QiVision.Pep.Pep1.Integration/QiVision.Pep.Pep1.Integration.csproj -c Release
```

本机结果：Materializer Release `0 warning / 0 error`；Materializer `9/9 PASS`；PEP-0 `40/40 PASS`；PEP-1 Catalog `10/10`、Validator `7/7`、Resolver `8/8`、Integration `3/3` 全部 PASS。

## 5. 停止条件

需要修改 solution/root build、公共 DTO/Port/Schema/Golden/Registry，需要 F-PIPELINE 编排，或需要资产库/文件系统写入时停止并上报。
