# WI-PEP2-FSTORES-001 — 文件型 Store 与 Owner Lease 安全接管

| 项目 | 内容 |
|---|---|
| 状态 | Builder 完成；待独立语义审查 |
| 批准依据 | [DR-PEP-003](../../decisions/DR-PEP-003.md) PEP2-STORE + [DR-PEP-004](../../decisions/DR-PEP-004.md) |
| 基线 | `main@26115f0` |
| Builder | Codex（单一 Contract Editor / Store Builder） |

## 1. 目标与边界

实现文件型 `PlanBlobStore / RecordStore / CandidateStore / OperationStore`，并把 DR-PEP-004 的 owner observation、显式 attested takeover、epoch 与 owner fence 落到公共 Port、内存替身、文件实现和同一组可执行语义测试。

不实现 F-PIPELINE、BuildExecutor、自动超时抢占、具体租约时长产品值、数据库或远程制品库；测试只直接驱动 Port，不形成第二套 Forge API。

## 2. 写集

```yaml
write_set:
  - QiVisionPlatform.sln
  - pep-dotnet/src/QiVision.Pep.Contracts/Application/Operations.cs
  - pep-dotnet/src/QiVision.Pep.Contracts/Ports/OperationPorts.cs
  - pep-dotnet/testing/QiVision.Pep.Testing/InMemoryOperationStore.cs
  - pep-dotnet/tests/QiVision.Pep.Conformance/Program.cs
  - pep-dotnet/src/QiVision.Pep.Storage/**
  - pep-dotnet/tests/QiVision.Pep.Storage.Conformance/**
  - docs/pep/QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md
  - docs/work-items/WI-PEP2-FSTORES-001.md
read_only:
  - decisions/DR-PEP-003.md
  - decisions/DR-PEP-004.md
  - docs/pep/QiVision_Forge_引擎模块与接口_v0.1.md
protected:
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/**
  - pep-dotnet/contracts/**
  - pep-dotnet/fixtures/**
  - docs/pep/examples/**
  - decisions/**
```

## 3. 必须证明的语义

1. Plan Blob 按规范摘要不可变，重启后可读可验；
2. Record fact append-once、finalize-once，重启不丢失；
3. Candidate 只有完整 seal 后可见，quarantine 不可逆且重启保持；
4. Operation CAS 与 outbox 同一原子文件替换，未确认 outbox 可重放；
5. 普通 acquire 不抢占 expired owner；takeover 必须有匹配 epoch/version/stage 的 RecoveryAttestation；
6. Build 及之后拒绝 `PreBuildNoExecutor`；只接受携带精确执行身份与证据引用的 confirmed-exited attestation；
7. 双 Host 对同一 expired epoch 竞争恰一成功；接管后旧 fence 的 renew/release/CAS 失败且零写入；
8. 文件 Store 关闭重开后 owner observation、epoch、outbox 与接管语义保持。

## 4. 必需验证

- 整解决方案 Release build：REQUIRED；
- PEP-0 Conformance（含 DR-PEP-004 内存语义）：REQUIRED；
- Storage Conformance（真实文件目录与重启）：REQUIRED；
- PEP-1 Catalog / Validator / Resolver / Integration 回归：REQUIRED；
- 写集与冻结面核验：REQUIRED。

## 5. 完成条件

- [x] Release 0 warning / 0 error
- [x] 所有必需 Conformance 通过
- [ ] 独立 Reviewer 无 P0/P1
- [x] 未修改 Identity、Golden、Schema 与既有 Error Registry 条目
