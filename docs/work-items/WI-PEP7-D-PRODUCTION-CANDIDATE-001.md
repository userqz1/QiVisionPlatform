# WI-PEP7-D-PRODUCTION-CANDIDATE-001 — PEP 生产候选纵向验收

| 项目 | 内容 |
|---|---|
| 状态 | **HISTORICAL SELF-VERIFICATION · EXTERNAL REVIEW BLOCKED THIS BASELINE · SUPERSEDED BY WI-PEP7-PRO-REVIEW-CLOSURE-001** |
| 授权 | [DR-PEP-013](../../decisions/DR-PEP-013.md)、[DR-PEP-014](../../decisions/DR-PEP-014.md) |
| 基线 | `main@340b8c379a19b713e3defb13f4bd9cee331a28ae`（PEP7-C1 已本地合并） |
| 角色 | Codex Builder、Integrator 与自验证 Waiver；不得称为独立 Reviewer PASS |

## 1. 目标

只完成 PEP7-D，不新增生产语义：从精确 Git 提交导出不含 Git 元数据的源快照，经受控 Build Input/Profile、
固定 .NET Adapter、Build Provenance、2-of-2 acceptance targets 封套、显式发布、目标机本地 Trust Root、不可变安装，
直到 PEP、捕获源码、签名器和导出源全部不可用后，已安装 Reference Product 仍能离线启动。

正式入口：`tools/pep7-production-candidate/Invoke-Pep7ProductionCandidate.ps1`。

> 外部 ChatGPT Pro 随后对 `e0a3a1a…` 给出 8×P1 `BLOCK`。本卡的 `c7ff017e…`、`287/287` 与摘要文件
> 只保留为历史自验证事实，不再代表当前生产候选通过状态；关闭路径见
> [WI-PEP7-PRO-REVIEW-CLOSURE-001](./WI-PEP7-PRO-REVIEW-CLOSURE-001.md)。

## 2. 写集与保护面

```yaml
write_set:
  - QiVisionPlatform.sln
  - pep-dotnet/tests/QiVision.Pep.Pep7.Integration/**
  - tools/pep7-production-candidate/**
  - docs/work-items/WI-PEP7-D-PRODUCTION-CANDIDATE-001.md
  - docs/work-items/WI-PEP7-PRODUCTION-CANDIDATE-START-CLOSURE-001.md
  - docs/work-items/README.md
  - docs/pep/README.md
  - docs/evidence/pep7-d/**
read_only:
  - pep-dotnet/src/**
  - product-dotnet/**
  - pep-dotnet/contracts/**
  - decisions/**
protected:
  - decisions/**
  - pep-dotnet/src/**
  - product-dotnet/**
  - pep-dotnet/contracts/**
```

## 3. 必须验收

1. 清洁精确提交归档，清空输出，不复用旧构建；
2. 实际 Host 走受控构建、来源证明、正式 acceptance 封套、发布、导出、目标机安装与离线运行；
3. 输入/Profile 身份稳定且变化敏感；错误 key/role/threshold、过期、撤销、root generation、payload/封套篡改失败关闭；
4. 发布、安装、升级、回滚崩溃窗口由同一 Evidence Pack 内的正式 Conformance 证明；
5. C1 双 MSI 从隔离源码重新构建并执行 package-only 安装、修复、升级、显式回滚、卸载；
6. 根解决方案和全部正式测试程序通过，制品、日志和证明逐文件哈希进入 Evidence Pack。

## 4. 明确边界

acceptance ECDSA 与 Authenticode 自签只证明接口、摘要、签名和本地信任策略闭环，不冒充商业信任。
商业证书链、RFC 3161 时间戳、all-users、自动更新、服务、驱动和独立 clean VM 维持 `NOT_VERIFIED`；
当前等价隔离环境是精确 `git archive` 源树 + package-only MSI 生命周期。

## 5. Builder 自验证结果

正式验收输入为 `c7ff017e3000dfa56948691059dc701f49dd1b55`。入口从该提交生成只读源码归档，在短路径隔离目录中清洁构建；
不复用工作树 `bin/obj` 或旧发布输出。完整结果：

| 验收面 | 结果 |
|---|---|
| 根解决方案与正式测试 | Release 0 警告/0 错误；25 个程序、`287/287 PASS` |
| 自包含闭包 | `win-x64`，1054 个逐文件哈希制品 |
| 正式信任链路 | 固定 Adapter + Build Provenance + 2-of-2 acceptance targets + 目标机本地 Trust Root，通过 |
| PEP Authoring | 1.0.0/2.0.0 MSI；安装、离线启动、修复、升级、显式回滚、卸载，通过 |
| Product Lifecycle Kit | 1.0.0/2.0.0 MSI；安装、离线启动、修复、升级、显式回滚、卸载，通过 |
| Reference Product | PEP、源码、导出源与签名器均不可用后，已安装产品 `--probe` 返回 ready |
| 失败关闭 | payload/封套篡改、threshold、角色、过期、撤销、root generation 失配均零可见版本 |
| 验收残留 | 临时 acceptance 证书 0；Authoring/Lifecycle 当前用户安装登记均不存在 |

机器摘要见 [PEP7-D committed evidence](../evidence/pep7-d/production-candidate-evidence.json)。运行期大制品、MSI 和完整日志保留在
`out/pep7-d/`，不进入 Git；该目录的 `evidence-pack.json` 及其 22 个文件已逐项复算 SHA-256，无缺失或失配。

此结论是 [DR-PEP-014](../../decisions/DR-PEP-014.md) 授权的 Builder/Integrator 自验证，不是独立 Reviewer PASS。
