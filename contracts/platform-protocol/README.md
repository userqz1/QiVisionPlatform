# C-PROTOCOL Gate A 最小范围快照

| 项目 | 值 |
|---|---|
| 版本 | `qivision.platform-protocol.gatea/0.1` |
| 状态 | **APPROVED · DR-PROTOCOL-GATEA-001；不是完整v1.0** |
| 逻辑消息模型 | [`protocol-gatea.schema.json`](./protocol-gatea.schema.json) |
| 命名空间 | [`namespaces.json`](./namespaces.json) |
| Conformance | [`../../tests/contract/platform-protocol/conformance-vectors.json`](../../tests/contract/platform-protocol/conformance-vectors.json) |

## Gate A批准范围

本候选只冻结Handshake、同Major版本协商、Capability、Session、请求/响应、结构化错误、最小Runtime/Run命令、事件流/gap、PreviewDescriptor、ResultDescriptor与Diagnostic Query/Page访问外壳，以及控制面/大数据面隔离。Result/Diagnostic中的DataRef、ArtifactRef、Workflow状态与时间只作为不透明权威引用，不在本协议重复定义。

`protocol-gatea.schema.json`是语言无关规范模型，**不是JSON线上协议选择**。本候选不批准gRPC/HTTP/WebSocket/命名管道、JSON/Protobuf、压缩、认证/加密算法、大数据分块、完整Device/Project/Debug命令面或生产安全完成度。

## 开放项处置

| 原开放项 | Gate A处置 |
|---|---|
| PP-OD-01 Schema/IDL | **Gate A关闭**：使用逻辑JSON Schema作为单一规范模型；线格式和代码生成待Transport ADR |
| PP-OD-02/03 Transport、编码与分块 | **后续归属**：可替换Transport；不阻塞无业务负载测试Transport |
| PP-OD-04 安全算法 | **后续归属**：SecurityContext、授权、审计语义保留；生产发布前关闭 |
| PP-OD-05 会话/订阅/游标限制 | **关闭**：Capability必须显式给出有界限制和游标保持语义，具体数值不写死 |
| PP-OD-06 Deadline编码 | **关闭**：客户端等待使用相对`request_budget_ns`，命令使用`operation_budget_ns`；不得跨主机比较单调钟绝对值 |
| PP-OD-07 命名空间 | **关闭**：`namespaces.json`为Feature/Error/Event/Command唯一Registry入口 |
| PP-OD-08 分页/流控 | **关闭**：查询必须有limit/cursor并受Capability上限；超限使用Registry结构化错误 |
| PP-OD-09 信息披露 | **后续归属**：Gate A只允许测试安全上下文；生产发布前关闭 |
| PP-OD-10 完整命令面 | **后续归属**：Gate A只冻结列出的五个命令和查询/订阅入口 |

## 兼容边界

同Major协商共同Minor与Feature；未知必需Feature拒绝，未知可选字段按声明忽略或保留。`request_id`不是幂等键，accepted不是completed，客户端超时不代表服务端未执行，事件只在所属stream内有序。
