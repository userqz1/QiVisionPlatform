# WI-PEP7-B1-TRUST-VERIFIER-001 — 目标机信任裁决与验收签名边界

| 项目 | 内容 |
|---|---|
| 状态 | **IMPLEMENTED · HUMAN-APPROVED ROLE WAIVER · BUILDER SELF-VERIFIED** |
| 授权 | [DR-PEP-013](../../decisions/DR-PEP-013.md) + [DR-PEP-014](../../decisions/DR-PEP-014.md) |
| 输入基线 | `main@e0a956b798762a9b43da1748cee2c3b932e06487`；PEP7-A=`b31fa004295c46cfc2689b1ee4ac164dd5fa4160` |
| Builder / Integrator / self-verifier | Codex（经 Human Waiver；不得称为独立 Reviewer PASS） |

## 1. 目标

实现目标机本地 Trust Root、阈值验签、过期/撤销/代际回退拒绝和旧/新 Root 双向授权更新；增加不持有
私钥的 acceptance Signature Envelope 组装边界；让 Product Lifecycle 在版本目录公开、激活、回滚与离线启动前
统一执行信任验证。既有 Mock Manifest 字节继续只表示 `internal-pilot` 身份兼容，不构成正式信任。

## 2. 写集

```yaml
write_set:
  - docs/work-items/WI-PEP7-B1-TRUST-VERIFIER-001.md
  - docs/work-items/README.md
  - docs/pep/README.md
  - pep-dotnet/src/QiVision.Pep.Deployment/**
  - pep-dotnet/src/QiVision.Pep.Application/ForgeHost.cs
  - pep-dotnet/src/QiVision.Pep.Application/ForgeHostOptions.cs
  - product-dotnet/lifecycle/src/QiVision.ProductLifecycle.Core/**
  - pep-dotnet/tests/QiVision.ProductLifecycle.Conformance/**
read_only:
  - decisions/DR-PEP-013.md
  - decisions/DR-PEP-014.md
  - pep-dotnet/contracts/qivision-signature-envelope/v1/**
  - pep-dotnet/contracts/qivision-trust-root/v1/**
  - pep-dotnet/contracts/qivision-trust-update/v1/**
  - pep-dotnet/contracts/qivision-verification-report/v1/**
protected:
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/**
  - docs/pep/examples/**
  - Camera Viewer 与其他子产品代码
```

## 3. 必须保持的边界

1. acceptance Provider 只组合一个或多个 `ISigner` 的签名结果，不持有、导出或落盘私钥；测试密钥只在进程内。
2. `signature-envelope.json` 签的是规范 Distribution Manifest 精确字节；旧 Mock 字段不参与信任裁决。
3. 有本地 Trust Root 的 Lifecycle root 属正式验证域：缺封套、错误角色、阈值不足、过期、撤销、代际不符、
   payload/Manifest/封套篡改均拒绝，且版本目录不得公开、活动指针不得变化。
4. Trust Root generation 只允许 `n -> n+1`；更新投影必须同时满足旧 Root 与新 Root 的 `root` 角色阈值。
5. Product Lifecycle 继续零 PEP 程序集依赖；Trust Root 只含公钥与策略，Distribution、日志、Record、CLI
   和仓库均不得出现私钥。
6. Authenticode 在 B1 报告为 `not_applicable`；适用的 PE/安装包验证留给 PEP7-C1，不能冒充已完成。

## 4. Conformance

- acceptance 阈值签名通过并可安装、激活、回滚、重启后离线复验；
- 单签、错误角色、未知 key、过期 Root、撤销 key、Root generation 回退全部失败关闭；
- payload、Manifest 与 Signature Envelope 任一字节变化失败关闭；
- Trust Update 必须由旧/新 Root 双阈值授权，generation 跳跃和回退零写入；
- 正式 root 拒绝无封套的 Pilot export；Legacy root 仍能读取旧 Pilot export；
- 失败安装不产生可见 version，既有活动指针保持不变；
- 根解决方案、Product Lifecycle、PEP 回归全绿，且产品侧程序集仍零 PEP 引用。

## 5. 不批准

商业/production CA、私钥落盘、HSM/证书服务选型、在线撤销、可信时间戳、Authenticode 完成声明、自动更新、
License、C-PLUGIN、Camera Viewer 或其他正式子产品。本卡 self-verification 不得写成独立 Reviewer PASS。

## 6. 实施与自验证结果

- `AcceptanceSignatureEnvelopeProvider` 只消费注入的 `ISigner`，按 key identity 稳定排序并生成
  `qivision.signature-envelope/v1`；它不持有 key、不决定 trust，也不把私钥写入 Distribution；
- `FileDistributionExporter` 在 acceptance provider 被显式配置时原子输出 `signature-envelope.json`；未配置时旧
  internal-pilot export 字节和行为保持兼容；`ForgeHostOptions` 只增加可选 provider 注入点；
- Product Lifecycle 新增零 PEP 依赖的 `LocalArtifactTrustPolicyVerifier`：目标机 Root、root/targets 角色阈值、
  ECDSA P-256/RSA PKCS#1 SHA-256 公钥验证、过期/撤销/代际/投影摘要检查、旧/新 Root 双阈值更新、跨进程
  更新 fence、规范 Verification Report；
- Lifecycle root 一旦存在 Trust Root 即进入正式模式：无封套的 Pilot export、封套错误或 Trust Root 失配在
  创建 install operation 和公开 version 之前拒绝；安装后每次 verify/activate/rollback/launch 仍走同一验证器；
- Product Lifecycle Conformance 从 `16/16` 增至 `20/20`，新增四个场景覆盖 2-of-2、错误角色/单签、过期、
  撤销、封套篡改、代际回退、并发 Root 更新恰一赢家、重启与离线验证、acceptance provider 确定性和零私钥；
- 根解决方案 Release 构建 `0 warning / 0 error`；23 个正式测试程序全部退出 0，基于 PEP7-A 的
  `272` 加本卡四个场景为 `276/276 PASS`；改动项目 `dotnet format --verify-no-changes` 全通过；UTF-8、
  Markdown 本地链接和 diff whitespace 检查通过；
- Authenticode 仍在报告中诚实标为 `not_applicable`，商业 CA/HSM、在线撤销与可信时间戳均未实现或宣称；
  未推送远程。

以上是 Human-approved role waiver 下的 Builder self-verification，不是独立 Reviewer PASS。
