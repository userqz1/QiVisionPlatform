# WI-PEP4-CONTRACT-HOST-001 — 正式 Forge Host 与 Workbench 必需公共契约

| 项目 | 内容 |
|---|---|
| 状态 | **Builder 完成；待 Codex 独立审查** |
| Builder / Contract Editor | Claude（本卡唯一写者） |
| 基线 | `main@52a3e2a0ed257f9587713a55ad96183149e508f7`（DR-PEP-009 已批准） |
| 分支 | `claude/pep4-contract-host-001` |
| 批准依据 | [DR-PEP-009](../../decisions/DR-PEP-009.md)、[WI-PEP4-START-CLOSURE-001](WI-PEP4-START-CLOSURE-001.md) §2 PEP4-A |

## 1. 写集与保护面

```yaml
write_set:
  - QiVisionPlatform.sln                                        # 仅登记新 Conformance 项目
  - pep-dotnet/src/QiVision.Pep.Application/**                  # Host/组合根 + adapter + provider
  - pep-dotnet/src/QiVision.Pep.Contracts/Application/ForgeApi.cs        # DR-PEP-009 修订
  - pep-dotnet/src/QiVision.Pep.Contracts/Application/BuildRecordViews.cs # 新增类型化视图 DTO
  - pep-dotnet/src/QiVision.Pep.Provenance/BuildRecordViewProjection.cs  # 视图解析（F-PROVENANCE 所有权）
  - pep-dotnet/src/QiVision.Pep.Validator/ProductDefinitionValidator.cs  # severity + input digest
  - pep-dotnet/src/QiVision.Pep.Resolver/ResolvedPlan.cs                 # ToContractResult 携带 digest
  - pep-dotnet/src/QiVision.Pep.Resolver/ResolverAssets.cs               # TemplateAsset 可选 content（求解不读）
  - pep-dotnet/contracts/application/v0.1/schema.json                    # additive 消息与定义
  - pep-dotnet/contracts/application/v0.1/vectors/**                     # 新增正负向量
  - pep-dotnet/tests/QiVision.Pep.Application.Conformance/**             # 新套件
  - pep-dotnet/tests/QiVision.Pep.Pep3.Integration/**                    # 迁移到 Host 组合
  - pep-dotnet/tests/QiVision.Pep.Resolver.Conformance/Program.cs        # ToContractResult 迁移
  - pep-dotnet/tests/QiVision.Pep.Pep1.Integration/Program.cs            # 同上
  - docs/pep/QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md # §4 表同步
  - docs/work-items/WI-PEP4-CONTRACT-HOST-001.md
protected:
  - pep-dotnet/src/QiVision.Pep.Domain/Canonicalization/**
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/PepIdentityProjection.cs
  - pep-dotnet/contracts/product-definition/**、plan-core/**、payload-manifest/**、distribution-manifest/**
  - pep-dotnet/contracts/registries/**（本卡零修改）
  - pep-dotnet/fixtures/**、docs/pep/examples/**（Golden 全部不变）
  - pep-dotnet/src/QiVision.Pep.{Pipeline,Publish,Package,Materializer,Conformance,MockBuildExecutor,Storage,Catalog}/**
    的既有语义（本卡未修改任何一行）
  - spikes/**、Platform Core、Runtime、Studio
```

## 2. 正式 Forge Host（唯一组合根）

`QiVision.Pep.Application.ForgeHost`：从显式 `ForgeHostOptions` 组装 File 型
Definition/Asset Repository、九个 File Store、Validator、Resolver、Materializer、Provenance、
Mock Build Executor、F-CONFORMANCE 评估器、F-PACKAGE + Mock Signer、F-PIPELINE（Coordinator +
BackgroundProcessor）、F-PUBLISH 与唯一 `ForgeApplication`。

- 生命周期：`StartAsync`（幂等；后台处理器启动序列先完成持久恢复扫描再开放 signal worker）、
  `StopAsync`（幂等；持久化取消 + 有界等待）、`DisposeAsync`（可重复；含 Mock Executor
  进程树清理）、`RecoverNowAsync`（宿主节奏钩子，不返回模块类型）；
- 公共面只有 `Application`（`IForgeApplication`）与上述生命周期；反射级 Conformance 证明
  不暴露任何 Store/F-* 类型；
- 路径、owner identity、并发度、执行轮询、恢复分页、队列容量、双租约与关闭等待全部由
  `ForgeHostOptions` 构造参数显式传入并验证；无参构造不存在，默认数值不进入公共契约；
- CLI/Workbench 只能消费本 Host；`Pep3.Integration` 已从手工组装 13 个模块改为 Host 消费，
  仓库中不再有第二份生产组合代码。

**真实 CatalogMaterializationInputAdapter**：从 Plan 的 `templates` 绑定出发，完整分页枚举
template 资产（重复 cursor 失败关闭），按 `(id, version)` 精确匹配（0 个 → missing、多个 →
ambiguous 均失败关闭），经 Repository 摘要验证读取，再逐字段核对资产元数据
（template_id/kind/version/hash）与 Plan 绑定一致后，提取嵌套 `content` 节点规范化交给
F-MATERIALIZER（后者继续独立复验文档身份）。Host 不携带任何固定测试字节。

**目录模板资产约定（第一阶段）**：template 资产 = Resolver 元数据四字段 + 可选嵌套
`content`（精确 `pep.materializer-template/v1` 文档）。为此 `TemplateAsset` additive 增加一个
Resolver **从不读取**的可选 `content` 属性——求解、Plan 绑定与既有纯元数据资产的解析行为
零变化（Resolver/Validator 套件与 Plan Golden 未动即为证）。

**MockConformanceProvider**：显式 Mock（DR-PEP-005 无真实工具链），但每个检查执行真实确定
机器规则并产出绑定输入摘要的 evidence：CONTRACT.VECTORS 校验规范输入/plan digest/全部产物
身份；EXTENSION.ENVELOPE 按 enumerate 时缓存的 Plan 声明审计扩展 artifact 不逃逸
`extensions/`；PAYLOAD.OWNER 校验大小写唯一与受辖根（bin/composition/config/extensions/
evidence/logs）；PRODUCT.SMOKE 要求 `bin/*.exe` 入口与 composition manifest 同时在场。
任何一条可失败（Pipeline 纵向失败即证明），无匿名全 PASS 替身。

## 3. 公共 DTO/API 修订（severity / digest / 视图 / 反查）

1. `ValidationSeverity { Error, Warning }` + `ValidationFinding.Severity`；现有 Validator 全部
   Finding 迁移为 `Error`（共 8 处构造点），无文本推断；Schema 负向量：缺失 severity、未知
   severity 均拒绝。
2. `ValidationResult`/`ResolutionResult` 增加 `InputSemanticDigest`，由持有 OpenedDefinition 的
   一侧盖章（Validator 用 `Summary.SemanticDigest`；应用层给 `ToContractResult(digest)` 传同一
   值）；保存新 Revision 后旧结果按摘要机械判stale（Conformance 实测）。模块级
   `ValidateAsync(ProductDefinition)` 对不可投影输入返回文档化的空字节哨兵摘要（API 路径
   不可达该分支）。
3. `GetBuildRecordAsync` 改为类型化只读 `BuildRecordView`（draft/finalized、outcome、
   record_hash、Definition 身份、target、Plan/Execution/Candidate 引用、stage 结果、outputs、
   failure、cancellation）；解析在 F-PROVENANCE 的 `BuildRecordViewProjection`（基于既有
   fail-closed 恢复快照）；draft 损坏或 finalized hash 不符整体拒绝（篡改 Conformance 实测）。
4. additive `LookupProvenanceAsync`：五类定位符（`br-…`、`pep://build-records/<id>`、
   `candidate-sha256-…`、`distribution-sha256-…`、`publication-sha256-…`）经 Candidate →
   Record、Release binding → Candidate → Record 权威链解析并做跨身份核对；未知 →
   `PEP.RESOURCE.NOT_FOUND`、语法不识别/多段 → `PEP.SCHEMA.INVALID`、断链/歧义/身份失配 →
   `PEP.INTEGRITY.DIGEST_MISMATCH`；不做模糊搜索。未发布的 distribution 定位符按可判定
   not-found 处理（首阶段无候选枚举索引，文档化）。
5. `MinimalConflictSet` 语义未动（Resolver 权威；仅结果记录携带 digest）。
6. Schema additive：6 个新消息类型 + 12 个新定义；新增 3 valid + 4 invalid 向量并由新套件
   执行。**Error Registry 零修改**：not-found/schema/integrity 全部复用既有稳定码，具体原因在
   `rule_id`（`catalog_snapshot_mismatch` 维持 DR-PEP-008 批文）。

## 4. 明确延后与未批准

- Operation 历史枚举保持已知延后项；Host/未来前端不建私有台账；
- 不新增 Receipt DTO；PEP4-D 按公共 binding 逐字段一致 + 幂等身份重放验收；
- 不实现 F-CLI/Workbench，不修改 Spike，不动 CanonicalJson/PepIdentityProjection/Manifest
  Schema/Golden/Catalog Snapshot 投影/Platform Core/Runtime/Studio，不启动 PEP-5，不引入真实
  签名、License、C-PLUGIN、远程服务或长期数据库。

## 5. Builder 验证结果（全部本机实跑）

- 根解决方案 Release：0 warning / 0 error；`dotnet format QiVisionPlatform.sln
  --verify-no-changes --no-restore`：PASS；
- **16 个测试程序 185/185 PASS**：Catalog 11、PEP-0 55、ConformanceEngine 9、Materializer 9、
  MockExecutor 8、Package 11、PEP-1 集成 3、PEP-2 集成 2、PEP-3 集成 4（已迁 Host）、
  Pipeline 9、Provenance 10、Publish 12、Resolver 8、Storage 19、Validator 7、
  **Application（新）8**；
- 新套件覆盖：Host 启停/重复 Dispose/同根重开、**Start→Stop→Start 后新派生不经手动恢复自行
  达终态（RV-PEP4A-P1-01 回归，修复前证实失败）**、双 Host 同根同模型（快照/Operation/Record
  hash/binding/反查一致）、分析摘要与 stale 机械判定、severity 封闭词汇、五类定位符正反向
  （未知/语法/多段/篡改 Record 失败关闭 + 复原后恢复）、应用契约正负向量、Host 公共面反射
  纯度；PEP-3 集成在 Host + 真实 Adapter + Mock Provider 下完成全链 + 五类定位符正向反查 +
  重启身份稳定。

## 6. 复审修复记录

**RV-PEP4A-P1-01（Codex，P1）**：Processor 的有界信号 Channel 在停机时永久 Complete，而 Host
二次 `StartAsync` 复用同一 Processor 实例，重启后接受的派生停在 `queued` 不再被执行。修复：
每个生命周期启动在 `StartAsync` 内新建 Processor（其启动序列先扫描持久 Store，顺带收养停机
期间接受的任务）；`ForgeApplication` 的信号入口改为指向**当前**生命周期 Processor 的委托
（停机时返回 false，持久 Store 保持唯一权威）；`RecoverNowAsync` 改为直接经 Coordinator 执行，
启停状态均可用。Pipeline 模块零改动。回归测试
`restarted_host_processes_new_work_without_manual_recovery`（不调用 RecoverNowAsync）在修复前
实测失败、修复后通过。

Builder 完成不等于 Reviewer PASS、合并授权或 PEP4-B/C 开工授权。
