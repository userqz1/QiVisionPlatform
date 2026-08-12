# Gate A 一次性审批包

| 项目 | 值 |
|---|---|
| 包版本 | v0.1 approved |
| 状态 | **Human Approved · 2026-08-12T16:49:47Z；五份Decision Record已发布** |
| 人类操作 | zqfly以QiVision Architecture Owner身份批准commit `782284a2c7eadea5e3d0a177750276304b0e969c` |
| 不包含 | D8-B结论、OD-1、Plugin ABI、Transport/Codec、数据库、GPU后端、性能/容量数值 |

## 1. 为什么是一条指令、五份记录

Human Owner可以在同一次评审会话中批准五个范围，减少反复操作；长期追溯仍必须分成DM-E、DM-S、Workflow、Project和Protocol五份记录。任何一项被修改或拒绝时，只影响对应记录，不能让总括措辞把其余项一起变成含糊状态。

## 2. 批准结果

| 记录 | 结果 | 冻结内容 | 保留开放 |
|---|---|---|---|
| DR-DM-E-001 | **APPROVED** | Profile、Admission/Completion、Run事实、ExternalEffect、Recording完整性、崩溃不变量 | 队列/Deadline数值、存储/线程实现、exactly-once |
| DR-DM-S-001 | **APPROVED** | Artifact/引用、Catalog投影、Retention安全、ReplayClockMapping | OD-1、自动生产删除、哈希/数据库/Recording格式 |
| DR-WORKFLOW-GATEA-001 | **APPROVED · Gate A范围** | 三节点DAG、状态/取消/超时、InputSet、Publication、Effect事实 | 完整Job、调度实现、Plugin ABI、物理RunRecord |
| DR-PROJECT-GATEA-001 | **APPROVED · Gate A范围** | Revision/Snapshot、资源/能力/Policy引用、迁移拒绝边界 | 包格式、签名、数据库、秘密、UI状态、跨Major |
| DR-PROTOCOL-GATEA-001 | **APPROVED · Gate A范围** | Handshake/Capability/Session、最小命令、事件/gap、Preview/Result/Diagnostic逻辑面 | Transport/Codec、安全算法、大数据分块、完整命令面 |

## 3. 批准证据

- 最终候选commit和五组源文件SHA-256/目录Manifest；
- DM 9项逐项推荐表与跨文档一致性扫描；
- WF 14/14、PRJ 12/12、PP 16/16向量完整性；
- Schema/Registry/样本严格JSON解析及引用检查；
- 独立Sol XHigh Review Report，所有P0/P1关闭，P2修复或登记；
- 五份Decision Record仍为DRAFT且没有预填Human批准事实。

上述证据已由`WI-GATEA-CLOSURE-001` Round 2独立复审闭合：五个范围全部PASS，RV-GAC-001～006全部CLOSED，36个单文件哈希与4组Manifest独立复算零不符。通用JSON Schema 2020-12验证器仍是环境能力`NOT_VERIFIED`，但不属于该Work Item §7 REQUIRED检查，且Reviewer已用受控目标求值器和变异测试覆盖相关Finding。

## 4. 已执行的一次性批准声明

> 以下声明已由Human Owner发送并由五份Decision Record分别承载；后续不得原地改写批准结论。

```text
我批准QiVision Gate A开工收口包，批准人zqfly，角色QiVision Architecture Owner，批准输入为commit 782284a2c7eadea5e3d0a177750276304b0e969c；独立审查结论为DM-E、DM-S、C-WORKFLOW Gate A、C-PROJECT Gate A、C-PROTOCOL Gate A全部PASS，RV-GAC-001～006全部CLOSED：

1. 批准DM-E：DM-6、DM-9、DM-10、DM-15，绑定《数据模型与数据管理架构》SHA-256 704ac319aa469497e29423c15912efe939070979244bbad19367436d9bb7a8f4，范围与排除项以DR-DM-E-001为准；
2. 批准DM-S：DM-7、DM-8、DM-11、DM-12、DM-13，绑定同一文档SHA-256 704ac319aa469497e29423c15912efe939070979244bbad19367436d9bb7a8f4，OD-1继续开放且不授权生产Artifact自动物理删除；
3. 批准C-WORKFLOW Gate A最小范围，绑定正文SHA-256 a7a94c427e45716dae97e48d62830b88b23b47c22d0d8159aa0eec57bd63c63a、组Manifest SHA-256 46ba2442444bf4abb360e6c1bfab316aa1bb22d66c8cadf584b931f094bda7b1及Conformance向量SHA-256 701fa60ad86082e1dadc306f7a1540f826e55fa906a0bebdf9c5d083c5d9b00b，不等于完整Workflow Contract v1.0；
4. 批准C-PROJECT Gate A最小范围，绑定正文SHA-256 300e8356001c23179d080ada3526ae249ad117b675239e66e80afff4ec01b166、组Manifest SHA-256 755d72bd4b4cef71f2159ae6322b323314459098b88cd4a98c67c7ee00ccb18c及Conformance向量SHA-256 de3706dded48eaf1c3371afc3789973f4856211a3aaa71748aeae6bfa75b1881，不批准包格式、签名算法、数据库、秘密或UI Workspace格式；
5. 批准C-PROTOCOL Gate A最小范围，绑定正文SHA-256 49b38c9e983e869a8b80861527bf2b435cdf6860b5d8a67222ebe23dd8242970、组Manifest SHA-256 a8d06aec204f4727ca1630182fc436aa4b4693dc02ff0fc3c9076b5c0a2faecf及Conformance向量SHA-256 6766479db5ca3e0707b62443224751219e7f5e2b403b7a89adcfe8801c7fa363，不批准具体Transport/Codec、安全算法、大数据分块或完整命令面。

我确认本次批准只关闭Gate A入口中的DM与三份最小契约范围；不批准D8-B、OD-1、Plugin ABI、Recording Format、Buffer ABI、GPU后端、具体容量/Deadline/性能数值，也不把尚未登记的Linux环境、Replay数据、目标工控机、3D数据或Review Eval标记为已完成。A-2xx生产实现只有在Gate A §2其余入口取得真实证据后才可启动。
```

## 5. 审批后的实际开工边界

五份记录批准后，契约阻塞会消失；但当前入口台账中的MODULE/Work Item、Linux环境、Replay数据、目标硬件/性能、3D准备和Review Eval仍须关闭。它们可以并行准备。第一个生产实现波次只在全部入口变为SATISFIED后启动，优先形成Replay→Mock→Sink纵向链路，而不是同时铺开所有模块。
