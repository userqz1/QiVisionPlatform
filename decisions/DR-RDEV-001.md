# DR-RDEV-001 — R-DEVICE独立Runtime模块

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-RDEV-001` |
| Status | **APPROVED** |
| Decision scope | `HD-1`、`HW-OD-01`、`RDEV-OD-01`：R-DEVICE模块存在及MODULE §1～§4职责/依赖边界 |
| Human Approver | QiVision Workspace Owner（当前任务用户，可由任务审计记录追溯） |
| Approver role | Architecture Owner / Product Owner |
| Decided at | `2026-08-12T02:27:18Z` |
| Effective contract/version | R-DEVICE MODULE boundary v0.1；不构成C-PLUGIN Device/I/O Profile或公共ABI版本批准 |
| Supersedes / superseded by | None |

## 1. 被批准的不可变输入

| 字段 | 值 |
|---|---|
| Source document | `docs/modules/R-DEVICE/MODULE.md` |
| Document version/status | v0.1 candidate，批准前状态Proposed |
| Source SHA-256 | `271B13CE0EA28F8DE7BDE8D2DEC57B043ED9F08DE75BF34D3CD22C45A632A3C6` |
| Source Git commit / blob | commit `0bc8437463295ab6955ad4bcc7d491de237de39c`；blob `5617dfc49b964a13ec5a15b6d8b8adc3d40f01a0` |
| Immutable source snapshot | 上述Git commit/blob；批准范围只读取该提交中的MODULE §1～§4 |
| Reviewed clause/decision IDs | MODULE §1～§4；`HD-1`；`HW-OD-01`；`RDEV-OD-01` |
| Review Report references | 用户转交的独立会话审查意见：支持独立R-DEVICE，但要求批准范围不包含RDEV-OD-02～06，并收口Builder写集授权 |
| Evidence references | `artifacts/evidence/WI-RDEV-MOD-001/evidence-manifest.json`；治理器非ASCII路径修复commit `2fd49d7` |

作为来源上下文但未被本记录整体批准的文件：

- `docs/architecture/QiVision_硬件集成层架构_v0.1.md`，SHA-256 `4B2D829464FC7A3436533D6C8F6817D2CEAA0A6B1A86C1CAFD90257A7BA025C5`；
- `docs/architecture/QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md`，SHA-256 `430E0FCD9DFA4F7D43C9D698C2FB5EE0A4B84B48C6FB3239698BF8D8B251D9DE`。

## 2. 逐项决定

| Decision ID | Outcome | Approved value / rejection reason | Conditions |
|---|---|---|---|
| `HD-1` | APPROVED | 硬件集成能力在Runtime中设置独立的`R-DEVICE`模块，负责跨Run设备目录、Binding、Session仲裁、配置代次、健康与恢复协调 | 这里的“硬件层”是Runtime责任模块，不是新的独立进程、产品或安全控制层 |
| `HW-OD-01` | APPROVED | `R-DEVICE`作为独立Runtime模块，而不是`R-PLUGIN`内部子服务 | `R-PLUGIN`继续拥有插件发现、验证、装载和隔离Host生命周期 |
| `RDEV-OD-01` | APPROVED | 批准来源MODULE §1～§4的目的、非目标、端口角色、Owner划分和允许/禁止依赖 | 端口函数签名、ABI、IDL、序列化、实现库和线程池不在批准范围 |
| `RDEV-OD-02` | NOT DECIDED | 端口Schema与C-PLUGIN/模块/Protocol的最终归属继续评审 | 机器可读定义前决定 |
| `RDEV-OD-03` | NOT DECIDED | DeviceSelector降级匹配规则继续评审 | A-103设备绑定条款前决定 |
| `RDEV-OD-04` | NOT DECIDED | Provider Ingress与Production Pool零拷贝资格继续实测/评审 | 首个高吞吐Adapter前决定 |
| `RDEV-OD-05` | NOT DECIDED | 自动重连策略集合继续评审 | 首个Production Runtime前决定 |
| `RDEV-OD-06` | NOT DECIDED | 远程网段发现/配置产品阶段继续评审 | Gate C规划前决定 |

没有列为`APPROVED`的内容保持未批准。尤其是MODULE §5以后给出的内部分区、状态、并发、Buffer、错误、性能、测试与兼容内容仍是设计候选和实现约束输入，须经独立语义审查及相应契约批准，不因本记录自动冻结。

## 3. 依据与已知代价

- 选择依据：设备连接、Session、配置和健康状态跨多个Run存在；把它们放入Workflow节点会污染通用调度器，放入Plugin Loader会混淆装载生命周期与设备生命周期。
- 被拒绝方案：把设备服务作为`R-PLUGIN`内部子服务；让Workflow节点或Studio直接拥有设备连接；建立绕过Runtime的第二套DeviceCtl/Studio厂商SDK路径。
- 兼容性/迁移影响：模块边界获批后，模块边界文档、Runtime组合根和未来构建目标需要由各自Owner登记`R-DEVICE`；现阶段没有产品代码迁移。
- 安全、性能或商业代价：新增一个明确模块和集成边界；零拷贝、自动重连、远程发现等性能或产品选择没有随本决定获批。
- 尚未解决但不阻塞本决定的事项：`RDEV-OD-02～06`、五项长期契约、C-PLUGIN Device/I/O Profile、独立Reviewer语义结论和Gate A生产实现入口。

## 4. 下游落地要求

| 目标规格/模块 | 必须落地的语义 | 验证入口 | 状态 |
|---|---|---|---|
| 模块边界与依赖规则 | 登记R-DEVICE为独立Runtime模块；明确R-PLUGIN/R-ADAPTER/R-WORKFLOW/R-BUFFER/R-PROTOCOL唯一Owner和禁止依赖 | CMake/public-header依赖审计 | 待Integrator/Architecture Owner落地 |
| C-PLUGIN Device/I/O Profile | Provider、Capability、Session epoch、配置与ExternalEffect语言无关语义 | HW-CF-01～20 | 候选，待契约批准 |
| C-WORKFLOW / Host Service | Workflow Engine不直接拥有长期设备连接；Device节点只取得有作用域能力 | Replay→Source→Process→Sink与Session故障注入 | 待落地 |
| C-PROJECT | DeviceSelector、Binding与部署快照的持久化归属 | 唯一/无匹配/多匹配测试 | 待落地 |
| C-PROTOCOL / DeviceCtl | Studio和DeviceCtl读取同一Runtime设备事实 | Windows/Linux诊断一致性 | 待落地 |
| R-HOST | 组合R-PLUGIN、R-BUFFER、R-DEVICE及应用端口，不制造直接私有依赖 | 组合根依赖测试 | 待模块实现授权 |

## 5. 人类批准声明

```text
Original approval instruction: 硬件层 作为 独立的Runtime 模块

Interpreted and recorded scope:
- APPROVE R-DEVICE as an independent Runtime module.
- APPROVE MODULE sections 1-4 responsibility and dependency boundary.
- DO NOT approve RDEV-OD-02 through RDEV-OD-06.
- DO NOT authorize product implementation, public ABI/IDL, vendor SDK integration,
  or a separate hardware process/product/safety-control layer.

Approver: QiVision Workspace Owner (current task user; traceable through task audit record)
Role: Architecture Owner / Product Owner
UTC timestamp: 2026-08-12T02:27:18Z
Approval reference/signature method: explicit user instruction in the current Codex task
```

## 6. 后续替代

本记录发布后不原地改变批准范围。纠正、撤销、扩大到`RDEV-OD-02～06`或改变R-DEVICE职责/依赖边界时，创建新的Decision Record并建立`supersedes / superseded by`关系。
