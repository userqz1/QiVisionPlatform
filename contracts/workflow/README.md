# C-WORKFLOW Gate A 最小范围快照

| 项目 | 值 |
|---|---|
| 版本 | `qivision.workflow.gatea/0.1` |
| 状态 | **APPROVED · DR-WORKFLOW-GATEA-001；不是完整v1.0** |
| 上游 | Data Contract v1.0；DM-1～DM-16已批准 |
| 机器定义 | [`workflow-gatea.schema.json`](./workflow-gatea.schema.json) |
| Registry | [`registries.json`](./registries.json) |
| 状态竞争 | [`state-race-table.json`](./state-race-table.json) |
| Conformance | [`../../tests/contract/workflow/conformance-vectors.json`](../../tests/contract/workflow/conformance-vectors.json) |

## Gate A批准范围

本候选只冻结：Source/Process/Sink角色；端口与无隐式转换；Inspection DAG；Run/Node Execution身份与状态事实；取消、Deadline与显式重试；ExecutionInputSet；七类标准Delivery Profile；DataPublication、PublicationAdmission与PublicationCompletion三种独立机器消息；ExternalEffect与RequiredEvidenceGap事实；Run/Node/Edge事实投影。

它不冻结C++/C ABI/IDL布局、调度线程模型、队列容量、时间数值、插件ABI、Project策略值、RunRecord物理格式或传输实现。Schema中的JSON字段是语言无关规范模型，不表示Runtime内部对象必须使用JSON。

## 开放项处置

| 原开放项 | Gate A处置 |
|---|---|
| WF-OD-01 Job Orchestration完整模型 | **后续归属**：Gate A只批准Inspection DAG；Job完整状态机不阻塞三节点纵向链路 |
| WF-OD-02 端口类型/基数/转换 | **关闭**：Schema固定`data_type_id`、required/cardinality；不允许隐式数值或坐标转换 |
| WF-OD-03 多输入策略 | **Gate A关闭**：必须引用版本化`selection_policy_ref`并记录逐输入决定；不提供平台隐式默认策略 |
| WF-OD-04 取消/超时/重试策略 | **Gate A关闭**：事实与策略引用冻结；次数、退避和时长保留为Project/部署配置 |
| WF-OD-05 Error Model权威 | **关闭**：机器码Registry归C-PROTOCOL；Workflow只占`qivision.workflow.*`命名空间 |
| WF-OD-06 状态竞争 | **关闭**：`state-race-table.json`给出四类Gate A竞争的线性化/事实保留规则，并固定取消终态后的显式Reset再入规则 |
| WF-OD-07 Publication生命周期 | **关闭**：DM-6的Admission/Completion分别投影为Schema中的独立消息类型，并与Registry取值一致；不选择线程/Transport |
| WF-OD-08 External Effect恢复映射 | **Gate A关闭**：ExternalEffect事实由Workflow产生；策略引用归C-PROJECT；传输投影归C-PROTOCOL |

## 变更规则

删除/重命名Registry值、放宽必需字段或改变状态竞争结果属于规范性变化，必须建立新Decision Record；新增独立命名空间扩展不得弱化标准语义。本快照不冻结线程、队列、IDL/ABI、Transport、容量或时长数值。
