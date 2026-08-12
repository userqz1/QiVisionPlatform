# WI-DML-APPROVAL-001 · 发布DM-L批准记录

| 字段 | 值 |
|---|---|
| Work Item | `WI-DML-APPROVAL-001` |
| 风险等级 | L3 · 生命周期 / 跨进程内存 / Workflow公共面 |
| Owner | Human Architecture Owner `zqfly` |
| Integrator | Codex root |
| 状态 | Active |
| 批准输入 | `02be22f7e2379af49444c047bb9d208bc59fa1d3`及三份源文档SHA-256 |

## 1. 目标

发布`DR-DM-L-001`，把DM-1～DM-5、DM-14、DM-16逐项标为已批准，并只同步直接消费者的依赖状态。

## 2. 非目标

- 不批准DM-E、DM-S或Workflow/Protocol/Project契约；
- 不修改批准候选的规范性正文；
- 不冻结ABI/IDL、具体容量、超时、线程、队列或Transport；
- 不授权A-2xx生产实现。

## 3. 输入

- Human Owner明确批准声明；
- 三份源文档及其SHA-256；
- `WI-DML-PREAPPROVAL-001`修订与验证结果。

## 4. 写集

```yaml
write_set:
  - docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md
  - docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Gate_A_实施准备与任务依赖_v0.1.md
  - docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md
  - docs/architecture/AGENTS.md
  - docs/architecture/README.md
  - docs/architecture/decisions/DR-DM-L-001.md
  - docs/work-items/WI-DML-PREAPPROVAL-001_Lifecycle_Pools_Publication.md
  - docs/work-items/WI-DML-APPROVAL-001_Publish_Decision_Record.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-DML-APPROVAL-001/**
read_only:
  - docs/architecture/QiVision_Data_Contract_Specification_v1.0.md
  - docs/architecture/QiVision_模块边界与依赖规则_v0.1.md
protected:
  - contracts/**
  - runtime-cpp/**
  - studio-dotnet/**
  - viewer-native/**
  - CMakeLists.txt
```

## 5. 约束

- 七项逐项链接Decision Record；其余九项保持`☐`；
- 三份批准输入哈希必须从commit重新计算并匹配；
- Workflow和Protocol只更新上游状态，不冒充自身获批；
- Gate A整体入口继续未满足。

## 6. 验收

1. `DR-DM-L-001`包含批准人、角色、UTC、commit、三份SHA-256与七项Outcome；
2. DM-L 7/7链接记录，DM-E/DM-S 0/9保持未批准；
3. Workflow明确DM-16边界已批准但DM-6和A-102仍未完成；
4. Gate A只把DM-L批次标为已批准，不勾选完整DM入口；
5. 没有任何文档授权A-2xx生产实现。

## 7. 必须验证

```text
UTF-8 / local links / Markdown fences: REQUIRED
Three-source commit/SHA binding: REQUIRED
DM-L approved=7 and remaining DM unchecked=9: REQUIRED
Downstream status does not imply contract approval: REQUIRED
Governance write-set/protected-path check: REQUIRED
Product build: NOT APPLICABLE
```

## 8. Evidence Pack

- Human批准声明与Decision Record；
- 三份不可变批准输入哈希复算；
- 7/7与0/9决策索引扫描；
- 下游状态传播和Gate边界扫描；
- UTF-8、链接、围栏、治理与Git结果。

## 9. 停止条件

- 任一commit/hash不匹配；
- DM-E或DM-S被误标批准；
- Workflow/Protocol被误写成已批准；
- Gate A被误写成整体满足；
- 发布动作改变候选规范正文。

## 10. Done Checklist

- [ ] `DR-DM-L-001`发布；
- [ ] 七项批准索引完整；
- [ ] 九项未批准状态保持；
- [ ] 三份哈希复算匹配；
- [ ] 必须验证取得真实结果；
- [ ] main合并后工作区干净。
