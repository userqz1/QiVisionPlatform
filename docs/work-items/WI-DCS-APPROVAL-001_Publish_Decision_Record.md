# WI-DCS-APPROVAL-001 · 发布 DC-S 人类批准记录

| 字段 | 值 |
|---|---|
| Work Item | `WI-DCS-APPROVAL-001` |
| 风险等级 | L3 · 长期契约批准发布 |
| Owner | Human Architecture Owner `zqfly` |
| Integrator | Codex root |
| 状态 | Active |
| 批准输入 | `2f1fe5586c04e53b1a88386dc99fff949fc745d0` / SHA-256 `a4289d01...9168b` |

## 1. 目标

把 Human Architecture Owner 对 DC-S 十项的明确批准发布为不可变 Decision Record，并只更新直接状态索引。

## 2. 非目标

- 不批准 DC-9、DC-10、DC-13、DC-14；
- 不发布完整 Data Contract v1.0；
- 不解除 Gate A 的消费者生产实现入口；
- 不修改候选 commit 中已经批准的规范正文。

## 3. 批准输入

- Candidate commit：`2f1fe5586c04e53b1a88386dc99fff949fc745d0`；
- Candidate SHA-256：`a4289d014258b6f0540c2b0ff447f07cc5e483434605a154deb7165a2399168b`；
- Human approval：DC-1～DC-8、DC-11～DC-12；DC-T明确排除。

## 4. 写集

```yaml
write_set:
  - docs/architecture/decisions/DR-DC-S-001.md
  - docs/architecture/QiVision_Data_Contract_Specification_v0.1.md
  - docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md
  - docs/architecture/QiVision_Gate_A_实施准备与任务依赖_v0.1.md
  - docs/architecture/AGENTS.md
  - docs/architecture/README.md
  - docs/work-items/WI-DCS-PREAPPROVAL-001_Semantic_Clarifications.md
  - docs/work-items/WI-DCS-APPROVAL-001_Publish_Decision_Record.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-DCS-APPROVAL-001/**
read_only:
  - docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md
protected:
  - contracts/**
  - runtime-cpp/**
  - studio-dotnet/**
  - viewer-native/**
  - CMakeLists.txt
```

## 5. 约束

- 十项逐项登记，不使用“全文默认批准”；
- DC-T 四项在所有索引中保持未批准；
- D7 和 Data Contract v1.0 保持未关闭；
- 原候选 commit 与 SHA-256 必须可恢复。

## 6. 验收

1. 正式 Decision Record 含批准人、角色、UTC、commit、SHA-256、逐项结果和排除项；
2. DC-S 10项指向本记录，DC-T 4项仍为 `☐`；
3. 主干、Gate、README、AGENTS 对“部分批准但未解锁生产实现”的描述一致；
4. 不改变候选规范正文；
5. 所有机械验证通过。

## 7. 必须验证

```text
UTF-8 / local links / Markdown fences: REQUIRED
DC-S approved=10 and DC-T unapproved=4 scan: REQUIRED
Decision Record commit/SHA binding: REQUIRED
Governance write-set/protected-path check: REQUIRED
Product build: NOT APPLICABLE
```

## 8. Evidence Pack

- 不可变候选 commit 与 SHA-256；
- Human Owner 批准声明；
- 十项批准/四项未批准计数；
- 状态传播矩阵；
- UTF-8、链接、围栏、治理和 Git 结果。

## 9. 停止条件

- 批准声明或哈希不匹配；
- 任一 DC-T 项被误标为批准；
- 更新动作改变规范正文；
- 主干被写成 Data Contract v1.0 已发布或生产实现已解锁；
- 合并需要丢弃 main 上已有无关变更。

## 10. Done Checklist

- [ ] DR-DC-S-001 已发布；
- [ ] DC-S 10/10 指向记录，DC-T 0/4 保持未批准；
- [ ] D7、Gate A 与 v1.0 保持未关闭；
- [ ] 必须验证取得真实结果；
- [ ] main 合并后工作区干净。
