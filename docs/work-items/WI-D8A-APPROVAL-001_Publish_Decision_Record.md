# WI-D8A-APPROVAL-001 · 发布 D8-A 人类批准记录

| 字段 | 值 |
|---|---|
| Work Item | `WI-D8A-APPROVAL-001` |
| 风险等级 | L3 · 架构批准发布 |
| Owner | Human Architecture Owner `zqfly` |
| Integrator | Codex root |
| 状态 | Active |
| 批准输入 | `bb147b8db5f6e047cba944657b7136cd7bd0d314` / SHA-256 `cfe81eb9...a40df` |

## 1. 目标

把 Human Architecture Owner 对 D8-A 七项边界的明确批准发布为不可变 Decision Record，并只更新直接状态索引。

## 2. 非目标

- 不重新评审 D8-A 技术内容；
- 不批准 D8-B、D11 或任何实现选型；
- 不修改 DC、DM、Protocol、Workflow 或 Project/Recipe 契约。

## 3. 批准输入

- Candidate commit：`bb147b8db5f6e047cba944657b7136cd7bd0d314`；
- Candidate SHA-256：`cfe81eb90d4fd6628f38c2e5db412c948165fa134bc75ee30c77ef09843a40df`；
- Human approval：D8-A.1～D8-A.7，明确排除 D8-B 与具体实现选型。

## 4. 写集

```yaml
write_set:
  - docs/architecture/decisions/DR-D8-A-001.md
  - docs/architecture/decisions/drafts/DR-D8-A-001.md
  - docs/architecture/reviews/D8-A/RV-D8A-001.md
  - docs/architecture/QiVision_3D_Viewer架构与验证方案_v0.1.md
  - docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md
  - docs/architecture/QiVisionStudio_WPF与CPlusPlusRuntime技术方案_v0.1.md
  - docs/architecture/QiVision_Gate_A_实施准备与任务依赖_v0.1.md
  - docs/architecture/AGENTS.md
  - docs/architecture/README.md
  - docs/work-items/WI-D8A-APPROVAL-001_Publish_Decision_Record.md
  - docs/work-items/README.md
read_only:
  - docs/architecture/QiVision_Data_Contract_Specification_v0.1.md
  - docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md
protected:
  - contracts/**
  - runtime-cpp/**
  - studio-dotnet/**
  - viewer-native/**
  - CMakeLists.txt
```

## 5. 约束

- 只发布 D8-A.1～D8-A.7；不得批准 D8-B、D11 或任何实现选型。
- Decision Record 必须绑定批准前候选 commit、SHA-256、人类身份、角色和 UTC 时间。
- 原 BLOCK 报告保持原 Verdict，只追加后续处置注记。
- 批准后清单更新只是索引变化；不得改写已批准候选的责任边界。

## 6. 验收

- [ ] 正式 Decision Record 可定位且草稿不再作为当前权威；
- [ ] 七项逐项 APPROVED，无打包式“全文批准”；
- [ ] D8-B 与实现选型仍明确未批准；
- [ ] 主干、专题、WPF方案、Gate、README 与 AGENTS 状态一致；
- [ ] UTF-8、本地链接、Mermaid 围栏、决策计数和 Git diff 通过。

## 7. 必须验证

```text
UTF-8 / Markdown local links / Mermaid fences: REQUIRED
D8-A seven-item approval index scan: REQUIRED
Decision Record source commit and SHA-256 match: REQUIRED
Governance write-set and protected-path checks: REQUIRED
Product build: NOT APPLICABLE
```

## 8. Evidence Pack

- 不可变候选 commit 与 SHA-256；
- Human Owner 逐项批准声明、身份、角色与 UTC 时间；
- 原独立审查报告及发现关闭映射；
- 七项批准索引与未批准事项扫描结果；
- UTF-8、链接、围栏、治理与 Git 回归结果。

## 9. 停止条件

- 人类批准声明未明确覆盖 D8-A.1～D8-A.7；
- 候选源 hash 与 Decision Record 不一致；
- 发布动作改变 D8-A 规范性责任边界；
- 任何文件把 D8-B 或具体技术选型写成已批准；
- 合并需要丢弃 main 上已有的无关变更。

## 10. Done Checklist

- [ ] 正式 Decision Record 已发布且可恢复不可变输入；
- [ ] 七项索引和所有直接状态引用一致；
- [ ] D8-B 与具体技术选型保持未批准；
- [ ] 原审查历史未被改写；
- [ ] 必须验证全部取得真实结果；
- [ ] 合并后 main 工作区干净。
