# REM-004 — Deployment Revision 追溯闭包 RFC v0.1

> 状态：**CANDIDATE / NOT APPROVED**。本文是给单一 Contract Editor 的只读输入，
> 不修改或批准任何长期契约，也不冻结字段布局、序列化或存储实现。

## 1. 结论

推荐采用“两级引用”闭环：

1. RunRecord 记录启动来源和不可变 `execution_snapshot_id`；
2. 经 Deployment 启动时，同时记录精确 `deployment_id + deployment_revision_id`；
3. execution snapshot 由 Project/Deployment 权威存储拥有，固化**实际解析结果**而非版本约束；
4. RunRecord 只投影稳定引用、闭包摘要、解析状态和执行时观察事实，不复制完整 Deployment；
5. 不经 Deployment 启动的 Run 不伪造 Deployment ID，但仍必须绑定不可变 execution snapshot，
   并记录版本化的 `deployment_absence_reason`。

因此 `deployment_revision_id` 可以合法缺失，**可复现执行快照不可缺失**。这条区分既允许开发、
测试或 Replay 等非生产入口，又不会让“不是 Deployment 启动”退化成“本次究竟跑了什么不可知”。

## 2. 权威来源与输入快照

| 输入 | 相关条款 | SHA-256 |
|---|---|---|
| [Project/Recipe Contract 候选](../../../architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md) | PRJ-004～018、PRJ-CT-001～012 | `CDBB53B5AA10F5C554D82DE453AD0F6C4A79DCEE345FC74B22E7410CA96668E0` |
| [Workflow Contract 候选](../../../architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md) | WF-011、RunRecord 事实面 | `580EF3D593D9445ECBD59863BE0C0AD0893BE57B7ADD9393AA21CFF8A9A7384E` |
| [Platform Protocol 候选](../../../architecture/QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md) | PP-403、PP-405、PP-600～602、PP-801 | `1FCA1849C177F57167014FEF93BA6EB85F4EF1258A3D90FEB16ABDB3EC94FC8B` |
| [数据模型与数据管理候选](../../../architecture/QiVision_数据模型与数据管理架构_v0.1.md) | §3、§9、§10、§13～15 | `6F64EFAFE0ECA1A8E5AA2BD78A3E0C71458478F630B61212C6FFEA5D5EC5BC46` |
| [Data Contract v1.0](../../../architecture/QiVision_Data_Contract_Specification_v1.0.md) | `snapshot_id`、lineage 边界 | `0DA48B1DD582BC96F14ADF6DF82DBD0F6AD08945322D05016FC22B9522FDA4AD`（本RFC原始候选输入） |

表中 SHA-256 保留本RFC起草时的原始候选输入身份，不表示当前文件字节。此后 Data Contract v1.0、DM-1～16及Workflow/Project/Protocol Gate A最小范围已经分别批准；本文仍只是部署来源追溯的候选RFC，不扩大这些批准范围，也不自行获得批准。

## 3. 当前缺口

现有候选分别说明：Deployment Revision 是已解析的不可变闭包、Run 必须冻结 Project/Workflow/
Recipe/资源快照、RunRecord 要记录插件/算法/模型版本。但缺少一条端到端关联规则：

```text
run_id
  -> 启动来源
  -> deployment_revision_id? + execution_snapshot_id
  -> 实际解析的插件/资源/策略闭包
  -> 激活时能力与信任判断
  -> 可验证的摘要与保留根
```

若只记录 `deployment_id`，同名 Deployment 的 Revision A/B 会混淆；若只记录配置显示名称或版本
约束，后续解析可能得到不同插件；若把完整 Deployment 复制进 RunRecord，则出现两个都声称权威的结构。

## 4. 候选语义模型

以下名称只表达逻辑事实，不承诺物理字段：

```text
RunLaunchProvenance
├── launch_origin_kind
├── execution_snapshot_id
├── execution_snapshot_digest
├── deployment_id?                  # 仅经 Deployment 启动
├── deployment_revision_id?         # 与 deployment_id 同时出现/缺失
├── deployment_absence_reason?      # 未经 Deployment 启动时必填
├── provenance_resolution_status
└── activation_observation_ref?

ExecutionSnapshot (Project-owned)
├── project_revision_id
├── workflow_revision_id
├── recipe_revision_ids[]
├── policy_revision_ids[]
├── resolved_plugin_bindings[]
├── resolved_resource_bindings[]
├── capability_requirement_profile_ref
├── deployment_integrity_and_trust_ref?
└── closure_digest

ActivationObservation (execution fact)
├── target/runtime identity + version
├── observed_capability_snapshot_ref/digest
├── capability_match_result
├── trust_evaluation_ref/digest + result
└── activation_time / evaluator version
```

### 4.1 必须同时成立的不变量

- `deployment_id` 与 `deployment_revision_id` 必须同时出现或同时缺失；禁止只记录逻辑 ID。
- `execution_snapshot_id` 对所有已开始 Run 必填；Run 启动后不得指向“latest/current”。
- 经 Deployment 启动时，execution snapshot 必须与该 Deployment Revision 的闭包摘要匹配。
- 未经 Deployment 启动时必须有结构化缺失原因；缺失原因不等于允许列表，允许哪些入口仍由产品/Project Policy 决定。
- 插件记录**实际解析出的稳定插件/包身份和版本**，不能只记 `>=1.2` 之类约束。
- 资源记录资源 Revision 与 `ArtifactRef`/等价权威引用，不记录本机路径。
- 能力要求与激活时观察分开：要求属于 Project/Deployment，观察结果属于执行事实。
- 信任策略、签名声明与激活时验证结果分开；后续信任根变化不得改写历史 RunRecord。
- 任何引用无法解析或摘要不匹配时返回 `unavailable`/`integrity-failed` 等显式状态，禁止把它解释为“未使用 Deployment”。

### 4.2 非 Deployment 启动

本文不替 Owner 决定开发运行、测试夹具、Replay、SDK 临时运行等哪些入口进入正式产品。无论允许集合如何，
一个合法的非 Deployment Run 必须满足：

1. `deployment_id` 和 `deployment_revision_id` 均缺失；
2. `deployment_absence_reason` 是版本化代码，不是自由文本唯一依据；
3. 启动前解析并冻结 execution snapshot；
4. RunRecord 持久化 snapshot 引用、摘要和激活观察；
5. 该模式的权限、可用于生产与否由 Project/Runtime Policy 显式判定。

如果启动时无法冻结 execution snapshot，应在产生外部副作用前拒绝，而不是生成不可追溯 Run。

## 5. 四类闭包事实的唯一权威

| 事实 | 唯一权威 | RunRecord 投影 | Protocol 投影 |
|---|---|---|---|
| Deployment/Project/Workflow/Recipe Revision | Project Contract / 不可变 snapshot | 精确引用 + closure digest | 原样投影引用与解析状态 |
| 实际插件闭包 | Project-owned resolved binding；插件身份语义由 Plugin Contract 消费/补齐 | snapshot 引用；必要时实际绑定摘要 | 查询摘要，不重新定义插件结构 |
| 资源闭包 | Project resource binding + Data/DM `ArtifactRef` | snapshot 引用 + 完整性/可用性状态 | `ArtifactRef` 按其权威编码投影 |
| 能力要求 | Project/Deployment | requirement profile 引用 | Capability Service 提供观察快照 |
| 激活时能力观察 | Runtime execution fact | observation ref/digest + match result | 状态/诊断查询投影 |
| 信任声明/策略 | Project/Deployment | trust policy/statement 引用 | 不复制签名结构 |
| 激活时信任判断 | Runtime/安全验证组件的执行事实 | evaluation ref/digest + result | 只投影结果、原因和审计入口 |

RunRecord 不保存第二份资源列表或插件 Schema；它保存“这次 Run 引用了哪个不可变闭包、闭包摘要是什么、
激活时实际观察结果是什么”。Project 数据丢失时，RunRecord 仍能证明自己原先引用了什么并报告不可解析，
但不能凭一份不完整投影重造权威 Deployment。

## 6. 方案比较

| 方案 | 优点 | 失败模式 | 判断 |
|---|---|---|---|
| A. 只存 `deployment_revision_id` | 最小 | 非 Deployment 无法表达；存储损坏后缺少摘要；激活观察不可追溯 | 不足 |
| B. RunRecord 内嵌完整 Deployment 闭包 | 单记录看似自包含 | 复制 Project-owned 结构、记录膨胀、迁移双写、两份真相漂移 | 拒绝 |
| C. Revision + execution snapshot 引用/摘要 + activation observation | 同时覆盖 Deployment/非 Deployment；唯一权威清晰；可审计不可解析 | 需要 snapshot 保留根和解析服务 | **推荐候选** |

方案 C 的代价应被显式接受：execution snapshot 必须参与 Retention/GC 根集合；Protocol 查询可能返回
“引用存在但当前不可解析”；Project Contract 与 RunRecord Schema 需要共同的 Conformance 向量。

## 7. 生命周期与失败语义

| 场景 | 必须行为 |
|---|---|
| Deployment Revision A 激活后发布 B | 已启动 Run 仍引用 A；新 Run 只有显式激活 B 后才能引用 B |
| 同一 `deployment_id` 的 A/B 并行 Run | 各自记录精确 Revision 与 snapshot；查询不得用逻辑 ID 合并覆盖 |
| 插件约束解析为新版本 | 产生新 Deployment Revision/execution snapshot；不得让旧 Revision 行为静默变化 |
| 激活时能力不匹配 | 在副作用前拒绝；记录 match result 和观察快照引用 |
| 信任验证失败或未知 | 按显式策略拒绝/降级；历史结果不可被后续信任根变化重写 |
| snapshot 引用存在但制品缺失 | `provenance_resolution_status=unavailable`；不得改写为无 Deployment |
| snapshot 摘要不匹配 | `integrity-failed`，停止解析并产生审计事件 |
| Runtime 在 Started 后崩溃 | 恢复的 incomplete Run 仍保留同一 launch provenance |

## 8. 下游 Contract Editor 落地顺序

1. **Project Editor**：补 Deployment Revision → execution snapshot 的闭包、非 Deployment 缺失原因位置和 snapshot 保留责任；不选物理编码。
2. **Workflow Editor**：Run 启动事实引用 `execution_snapshot_id`，经 Deployment 时携带精确 Revision；不拥有闭包结构。
3. **RunRecord/DM Editor**：持久化 launch provenance、摘要、解析状态与 activation observation 引用；不复制 Project 结构。
4. **Protocol Editor**：投影稳定引用、状态和诊断入口；遵守 PP-801，不重新定义 Project/RunRecord 字段。
5. **Conformance Editor**：以同一组跨契约向量验证，不允许各规格各自造样本后声称一致。

这是一条有依赖边的顺序，不能让四个 Editor 同时改候选正文。

## 9. Conformance 向量

| ID | 输入 | 预期 |
|---|---|---|
| REM004-CT-01 | 同一 deployment_id，Revision A/B 各启动一次 | 两个 RunRecord 精确区分 Revision 与 closure digest |
| REM004-CT-02 | A 启动后 Studio 修改工作副本 | A 的 snapshot、插件和资源闭包不变 |
| REM004-CT-03 | A/B 使用不同插件解析结果 | 每个 Run 可回查实际插件稳定 ID、版本及包/制品引用 |
| REM004-CT-04 | A/B 使用不同模型或标定资源 | 每个 Run 可回查对应 resource revision 与 ArtifactRef |
| REM004-CT-05 | 能力要求相同、目标 capability snapshot 不同 | 要求与观察分开记录，match result 可解释 |
| REM004-CT-06 | 同一包在两个信任策略/时刻验证 | 历史 trust evaluation 不被后来状态覆盖 |
| REM004-CT-07 | 合法非 Deployment 启动 | Deployment 两字段均缺失；reason + execution snapshot 必填 |
| REM004-CT-08 | 非 Deployment 且无法冻结 snapshot | 在外部副作用前拒绝 |
| REM004-CT-09 | snapshot 制品丢失 | RunRecord 返回 unavailable，不伪装成无 Deployment |
| REM004-CT-10 | snapshot 摘要被篡改 | integrity-failed；不返回部分闭包冒充成功 |
| REM004-CT-11 | Runtime 崩溃恢复 incomplete Run | launch provenance 保持不变 |
| REM004-CT-12 | Protocol 查询 A/B | DTO 只投影权威引用/状态，结果与 RunRecord 一致 |

## 10. Contract Editor 必须回看的开放点

这些不是本 RFC 要求用户现在选择的产品决策：

- execution snapshot 是专用不可变 Revision 还是由 ArtifactRef 承载的 Manifest；
- closure digest 的规范化描述与算法版本放在哪个下游 Schema；
- `deployment_absence_reason` 的最终稳定枚举及哪些模式允许进入生产；
- capability/trust observation 的保留期与审计访问权限；
- snapshot 无法解析时哪些查询仍可返回安全摘要。

无论怎样选择，§4.1 的身份、成对出现、不可变、唯一权威和显式失败不变量不能被破坏。

## 11. 评审结论模板

```text
Reviewer status: PASS / BLOCK / NOT_VERIFIED
Source hashes verified:
Authority ownership conflicts:
Unresolved contract ambiguity:
Required Contract Editor changes:
Human decision required (if any):
```
