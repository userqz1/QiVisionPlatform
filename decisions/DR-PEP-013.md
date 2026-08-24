# DR-PEP-013 — PEP-7 生产工程候选边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-013` |
| Status | **DRAFT · NOT APPROVED** |
| Candidate input | `<由候选提交的完整 commit SHA 填入；不得预填>` |
| Effective baseline | `main@4e89618e63893a5816d01cc2f6d8f46b1c5b9f68` |
| Human Approver / role | `<未批准>` |
| Decided at | `<未批准>` |
| Relation | additive 扩展 DR-PEP-001/005/010～012；既有 Mock/Pilot profile 保持兼容，其余决定不变 |

## 1. 候选结果

| # | 候选 | Outcome |
|---|---|---|
| 1 | 信任由目标机 policy verifier 裁决；Signer 不得自报 trusted/production | **CANDIDATE** |
| 2 | 版本化 Signature Envelope、Trust Root/Update、Verification Report 与 Build Provenance | **CANDIDATE** |
| 3 | 私钥只经 OS Store/HSM/托管 Provider 边界使用；仓库、Definition、日志和包内零私钥 | **CANDIDATE** |
| 4 | 受控 Build Profile + 不可变 Build Input + 固定 Adapter；禁止任意命令、路径、环境与默认联网 | **CANDIDATE** |
| 5 | PEP Authoring/Lifecycle Kit self-contained Windows x64 交付；安装技术先比较再选 | **CANDIDATE** |
| 6 | Manifest trust、Windows Authenticode 与安装包信任为独立适用门 | **CANDIDATE** |
| 7 | PEP7-A→B1/B2/C0→C1→D 的解锁顺序、Conformance、Evidence Pack 与停止条件 | **CANDIDATE** |

完整范围、术语、成熟机制参照、波次和不批准项以
[WI-PEP7-PRODUCTION-CANDIDATE-START-CLOSURE-001](../docs/work-items/WI-PEP7-PRODUCTION-CANDIDATE-START-CLOSURE-001.md)为准。

## 2. 候选批准效果

若本记录获 Human Approval，只立即解锁 **PEP7-A 单一 Contract Editor**。B1/B2/C0 必须等待 A 的机器契约、
Golden、迁移影响与 Conformance 完成；C1 还必须等待安装技术 ADR；D 只能集成已批准实现。

Builder/Integrator/Reviewer 角色若合并，必须由 Human Architecture Owner 对 PEP-7 另发精确 Waiver。
PEP-5/6 的旧 Waiver 不得沿用，也不得把 Builder self-verification 称为独立 Reviewer PASS。

## 3. 不批准

本记录不批准正式 License、C-PLUGIN、远程 Forge/云构建、自动更新、系统服务、驱动、Linux/ARM64、长期
数据库/制品库、正式业务子产品或商业发布。Acceptance root、自签名证书与 Reference Product 只能证明候选机制，
不能标记 commercial。没有可执行符合性证据时不得宣称 TUF/Sigstore/SLSA Level/MSIX Certification 兼容。

## 4. 依据与代价

选择“Verifier 决定信任、Signer 只签名”是为了消除当前 `IsTrusted/IsProduction` 由签名方自报的错误信任边界。
选择固定 Build Adapter 而非任意脚本，是为了保留可恢复进程所有权、构建可复现性与秘密隔离。选择先比较安装
技术，是因为 PEP Authoring、CLI 与未来工业现场的部署需求不同，不能只因某工具易用就冻结长期安装边界。

代价是 PEP-7 不会在一张卡里直接变成商业发布：生产 CA/HSM/Artifact Signing 账户、可信时间/时间戳服务、
企业设备信任下发与安装技术选择仍需外部条件。候选必须把这些条件写成验收输入，而不是用测试证书掩盖。

## 5. Human Approval

当前为空。只有 Human Architecture Owner 对候选完整 commit 发出明确批准后，才能把本记录改为 `APPROVED`。

建议批准语句（仅供人类选择，不构成批准）：

```text
我批准 DR-PEP-013：PEP-7 生产工程候选边界，批准输入为 commit <FULL_SHA>；批准范围、实施波次、
Conformance、安全边界与不批准项以 WI-PEP7-PRODUCTION-CANDIDATE-START-CLOSURE-001 和
DR-PEP-013 候选为准。本次只立即解锁 PEP7-A 单一 Contract Editor。
批准人 zqfly，角色 QiVision Architecture Owner。
```

