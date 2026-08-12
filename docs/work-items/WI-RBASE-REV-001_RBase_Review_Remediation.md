# WI-RBASE-REV-001 — R-BASE Review Remediation

| 项目 | 内容 |
|---|---|
| Work Item | `WI-RBASE-REV-001` |
| 标题 | 关闭RV-RBASE-001指出的首批能力授权与首次Admission索引缺口 |
| 状态 | Review |
| Builder | Codex / R-BASE原Builder |
| Reviewer | RV-RBASE-001原独立Reviewer进行有限复审 |
| 依赖 | `main@f8230c9`、`RV-RBASE-001 Round 1` |
| 风险等级 | Contract |

## 1. 目标

在不扩大R-BASE职责、不批准生产实现的前提下，关闭`RV-RB-001`与`RV-RB-002`：明确首批能力只是种子候选且不得绕过Admission，并把第一次真实提案时创建机器索引登记为失败关闭的Integrator动作。

## 2. 非目标

- 不实现R-BASE C++代码、Architecture Check或Admission索引工具。
- 不创建虚假的Admission Record或空索引。
- 不关闭`RBAS-OD-01～06`，不修改五项长期契约。
- 不把Reviewer PASS升级为Human Approval或`EVIDENCE-002`闭合。

## 3. 输入与权威依据

| 输入 | 版本/条款 | 用途 |
|---|---|---|
| R-BASE MODULE | `main@f8230c9` | 修订目标 |
| RV-RBASE-001 | Round 1，`RV-RB-001/002` | Finding与修复验收 |
| Repository AGENTS.md | `main@f8230c9` | 候选、批准和写集规则 |

## 4. 写入范围

```yaml
write_set:
  - docs/modules/R-BASE/MODULE.md
  - docs/work-items/WI-RBASE-REV-001_RBase_Review_Remediation.md
  - docs/work-items/README.md
read_only:
  - AGENTS.md
  - docs/architecture/**
  - docs/modules/R-BASE/RBASE_ADMISSION_RECORD_TEMPLATE.md
  - docs/work-items/WI-RBASE-MOD-001_RBase_Module_Candidate.md
protected:
  - contracts/**
  - decisions/**
  - runtime-cpp/**
  - CMakeLists.txt
  - CMakePresets.json
  - cmake/**
  - ci/**
  - tools/governance/**
```

## 5. 实现约束

- 首批能力不得因MODULE边界批准而取得生产准入。
- Bootstrap Admission不得使用弱于普通`RB-ADM-01～06`的流程。
- 尚无真实消费者时必须保留`NOT_VERIFIED`，不得用计划替代实现证据。
- 第一次真实Admission提案必须同时创建索引并登记首条记录，失败时关闭。
- 不指定索引JSON/YAML等物理编码，不创建不存在的批准或证据。

## 6. 验收场景

1. Given MODULE首次列出R-BASE能力，When Human批准职责边界，Then正文明确该动作不等于生产准入或消费者证据豁免。
2. Given首批能力尚无两个真实消费者，When进行Admission判定，Then`RB-ADM-01`保持`NOT_VERIFIED`且不得进入生产实现。
3. Given第一份Admission Record进入审查，When机器索引缺失或未登记首条记录，Then Architecture Test要求失败关闭。
4. Given未来普通新增能力，When引用首批种子规则请求豁免，Then正文明确拒绝该先例。

## 7. 必须运行

```text
UTF-8/local-link/fence validation: REQUIRED
RV-RB-001/002 terminology and traceability check: REQUIRED
Governance write-set/protected-path check: REQUIRED
Independent limited re-review of this diff: REQUIRED
Product build: NOT APPLICABLE
```

## 8. 完成证据（Evidence Pack）

- Scope：仅本Work Item写集。
- Changes：MODULE新增种子能力与首次索引失败关闭规则。
- Commands：保存机械验证的精确命令与原始输出。
- Review：由RV-RBASE-001原独立Reviewer确认两项P2关闭且未扩大语义。
- Risks：本文不闭合实现期Conformance和整体`EVIDENCE-002`。

## 9. 停止条件

- 修复需要修改长期契约、架构主干或治理器；
- 修复把MODULE批准变成自动生产准入；
- 修复要求在没有真实提案时伪造Admission记录；
- 同一Finding第二轮仍未关闭。

## 10. Done Checklist

- [x] 两项Finding有可定位正文修复
- [x] 未扩大R-BASE职责或冻结接口
- [ ] 机械验证通过并形成Evidence Pack
- [ ] 原独立Reviewer有限复审PASS
- [ ] Reviewer PASS未被描述为Human Approval或整体`EVIDENCE-002`
