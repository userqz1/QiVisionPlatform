# WI-P004-CONSOLIDATION-001 — P-004 单一权威工程收敛

| 项目 | 内容 |
|---|---|
| Work Item | `WI-P004-CONSOLIDATION-001` |
| 标题 | 把 P-004 环境事实、测试数据事实与就绪判定收敛为单一权威并加机械校验 |
| 状态 | P-004领域有限复审PASS；Evidence v2封装待原Reviewer有限复审 |
| Builder | Claude（P-004领域主体）；Codex（Evidence v2封装迁移） |
| Reviewer | P-004领域原独立Reviewer；`RV-P004-P2-01`已CLOSED，v2封装仍待复审 |
| 依赖 | `REM-009` 收敛计划（`codex/rem-009-p004-authority@5a75fca`） |
| 风险等级 | L3（跨分支语义所有权） |

## 1. 目标

按 `REM-009` §5 的集成 DAG 执行收敛：从当时的 `origin/main` 建立一个 P-004 集成分支，引入环境事实实现与 clean 数据实现，只手工吸收 readiness 的规则（不合入两个 YAML 事实模板），并补齐稳定身份、引用完整性和状态投影的机械测试。

本卡交付**工具、数据、测试和可执行证据**，不扩写长期架构。

## 2. 非目标

- 不把模板、`planned` 数据、开发机或 `synthetic` 数据标记为 Gate A `READY`；
- 不批准 D8-B、D10、D11、DC/DM 或任何长期契约；
- 不伪造 Linux、目标工控机、真实设备数据或独立复核证据；
- 不修改 Gate A 总体入口状态（`GATE_A_ENTRY_STATUS.md`）；
- 不充当独立 Reviewer，也不代替 Reviewer 记录复核结论。

## 3. 输入与权威依据

| 输入 | 精确分支/提交 | 处置 |
|---|---|---|
| 收敛计划 | `codex/rem-009-p004-authority@5a75fca` | 逐条执行 §3 路径处置与 §6 机械验收 |
| 环境事实与采集器 | `claude/wi-p004-001@dc25990` | 保留为环境事实唯一实现；迁移到 `machine_id`/`registry_id` |
| 数据事实与生成器 | `claude/wi-p004-002-clean@5afceeb` | 保留为数据事实唯一实现；新增 Replay 读取器 |
| Gate A readiness | `codex/wi-gatea-env-data-001@af48ace` | **只吸收规则**，改写为派生投影；两个 YAML 事实模板不合入 |

三条来源分支在本卡完成后标记为 superseded / not-merged，本卡不修改它们。

## 4. 写入范围

```yaml
write_set:
  - docs/gates/environment/**
  - docs/gates/test-data/**
  - docs/gates/preparation/P004_READINESS.md
  - docs/gates/preparation/P004_READINESS.json
  - docs/gates/preparation/P004_REVIEW_ATTESTATIONS.json
  - docs/gates/preparation/P004_EVIDENCE_MANIFEST.json
  - docs/gates/preparation/README.md
  - docs/work-items/WI-P004-CONSOLIDATION-001_Single_Authority.md
  - tests/data-manifests/**
  - tests/p004-readiness/**
  - tools/environment-inventory/**
  - tools/testdata-generation/**
  - tools/p004-readiness/**
  - artifacts/evidence/WI-P004-CONSOLIDATION-001/**
read_only:
  - docs/architecture/**
  - docs/gates/integration/**
  - contracts/**
  - AGENTS.md
protected:
  - contracts/**
  - docs/architecture/**
  - docs/gates/preparation/GATE_A_ENTRY_STATUS.md
  - docs/gates/preparation/GATE_A_APPROVAL_PACKAGE.md
  - docs/gates/preparation/GATE_A_CANDIDATE_HASHES.md
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - Directory.Build.props
  - global.json
  - cmake/**
  - ci/**
  - tests/contract/**
  - tools/governance/**
  - tools/contract-validation/**
```

## 5. 实现约束

- 事实与就绪判断分层：`P004_READINESS.md` 只引用身份和哈希，不保存第二份机器配置或数据内容；
- 环境身份用 `machine_id` + `registry_id`，`machine_label` 降级为显示字符串；模板不带任何机器身份；
- 来源事实状态（`observed/declared/not_recorded/planned/generated/real`）与派生 Gate 状态（`DRAFT/BLOCKED/NOT_VERIFIED/READY/NOT_APPLICABLE`）互不覆盖；
- `synthetic` 不得被改写为 `real`；
- 没有非 Builder 复核的事实最高只能到 `NOT_VERIFIED`；
- 就绪报告是生成物，手工编辑必须被漂移检查发现。

## 6. 验收场景

1. 环境事实只有一个 Schema/Validator/实例目录，且不存在第二份 YAML 环境事实模板。
2. 测试数据事实只有一个 Schema/Validator/实例目录，且不存在第二份 YAML 数据事实模板。
3. 聚合 READY 只由一个派生报告计算，并引用稳定的 `registry_id`/`machine_id` 与 `dataset_id`/`manifest_hash`。
4. 开发机 `observed` 不会被解释为代表性目标机 `READY`；`not_recorded` 必需字段强制 `BLOCKED`。
5. `planned` 与 `synthetic` 数据不会被解释为真实设备证据或 Gate 完成，即使被完全复核。
6. 标准 2D Replay 可以生成、读取，并从帧字节独立复算结构摘要。
7. 性能报告缺少 `registry_id`/`machine_id`，或引用已漂移的快照时，校验失败。
8. 就绪报告被手工编辑或事实在报告之后变化时，漂移/交叉引用检查失败。

## 7. 必须运行

```text
Environment manifest schema + sensitive-field scan: REQUIRED
Environment registry identity uniqueness: REQUIRED
Dataset manifest schema + licence/provenance + hash: REQUIRED
Standard 2D Replay read-back and summary recomputation: REQUIRED
Test-data generator/validator/reader regression suite: REQUIRED
P-004 readiness derivation, drift check and cross-reference: REQUIRED
Single-authority check (no second fact template): REQUIRED
Performance-report reference check (registry_id + machine_id): REQUIRED
P-004 readiness negative test suite: REQUIRED
Linux collector syntax check: REQUIRED
Governance scope and markdown check: REQUIRED
Linux / target-IPC / real 3D data collection: NOT APPLICABLE (no accessible input; recorded BLOCKED)
Product build: NOT APPLICABLE (P-002 Bootstrap)
Independent Reviewer: REQUIRED before merge
```

## 8. 完成证据

- 派生就绪投影 `docs/gates/preparation/P004_READINESS.md` 与 `P004_READINESS.json`；
- 环境事实实例与模板（`docs/gates/environment/manifests/**`）及索引文档；
- 数据事实 Schema、smoke/Replay 载荷与 planned Manifest（`tests/data-manifests/**`）及索引文档；
- 工具：`tools/environment-inventory/**`、`tools/testdata-generation/**`、`tools/p004-readiness/**`；
- 测试：`tools/p004-readiness/test_p004_readiness.py`、`tools/testdata-generation/test_validator.py`；
- 性能报告引用向量：`tests/p004-readiness/perf-ref-samples/**`；
- 当前Evidence v2权威：`artifacts/evidence/WI-P004-CONSOLIDATION-001/evidence-manifest.json`；`docs/gates/preparation/P004_EVIDENCE_MANIFEST.json`及既有日志只保留为历史输入，不再绑定当前合并候选。

## 9. 停止条件

- 必须改变 DC/DM、D8-B、D10 或 D11 才能收敛；
- 需要把未验证事实升级为 `READY`；
- 需要直接修改本卡写集外文件；
- 需要伪造 Linux、目标工控机或真实设备证据；
- 同一根因两轮仍未关闭。

## 10. Done Checklist

- [x] 环境事实唯一权威（Schema + Validator + 实例目录）
- [x] 测试数据事实唯一权威（Schema + Validator + 实例目录）
- [x] READY 唯一派生来源，且只引用身份与哈希
- [x] `machine_id` / `registry_id` / `dataset_id` / `manifest_hash` 交叉校验
- [x] 标准 2D Replay 生成、读取与摘要复算
- [x] `planned` / `not_recorded` 无法聚合为 `READY` 的机械测试
- [x] `synthetic` 无法改写为 `real` 的机械测试
- [x] Linux / 目标工控机 / 真实 3D 数据保持 `BLOCKED`
- [x] Evidence Manifest 与原始日志（v2 Manifest在纯Evidence envelope提交中生成）
- [x] P-004领域有限复审PASS；`RV-P004-P2-01` CLOSED
- [ ] 原Reviewer对Evidence v2封装有限复审；此前`P1-01`在完成该复审前仍保持OPEN

## 11. Evidence v2 合并候选边界

本候选从`codex/wi-evidence-manifest-v2-001@f24d9c747e7b16f187a5ba35598ee2f20419d6f8`建立，并无冲突迁入`claude/wi-p004-consolidation-001@29f646bfc48b9a1a1a2a788f51e107b5efa593c8`的全部P-004主体、旧证据和`generation_status`修复。迁入后原P-004路径逐字节不变；本节只同步证据治理状态，不改变领域语义。

- `docs/gates/preparation/P004_EVIDENCE_MANIFEST.json`及此前Evidence日志为历史v1材料，不是当前权威，不得用于关闭旧`P1-01`；
- 当前权威必须是规范路径`artifacts/evidence/WI-P004-CONSOLIDATION-001/evidence-manifest.json`中的`qivision.evidence-manifest/2`，并绑定最终audited subject commit；
- audited subject之后只能有一个单父纯Evidence envelope提交，且全部触碰路径必须位于上述Evidence根；
- P-004领域有限复审已PASS且`RV-P004-P2-01`已CLOSED；原Reviewer尚未复审v2封装，因此`EVIDENCE-002`、Evidence封装复审及旧`P1-01`关闭均保持`NOT_VERIFIED`/OPEN。
