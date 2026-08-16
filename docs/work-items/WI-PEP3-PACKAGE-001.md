# WI-PEP3-PACKAGE-001 — PEP3-C3 F-PACKAGE 与 Mock Signer

| 项目 | 内容 |
|---|---|
| 状态 | **Builder 完成；待独立 Reviewer** |
| Builder | Codex（本卡唯一写者） |
| 基线 | `main@64470dd0f7821c6b552f220e77738ef5cecda639`；PEP3-A/B/C2 已合入本地 main |
| 批准依据 | [DR-PEP-005](../../decisions/DR-PEP-005.md) 的 `PEP3-PKG` |

## 1. 写集

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Package/**
  - pep-dotnet/tests/QiVision.Pep.Package.Conformance/**
  - docs/work-items/WI-PEP3-PACKAGE-001.md
read_only:
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/src/QiVision.Pep.Storage/**
  - pep-dotnet/testing/QiVision.Pep.Testing/**
  - pep-dotnet/contracts/payload-manifest/**
  - pep-dotnet/contracts/distribution-manifest/**
  - decisions/DR-PEP-005.md
  - docs/pep/**
protected:
  - QiVisionPlatform.sln
  - pep-dotnet/contracts/**
  - pep-dotnet/fixtures/**
  - docs/pep/examples/**
  - decisions/**
```

## 2. 交付边界

本卡从调用方显式选择的受管 staging 路径读取并复算真实字节，生成正式 `pep.payload-manifest/v1` 与 `pep.distribution-manifest/v1`，调用 PEP-0 冻结投影产生 payload digest、`distribution_id`、unsigned Manifest digest 与 `candidate_id`，再输出可交给 `ICandidateStore.SealAsync` 的 Candidate 与确定性 Distribution bytes。

调用方只能选择已存在的规范路径并提供 payload type；media type、SHA-256 与 size 均来自 staging 的真实 `BuildOutputRef/bytes`。`logs/`、`.forge/`、`internal/` 以及 Manifest 自身路径禁止进入包。Windows target 的大小写折叠冲突必须拒绝。

物理 Distribution bytes 使用第一阶段内部 canonical JSON envelope，把两份正式 Manifest 与逐路径 payload bytes 绑定为单一不可变字节对象。该 envelope 不是长期 Recording/Archive/Installer 格式，不登记为新的平台 Projection；`PackagedDistributionCodec.ReadVerified` 是 C4 可消费的模块产物读取面，写入入口保持模块内部。

本卡不调用 CandidateStore、不发布、不依赖 F-PUBLISH/F-PIPELINE，不选择真实签名算法、密钥或证书。

## 3. 身份与签名不变量

1. Payload Manifest 与 Distribution Manifest 的 payload 集合及 target 必须完全一致；target 不能依赖 payload digest 间接推断；
2. 任一 payload 字节变化必须依次改变 payload digest、`distribution_id`、unsigned Manifest digest 与 `candidate_id`；
3. Distribution Manifest 精确包含 v1 Schema 的 21 个字段，未知/敏感字段拒绝；
4. Mock Signer 只对不含 `signature` 的 canonical Manifest 精确字节做 SHA-256 型测试签名；固定 `mock-sha256/v1` / `mock.pep3`，始终 `IsTrusted=false`、`IsProduction=false`；
5. Reader 不只检查签名形状，还验证签名等于 unsigned Manifest 精确字节摘要；即使攻击者同步重绑 candidate_id，伪签名仍拒绝；
6. Candidate 同时绑定 Distribution、Build Record、unsigned Manifest digest、payload digest 与 sealed UTC；F-PACKAGE 只构造待封存快照，不自行写 Store；
7. Manifest 和内部 envelope 全部 canonical；输入集合顺序不得改变输出字节。

## 4. Error Registry additive 提案

本卡未修改冻结 Registry。PEP3-D 若映射公共错误，应按 additive 流程登记：

| Code | Category | Owner | Retryability |
|---|---|---|---|
| `PEP.PACKAGE.INVALID_REQUEST` | validation | F-PACKAGE | never |
| `PEP.PACKAGE.MISSING_PAYLOAD` | not_found | F-PACKAGE | after_external_change |
| `PEP.PACKAGE.PAYLOAD_CONFLICT` | conflict | F-PACKAGE | never |
| `PEP.PACKAGE.SENSITIVE_PATH` | integrity | F-PACKAGE | never |
| `PEP.PACKAGE.SIGNER_REJECTED` | integrity | F-PACKAGE | after_external_change |
| `PEP.PACKAGE.INTEGRITY_FAILURE` | integrity | F-PACKAGE | new_operation |

## 5. Builder 验证

- F-PACKAGE Release：0 warning / 0 error；
- Package Conformance：11/11 PASS；
- 全仓既有回归与本卡合计：132/132 PASS（PEP-0 51、Storage 14、Catalog 10、Validator 7、Resolver 8、Materializer 9、Provenance 8、PEP-1 3、PEP-2 2、F-CONFORMANCE 9、F-PACKAGE 11）；
- 覆盖真实 staging、全身份传导、路径碰撞/内部路径、缺失/摘要失败、精确 Mock 签名、假可信 Signer、payload 字节篡改、伪签名+重绑 candidate、双 Manifest target 分叉、未知敏感字段与集合顺序确定性；
- 根 solution、公共 DTO/Port、Schema/向量、Golden、Error Registry 与其他业务模块零修改；
- 本卡不自宣 Reviewer PASS，也不解锁 PEP3-D/E 或 PEP-4。
