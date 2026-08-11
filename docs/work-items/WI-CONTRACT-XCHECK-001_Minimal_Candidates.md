# WI-CONTRACT-XCHECK-001 — Minimal Contract Candidates Cross-check

| 项目 | 内容 |
|---|---|
| Work Item | `WI-CONTRACT-XCHECK-001` |
| 标题 | 对Workflow、Project Recipe与Platform Protocol最小候选做跨文档一致性审查 |
| 状态 | Ready |
| Builder | Terra XHigh（单一独立任务会话） |
| Reviewer | 另行指定，必须与Builder隔离 |
| 依赖 | 三份最小候选已存在；DC/DM仍未批准 |
| 风险等级 | Contract |

## 1. 目标

只读交叉审查三份最小候选的责任边界、状态机、标识、版本、错误、发布观察面和前向依赖，找出重复定义、权威归属漂移、无法实现的循环依赖、缺失失败语义及候选之间的术语冲突。输出可定位的PASS/BLOCK报告，不直接修源文档。

## 2. 非目标

- 不批准或提升任何候选为v1.0。
- 不补写完整契约，不设计IDL、序列化、线程模型、传输库或ABI。
- 不决定队列容量、超时、数值容差、认证产品或部署拓扑。
- 不修改总体架构、DC、DM、Gate或三份候选。
- 不把相似术语自动合并为同一权威概念。

## 3. 输入与权威依据

| 输入 | 用途 |
|---|---|
| `docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md` | Workflow候选 |
| `docs/architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md` | Project/Recipe候选 |
| `docs/architecture/QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md` | Protocol候选 |
| `docs/architecture/QiVision_Data_Contract_Specification_v0.1.md` | 数据语义候选权威 |
| `docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md` | DataPublication、ExternalEffect与持久化约束 |
| 总体架构、模块边界、Gate A、AI协作规范 | 产品边界、依赖方向与审查规则 |

所有未批准文档必须称为候选。Reviewer PASS不等于Human APPROVED。

## 4. 写入范围

```yaml
write_set:
  - docs/architecture/reviews/minimal-contract-candidates/terra-xcheck/**
read_only:
  - docs/architecture/**
protected:
  - docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Data_Contract_Specification_v0.1.md
  - docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md
  - contracts/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
```

## 5. 实现约束

- 先做机械核验：条款ID唯一性、引用目标、开放项、Conformance编号及本地链接。
- 再做语义核验：权威归属、状态转换、`run_id/revision_id/deployment_id/data_id/artifact_id`、命令幂等、错误可观察性、Capability/版本协商、控制面与数据面、DataPublicationPort、ExternalEffectRecord与RequiredEvidenceGapAfterActuation。
- 建立“概念→唯一权威文档→其他文档仅引用”的矩阵。
- 每个Finding包含严重度、精确位置、冲突链、可观察后果和最小修正方向；不得直接实施修正。
- 显式检查`FD-WF051-DM6`及所有已登记前向依赖是否需要回看。

## 6. 验收场景

1. 三份候选均完成机械与语义检查。
2. 共享概念都有唯一权威归属或明确BLOCK。
3. 不把实现选型缺失误报为契约缺失。
4. 候选依赖DC/DM未批准的地方均被标注，而非当作冻结事实。
5. 报告可以直接成为后续Contract Editor的修订输入。

## 7. 必须运行

```text
Clause ID uniqueness and reference check: REQUIRED
Open-item and conformance coverage check: REQUIRED
Markdown link/fence validation: REQUIRED
Source document SHA-256: REQUIRED
Product build: NOT APPLICABLE
```

## 8. 完成证据

- 三份候选机械核验原始结果；
- 概念权威矩阵；
- 前向依赖回看表；
- 按严重度排序的Finding；
- 源文件哈希；
- 写集外文件零修改证明。

## 9. 停止条件

- 需要直接修改候选或权威架构文档；
- 同一概念存在两份都声称权威且无法按现有规则裁决；
- 需要新增契约范围才能闭合问题；
- 写集外文件需要修改；
- 同一根因两轮BLOCK仍未关闭。

## 10. Done Checklist

- [ ] 三份候选机械核验完成
- [ ] 三份候选语义核验完成
- [ ] 唯一权威矩阵完成
- [ ] 前向依赖回看完成
- [ ] Finding可定位、可判定
- [ ] 无源文档修改
- [ ] 无写集越界

