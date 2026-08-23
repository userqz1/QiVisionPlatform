# WI-PEP6-IMPLEMENTATION-PLANNING-001 — PEP-6 实施任务拆分

| 项目 | 内容 |
|---|---|
| 状态 | Done（文档任务）；DR-PEP-011 已批准，A/C Ready，B/D 仍受前置波次约束 |
| Builder | Codex |
| 依赖 | PEP-6 候选 `deb6d58` 与安装生命周期 Spike `2dc4a64` |
| 输出 | A/B/C/D 四张可执行工作项；本任务本身不构成批准，批准由 DR-PEP-011 单独记录 |

## 1. 目标

把 PEP-6 候选拆成四张单写者工作项，明确公共 Owner、写集、错误语义、崩溃窗口和验收，使批准后可以
直接开工，同时保持生产代码冻结。

## 2. 非目标

不选择 Builder/Reviewer，不创建公共 DTO、Schema 或生产代码。Human Approval 到达后可以只转录批准元数据，
不得借转录改变候选规范性范围。

## 3. 输入

PEP-6 候选 §3～§6、DR-PEP-011 DRAFT 和隔离 Spike 8/8 自验证结果。

## 4. 写集

```yaml
write_set:
  - docs/work-items/WI-PEP6-IMPLEMENTATION-PLANNING-001.md
  - docs/work-items/WI-PEP6-A-OPERATIONAL-QUERIES-001.md
  - docs/work-items/WI-PEP6-B-STORAGE-HEALTH-001.md
  - docs/work-items/WI-PEP6-C-INSTALLATION-001.md
  - docs/work-items/WI-PEP6-D-PILOT-INTEGRATION-001.md
  - docs/work-items/WI-PEP6-START-CLOSURE-001.md
  - docs/work-items/WI-PEP6-INSTALL-LIFECYCLE-SPIKE-001.md
  - docs/work-items/uml/pep6/**
  - decisions/DR-PEP-011.md
  - docs/work-items/README.md
  - docs/pep/README.md
read_only:
  - spikes/pep6-install-lifecycle/**
  - pep-dotnet/**
protected:
  - decisions/DR-PEP-001.md
  - decisions/DR-PEP-002.md
  - decisions/DR-PEP-003.md
  - decisions/DR-PEP-004.md
  - decisions/DR-PEP-005.md
  - decisions/DR-PEP-006.md
  - decisions/DR-PEP-007.md
  - decisions/DR-PEP-008.md
  - decisions/DR-PEP-009.md
  - decisions/DR-PEP-010.md
  - contracts/**
  - pep-dotnet/**
```

## 5. 拆分规则

A 唯一修改公共查询；B 在 A 后处理存储/健康；C 在独立产品侧实现零 PEP 依赖的生命周期工具，且不等待
A/B 即可起步；D 等 A/B/C 齐备后只做集成和状态收口。
各卡不得在本地复制尚未合入的公共类型预演生产实现。

## 6. 验收

四张卡分别包含目标、非目标、Owner、写集、不变量、机器验收、Evidence、停止条件和 Done Checklist；依赖
无环；任何生产卡都明确等待 DR-PEP-011。

## 7. 必须运行

```text
REQUIRED Markdown links/fences/UTF-8 validation
REQUIRED scoped governance and exact diff
REQUIRED search proving all production cards remain BLOCKED
```

## 8. 完成证据

四张卡与索引差异、链接检查、治理结果，以及批准前后的状态迁移审计。

## 9. 停止条件

需要修改生产代码或改变已批准 Decision Record 的规范性范围；任务之间产生公共文件多写者；实现卡冒充已完成。

### 批准前语义自审修正

| ID | 原候选风险 | 修正 |
|---|---|---|
| PEP6-PRE-01 | 安装命令逐次接受任意 `pilot_root`，可把部署写入面扩大到任意路径 | 只有未安装的 productctl 首次 install 接受一个受限的新根；安装后工具从自身位置确定根，PEP 前端永不接收该参数 |
| PEP6-PRE-02 | 类型化 Plan 视图误列 Derivation target，破坏 Plan 目标中立性 | 删除 target；target 继续只属于 Derivation/Distribution |
| PEP6-PRE-03 | Candidate/release 单值反查在多个真实 Publish Operation 时产生歧义 | 改为完整稳定分页，不任意选择一项 |
| PEP6-PRE-04 | 新 I/O 错误使用 Registry 中不存在的 `resource` 类别 | 收敛到既有 `execution` 类别，Owner 为 `PEP6-HOST` |
| PEP6-PRE-05 | 离线安装只相信目录自报身份 | Export additive 生成公开 binding sidecar；productctl 独立交叉验证并明确 Mock 非可信边界 |
| PEP6-PRE-06 | 安装/激活/回滚被错误放进 PEP Application，导致现场依赖母产品 | 改为零 PEP 依赖 productctl/launcher；PEP 只派生、发布和导出 |

## 10. Done Checklist

- [x] A/B/C/D 四卡完成
- [x] 依赖和唯一写者明确
- [x] 批准前全部生产卡保持 Blocked；批准后只按依赖解锁 A/C
- [x] 文档治理检查完成（结构 PASS；独立 Reviewer/Evidence Manifest 按事实保持 `NOT_VERIFIED`）
- [x] 无远程推送
