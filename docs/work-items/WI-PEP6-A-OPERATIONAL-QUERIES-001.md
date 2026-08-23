# WI-PEP6-A-OPERATIONAL-QUERIES-001 — 运维只读公共面

| 项目 | 内容 |
|---|---|
| 状态 | **BUILDER COMPLETE · REVIEW REQUIRED**；实现与自验证完成，未合并 |
| Builder | Codex，单一 Contract Editor |
| Reviewer | 必须与 Builder 独立，除非另有精确 Human Waiver |
| 依赖 | `main@5a7ef92`、DR-PEP-008/009、DR-PEP-011 §3.1 |
| 风险 | F3：公共 API、Port、Schema 与多 Owner 只读投影 |

## 1. 目标

关闭 GAP-WB-01～04。Workbench、CLI 和测试只能经 `IForgeApplication` 找回历史派生、发布、Plan 视图
和精确 Release 的能力成员，不得扫描 Store 或解析内部 JSON。

## 2. 非目标

不增加写命令、恢复触发、隐式 current、自动发布、安装动作、搜索引擎或长期数据库索引。

## 3. Owner 与候选形状

| 操作 | 唯一 Owner | 最小返回 |
|---|---|---|
| `ListDerivationOperations` | F-PIPELINE + F-PROVENANCE 只读 adapter | Operation/Record ID、Definition 身份、state/stage、target、updated、cursor |
| `ListPublishOperations` | F-PUBLISH | 按 publication ID、Candidate、release key、state 过滤的稳定分页 PublishOperationSnapshot |
| `GetResolvedPlanView` | F-RESOLVER | plan digest/version、variant、精确 Release、显式/闭包能力、扩展与模板引用；不得加入 Derivation target |
| `GetReleaseCapabilityIndex` | F-CATALOG | snapshot ID、Release identity/digest、按 ID/version 排序的能力成员与投影摘要 |

新增 Store 列举只能稳定分页和验证既有信封。它不得取得 lease、调用接管或改变 outbox。
为 PEP6-B 健康统计 additive 提供 `IPublishOperationStore.ListNonTerminalAsync` 内部只读 Port；它不增加
第五个前端查询，也不得被前端直接消费。

## 4. 写集

```yaml
write_set:
  - pep-dotnet/contracts/application/v0.1/**
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/src/QiVision.Pep.Application/**
  - pep-dotnet/src/QiVision.Pep.Storage/**
  - pep-dotnet/src/QiVision.Pep.Pipeline/**
  - pep-dotnet/src/QiVision.Pep.Provenance/**
  - pep-dotnet/src/QiVision.Pep.Publish/**
  - pep-dotnet/src/QiVision.Pep.Resolver/**
  - pep-dotnet/src/QiVision.Pep.Catalog/**
  - pep-dotnet/src/QiVision.Pep.Cli/**
  - pep-dotnet/src/QiVision.Pep.Workbench/Gateway/**
  - pep-dotnet/testing/QiVision.Pep.Testing/**
  - pep-dotnet/tests/**/Program.cs
  - docs/pep/QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md
  - docs/pep/QiVision_PEP_UML2_4加1架构视图_v1.0.md
  - docs/work-items/WI-PEP6-A-OPERATIONAL-QUERIES-001.md
read_only:
  - decisions/DR-PEP-011.md
  - docs/work-items/WI-PEP6-START-CLOSURE-001.md
  - pep-dotnet/contracts/registries/**
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/**
protected:
  - decisions/**
  - contracts/**
  - docs/pep/examples/**
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/**
```

公共文件由一个 Contract Editor 一次提交；模块实现可在公共提交合入后拆分，不得并行修改 DTO/Schema。

## 5. 约束

- 所有集合 Ordinal 排序，游标不透明且重启稳定；
- Publication ID 过滤至多返回一项；Candidate/release 过滤允许返回多个真实 Operation，必须全部按
  `PublishOperationId` Ordinal 排序，不得因“看起来等价”任意挑一个；
- Plan/Release 投影由 Owner 解析，调用端不得复用 JSON Pointer 或字段名；
- Catalog snapshot stale 使用 `PEP.RESOLVER.INPUT_INTEGRITY` + 既有 rule_id 纪律，不自动升级；
- 损坏任一 Store/Plan/Release 文档时整条结果失败，不返回部分投影。

## 6. 验收

1. 跨 Host 重启后历史终态与非终态 Operation 稳定分页；
2. 并发状态推进与分页重复扫描不会产生重复身份或伪造快照；
3. Publish 以 publication ID 精确过滤至多一项；Candidate/release 的多 Operation 结果完整、稳定且断链失败；
4. Plan 类型化视图与冻结 Plan Core 字节逐字段一致；
5. Release 能力索引与 Catalog Snapshot 绑定，成员漂移改变投影摘要；
6. 四个调用只经同一 `IForgeApplication`，引用图无 Store/F-* 前端依赖；
7. PEP-0～5 Golden、发布身份和错误注册表既有条目逐字节不变。

## 7. 必须运行

```text
REQUIRED contract vectors and application conformance
REQUIRED owner-module conformance and restart/corruption negatives
REQUIRED CLI/Workbench API-only reference graph
REQUIRED root Release build and full regression
```

## 8. 完成证据

API/Schema diff、四个 Owner 映射、分页/重启/损坏结果、引用图、全回归与冻结面空差异。

### 8.1 实现结果

- `IForgeApplication` 从 22 项扩展为 26 项；CLI 与 Workbench Gateway 均以一对一 adapter 暴露四项查询，
  不读取 Store、不复制 Plan/Catalog 算法；
- Derivation 与 Publish 历史列举由 Store 验证既有信封后稳定分页，前端游标不透明；Publish 另提供
  仅供 PEP6-B 消费的非终态只读列举；
- F-RESOLVER 通过独立、不可变、内容摘要保护的 Plan View 元数据记录显式 Capability；Plan Core、
  Build Record 与既有 Golden 字节不变。旧记录只有在当前 Definition 的语义摘要与源修订均精确相同时
  才允许恢复该元数据，否则失败关闭；
- F-CATALOG 从精确 `platform-release` 资产投影 Capability 索引，并绑定调用方指定的 Catalog Snapshot；
- 损坏 Record、Plan 元数据、Plan Blob 或 Release 资产时整条查询失败；stale Snapshot 返回既有
  `PEP.RESOLVER.INPUT_INTEGRITY` / `catalog_snapshot_mismatch`，不自动升级。

### 8.2 自验证

- 根解决方案 Release：0 warning / 0 error；
- 20 套件合计 **232/232 PASS**，其中 Application 8、Catalog 12、CLI 9、PEP-0 55、
  Conformance Engine 9、Materializer 9、Mock Executor 8、Package 11、PEP-1 3、PEP-2 2、
  PEP-3 4、PEP-4 4、PEP-5 3、Pipeline 9、Provenance 10、Publish 12、Resolver 9、Storage 22、
  Validator 7、Workbench 26；
- Workbench 20 张渲染、虚拟化与键盘负向控制随 26/26 一并通过；
- 本轮变更文件定向 `dotnet format --verify-no-changes`、`git diff --check` 与 application Schema JSON
  解析通过。全仓 format 仍报告 PEP-5 既有文件的空白差异，本卡未越权修改；
- Error Registry、身份投影、Plan Core Schema/Golden、Manifest Schema 与 `docs/pep/examples/**` 零差异。

## 9. 停止条件

需要复制 Plan/Catalog 算法到 Application 或前端；查询需要 lease/恢复；需要修改身份投影、Manifest 或既有
错误条目；无法在损坏输入上失败关闭。

## 10. Done Checklist

- [x] DR-PEP-011 已批准
- [ ] 公共面由单一 Contract Editor 合入（待审查/授权）
- [x] 四个 Owner 实现和 Conformance 完成
- [ ] 独立 Reviewer PASS 或精确 Human Waiver
- [x] 无远程推送
