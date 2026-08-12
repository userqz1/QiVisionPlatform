# QiVision Platform Protocol 最小预候选

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.1 |
| 状态 | **A-104 Gate A最小范围已批准：DR-PROTOCOL-GATEA-001；不是完整Platform Protocol v1.0** |
| 日期 | 2026-08-12 |
| 规格等级 | 五项长期契约之一的预候选骨架 |
| 权威范围 | Studio、Operator、Platform SDK、诊断 CLI 与 Runtime 之间的服务面、会话、能力协商、错误、命令和事件语义 |
| 上游架构 | [总体架构设计 v0.4](./QiVision通用视觉平台_总体架构设计_v0.4.md) |
| 实施专题 | [WPF 与 C++ Runtime 技术方案](./QiVisionStudio_WPF与CPlusPlusRuntime技术方案_v0.1.md) |
| 直接依赖 | [Data Contract v1.0](./QiVision_Data_Contract_Specification_v1.0.md) · [数据模型与数据管理架构候选](./QiVision_数据模型与数据管理架构_v0.1.md) |
| 模块边界 | [模块边界与依赖规则](./QiVision_模块边界与依赖规则_v0.1.md) |
| 提升工作项 | [Gate A A-104](./QiVision_Gate_A_实施准备与任务依赖_v0.1.md) |
| 机器候选 | [`contracts/platform-protocol`](../../contracts/platform-protocol/README.md) · [Conformance向量](../../tests/contract/platform-protocol/conformance-vectors.json) |

> **阅读边界**：本文与`contracts/platform-protocol/**`共同构成由[DR-PROTOCOL-GATEA-001](./decisions/DR-PROTOCOL-GATEA-001.md)批准的A-104 Gate A最小范围快照，不是完整Platform Protocol v1.0。JSON Schema是语言无关逻辑模型，**不选择JSON线上编码**。所有`PP-xxx`是稳定条款ID，机器投影不得反向改写本文语义。
>
> **依赖边界**：DC-1～DC-14已由Data Contract v1.0冻结；DM-1～DM-16分别由[DR-DM-L-001](./decisions/DR-DM-L-001.md)、[DR-DM-E-001](./decisions/DR-DM-E-001.md)与[DR-DM-S-001](./decisions/DR-DM-S-001.md)批准。A-104仅按DR-PROTOCOL-GATEA-001列出的逻辑范围生效；不批准Transport/Codec、安全算法、大数据分块或完整命令面，也不单独授权A-2xx生产实现。

---

## 1. 权威范围与明确非范围

### 1.1 本规格拥有的语义

- **PP-001**：Platform Protocol 是 Debug Runtime 与 Production Runtime 共用的、与宿主形态无关的客户端—Runtime 契约；两种 Host 可以有不同生命周期、权限和调试能力，但不得各自发明一套协议语义。
- **PP-002**：本规格拥有 handshake、capability、session、request、structured error、command、event、preview control、result access 与 diagnostic access 的跨进程语义。
- **PP-003**：Runtime 端 `R-PROTOCOL` 只把协议 DTO 映射到公开 Runtime Application Port；不得直接调用具体节点、算法、设备 SDK 或 Workflow 私有实现。
- **PP-004**：Studio `S-CLIENT`、Platform SDK、Operator Gateway 和 `qivision-devicectl` 必须复用本规格的共同语义；WPF ViewModel、CLI 参数和各语言异常类型不是协议权威。
- **PP-005**：机器可读 Schema/IDL 与语言无关 Conformance 向量最终执行本文语义；在 A-104 完成前，它们尚不存在，本文不得被解释为已冻结物理编码。

### 1.2 本规格不拥有的内容

- **PP-010**：本文不定义 Data Contract 的单位、坐标、时间、来源、类型与数值等价语义，只引用经批准的 C-DATA 快照。
- **PP-011**：本文不定义 Workflow 的节点、端口、DAG、状态迁移、取消或重试规则；协议只暴露 C-WORKFLOW 的受控投影。
- **PP-012**：本文不定义 Project/Recipe/Deployment Schema，也不以协议 DTO 替代 C-PROJECT。
- **PP-013**：本文不定义 Plugin SPI/ABI、Algorithm C ABI、Runtime 私有调用、共享内存 ABI 或 `BufferRef` 布局。
- **PP-014**：本文不选择 gRPC、HTTP、WebSocket、命名管道、套接字或其他传输，不选择 JSON、Protobuf、FlatBuffers 或其他序列化，也不选择认证、加密、压缩、哈希或证书算法。
- **PP-015**：本文不承诺 exactly-once 网络交付，不把连接仍存在等同于 Runtime 健康，也不把一次传输成功等同于外部物理副作用生效。

---

## 2. 抽象端点与协议上下文

以下结构是**逻辑字段集合**，不声明字段编号、字节布局、可空编码或线上消息形状。

```text
ProtocolContext
├── negotiated_protocol_version
├── server_instance_id
├── session_id
├── request_id / command_id? / causation_id?
├── timeout_or_expiry_semantics
├── capability_epoch
└── security_context_reference
```

- **PP-020**：每个已建立会话中的请求必须可确定 `request_id`、`session_id`、协商后的协议版本与超时/失效语义；服务端响应和派生错误必须能关联原请求。
- **PP-021**：`server_instance_id` 必须区分 Runtime 服务实例或启动周期。客户端不得在实例变化后假定旧会话、旧订阅、旧游标或旧命令去重状态仍然有效。
- **PP-022**：`request_id` 只用于关联一次请求与响应，**不构成幂等键**；具有副作用或可能重试的命令必须使用独立、作用域明确的 `command_id`/`idempotency_key` 语义。
- **PP-023**：跨机器超时不得直接比较两个主机的单调时钟数值。A-104 必须把请求等待预算、服务端本地 Deadline 与业务/Actuation Deadline 分开编码和测试。
- **PP-024**：未知的可选字段必须可忽略；未知的必需语义、命令类型或 Feature 必须显式拒绝，禁止猜测、默认启用或静默降级。

---

## 3. Handshake、版本与能力协商

### 3.1 Handshake

```text
ClientHello (logical)
├── supported_protocol_versions
├── requested_features
├── client_kind / client_build
└── requested_session_action

ServerHello (logical)
├── accepted | rejected
├── selected_protocol_version?
├── negotiated_features?
├── server_instance_id / runtime_build?
├── capability_epoch?
└── structured_error?
```

- **PP-100**：任何业务请求前必须完成 handshake，并得到唯一的协议版本和 Feature 集合；连接建立本身不代表协议可用。
- **PP-101**：Platform Protocol 同 Major 才允许继续协商共同 Minor 与 Feature；没有共同 Major 时必须拒绝连接并返回结构化原因和可用时的升级建议。
- **PP-102**：Minor 协商取双方明确支持的共同语义，不得仅比较版本字符串后假定所有 Feature 可用。
- **PP-103**：客户端发送命令前必须检查已协商 Capability；服务端仍须独立校验。缺失 Capability 必须返回显式错误，不得用旧行为静默代替。
- **PP-104**：握手拒绝不得创建可执行命令的业务会话；是否允许受限诊断以及其授权边界属于 A-104 待定项。

### 3.2 Capability

```text
CapabilitySnapshot (logical)
├── capability_epoch
├── protocol_version / features
├── data_contract_version
├── workflow_contract_version
├── project_schema_versions
├── plugin_host_api_version / plugin_capabilities
├── device_capabilities
├── accelerator_capabilities
└── service_limits / availability
```

- **PP-120**：Capability Service 必须提供协议、Project Schema、Plugin Host API、插件、设备与加速器能力，并能声明服务是否可用；Data/Workflow 契约版本在相应快照存在后纳入。
- **PP-121**：CapabilitySnapshot 必须带可比较的 `capability_epoch` 或等价版本。会话期间能力变化必须产生显式事件或使旧 epoch 的相关命令明确失败。
- **PP-122**：能力可以因 Host 模式、许可证、运行状态和授权上下文而不同；客户端不得从产品版本号推断未返回的能力。
- **PP-123**：Feature 标识、参数与限制必须进入单一机器可读权威定义；Studio、SDK 和 Runtime 不得各自维护同名枚举。
- **PP-124**：Capabilities 可以按权限裁剪，但不得把“未获授权”伪装成“协议不支持”而破坏诊断；对外暴露程度与防信息泄漏策略由后续安全条款确定。

---

## 4. 安全上下文与会话

### 4.1 安全边界

- **PP-140**：远程 Production Runtime 的控制、项目/配方修改、在线参数修改和调试能力必须经过认证、授权与审计；本文不选择认证或加密算法。
- **PP-141**：协议会话必须引用一个可审计的安全上下文；`session_id` 本身不是凭证，也不得被当作授权证明。
- **PP-142**：权限拒绝必须使用结构化 Error，且不得执行部分副作用。诊断、Capability 和错误细节必须遵守同一信息披露策略。

### 4.2 Session Service

```text
SessionDescriptor (logical)
├── session_id
├── server_instance_id
├── host_mode: debug | production
├── state
├── negotiated_protocol_version / capability_epoch
├── security_context_reference
└── resume_metadata / expiry_semantics
```

- **PP-200**：Session Service 至少支持创建、恢复和显式关闭会话；会话的保持期、并发数与失效策略必须被能力描述或明确拒绝，不能由客户端猜测。
- **PP-201**：网络断开不等于显式关闭会话。Production Runtime 的 Job 生命周期独立于 Studio 连接；客户端重连后必须先恢复或重建会话，再决定如何同步状态。
- **PP-202**：Debug 会话归 Studio 调试生命周期所有，但 Runtime 子进程回收属于 Host 策略；Platform Protocol 只报告会话关闭/失效事实，不把 Windows Job Object 等宿主机制写入契约。
- **PP-203**：会话恢复必须校验 `server_instance_id`、安全上下文、协议版本和恢复能力。无法恢复时返回明确结果与当前快照入口，不得假装延续旧订阅或盲目重复命令。
- **PP-204**：同一 Runtime Core 在 Debug/Production Host 下共享请求、错误、命令和事件语义；模式差异只能通过 Capability、权限和明确状态表达。

---

## 5. Request、Response 与 Error

### 5.1 请求/响应

- **PP-300**：每个请求必须得到成功响应、结构化失败或可判定的超时/连接终止；客户端等待超时不等价于服务端操作未执行。
- **PP-301**：查询请求必须声明分页/游标或有界结果语义；任何实现不得默认返回无界日志、RunRecord、设备或插件集合。
- **PP-302**：取消一个客户端等待不得自动取消已接受的业务命令。命令取消必须使用 C-WORKFLOW/Runtime 明确允许的命令语义并返回独立结果。
- **PP-303**：响应必须携带或隐式绑定与请求一致的 `request_id`、会话和协议上下文；跨会话复用 `request_id` 不得被解释为同一请求。

### 5.2 结构化错误

```text
Error (logical)
├── code
├── category
├── severity
├── message
├── details
├── source
├── request_id / operation_id
├── recoverable
├── suggested_action
└── native_diagnostic_ref?
```

- **PP-320**：跨语言错误必须至少表达上述字段；机器行为依据稳定 `code/category` 和明确状态，不得解析 `message` 文本。
- **PP-321**：C++ 异常、堆栈、设备 SDK 原文和文件路径不得作为唯一错误语义或未经治理直接展示给最终用户；完整工程诊断通过受控 `native_diagnostic_ref` 获取。
- **PP-322**：未知错误码按所属 Major 的“未知错误”规则处理并保留原码；不得映射为成功或随意重试。
- **PP-323**：`recoverable=true` 只表示存在声明的恢复动作，不自动授权客户端重试。重试还必须满足命令幂等性、Deadline、当前状态与权限条件。
- **PP-324**：共享 Error Model 的机器可读定义只能有一个权威写者；C-PROTOCOL 引用该定义，C-WORKFLOW、SDK 和 Studio 不得复制出兼容性不同的枚举。

---

## 6. Command 与 Event

### 6.1 命令

```text
Command (logical)
├── command_id / request_id
├── command_type
├── target / expected_state_or_revision?
├── idempotency_scope?
├── operation_deadline?
└── payload governed by owning contract
```

- **PP-400**：Gate A 最小命令面至少覆盖 Runtime/Run 的 start、stop、cancel、reset 以及所需的状态查询；Project、Device 和 Debug Service 的完整命令集不在本预候选中冻结。
- **PP-401**：命令“已接受”与“已完成”必须分开。接受响应只证明 Runtime 已接管请求；最终状态由 Command Outcome、Run/Node 状态或正式事件表达。
- **PP-402**：具有副作用或可能自动重试的命令必须声明幂等策略、去重作用域和过期规则；没有幂等保证时，断线后的结果必须允许 `unknown`，不得盲目重发。
- **PP-403**：状态前置条件、目标 Revision 和权限不满足时必须在产生副作用前失败；并发修改冲突不得以 last-write-wins 静默覆盖。
- **PP-404**：Platform Protocol 不重新定义 C-WORKFLOW 的状态、取消、超时或重试语义，只传输其稳定标识、状态事实和允许的操作。
- **PP-405**：Runtime/Run 状态查询必须返回可关联 `server_instance_id`、状态 Revision/epoch 和适用 Run 的一致快照；客户端不得把不同时间取得的局部字段拼成一个未经声明的一致状态。

### 6.2 事件、订阅与恢复

```text
EventEnvelope (logical)
├── event_id / event_type
├── event_stream_id / sequence
├── session_id? / run_id? / node_execution_id?
├── causation_id? / correlation_id?
├── occurred_time
├── payload governed by owning contract
└── delivery_metadata
```

- **PP-420**：事件必须有稳定身份，并只在声明的 `event_stream_id` 内提供顺序；不同事件流之间没有隐含全局总序。
- **PP-421**：客户端必须容忍重复事件并按 `event_id`/声明键去重；协议不得暗示网络订阅 exactly-once。
- **PP-422**：订阅恢复必须携带游标或等价位置。若服务端无法覆盖断线区间，必须返回显式 gap 与获取当前快照的入口，禁止把残缺历史伪装为连续。
- **PP-423**：事件发生时间引用经批准的 Data/Runtime 时间语义并携带其时钟域或质量上下文；不得把网络接收时间冒充事件发生时间。
- **PP-424**：状态、错误、结果、诊断和 Preview 可以使用不同的交付 Profile、保留窗口与队列预算；这些差异必须通过 Capability/订阅描述可见，不能共享一个隐式默认值。

---

## 7. 控制面与大数据面分离

- **PP-500**：Handshake、Capability、Session、Command、状态、错误和订阅管理属于控制面；图像、DepthMap、PointCloud、大型诊断包和 Recording 载荷属于大数据面或 Artifact 访问面。
- **PP-501**：控制消息可以携带小型结果摘要、`DataRef`、`ArtifactRef`、PreviewDescriptor 与受控获取票据，但不得默认内联完整图像、点云或 Recording 大 BLOB。
- **PP-502**：控制面和大数据面可以由同一产品能力承载，也可以使用不同物理通道；无论实现如何，二者必须有独立的大小、队列、流控、超时和可观测预算。
- **PP-503**：大数据面变慢、断开或无订阅者不得阻塞 Inspection/Actuation 关键路径，也不得使 Production Buffer 因跨进程 Viewer 长期持有而耗尽。
- **PP-504**：本机共享内存、远程 LOD、压缩与 GPU 共享资源均属于后续 Transport/Preview 实现选择；它们必须遵守同一 Data/Preview 语义，不得进入协议 Major 的默认承诺。

---

## 8. Preview Service 最小语义

```text
PreviewSubscription (logical)
├── subscription_id
├── source_selector
├── accepted_data_types / fields
├── roi / lod / point_budget preferences?
├── update_policy
└── negotiated_limits

PreviewDescriptor (logical)
├── preview_id / subscription_id / sequence
├── source_data_ref
├── data_type / shape / selected_fields
├── roi / lod / reduction metadata
├── acquisition_reference
├── expiry / validity
└── drop_or_gap_metadata?
```

- **PP-520**：Preview 订阅是 best-effort、容量有界、允许 latest-wins 的观察能力；丢帧、覆盖和订阅端停滞必须可统计，但不得改变生产结果。
- **PP-521**：`PreviewDescriptor` 必须区分源 `DataRef` 与预览派生物，并显式记录 ROI/LOD/字段裁剪等变换；预览不得冒充权威原始数据。
- **PP-522**：`acquisition_reference` 是受 Capability、会话和有效期约束的协议数据面引用，不是 DataRef，也不得直接暴露 Production Pool 的 `BufferRef` 或租约。
- **PP-523**：Gate A 默认先复制/降采样到独立 Preview Pool 或会话导出区，再进行后续压缩、IPC 或 GPU 上传；Viewer/Transport 不得跨进程持有 Production Lease。未来零拷贝路径必须使用独立、有界且可整体隔离的 Preview/Export 资源并经 Capability 显式协商，不能把 Production Lease 包装成协议引用。
- **PP-524**：慢、停止或断开的 Viewer 只导致 Preview 丢弃/覆盖/订阅结束；Runtime 的生产吞吐、RunRecord 与正式结果不得依赖 Viewer 确认。
- **PP-525**：PreviewDescriptor 过期、序列跳跃或获取失败必须显式可辨认；客户端不得把旧预览与新 Run/新 source_data_ref 错配。

---

## 9. Result Service 与正式运行事实

- **PP-600**：Result Service 至少支持按 `run_id` 查询终态/当前摘要，并允许订阅正式结果事件；RunRecord 的完整模型由其权威规格拥有，协议只定义访问与投影。
- **PP-601**：结果响应存摘要和 `DataRef`/`ArtifactRef`，不嵌入图像或点云大 BLOB。载荷未保留时必须返回 `not-retained` 及原因，不得提供看似有效但不可解析的引用。
- **PP-602**：`ArtifactRef` 只有在 Artifact Manifest 成功发布后才能对外返回为有效引用；临时写入或 incomplete 数据不得冒充成功 Artifact。
- **PP-603**：Result Notification 是 SDK、Operator、MES/SCADA 的非 Actuation 通知路径，必须与 PLC/机器人所需的 Actuation Result 区分；通知重试或 Durable Outbox 不得阻塞 Actuation Deadline。
- **PP-604**：外部副作用必须投影 `ExternalEffectRecord` 的确认层级与状态；`transport`、`command_accepted` 和 `physical_effect` 不得折叠，确认丢失时允许且必须保留 `unknown`。
- **PP-605**：`RequiredEvidenceGapAfterActuation` 是可查询、可订阅、可审计的正式事件，必须关联 Run、External Effect、Recording Policy 与缺失范围；不能降级为普通日志或只有 `run_state=failed`。
- **PP-606**：Run 终态、Recording 完整性、External Effect 状态必须保持正交，不得压缩成单一成功/失败枚举。
- **PP-607**：协议传输数值结果不赋予其跨平台“相等”含义。需要做等价声明时必须引用经批准、版本化的 ComparisonProfile；不得引入平台全局隐式容差。

---

## 10. Diagnostic Service 最小语义

- **PP-700**：Diagnostic Service 至少暴露结构化日志、指标、错误记录与诊断包引用，并支持按时间、组件、Run、request/command、severity 的有界过滤。
- **PP-701**：日志/指标允许按声明策略聚合、采样或丢弃；正式 Error、Run 终态、ExternalEffect 与 `RequiredEvidenceGapAfterActuation` 不得仅依赖日志保存。
- **PP-702**：大型转储、追踪和诊断包通过 ArtifactRef 或受控数据面获取，不得内联到无界控制响应。
- **PP-703**：诊断记录必须携带 Runtime/服务实例和版本，能关联 `request_id`、`command_id`、`run_id` 或 `node_execution_id` 中适用的标识。
- **PP-704**：诊断访问必须服从权限、审计、脱敏和保留策略；`native_diagnostic_ref` 是受控引用，不是任意本机路径读取能力。
- **PP-705**：诊断订阅中断后的 gap 必须可辨认。系统不得因日志连续性缺失而宣称正式业务事件也缺失，二者使用独立交付语义。

---

## 11. 上游依赖台账

本表登记A-104如何消费已批准的DC/DM上游；C-PROTOCOL自身只在[DR-PROTOCOL-GATEA-001](./decisions/DR-PROTOCOL-GATEA-001.md)列出的Gate A范围内生效。

| 上游来源 | 影响的协议条款 | A-104 所需落地 |
|---|---|---|
| DC-1 ~ DC-12 | PP-010、PP-423、PP-501、PP-521、PP-607 | 使用唯一 C-DATA 类型/单位/坐标/无效值/时间/精度定义；协议 Schema 只编码，不复制语义 |
| DC-13 | PP-420、PP-521、PP-600 ~ PP-601 | DataHeader、producer、lineage 与多输入实际来源的协议投影和往返向量 |
| DC-14 | PP-607 | ComparisonProfile ID/版本的引用位置和不允许隐式容差的负向测试 |
| DM-4、DM-5、DM-14 | PP-502 ~ PP-525 | Preview/Export Session 与 Production Lease 隔离；跨进程过期不等于安全回收 |
| DM-6、DM-9、DM-10、DM-15 | PP-402、PP-424、PP-603 ~ PP-606、PP-701 | delivery profile、ExternalEffect、unknown、RequiredEvidenceGapAfterActuation 与崩溃恢复事件 |
| DM-7、DM-8 | PP-501、PP-601 ~ PP-602、PP-702 | ArtifactRef 编码、not-retained、Manifest 发布后引用才有效 |
| DM-16 | PP-520 ~ PP-524 | Protocol Preview Adapter 消费 DataPublicationPort 的投影；不得把内部 scoped acquisition capability 原样暴露给客户端 |

依赖处理规则：

- **PP-800**：来源 Decision Record 批准后，A-104 必须记录所消费的不可变快照/版本；来源候选变化时重新评估对应条款和 Conformance 向量。
- **PP-801**：协议不得复制 `DataRef`、`ArtifactRef`、DataHeader、ExternalEffectRecord 或 Workflow State 的权威字段定义；机器可读定义应引用或生成自唯一来源。
- **PP-802**：若来源规格尚未给出可编码的字段/枚举，A-104 必须登记为阻塞项或使用明确的 provisional namespace；不得由协议 Editor 私自补齐后反向固化来源契约。

---

## 12. 明确待定项

以下问题必须在 A-104 或后续独立 ADR/RFC 中有可定位结论。它们当前**不是默认选择**：

| ID | 待定项 | A-104 前是否必须关闭 |
|---|---|---|
| PP-OD-01 | 机器可读 Schema/IDL 的形式、字段编号与代码生成链 | Gate A已用逻辑JSON Schema关闭；线格式/字段编号/代码生成待Transport ADR，不改变逻辑语义 |
| PP-OD-02 | 控制传输与本机/远程通道实现 | 否；A-104 只需可替换 Transport 接口和测试 Transport |
| PP-OD-03 | 序列化、压缩和大数据面分块实现 | 否；必须保留能力协商和独立预算 |
| PP-OD-04 | 认证、加密、凭据与证书算法 | 否；A-104 必须保留 SecurityContext/授权/审计语义，不得伪造生产安全完成度 |
| PP-OD-05 | Session 保持期、订阅保留窗口、游标存储和并发上限 | Gate A关闭：Capability必须返回有界数值与游标保持语义；不编造统一默认数值 |
| PP-OD-06 | 请求等待预算、服务端本地 Deadline 与业务 Deadline 的机器编码 | Gate A关闭：相对`request_budget_ns`与`operation_budget_ns`分离；不跨主机传单调钟绝对值 |
| PP-OD-07 | Feature ID、Error Code、Event Type 和 Command Type 的命名空间及唯一写者 | 由`contracts/platform-protocol/namespaces.json`关闭，C-PROTOCOL为Registry唯一写者 |
| PP-OD-08 | 查询分页、流控、限额与超限错误码 | Gate A关闭：limit/cursor + Capability上限 + Registry结构化错误；具体数值能力化 |
| PP-OD-09 | 受限握手失败诊断、能力裁剪与信息披露策略 | 否；生产发布前必须关闭 |
| PP-OD-10 | Debug/Device/Project Service 的完整命令面 | 否；Gate A 只冻结本规格列出的最小面 |

待定项关闭不能暗中新增产品承诺。若选择会改变五项长期契约、信任边界或兼容规则，必须单独进入人类评审，而不是在协议实现中顺手决定。

---

## 13. A-104 提升条件

本预候选只有同时满足下列条件，才可提升为 **A-104 可评审候选快照**：

1. `PP-xxx` 条款完成 Contract Editor 自检和独立 Sol XHigh Reviewer 审查，所有 BLOCK 已关闭或按治理规则升级；
2. DC-1 ~ DC-14 与 Gate A 依赖的 DM-1 ~ DM-16 已有人类 Decision Record，并在 §11 绑定精确快照；
3. handshake、capability、session、request/error、command/event、preview、result、diagnostic 均有机器可读候选定义，且不复制 Data/Workflow/Project 的权威语义；
4. Version Model、Error Model、DataTypeId/Event/Command 命名空间均有唯一权威文件和写者；
5. C++ Runtime Server 与非 WPF Platform Client 可以从同一候选定义生成或实现兼容 DTO；WPF 不出现在协议依赖中；
6. §14 的最小 Conformance 场景有语言无关向量、可执行入口和可审计 Evidence Pack；
7. 大数据面测试确认完整图像/点云不进入默认控制消息，Preview 慢/停/断不反压生产；
8. 候选快照记录版本、哈希、来源依赖、已关闭待定项和仍需 ADR/RFC 的实现选择。

**提升与批准分开。** A-104 Reviewer的PASS已由Human Contract Owner通过[DR-PROTOCOL-GATEA-001](./decisions/DR-PROTOCOL-GATEA-001.md)转化为Gate A可消费快照；该有限范围批准不等于完整Platform Protocol v1.0已经发布，也不自动批准未来服务面、传输实现或更广兼容承诺。

当前工作项已形成逻辑Schema、命名空间Registry、样本与PP-CT-01～16语言无关向量，并已完成DM-E/DM-S绑定、独立Reviewer审查与Human Gate A范围签署。该契约入口已满足；A-2xx仍须等待Gate A其余入口。

### 13.1 已批准的Gate A范围

经[DR-PROTOCOL-GATEA-001](./decisions/DR-PROTOCOL-GATEA-001.md)批准的范围为PP-001～PP-802及`contracts/platform-protocol/**`的机器投影，限于Handshake、版本/Capability、Session、Request/Response/Error、五个最小Command、Event/gap、PreviewDescriptor、Result/Diagnostic访问和控制面/大数据面隔离。明确排除具体Transport/Codec、认证/加密算法、生产安全完成度、大数据分块、完整Device/Project/Debug命令面和更广兼容承诺；不等于完整Platform Protocol v1.0。

---

## 14. 最小 Conformance 场景

| ID | 场景 | 必须证明 |
|---|---|---|
| PP-CT-01 | 同 Major、不同 Minor 握手 | 选择共同 Minor/Feature；未知可选字段被忽略；未知必需 Feature 被显式拒绝 |
| PP-CT-02 | Major 不兼容 | 不创建业务会话；返回结构化错误和可用时的升级建议 |
| PP-CT-03 | Capability 缺失/epoch 改变 | 客户端不发送不支持命令；服务端仍拒绝；变化事件或失败明确，不静默降级 |
| PP-CT-04 | Production 会话断线与恢复 | Job 不因 Studio 断线终止；恢复校验 server_instance；不可恢复时不盲目重复命令 |
| PP-CT-05 | request 超时但服务端结果未知 | 客户端不得推断“未执行”；相同 request_id 与独立 command/idempotency 语义被区分 |
| PP-CT-06 | 结构化错误跨语言往返 | code/category/severity/source/correlation/recoverable 等保持；未知错误不变成成功 |
| PP-CT-07 | start/stop/cancel/reset 命令 | accepted 与 completed 分开；状态来自 C-WORKFLOW/Runtime 快照；不合法前置状态显式失败 |
| PP-CT-08 | 事件重复、乱序、断档和恢复 | 只在声明流内排序；重复可去重；无法补齐时返回 gap + snapshot 入口 |
| PP-CT-09 | Preview off/slow/stopped/disconnected | latest-wins/丢弃可观测；不暴露 Production Lease；生产吞吐与 RunRecord 不依赖 Viewer |
| PP-CT-10 | 本机描述符过期与远程 LOD | 过期明确失败；source DataRef、派生/LOD metadata 不丢失；两种路径语义一致 |
| PP-CT-11 | Result 未保留/Artifact 提交失败 | 返回 not-retained 或失败原因；未发布 Manifest 不产生有效 ArtifactRef；无大 BLOB 内联 |
| PP-CT-12 | ExternalEffect 确认丢失 | 状态为 unknown，确认层级不折叠，客户端/Runtime 不盲目重发 |
| PP-CT-13 | Actuation 可能生效 + Required Recording 失败 | 可查询、可订阅 `RequiredEvidenceGapAfterActuation`，包含关联与缺失范围；不只写日志 |
| PP-CT-14 | Diagnostic 大包、采样与权限 | 大包走受控引用；日志 gap 可见；正式业务事件不依赖日志；无权限时结构化拒绝 |
| PP-CT-15 | Data/Result 跨语言往返 | 严格保持已批准结构语义；数值比较只引用版本化 ComparisonProfile |
| PP-CT-16 | 控制面与大数据面资源隔离 | 大数据通道阻塞、超限或中断不会堵塞状态/错误/Actuation 控制路径 |

Conformance 不能凭本预候选编造延迟、吞吐、消息大小或保留窗口阈值；数值必须由测试环境、Capability 或批准的性能预算预先登记。

---

## 15. 预候选评审清单

- [x] 权威范围没有侵入 Data、Workflow、Project、Plugin 或 Algorithm ABI；
- [x] Debug/Production Runtime 只差 Host 生命周期、权限和 Capability，没有协议分叉；
- [x] 同 Major 协商、Major 拒绝、未知字段与未知 Feature 语义可判定；
- [x] `request_id`、`command_id/idempotency_key`、event identity 没有混用；
- [x] accepted/completed、disconnect/close、timeout/not-executed 没有混用；
- [x] Preview、Result Notification、Actuation Result 和 Recording 交付语义没有混用；
- [x] DataRef、BufferRef、ArtifactRef 没有重复定义或互相替代；
- [x] ExternalEffect `unknown` 与 `RequiredEvidenceGapAfterActuation` 是正式事件；
- [x] 控制面不默认承载完整图像、点云或诊断大包；
- [x] 没有选择或暗示特定传输、序列化、认证、加密、压缩实现；
- [x] 所有DC/DM依赖都标明真实批准状态、未决边界和回看入口；
- [x] A-104 提升与 Human Contract Owner 最终批准明确分开。

---

## 变更记录

| 日期 | 版本 | 变更 |
|---|---|---|
| 2026-08-12 | v0.1 Gate A批准状态同步 | DR-PROTOCOL-GATEA-001限范围批准PP-001～PP-802及机器投影；绑定完整DM快照，保留Transport/Codec/Security与完整命令面排除项。 |
| 2026-08-12 | v0.1 A-104候选提升 | 增加逻辑消息JSON Schema、命名空间Registry、正/负样本与PP-CT-01～16向量；关闭Gate A必需开放项并保留Transport/Security后续ADR；保持未批准。 |
| 2026-08-12 | v0.1 DM-L状态同步 | 绑定DR-DM-L-001批准状态；保持Platform Protocol本身未批准，并保留DM-6 Profile前向依赖。 |
| 2026-08-11 | v0.1 | 建立 Platform Protocol 最小预候选；定义稳定 PP 条款、最小服务语义、控制/大数据面边界、DC/DM 依赖、待定项、A-104 提升条件与 Conformance 场景。 |
