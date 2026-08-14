# WI-PEP-AUTHORITY-MIGRATION-001 — PEP 权威文档迁移

| 项目 | 内容 |
|---|---|
| 状态 | COMPLETED |
| 授权 | [DR-PEP-001](../../decisions/DR-PEP-001.md) |
| 批准输入 | `f059c78edc33604cb0f0a3ccb075f32f336f3170`；语义快照 `9987503473553976175a058e436a2b2b71c9d1d0` |
| 目标 | 一次性把已批准 PEP 候选转为权威入口，不改变 Platform Core 契约与技术语义 |

## 写入范围

```yaml
write_set:
  - decisions/DR-PEP-001.md
  - docs/pep/**
  - docs/architecture/README.md
  - docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md
  - docs/architecture/QiVision_产品平台与产品派生架构_v0.1.md
  - docs/architecture/QiVision_平台实现架构与接口总览_v0.1.md
  - docs/architecture/QiVisionStudio_WPF与CPlusPlusRuntime技术方案_v0.1.md
  - docs/architecture/drafts/QiVision_PEP_文档迁移执行方案_v0.1.md
  - docs/architecture/drafts/QiVision_现有设计文档整合盘点.md
  - docs/work-items/WI-PEP-DOC-CLOSURE-001.md
  - docs/work-items/WI-PEP-MOTHER-PRODUCT-V1-001.md
  - docs/work-items/WI-PEP-AUTHORITY-MIGRATION-001.md
  - docs/work-items/README.md
  - README.md
  - AGENTS.md
protected:
  - contracts/**
  - docs/architecture/decisions/**
  - docs/gates/**
  - docs/modules/**
  - CMakeLists.txt
  - QiVisionPlatform.sln
  - Directory.Build.props
```

## 完成判定

- `QiVision_PEP_总体架构_v1.0.md` 成为最高产品/架构入口；
- Platform Core v0.4 仅改定位声明，已批准契约与决策没有改变；
- 旧产品平台文档显式 `SUPERSEDED`，不形成第二权威；
- README/AGENTS/直接入口指向同一 PEP 主干；
- 本地链接、UTF-8、Mermaid 围栏和 `git diff --check` 通过。
