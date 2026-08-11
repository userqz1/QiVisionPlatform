# Claude/Terra Batch 1 Integrator Review Plan

| 项目 | 内容 |
|---|---|
| 状态 | Ready |
| 基线 | 各任务分支与`main`的merge-base |
| 自动检查 | `qivision.integrator-review/1` |
| 最终权限 | Integrator可合并；Reviewer不能批准契约；Human Contract Owner才能APPROVE |

## 1. 目的

本计划为首批六个独立工作分支提供相同、可重复的机械审查入口。自动化负责证明写集、受保护路径、文档结构、Bootstrap隔离、Git状态和已执行构建；独立Reviewer仍负责语义正确性和Evidence Pack真实性。

自动报告出现`PASS`不等于契约`APPROVED`，出现`NOT_VERIFIED`不得被汇总工具改写为`PASS`。

## 2. 批次清单

| Work Item | 分支 | Work Item路径 | 允许并行 |
|---|---|---|---|
| WI-D8A-001 | `claude/wi-d8a-001` | `docs/work-items/WI-D8A-001_Independent_Review.md` | 是 |
| WI-P003-001 | `claude/wi-p003-001` | `docs/work-items/WI-P003-001_Review_Eval_Baseline.md` | 是 |
| WI-P004-001 | `claude/wi-p004-001` | `docs/work-items/WI-P004-001_Environment_Inventory.md` | 是 |
| WI-P004-002 | `claude/wi-p004-002` | `docs/work-items/WI-P004-002_Test_Data_Registry.md` | 是 |
| WI-DCS-001 | `terra/wi-dcs-001` | `docs/work-items/WI-DCS-001_Independent_Decision_Analysis.md` | 是 |
| WI-CONTRACT-XCHECK-001 | `terra/wi-contract-xcheck-001` | `docs/work-items/WI-CONTRACT-XCHECK-001_Minimal_Candidates.md` | 是 |

## 3. 单分支机械检查

在待审worktree根目录执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\ci\governance-check.ps1 `
  -BaseRef main `
  -WorkItemPath <work-item-path> `
  -EvidenceManifestPath <evidence-manifest-path> `
  -ReportDirectory artifacts\evidence\<work-item>\integrator `
  -EnforceBootstrapIsolation
```

需要复跑产品Bootstrap时增加`-RunBuild`。准备类任务的Work Item若标明`Product build: NOT APPLICABLE`，Reviewer不得仅因未跑产品构建给出BLOCK，但必须保留该事实。

## 4. 自动检查语义

| ID | 证明什么 | 不能证明什么 |
|---|---|---|
| `LAYOUT-001` | 长期目录仍存在 | 模块设计正确 |
| `DOC-001` | Markdown围栏成对、本地文件链接存在 | 条款语义或外部URL正确 |
| `BOOT-001` | P-002构建文件未声明模块依赖 | 未来依赖DAG正确 |
| `SCOPE-002` | 未修改Work Item显式protected路径 | 修改内容正确 |
| `SCOPE-003` | 所有改动均在write_set内 | write_set本身设计正确 |
| `EVIDENCE-001` | Work Item包含验收与证据章节 | Evidence Pack已经满足 |
| `EVIDENCE-002` | 始终提醒人工比对实际证据 | 不自动给语义PASS |
| `EVIDENCE-003` | [Evidence Manifest](./EVIDENCE_MANIFEST_SPEC_v0.1.md)与HEAD、文件哈希、REQUIRED检查及验收映射一致 | 测试是否足以证明产品语义 |
| `BUILD-001` | 指定Bootstrap命令真实执行并返回0 | 未覆盖的性能/故障场景通过 |
| `GIT-001` | 审核时工作区无未提交改动 | 提交历史质量正确 |

## 5. 人工语义审查

机械检查无BLOCK后，Reviewer逐项执行：

1. 读取Work Item、权威输入和完整diff，不只读Builder摘要。
2. 把每项验收场景映射到命令、原始输出、制品哈希或明确`NOT_VERIFIED`。
3. 检查Builder有没有把候选、推论或Reviewer PASS写成已批准事实。
4. 检查输出是否引入新依赖、许可、公共接口或未登记长期约束。
5. 使用[Integrator Review Report模板](./INTEGRATOR_REVIEW_REPORT_TEMPLATE.md)逐Finding给出`PASS/BLOCK`。
6. 同一根因两轮仍未关闭时停止自动修复并升级，不得通过改名或拆Finding重置轮次。

## 6. 合并规则

- 机械报告含任一`BLOCK`：不得合并。
- Work Item要求的REQUIRED证据缺失：不得以整体PASS覆盖；按条款决定BLOCK或保持NOT_VERIFIED。
- 独立Reviewer为Builder本人或共享同一可写会话：审查无效。
- 契约类输出即使Reviewer PASS，仍只是Human评审输入。
- 无依赖边且写集不重叠的兄弟项按完成顺序合并；合并前均需在最新`main`上重新运行机械检查。
- Integrator检查合并结果，不直接把多个分支的Evidence Pack拼成一个虚假原子结论。

## 7. 首批退出条件

每个分支必须有：提交哈希、自动报告JSON/Markdown、原始必需命令输出、写集证明、独立Review Report和未验证项清单。六项可以分别完成；一个任务BLOCK不应阻塞无依赖兄弟项的审查。
