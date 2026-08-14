# WI-PEP2-INTEGRATION-001 — PEP2-E 真实文件存储纵向集成

| 项目 | 内容 |
|---|---|
| 状态 | 独立 Reviewer PASS；已合入本地 `main@60f15d8`，PEP-3 未解锁 |
| 批准依据 | `DR-PEP-003` §4 PEP2-E、§4a |
| Builder | Codex（本卡唯一写者） |
| 基线 | 本地 `main@09c2e3b`（PEP2-B/C/D 已独立审查 PASS 并合并） |

## 1. 写集与边界

```yaml
write_set:
  - pep-dotnet/tests/QiVision.Pep.Pep2.Integration/**
  - docs/work-items/WI-PEP2-INTEGRATION-001.md
  - QiVisionPlatform.sln
read_only:
  - pep-dotnet/src/**
  - pep-dotnet/contracts/**
  - docs/pep/examples/**
protected:
  - decisions/**
  - contracts/**
  - pep-dotnet/src/**
  - pep-dotnet/contracts/**
```

本卡只有测试装置，直接驱动已批准模块和 Port。它不得形成生产 Coordinator、第二套 Forge API、缩水 F-PIPELINE、Mock Build Executor、F-PACKAGE 或 F-PUBLISH。

## 2. 验收场景

1. `approved_plan_materializes_and_finalizes_across_restart`：冻结 Plan 经 FilePlanBlobStore 持久化，F-MATERIALIZER 生成封闭五件组合物，Candidate 与 Build Record 通过文件 Store 封存/定稿，Operation 与终态 outbox 同一 CAS 提交；重新创建四个 Store 后全部身份、状态和哈希仍一致。
2. `attested_takeover_finalizes_process_lost_across_restart`：Build 阶段 owner 超期后普通 acquire 仍失败；只有携带精确执行器退出证明的显式 takeover 可获得新 epoch，旧 fence 零写入，新 owner 以 Golden `process_lost` Record 与终态 outbox 收口；重启后 Plan、Record、Operation 可恢复。

## 3. 有意不验证的范围

- F-PACKAGE 未获批准，因此 Materializer 的真实输出摘要不被伪装成已签名 Payload Manifest；本卡只要求五件输出路径与批准 Golden 一致。
- 正式 Operation 编排属于 PEP-3；场景中的调用顺序只存在于测试程序，不能被生产代码引用。
- Workbench、CLI、真实构建节点、签名、发布与 License 服务均不在本卡。

## 4. 完成条件

- PEP2-E 两项场景全部通过；
- PEP-0、PEP-1、PEP2-B/C/D 回归全部通过；
- Release 构建 0 warning / 0 error；
- 独立 Reviewer 无 P0/P1 Finding。
