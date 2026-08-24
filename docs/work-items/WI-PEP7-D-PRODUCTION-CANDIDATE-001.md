# WI-PEP7-D-PRODUCTION-CANDIDATE-001 — PEP 生产候选纵向验收

| 项目 | 内容 |
|---|---|
| 状态 | **IMPLEMENTING · BUILDER SELF-VERIFICATION PENDING** |
| 授权 | [DR-PEP-013](../../decisions/DR-PEP-013.md)、[DR-PEP-014](../../decisions/DR-PEP-014.md) |
| 基线 | `main@340b8c379a19b713e3defb13f4bd9cee331a28ae`（PEP7-C1 已本地合并） |
| 角色 | Codex Builder、Integrator 与自验证 Waiver；不得称为独立 Reviewer PASS |

## 1. 目标

只完成 PEP7-D，不新增生产语义：从精确 Git 提交导出不含 Git 元数据的源快照，经受控 Build Input/Profile、
固定 .NET Adapter、Build Provenance、2-of-2 acceptance targets 封套、显式发布、目标机本地 Trust Root、不可变安装，
直到 PEP、捕获源码、签名器和导出源全部不可用后，已安装 Reference Product 仍能离线启动。

正式入口：`tools/pep7-production-candidate/Invoke-Pep7ProductionCandidate.ps1`。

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

