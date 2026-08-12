# WI-GATEA-CLOSURE-001 · Gate A 开工收口包

| 项目 | 内容 |
|---|---|
| Work Item | `WI-GATEA-CLOSURE-001` |
| 标题 | 剩余DM与A-102～A-104候选及入口证据收口 |
| 状态 | Human Approved · Decision Records published |
| Builder / Contract Editor | Codex root |
| Reviewer | 原独立Reviewer Round 1 + Round 2有限复审；五个范围最终PASS |
| 依赖 | `main@e44df6b`、Data Contract v1.0、DR-DM-L-001、DR-D8-A-001 |
| 风险等级 | Contract / Concurrency / Release |

## 1. 目标

形成一个可一次性交给Human Architecture Owner审批、但内部仍保持五份独立Decision Record的Gate A开工收口包：DM-E、DM-S、C-WORKFLOW Gate A范围、C-PROJECT Gate A范围和C-PROTOCOL Gate A范围；同时核验十二项Gate A生产实现入口，关闭有仓库证据支持的项目，对需要真实环境、数据或人类角色的项目保持未完成并给出精确制品要求。

## 2. 非目标

- 不代替Human Owner批准，不把Reviewer PASS改写为APPROVED；
- 不实现A-2xx Runtime/Studio生产代码；
- 不冻结Plugin ABI、Recording Format、Buffer ABI、传输库、序列化库、数据库、GPU后端或安全算法；
- 不为容量、Deadline、性能、保留窗口编造数值；
- 不关闭OD-1，也不授权对生产Artifact自动物理删除；
- 不把候选Schema或测试向量宣称为完整契约v1.0。

## 3. 输入与权威依据

| 输入 | 版本/条款 | 用途 |
|---|---|---|
| Data Contract | v1.0 / DC-1～DC-14 | 数据、时间、lineage与ComparisonProfile权威语义 |
| Data Management | v0.1 / DM-L已批准，DM-E/DM-S候选 | 生命周期、交付、执行事实、持久化、Replay |
| Gate A计划 | v0.1 §2、§5～§7 | 入口、A-102～A-104与允许工作边界 |
| 模块边界 | v0.1 | 依赖方向和公共面所有权 |
| 已有最小预候选 | C-WORKFLOW / C-PROJECT / C-PROTOCOL | 稳定条款ID和Conformance靶点 |

发生冲突时停止并报告，不通过Schema或实现反向改写权威语义。

## 4. 写入范围

```yaml
write_set:
  - docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md
  - docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Gate_A_实施准备与任务依赖_v0.1.md
  - docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md
  - docs/architecture/QiVision_模块边界与依赖规则_v0.1.md
  - docs/architecture/QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md
  - docs/architecture/AGENTS.md
  - docs/architecture/README.md
  - docs/architecture/decisions/DR-DM-E-001.md
  - docs/architecture/decisions/DR-DM-S-001.md
  - docs/architecture/decisions/DR-WORKFLOW-GATEA-001.md
  - docs/architecture/decisions/DR-PROJECT-GATEA-001.md
  - docs/architecture/decisions/DR-PROTOCOL-GATEA-001.md
  - contracts/workflow/**
  - contracts/project-schema/**
  - contracts/platform-protocol/**
  - tests/contract/workflow/**
  - tests/contract/project-schema/**
  - tests/contract/platform-protocol/**
  - tools/contract-validation/**
  - docs/gates/preparation/**
  - docs/work-items/WI-GATEA-CLOSURE-001_Remaining_Contracts_and_Entry_Evidence.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-GATEA-CLOSURE-001/**
read_only:
  - docs/architecture/QiVision_Data_Contract_Specification_v1.0.md
  - docs/architecture/decisions/DR-DC-S-001.md
  - docs/architecture/decisions/DR-DC-T-001.md
  - docs/architecture/decisions/DR-DM-L-001.md
  - docs/architecture/decisions/DR-D8-A-001.md
  - docs/modules/**
protected:
  - runtime-cpp/**
  - studio-dotnet/**
  - viewer-native/**
  - plugins/**
  - sdk/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - Directory.Build.props
  - global.json
  - ci/**
```

## 5. 实现约束

- 五个批准范围分别冻结、分别列出条款/决策和排除项；一次人类指令不等于一份模糊的总括批准；
- Schema只编码Gate A最小逻辑面，不复制DataRef、ArtifactRef、DataHeader或其他权威契约的语义；
- Conformance向量必须同时覆盖正向与负向场景，并能由不读取Editor私有说明的Reviewer判定；
- DM-E先关闭`FD-DM16-DM6`，再冻结Workflow的`delivery_profile`机器投影；
- Retention只冻结不可达才删除、Tombstone与dry-run；OD-1未关闭前不得批准生产自动物理删除；
- 任何真实环境、许可来源、硬件或性能信息缺失时保持`NOT_VERIFIED`。

## 6. 验收场景

1. DM索引恰好呈现已批准7项、待批9项；批准草稿不得提前改变该状态；
2. 三份契约候选均有机器可读Schema、语言无关Conformance manifest和正/负样本；
3. Workflow状态竞争、Protocol版本/幂等/事件gap、Project Revision/迁移/绝对路径拒绝均有可判定向量；
4. 五份Decision Record在Human批准前均为DRAFT，批准人、时间与Outcome保持未填；
5. Gate A入口只依据真实制品关闭；环境、数据、硬件或Review Eval没有证据时不得打勾；
6. 全部本地链接、UTF-8、Markdown围栏、JSON解析、引用与治理检查可重复运行。

## 7. 必须运行

```text
JSON parse and reference validation: REQUIRED
Contract vector manifest validation: REQUIRED
Frozen candidate commit/hash validation: REQUIRED
UTF-8 / Markdown links / fences: REQUIRED
DM decision-count and approval-boundary scan: REQUIRED
Gate A entry evidence scan: REQUIRED
Governance write-set/protected-path check: REQUIRED
Product build: NOT APPLICABLE（本工作项不含产品代码）
```

## 8. 完成证据

- 五个候选范围及其不可变commit/SHA-256；
- Schema、向量、样本和条款映射；
- Gate A入口逐项证据/阻塞表；
- 独立Reviewer报告及Finding闭环；
- 最终供Human Owner复制的一次性批准声明。

## 9. 停止条件

- 需要猜测硬件、性能、许可、容量或超时数值；
- 机器Schema与长期语义冲突或形成第二权威；
- 需要修改已批准Data Contract/DM-L/D8-A正文；
- 写集与其他活动工作项重叠且无法隔离；
- 同一根因第二轮仍被Reviewer BLOCK。

## 10. Done Checklist

- [x] DM-E与DM-S候选完成且建议逐项可判定；
- [x] A-102～A-104机器候选和测试向量完成；
- [x] 五份Decision Record草稿绑定候选commit与哈希；
- [x] Gate A入口证据表只反映真实状态；
- [x] 必须验证取得真实结果；
- [x] 独立Reviewer完成；RV-GAC-001～006全部CLOSED，五个范围最终PASS；
- [x] Human Owner完成一次性批准并发布五份Decision Record。

## 11. 独立审查Round 1闭环状态

独立Reviewer对首个冻结候选`75c44413be3d6cf2a2608cdd43b45cee37a10d78`给出：DM-E BLOCK、DM-S BLOCK、C-WORKFLOW BLOCK、C-PROJECT BLOCK、C-PROTOCOL PASS。该候选及其全部哈希已失效，不得用于Human签署。

本轮Builder修复范围严格对应原Finding，不重开编号：

| Finding | 修复结果 | 有限复审靶点 |
|---|---|---|
| RV-GAC-001 | Recording完整性只保留`not-selected/pending/committed/incomplete/failed`一套规范状态；`queued/writing`降为非权威诊断阶段 | 数据模型§4、§11.2 |
| RV-GAC-002 | `PublicationAdmission`与`PublicationCompletion`成为Workflow Schema顶层独立消息，并增加正向样本与WF-CF-10判定 | Workflow正文WF-060、Schema、Registry、向量和样本 |
| RV-GAC-003 | 绝对路径负向样本改为完整Project，仅在Schema治理的`artifact_id`中放入绝对路径 | Project负向样本与验证脚本 |
| RV-GAC-004 | Normal/High Watermark在OD-1关闭前只能评估候选与dry-run，不得物理删除生产Artifact | 数据模型§14.2～14.3 |
| RV-GAC-005 | Schema拒绝与行为拒绝样本使用不同后缀 | Project/Protocol样本名与验证脚本 |
| RV-GAC-006 | `run-state`与`node-state`按Registry投影为Schema枚举，并增加拼写错误负向样本 | Workflow Schema、Registry一致性检查与样本 |

最终修复候选为`782284a2c7eadea5e3d0a177750276304b0e969c`；其Project负向样本额外满足“移除唯一目标缺陷后与正常样本逐对象相同”的敏感性检查。必须以该commit重新生成四组Manifest和五份Decision Record草稿绑定；原Reviewer只需有限复审上述六项及新哈希，不得把C-PROTOCOL的首轮PASS误写为Human Approval。

## 12. 独立审查Round 2最终结论

原独立Reviewer已对最终候选`782284a2c7eadea5e3d0a177750276304b0e969c`和证据绑定提交进行有限复审：

| 范围 | 最终Verdict |
|---|---|
| DM-E（DM-6/9/10/15） | PASS |
| DM-S（DM-7/8/11/12/13） | PASS |
| C-WORKFLOW Gate A | PASS |
| C-PROJECT Gate A | PASS |
| C-PROTOCOL Gate A | PASS |

`RV-GAC-001～006`全部CLOSED；Reviewer确认36个单文件SHA-256与4组Manifest独立复算零不符，并确认最终候选与后续绑定提交之间没有规范源差异。通用JSON Schema 2020-12执行仍为环境能力`NOT_VERIFIED`，但不属于本Work Item §7的REQUIRED检查；Reviewer通过受控目标求值器和变异验证覆盖了本轮Finding涉及的规则，因此判定`EVIDENCE-002`可以关闭。

该PASS在批准发布前只关闭独立语义审查，不自行构成Human Approval。唯一有效的规范输入为`782284a2c7eadea5e3d0a177750276304b0e969c`；后续Human批准已按§13另行发布五份Decision Record。

## 13. Human Approval发布

zqfly以QiVision Architecture Owner身份于`2026-08-12T16:49:47Z`批准最终候选`782284a2c7eadea5e3d0a177750276304b0e969c`。批准分别发布为：

- [DR-DM-E-001](../architecture/decisions/DR-DM-E-001.md)：DM-6、DM-9、DM-10、DM-15；
- [DR-DM-S-001](../architecture/decisions/DR-DM-S-001.md)：DM-7、DM-8、DM-11、DM-12、DM-13；
- [DR-WORKFLOW-GATEA-001](../architecture/decisions/DR-WORKFLOW-GATEA-001.md)：C-WORKFLOW Gate A最小范围；
- [DR-PROJECT-GATEA-001](../architecture/decisions/DR-PROJECT-GATEA-001.md)：C-PROJECT Gate A最小范围；
- [DR-PROTOCOL-GATEA-001](../architecture/decisions/DR-PROTOCOL-GATEA-001.md)：C-PROTOCOL Gate A最小范围。

本次批准只关闭Gate A入口#2与#3。D8-B、OD-1、Plugin ABI、Recording Format、Buffer ABI、具体Transport/Codec、安全算法、GPU后端及具体容量、Deadline、性能数值继续开放；入口#6～#10与#12仍须真实证据，未满足依赖的A-2xx不得启动。
