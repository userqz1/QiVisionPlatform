# WI-P002-INT-001 — Integrator Governance Harness

| 项目 | 内容 |
|---|---|
| Work Item | `WI-P002-INT-001` |
| 标题 | 建立可重复的Work Item分支机械审核入口 |
| 状态 | Review |
| Builder | Codex / Integrator |
| Reviewer | 待指定，必须独立于Builder |
| 依赖 | P-002 Bootstrap、AI协作规范与Work Item模板 |
| 风险等级 | Concurrency |

## 1. 目标

提供无第三方依赖的Integrator审核器，自动检查分支写集、受保护路径、文档完整性、P-002依赖隔离、Git清洁度、真实Bootstrap构建和Evidence Manifest完整性，并输出机器/人工可读报告。

## 2. 非目标

- 不自动判断契约语义正确。
- 不把机械PASS转成Reviewer PASS或Human APPROVED。
- 不自动合并、修复、rebase或删除Builder分支。
- 不在P-002结束后继续无条件禁止模块依赖。

## 3. 输入与权威依据

| 输入 | 用途 |
|---|---|
| 根`AGENTS.md` | 写集、Integrator所有权、P-002限制 |
| AI协作规范 | Builder/Reviewer、BLOCK轮次和Evidence Pack |
| Work Item模板 | section 4写集与section 6-10证据结构 |
| Gate A准备文档 | P-002与首批任务边界 |

## 4. 写入范围

```yaml
write_set:
  - README.md
  - ci/**
  - tools/governance/**
  - tests/governance/**
  - docs/gates/integration/**
  - docs/work-items/WI-P002-INT-001_Integrator_Governance.md
  - docs/work-items/README.md
read_only:
  - docs/architecture/**
protected:
  - contracts/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - Directory.Build.props
```

## 5. 实现约束

- Windows PowerShell 5.1可执行；解析逻辑不得依赖非ASCII源码常量。
- 不安装模块或第三方包。
- `NOT_VERIFIED`不得自动提升为PASS。
- P-002隔离必须是显式阶段开关，不形成永久限制。
- 报告默认写入被忽略的`artifacts/`，不污染Builder提交。

## 6. 验收场景

1. write_set内文件通过，写集外文件BLOCK。
2. protected文件即使与其他模式重叠也BLOCK。
3. Work Item章节缺失或无REQUIRED检查可被发现。
4. 当前真实任务分支可生成稳定检查结果。
5. Markdown断链/围栏与P-002依赖声明可被发现。
6. `-RunBuild`真实执行Bootstrap并保存原始日志。
7. Evidence Manifest将Builder HEAD、REQUIRED检查、验收项与制品SHA-256绑定；哈希不符或无证据PASS必须BLOCK。

## 7. 必须运行

```text
Governance unit/negative tests: REQUIRED
Real worktree scope dry-run: REQUIRED
Repository governance check: REQUIRED
Windows Bootstrap through governance entry: REQUIRED
Independent Reviewer: REQUIRED before Done
```

## 8. 完成证据

- 单元与负向测试原始输出；
- 一个真实Work Item分支的报告；
- main全量报告与Bootstrap日志；
- 工具/报告Schema版本；
- 独立Review Report。

## 9. 停止条件

- 工具需要修改契约或公共构建语义；
- 误把语义审查宣称为自动化完成；
- 自动执行合并或破坏性Git操作；
- 同一根因两轮仍未关闭。

## 10. Done Checklist

- [x] 核心审核器
- [x] 正反测试
- [x] 批次计划与报告模板
- [x] main提交后全量构建报告
- [ ] 独立Reviewer PASS
