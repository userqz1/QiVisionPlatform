# WI-PEP7-A-TRUST-BUILD-CONTRACT-001 — 信任与构建来源公共契约

| 项目 | 内容 |
|---|---|
| 状态 | **IMPLEMENTED · BUILDER SELF-VERIFIED · WAITING INDEPENDENT REVIEW** |
| 授权 | [DR-PEP-013](../../decisions/DR-PEP-013.md)；仅 PEP7-A 单一 Contract Editor |
| 输入基线 | `main@0055d9a8ba623c453785900dc7d76b00f61ad5f1` |
| Builder | Codex |
| Reviewer | 待独立指派；本卡自验证不得称为 Reviewer PASS |

## 1. 目标

落地 `qivision.signature-envelope/v1`、`qivision.trust-root/v1`、
`qivision.trust-update/v1`、`qivision.verification-report/v1`、
`qivision.build-provenance/v1` 五类封闭机器契约及其正负向向量和 Golden；把 `ISigner`
收窄为只产生签名，把最终信任裁决交给目标机本地 `ITrustPolicyVerifier`；保持既有
Manifest v1 Mock 字节与身份 Golden 不变；为 PEP7-B2 登记唯一的构建端口迁移方案。

本卡不实现 Trust verifier、真实签名 Provider、真实构建 Adapter、安装器或商业密钥。

## 2. 写集

```yaml
write_set:
  - docs/work-items/WI-PEP7-A-TRUST-BUILD-CONTRACT-001.md
  - docs/work-items/README.md
  - docs/pep/README.md
  - pep-dotnet/contracts/qivision-signature-envelope/v1/**
  - pep-dotnet/contracts/qivision-trust-root/v1/**
  - pep-dotnet/contracts/qivision-trust-update/v1/**
  - pep-dotnet/contracts/qivision-verification-report/v1/**
  - pep-dotnet/contracts/qivision-build-provenance/v1/**
  - pep-dotnet/src/QiVision.Pep.Contracts/Application/Operations.cs
  - pep-dotnet/src/QiVision.Pep.Contracts/Application/TrustOperations.cs
  - pep-dotnet/src/QiVision.Pep.Contracts/Ports/ExecutionPorts.cs
  - pep-dotnet/src/QiVision.Pep.Package/MockSha256Signer.cs
  - pep-dotnet/src/QiVision.Pep.Package/DistributionPackager.cs
  - pep-dotnet/tests/QiVision.Pep.Package.Conformance/Program.cs
  - pep-dotnet/tests/QiVision.Pep.Conformance/Program.cs
read_only:
  - decisions/DR-PEP-013.md
  - pep-dotnet/contracts/product-definition/**
  - pep-dotnet/contracts/plan-core/**
  - pep-dotnet/contracts/payload-manifest/**
  - pep-dotnet/contracts/distribution-manifest/**
  - docs/pep/examples/**
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/**
protected:
  - product-dotnet/**
  - pep-dotnet/src/QiVision.Pep.Application/**
  - pep-dotnet/src/QiVision.Pep.Host/**
  - pep-dotnet/src/QiVision.ProductLifecycle/**
  - QiVisionPlatform.sln
```

## 3. 公共语义

1. `SignatureResult` 只携算法、signer identity、签名字节和被签输入摘要，不含
   `trusted`、`production` 或等价裁决。
2. `ISigner` 只签名并描述自身身份，不负责验证或信任裁决。
3. `ITrustPolicyVerifier` 持有目标机本地 trust state；调用方只提交精确被签投影字节、
   signature envelope 或 trust update，不得从调用方注入“当前 root”。
4. 验证结果必须以 `qivision.verification-report/v1` 规范字节返回；密码学有效、角色授权、
   策略信任、时间状态和 Authenticode 状态分别表达。
5. 旧 `mock-sha256/v1` 只保留 `internal-pilot` 兼容路径；它的 Manifest、Candidate 和既有
   Golden 不得变化，也不得因去掉两个布尔字段升级成 production。

## 4. PEP7-B2 构建端口迁移方案（本卡只登记）

1. 既有 `IBuildExecutor` 继续拥有启动、取消、退出确认和结果读取的恢复生命周期，不创建第二套
   Coordinator 或执行状态机。
2. B2 必须先以 additive 契约卡落地 `qivision.build-input/v1`、
   `qivision.build-profile/v1` 和 `qivision.build-execution-request/v2`，再实现固定
   `IBuildToolAdapter`。
3. Definition、CLI、Workbench 和 request 只能携精确 input/profile/plan/target ID 与摘要；
   不得携 executable、shell、任意参数、宿主绝对路径、继承环境或秘密。
4. Host 配置把已批准 profile 映射到固定 Adapter；Adapter 产生本卡冻结的
   `qivision.build-provenance/v1`，且输出只经 `IStagingArtifactStore` 进入 Package。
5. 私钥、签名服务凭据和构建秘密不得进入 Build request、provenance、stdout/stderr、Record
   或 Distribution。

## 5. 验收

- 五份 Schema 为 JSON Schema 2020-12，全部对象 `additionalProperties:false`；
- 每份至少一份有效向量和覆盖主要风险的无效向量；
- 每份有效向量的规范 JCS 字节和 SHA-256 Golden 固定且可复算；
- trust root generation/threshold、双 root 更新授权、验证报告交叉状态、provenance 禁止任意命令
  均由可执行 Conformance 覆盖；
- 反射证明 `ISigner`/`SignatureResult` 不包含信任裁决；
- Package Conformance 与全回归通过，既有身份 Golden 逐字节稳定；
- 写集审计通过，未实现 PEP7-B1/B2/C0 生产代码，未推送远程。

## 6. 停止条件

出现私钥/秘密字节、Signer 自报信任、调用方注入 trust root、隐式 root 升级、root generation
回退、旧 Mock 身份变化、或为构建器开放任意命令/路径/环境时立即停止并升级审查。

## 7. 实施与验证记录

- 五类机器契约已落地：5 份 Schema、6 份有效向量、13 份风险负向量、5 份规范字节 Golden；
- `ISigner` 已收窄为 `SignAsync` + `DescribeIdentityAsync`，`SignatureResult` 不再携带
  `trusted/production`，新增目标机本地 `ITrustPolicyVerifier`；
- 旧 `mock-sha256/v1` 的算法、key ID、签名字节和 Manifest 写法保持不变；Mock 验证只留在
  internal-pilot Package 兼容路径；
- PEP7 Contract Conformance `58/58 PASS`，其中新增三组门覆盖 Schema/向量、Golden、Signer/Verifier
  权限分离；Package Conformance `11/11 PASS`；
- 根解决方案 Release 构建 `0 warning / 0 error`；23 个测试程序合计 `272/272 PASS`；
- `QiVisionPlatform.sln`、身份投影实现、旧 Schema/Golden、Host、Application、Lifecycle 和
  Product 代码均未修改；未实现 PEP7-B1/B2/C0，未推送远程。

以上是 Builder 自验证，不是独立 Reviewer PASS，也不解锁 PEP7-B1/B2/C0。
