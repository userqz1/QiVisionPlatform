# WI-DCT-APPROVAL-001 · 发布DC-T批准与Data Contract v1.0快照

| 字段 | 值 |
|---|---|
| Work Item | `WI-DCT-APPROVAL-001` |
| 风险等级 | L3 · 长期契约发布 |
| Owner | Human Architecture Owner `zqfly` |
| Integrator | Codex root |
| 状态 | Active |
| 批准输入 | `6567e0d823cc2de501408f9bdee40f1f7a0107a8` / SHA-256 `9a3ac428...a7a8f` |

## 1. 目标

发布DC-T四项Human Approval，与`DR-DC-S-001`组合形成Data Contract v1.0语义快照；重命名当前权威文件并更新直接消费者状态。

## 2. 非目标

- 不批准DM、Workflow、Project/Recipe或Platform Protocol；
- 不宣称Gate A全部入口已满足；
- 不启动A-2xx生产实现；
- 不修改批准候选的规范性语义。

## 3. 批准输入

- Candidate commit：`6567e0d823cc2de501408f9bdee40f1f7a0107a8`；
- Candidate SHA-256：`9a3ac428c20ff2a9112197840536cf5d9d064bf5a3f29e71edc0811e525a7a8f`；
- Human approval：DC-9、DC-10、DC-13、DC-14；确认形成完整Data Contract v1.0快照但不解除其他Gate。

## 4. 写集

```yaml
write_set:
  - docs/architecture/QiVision_Data_Contract_Specification_v0.1.md
  - docs/architecture/QiVision_Data_Contract_Specification_v1.0.md
  - docs/architecture/decisions/DR-DC-T-001.md
  - docs/architecture/AGENTS.md
  - docs/architecture/README.md
  - docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md
  - docs/architecture/QiVision_Gate_A_实施准备与任务依赖_v0.1.md
  - docs/architecture/QiVision_3D_Viewer架构与验证方案_v0.1.md
  - docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md
  - docs/architecture/QiVision_模块边界与依赖规则_v0.1.md
  - docs/architecture/QiVision第三方插件体系设计_v0.1.md
  - docs/architecture/QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md
  - docs/work-items/WI-DCT-PREAPPROVAL-001_Time_Lineage_Comparison.md
  - docs/work-items/WI-DCT-APPROVAL-001_Publish_v1_Snapshot.md
  - docs/work-items/WI-STUDIO-UI-ARCH-001_Studio_UI_Node_Editor_Architecture.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-DCT-APPROVAL-001/**
read_only:
  - docs/architecture/decisions/DR-DC-S-001.md
protected:
  - contracts/**
  - runtime-cpp/**
  - studio-dotnet/**
  - viewer-native/**
  - CMakeLists.txt
```

## 5. 约束

- 四项逐项登记，不使用“全文默认批准”；
- 当前权威文件升级为v1.0，历史DR仍保留原v0.1候选路径与hash；
- 只更新实际直接消费者的链接与依赖状态，不改其候选机器定义；
- 任何文件不得写成Gate A全部满足或A-2xx已授权。

## 6. 验收

1. DR-DC-T-001包含人类身份、UTC、候选commit/hash和四项结果；
2. Data Contract 14/14均指向对应Decision Record；
3. 当前权威文件唯一命名为v1.0，本地链接零断链；
4. Gate A仅勾选Data Contract入口，其他入口不变；
5. 下游候选只把上游状态改为已批准，不冒充自身已批准；
6. 不改变候选规范正文。

## 7. 必须验证

```text
UTF-8 / local links / Markdown fences: REQUIRED
DC approved=14 and unapproved=0 scan: REQUIRED
No live Markdown link to retired v0.1 path: REQUIRED
Decision Record commit/SHA binding: REQUIRED
Governance write-set/protected-path check: REQUIRED
Product build: NOT APPLICABLE
```

## 8. Evidence Pack

- 两批Decision Record与不可变候选commit/hash；
- Human Owner批准声明；
- 14项批准计数与v1.0唯一权威路径；
- 下游状态传播矩阵；
- UTF-8、链接、围栏、治理和Git结果。

## 9. 停止条件

- 批准声明、候选commit或hash不匹配；
- 发布动作改变规范性正文；
- 任一下游候选被误写成已批准；
- Gate A被误写成全部满足；
- 重命名造成历史DR不可追溯或本地链接断裂。

## 10. Done Checklist

- [ ] DR-DC-T-001已发布；
- [ ] Data Contract v1.0成为唯一当前权威；
- [ ] 14/14批准索引完整；
- [ ] 其他Gate条件保持原状态；
- [ ] 必须验证取得真实结果；
- [ ] main合并后工作区干净。
