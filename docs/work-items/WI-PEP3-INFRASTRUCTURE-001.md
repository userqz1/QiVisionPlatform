# WI-PEP3-INFRASTRUCTURE-001 — PEP3-B 文件基础设施

| 项目 | 内容 |
|---|---|
| 状态 | **Builder 完成；待独立语义审查** |
| Builder | Codex（本卡唯一写者） |
| 基线 | `main@a1f04f9db0c6b15bb1f44d4c4f7c7bc047d9021f`；PEP3-A 已经独立 Reviewer PASS 并合入本地 main |
| 批准依据 | [DR-PEP-005](../../decisions/DR-PEP-005.md) 的 PEP3-B；只实现文件型基础设施，不实现业务模块 |

## 1. 目标与边界

在 PEP3-A 公共 Port 不变的前提下，为第一阶段本地 Forge 提供五个文件适配器：

1. `FileStagingArtifactStore`；
2. `FilePublishOperationStore`；
3. `FileIdempotencyStore`；
4. `FileEventStore`；
5. `FileReleaseRepository`。

本卡不实现 F-PIPELINE、F-PUBLISH、F-PACKAGE、F-CONFORMANCE、Build Executor 或第二套 Forge API；文件形态仅为第一阶段实现，不冻结长期数据库、对象存储、分布式锁、归档或自动清理方案。

## 2. 必须保持的不变量

- Staging 以 `operation_id + canonical relative path` 为键，写入不可变、读出复算摘要、列举稳定；隔离后不得继续写入、读取或列举，但不得删除恢复证据。
- PublishOperation 的状态、版本与 durable outbox 在同一文件信封中原子替换；序号严格递增，确认 outbox 不改变 Operation 事实。
- Idempotency 以 `operation_kind + idempotency_key` 分域；同 key 异 request digest 必须冲突，完成结果不可改写，重启后结论不变。
- Event 的 `event_id` 全局唯一；同一 operation 的 sequence 从 1 连续递增；完全相同重放幂等，改写既有事件必须失败。
- Release writer 普通获取不得抢占过期 writer；显式接管在 Store 权威时钟和单一跨进程临界区内完成；epoch 单调且释放/重启后不复用；旧或过期 fence 对 renew/release/commit 必须失败且零写入。
- 所有对恢复真相的替换写入先完成 write-through 与落盘刷新，再执行原子可见替换；临时目录、重解析点和身份回声不得成为旁路。

## 3. 非目标与已知边界

- 不增加或修改公共 DTO、Port、Schema、Golden、Projection Registry、Error Registry 或 Decision Record。
- 不改变 PEP3-A 的隔离语义。公共 `IStagingArtifactStore.ListAsync` 没有结构化隔离结果；文件实现与内存替身均采取明确拒绝，不在私有实现中制造另一套公共语义。
- `FileEventStore` 使用单一第一阶段本地事件文件和跨进程锁；这不构成长期开销、容量或数据库选型承诺。
- 共享文件锁工具对永久性 `IOException` 的细分、无锁读期间的瞬态共享冲突等既有 P2 不在本卡扩大处理；它们不得被描述为已经解决。

## 4. 写集

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Storage/FileStagingArtifactStore.cs
  - pep-dotnet/src/QiVision.Pep.Storage/FilePublishOperationStore.cs
  - pep-dotnet/src/QiVision.Pep.Storage/FileIdempotencyStore.cs
  - pep-dotnet/src/QiVision.Pep.Storage/FileEventStore.cs
  - pep-dotnet/src/QiVision.Pep.Storage/FileReleaseRepository.cs
  - pep-dotnet/tests/QiVision.Pep.Storage.Conformance/Program.cs
  - docs/work-items/WI-PEP3-INFRASTRUCTURE-001.md
  - docs/work-items/WI-PEP3-START-CLOSURE-001.md
  - docs/work-items/README.md
  - docs/pep/README.md
read_only:
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/src/QiVision.Pep.Application/**
  - pep-dotnet/src/QiVision.Pep.Storage/**
  - pep-dotnet/contracts/**
  - pep-dotnet/fixtures/**
  - docs/pep/**
  - decisions/DR-PEP-005.md
protected:
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/src/QiVision.Pep.Application/**
  - pep-dotnet/contracts/**
  - pep-dotnet/fixtures/**
  - pep-dotnet/testing/**
  - decisions/**
  - QiVisionPlatform.sln
  - Directory.Build.props
```

## 5. 直接依赖

- `main@a1f04f9db0c6b15bb1f44d4c4f7c7bc047d9021f`；
- [DR-PEP-005](../../decisions/DR-PEP-005.md)；
- PEP3-A 已合入的 Staging、PublishOperation、Idempotency、Event、Candidate 与 Release Port；
- PEP-0～2 已冻结的状态机、身份投影、outbox 和恢复语义。

## 6. 验收标准

1. 五个文件适配器均通过真实重启复读或双实例竞争测试，且无进程内静态状态充当权威。
2. Staging 覆盖幂等写、同键冲突、篡改拒绝、稳定列举、隔离保留和重启行为。
3. PublishOperation 覆盖恰一创建/CAS 胜者、版本与 event sequence、durable outbox、ack 与重启恢复。
4. Idempotency 覆盖 operation-kind 分域、同/异 digest、完成结果不可改写与重启恢复。
5. Event 覆盖全局 event ID、每 operation 连续 sequence、精确重放、漂移拒绝和 cursor 读取。
6. Release 覆盖普通获取不抢占、显式过期接管、双 Host 恰一胜者、旧 fence 隔离、epoch 重启不回退、不可变 binding 与 Receipt 重建。
7. 整体 Release 构建 0 warning / 0 error，PEP-0～2 及 Storage 全套回归通过。
8. 差异不包含业务模块、公共契约、根 solution、Golden 或长期存储选型。

## 7. REQUIRED 验证命令

```powershell
dotnet build .\QiVisionPlatform.sln -c Release --no-restore
dotnet run --project .\pep-dotnet\tests\QiVision.Pep.Conformance\QiVision.Pep.Conformance.csproj -c Release --no-build
dotnet run --project .\pep-dotnet\tests\QiVision.Pep.Storage.Conformance\QiVision.Pep.Storage.Conformance.csproj -c Release --no-build
dotnet run --project .\pep-dotnet\tests\QiVision.Pep.Catalog.Conformance\QiVision.Pep.Catalog.Conformance.csproj -c Release --no-build
dotnet run --project .\pep-dotnet\tests\QiVision.Pep.Validator.Conformance\QiVision.Pep.Validator.Conformance.csproj -c Release --no-build
dotnet run --project .\pep-dotnet\tests\QiVision.Pep.Resolver.Conformance\QiVision.Pep.Resolver.Conformance.csproj -c Release --no-build
dotnet run --project .\pep-dotnet\tests\QiVision.Pep.Materializer.Conformance\QiVision.Pep.Materializer.Conformance.csproj -c Release --no-build
dotnet run --project .\pep-dotnet\tests\QiVision.Pep.Provenance.Conformance\QiVision.Pep.Provenance.Conformance.csproj -c Release --no-build
dotnet run --project .\pep-dotnet\tests\QiVision.Pep.Pep1.Integration\QiVision.Pep.Pep1.Integration.csproj -c Release --no-build
dotnet run --project .\pep-dotnet\tests\QiVision.Pep.Pep2.Integration\QiVision.Pep.Pep2.Integration.csproj -c Release --no-build
dotnet format .\QiVisionPlatform.sln --verify-no-changes --no-restore
```

## 8. Evidence

- Builder 实跑结果：Release 构建 `0 warnings / 0 errors`；九套测试 `112/112 PASS`，其中 Storage Conformance `14/14 PASS`。
- 本卡不伪造独立语义审查；Reviewer Verdict 在分支冻结后由未参与实现者给出。
- 本卡未创建 Evidence Manifest，因此治理中的相应证据封装可保持 `NOT_VERIFIED`；这不改变已真实执行的构建和测试结果，也不冒充 Reviewer PASS。

## 9. 停止条件

- 需要修改 PEP3-A 公共 Port、Schema、身份投影、Golden、Error Registry 或 Decision Record；
- 需要引入 F-PACKAGE/F-PUBLISH/F-PIPELINE/Build Executor 或第二套业务 API；
- 文件适配器无法在同一临界区保持 writer fence、binding 或 Operation+outbox 原子性；
- 独立 Reviewer 发现具有可复现失败路径的 P0/P1。

## 10. Done Checklist

- [x] 五个文件适配器完成；
- [x] Storage Conformance 新增六项实质场景并通过；
- [x] PEP-0～2 全量回归通过；
- [x] 冻结面和写集检查完成；
- [ ] 独立 Reviewer PASS；
- [ ] 合入本地 main；
- [ ] PEP3-C1/C3/C4 解锁（须本卡合入后另行启动）。
