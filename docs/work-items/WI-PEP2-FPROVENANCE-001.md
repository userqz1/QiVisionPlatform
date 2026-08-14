# WI-PEP2-FPROVENANCE-001 — F-PROVENANCE

| 项目 | 内容 |
|---|---|
| 状态 | READY FOR INDEPENDENT REVIEW |
| 授权 | [DR-PEP-003](../../decisions/DR-PEP-003.md) `PEP2-PROV` |
| Builder | Codex（唯一写者） |
| 基线 | `main@3c5ba4d7622bf0099965913040419274c2a156cf` |

## 写集与边界

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Provenance/**
  - pep-dotnet/tests/QiVision.Pep.Provenance.Conformance/**
  - docs/work-items/WI-PEP2-FPROVENANCE-001.md
protected:
  - QiVisionPlatform.sln
  - public DTO/Port、Identity、Schema/向量/Golden/Registry
  - 其余 F-* 模块、Runtime、Studio
```

模块只持有 `IRecordStore`：创建草稿、按 JSON Pointer append-once 事实，并由调用方分别调用 succeeded/failed/canceled 定稿命令。定稿前验证全部累积事实进入最终 Record、显式 outcome、`record_state=finalized`、`pep.build-record/v1`、`record_hash` 与终态必需事实。成功命令额外验证调用方提供的 `CandidateSnapshot` 为 sealed、绑定同一 Build Record，且 Candidate/Distribution/Manifest 摘要、引用、封存时间与 package/output 事实一致。

F-PROVENANCE 不读取 CandidateStore/BuildExecutor，不判断 owner lease 或执行器状态，不隔离 Candidate，不推进 Operation，也不推断 outcome。process_lost 只验证调用方已经提供 `executor_absence_confirmed=true` 与 quarantine 事实。

## 冻结面与已知限制

- Error Registry 无新增提案；模块内失败使用 `ProvenanceFailure`，不修改公共错误面。
- `IRecordStore.GetAsync` 的 draft 投影不暴露其内部 `operation_id/request_digest`。因此在“Store 已创建草稿、模块初始化事实尚未写入”的窗口，`CreateDraftAsync` 无法证明重放者身份，必须安全拒绝而不能接管；显式恢复调用仍可追加终态事实并定稿该孤儿草稿。此限制不要求本卡修改 Port，Conformance 已覆盖“不被抢占且可收口”。

## 验收证据

- F-PROVENANCE Release 构建：0 warning / 0 error。
- 模块 Conformance：8/8 PASS；四终态 Golden 哈希分别保持 `6972cb…b709`、`7d25be…b195`、`5ca853…e184`、`fdb0fb…b01e`。
- PEP-0：40/40 PASS；F-CATALOG 10/10、F-VALIDATOR 7/7、F-RESOLVER 8/8、PEP-1 集成 3/3 PASS。

独立 Reviewer 尚未给出 Verdict；本记录不声称 PASS、合并或推送授权。
