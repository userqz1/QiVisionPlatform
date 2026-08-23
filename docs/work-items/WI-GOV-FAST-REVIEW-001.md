# WI-GOV-FAST-REVIEW-001 — 差异分级快速审查

| 项目 | 内容 |
|---|---|
| 状态 | **IMPLEMENTED · 待审核/合并** |
| 目标 | 继承精确已审基线，只审新增风险，停止对未变化文件和非阻塞表现问题的重复审核 |
| write_set | `AGENTS.md`、`docs/architecture/QiVision_AI协作开发与审查规范_v0.1.md`、`tools/governance/Test-ReviewFastPath.ps1`、本文件、`docs/work-items/README.md` |
| protected | `decisions/**`、`contracts/**`、`pep-dotnet/**`、身份/Schema/Golden、既有 Decision Record 与产品架构语义 |

## 1. 交付语义

- `F0` 自动复核：仅机械证据与生成物；
- `F1` 有限差异复审：精确已审基线上的 Finding 修复、局部实现或有守恒证据的表达迁移；
- `F2` 模块完整审查：新模块、未审生产行为或跨私有模块协作；
- `F3` 契约/系统审查：公共面、身份、状态、并发、恢复、持久化、签名、安全、发布、跨平台、Decision 与阶段解锁；
- byte-identical merge 只核合并身份、父提交、保护面和回归；
- P2/格式/截图/报告包装不触发重复修复—复审循环。

## 2. 安全边界

快速模式不降低 P0/P1 标准，不自动产生 Reviewer PASS，也不替代 Human Approval。路径分类器只给出保守的最低建议等级；实际语义只能升级、不能降低等级。

## 3. 验收

1. 脚本对无差异返回 `NO_CHANGE`；
2. 纯 evidence 差异返回 `F0`；
3. 已审基线上的 Finding-only 私有实现修复返回 `F1`；
4. 普通生产源码变化返回 `F2`；
5. Decision、契约、Schema、公共 API、身份、状态或发布相关路径返回 `F3`；
6. 输入 commit 不存在时失败关闭；
7. PowerShell 5.1 与当前 PowerShell 均可解析执行；
8. 文档链接、UTF-8 与 Git diff 检查通过。

## 4. 写集（机器可读）

```yaml
write_set:
  - AGENTS.md
  - docs/architecture/QiVision_AI协作开发与审查规范_v0.1.md
  - docs/work-items/WI-GOV-FAST-REVIEW-001.md
  - docs/work-items/README.md
  - tools/governance/Test-ReviewFastPath.ps1
read_only:
  - docs/pep/**
  - docs/modules/**
  - tools/governance/Invoke-QiVisionGovernanceCheck.ps1
  - tools/governance/QiVision.Governance.psm1
protected:
  - decisions/**
  - contracts/**
  - pep-dotnet/**
```

## 5. 非范围

- 不改变任何产品、模块、接口或批准语义；
- 不取消独立 Reviewer 要求；角色合并只能由人类逐项批准；
- 不减少 Work Item 的敏感回归、契约 Conformance 或崩溃/并发验证；
- 不自动合并或推送。

## 6. 验证结果

- `NO_CHANGE`：`main@d08e9a0` 对自身返回无差异；
- `F0`：`e8e22cb^..e8e22cb` 的四个 evidence 文件被识别为自动复核；
- `F1`：`65a0cab..acfa238` 携 `RV-PEP4A-P1-01` 和已审基线声明时，被识别为有限差异复审；
- `F1` 文档守恒：`fdb446a..4e738aa` 携无语义变化声明时，被识别为有限复审；
- `F2`：`05b0e76^..05b0e76` 的新 F-MATERIALIZER 模块被识别为模块完整审查；
- `F3`：`65a0cab^..65a0cab` 的 Application Schema/公共 API 变化被识别为契约/系统审查；
- `3e0eada^..3e0eada` 因 additive Error Registry 变化保守升级 F3，证明 Finding-only 或模块名称不能绕过公共面触发器；
- 不存在的 `deadbeef` 基线以非零退出失败关闭；
- 当前 PowerShell 与 Windows PowerShell 5.1 均实跑成功。
