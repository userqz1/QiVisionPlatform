# QiVision Device & Industrial I/O Plugin Profile — Minimal Candidate

| 项目 | 内容 |
|---|---|
| 文档版本 | v0.1 |
| 状态 | **最小候选，未批准，不是公共SDK承诺** |
| 归属 | C-PLUGIN下的Device & Industrial I/O Profile；不是第六项长期契约 |
| 架构说明 | [硬件集成层架构](./QiVision_硬件集成层架构_v0.1.md) |
| 数据语义 | [Data Contract v1.0](./QiVision_Data_Contract_Specification_v1.0.md) |
| 运行与持久化 | [数据模型与数据管理架构候选](./QiVision_数据模型与数据管理架构_v0.1.md) |

## 1. 规范定位

本候选只定义设备与工业I/O插件必须共同理解的**语言无关语义**。C ABI结构、Plugin Protocol消息、共享内存布局、厂商SDK包装类和具体传输不在本候选中。规范词`必须/不得/应/可以`均为候选条款，只有Human Contract Owner批准并产生Decision Record后才能成为Gate输入。

依赖状态：C-DATA v1.0、DM-1～DM-16以及C-WORKFLOW/C-PROJECT/C-PROTOCOL的Gate A最小范围已经批准；这些有限批准不等于Device Profile或C-PLUGIN获批。C-PLUGIN基础契约仍无正式最小候选，因此本Profile可以继续评审，但在C-PLUGIN明确Manifest、Host API、隔离和版本规则并完成独立批准前不能提升为v1.0。

## 2. 公共语义对象

以下对象是语义模型，不是ABI结构声明。

| 对象 | 最小字段/含义 |
|---|---|
| `DeviceProviderDescriptor` | provider稳定ID、版本、平台、信任、支持Profile、驱动/权限要求 |
| `DeviceDescriptor` | provider ID、device instance ID、身份稳定性、显示信息、定位提示、Capability摘要、可用性 |
| `DeviceSelector` | 期望Provider/Capability/稳定身份与经批准的匹配约束 |
| `DeviceBindingRecord` | selector解析到的实际设备、解析证据、插件/驱动版本、UTC |
| `DeviceSessionRef` | session ID、session epoch、访问模式、配置代次 |
| `CapabilityDescriptor` | capability ID/版本、限制、并发、平台与降级说明 |
| `ParameterDescriptor` | 稳定参数ID、类型、单位、约束、访问性、生效条件、敏感性 |
| `DeviceEvent` | provider/device/session/epoch、单调时间、UTC、事件类型、结构化状态与诊断 |
| `FramePublication` | DataRef/Buffer能力、stream/sequence、trigger correlation、DeviceOrigin、完整性 |
| `ExternalEffectRequest` | effect ID、Deadline、请求确认层级、幂等与查询上下文 |
| `ExternalEffectObservation` | 已证明确认层级、目标状态、unknown/失败、设备证据 |

## 3. 基础条款

### 3.1 Profile与权威归属

- **HW-COM-001**：设备Profile不得重新定义Data Contract的单位、坐标、无效值、时间、来源或等价规则。
- **HW-COM-002**：设备Profile不得重新定义Workflow的Run、取消、Deadline、重试和DataPublication语义。
- **HW-COM-003**：设备Profile不得重新定义Project/Recipe身份、Revision、迁移和部署包语义。
- **HW-COM-004**：厂商SDK类型、指针、句柄、枚举和错误对象不得进入任何公共语义对象。
- **HW-COM-005**：插件不能满足平台语义时，必须转换、声明降级质量或声明不支持；不得增加全局可配置开关改变契约含义。

### 3.2 Provider、发现与身份

- **HW-ID-001**：每个Provider必须具有跨安装稳定的`provider_id`和独立版本。
- **HW-ID-002**：每个发现结果必须携带`device_instance_id`及`stable/site-stable/session-only/unknown`身份稳定性等级。
- **HW-ID-003**：IP、USB路径、PCIe槽位、发现序号和显示名称默认只是定位属性，不得在未声明稳定性时充当永久身份。
- **HW-ID-004**：发现必须是只读操作；不得因枚举而改变设备参数、输出、固件或生产Session。
- **HW-ID-005**：发现失败必须区分Provider不可用、驱动缺失、权限不足、网络不可达和内部故障。
- **HW-ID-006**：Project/Recipe持久化`DeviceSelector`；部署时解析为`DeviceBindingRecord`，不得持久化SDK运行时句柄。

### 3.3 Capability

- **HW-CAP-001**：能力使用稳定、版本化Capability ID组合，不以厂商名或单一设备继承树推断。
- **HW-CAP-002**：Capability必须声明支持状态、限制、所需权限、并发和配置前置条件。
- **HW-CAP-003**：目标机缺少所需Capability时，部署必须在运行前失败并给出结构化诊断。
- **HW-CAP-004**：能力在重连后发生变化时，原Binding不得静默继续；必须重新验证或使部署不可运行。

## 4. Session与生命周期

- **HW-SES-001**：设备访问必须通过`DeviceSessionRef`，节点和客户端不得直接拥有Provider私有对象。
- **HW-SES-002**：Session必须声明`exclusive/shared-read/monitor-only/vendor-defined`访问模式。
- **HW-SES-003**：争用失败必须返回结构化busy状态和可披露的owner kind，不依赖错误字符串。
- **HW-SES-004**：每次成功打开或重连产生新的`session_epoch`；旧epoch上的请求、回调、Buffer和事件必须拒绝或丢弃并计入诊断。
- **HW-SES-005**：停止顺序必须阻止新请求、终止或截止在途操作、停止Capability子状态、排空/失效回调、关闭设备，再释放插件资源。
- **HW-SES-006**：Production Session默认不得被Studio或诊断工具隐式抢占、复位或改参。
- **HW-SES-007**：Runtime崩溃恢复不得假定设备动作未发生；外部效果按ExternalEffect语义恢复。

基础连接状态至少可观察为`discovered/opening/ready/suspect/recovering/faulted/closing`。Streaming、Armed、Moving等属于Capability子状态，不能改变基础状态的共同含义。

## 5. 参数与配置

- **HW-PARAM-001**：参数由稳定参数ID和Schema描述；UI显示名和厂商本地化文本不是稳定ID。
- **HW-PARAM-002**：Schema必须表达类型、单位、约束、读写性和`dynamic/stop-required/reopen-required/restart-required`生效条件。
- **HW-PARAM-003**：敏感参数必须标记，日志、诊断包和Project不得明文泄漏其值。
- **HW-PARAM-004**：参数应用必须返回逐字段验证与应用结果，并说明整体状态为`atomic-success/rolled-back/partial/unknown`。
- **HW-PARAM-005**：仅在期望参数经过应用后验证成功时推进`configuration_generation`；partial/unknown必须阻止把新代次写成成功。
- **HW-PARAM-006**：RunRecord记录实际session epoch、configuration generation和可比较配置摘要，而非只记录Recipe期望值。
- **HW-PARAM-007**：插件不得宣称设备支持事务或回滚，除非Conformance能够故障注入证明。

## 6. Acquisition与Buffer

- **HW-ACQ-001**：采集输出必须转换为Data Contract定义的数据对象和DeviceOrigin，不得发布厂商图像对象。
- **HW-ACQ-002**：每个Stream具有稳定stream ID、单调sequence和session epoch；重连后不得延续旧epoch而制造连续假象。
- **HW-ACQ-003**：厂商回调线程不得执行Workflow、远程IPC、压缩、磁盘I/O或等待Preview/Recording消费者。
- **HW-ACQ-004**：Ingress队列必须有界，满载策略必须由Capability/Profile声明并产生指标与事件。
- **HW-ACQ-005**：丢帧、重复帧、乱序、载荷不完整和格式变化必须显式可观察。
- **HW-ACQ-006**：厂商Buffer生命周期短于平台Lease时，Adapter必须在有效期内复制或完成已证明安全的所有权转移。
- **HW-ACQ-007**：禁止通过持有已归还厂商Buffer实现伪零拷贝；过期访问必须由测试发现。
- **HW-ACQ-008**：隔离Provider默认使用独立Ingress/Plugin Staging，不跨进程钉住Production Pool。
- **HW-ACQ-009**：Preview慢、停或断开不得改变Production采集吞吐，除非设备Profile本身显式选择了由生产消费驱动的采集模式。

## 7. Trigger、同步与时间

- **HW-TRIG-001**：每个触发请求具有独立`trigger_id`和Deadline；不得只用sequence猜测触发来源。
- **HW-TRIG-002**：Capability必须声明软件、外部、编码器、定时等支持类型及Arm/Disarm确认层级。
- **HW-TRIG-003**：FramePublication携带trigger correlation及`exact/inferred/unavailable`质量。
- **HW-TRIG-004**：设备原始时间、主机单调时间和UTC按Data Contract并存；Adapter不得把墙钟伪装成单调钟。
- **HW-TRIG-005**：多设备同步必须声明共同触发域、时钟域、误差/质量和失锁事件；sequence相同不证明同步。
- **HW-TRIG-006**：曝光时间戳语义不满足Data Contract时，Adapter必须转换或声明质量/不支持，不能改变全局时间语义。

## 8. Digital I/O、PLC、机器人与运动

- **HW-IO-001**：具有外部副作用的请求必须携带effect ID、Deadline和请求确认层级。
- **HW-IO-002**：确认层级只能是Profile批准的`none/transport/command_accepted/physical_effect`或显式失败/unknown。
- **HW-IO-003**：Socket/总线写成功最多证明transport，不得自动提升为command accepted或physical effect。
- **HW-IO-004**：插件必须声明effect ID去重和目标状态回查能力；不具备时不得盲目重发。
- **HW-IO-005**：Deadline或取消发生在命令可能外溢之后时，结果必须允许`unknown`；取消不表示物理动作撤销。
- **HW-IO-006**：Actuation Result走内存内有界Deadline路径，不等待RunStore、Recording或Artifact磁盘I/O。
- **HW-IO-007**：动作已经生效且Required Recording失败时，平台产生`RequiredEvidenceGapAfterActuation`；插件不得自行决定继续生产。
- **HW-IO-008**：Motion Capability只表示高层目标、状态和完成观察，不承诺安全、插补、伺服或硬实时周期。
- **HW-IO-009**：输入边沿等待必须声明去抖、采样/锁存、时间戳和漏事件语义。

## 9. 故障、重连与恢复

- **HW-FAULT-001**：设备断开后Provider必须停止发布新权威数据并发出带session epoch的状态事件。
- **HW-FAULT-002**：心跳或超时只能使连接进入suspect，不能单独证明旧回调、映射或设备动作已终止。
- **HW-FAULT-003**：自动重连必须有界并受Project/Job Policy控制；无限静默重试不允许作为生产默认。
- **HW-FAULT-004**：重连成功后必须重新验证身份、Capability、配置和时间同步质量，再允许新Run使用。
- **HW-FAULT-005**：旧Run不得因设备恢复而复活；恢复只为新Run或显式有界等待中的当前Run提供事实。
- **HW-FAULT-006**：Adapter故障不得被转换成空图像、默认测量值或虚假OK结果。
- **HW-FAULT-007**：Provider/隔离Host崩溃必须产生结构化诊断并释放或隔离其资源；不能确认安全回收的跨进程内存必须quarantine。

## 10. 诊断、安全与部署

- **HW-DIAG-001**：设备状态、Capability、参数代次、帧/事件统计和最近错误必须可通过Runtime诊断服务获取。
- **HW-DIAG-002**：`qivision-devicectl`和Studio必须消费同一Runtime事实，不得各自形成第二套设备状态。
- **HW-DIAG-003**：厂商错误码可以作为诊断附件保留，但公共错误分类必须稳定、结构化且可测试。
- **HW-DIAG-004**：诊断采集不得包含密钥、无关个人身份、设备秘密或未授权敏感参数。
- **HW-SEC-001**：改变参数、触发输出、运动、复位和固件操作必须声明权限并进入审计。
- **HW-SEC-002**：插件Manifest必须声明OS/架构、驱动/固件范围、权限、再分发责任和进程内资格。
- **HW-DEPLOY-001**：部署前必须验证所需Provider、Capability、插件哈希、信任、授权、驱动和目标平台。
- **HW-DEPLOY-002**：缺失或不兼容必须在启动生产Job前失败，不得延迟到第一次硬件调用才暴露。
- **HW-DEPLOY-003**：Production默认禁止未验证插件和未经授权的进程内加载。

## 11. 错误分类候选

Profile至少能稳定区分：

```text
provider_unavailable
driver_missing_or_incompatible
permission_denied
device_not_found
device_busy
identity_mismatch
capability_missing_or_changed
configuration_invalid
configuration_partial
open_timeout
operation_timeout
cancelled_before_effect
cancelled_effect_unknown
device_disconnected
payload_incomplete
buffer_lifetime_violation
effect_unknown
plugin_faulted
resource_exhausted
```

具体Error Model编号、序列化和语言映射由C-PLUGIN/C-PROTOCOL后续规格拥有，本Profile只要求这些失败不可被压成单一`device_error`字符串。

## 12. 最小Conformance场景

| ID | 场景 | 必须证明 |
|---|---|---|
| HW-CF-01 | 只读发现 | 枚举不改变设备或输出 |
| HW-CF-02 | 身份重排 | 发现顺序/IP变化不错误绑定稳定设备 |
| HW-CF-03 | Session争用 | Production不被诊断工具隐式抢占 |
| HW-CF-04 | 重连代次 | 旧epoch请求/回调/帧均不可进入新Session |
| HW-CF-05 | 参数原子成功 | 验证后才推进configuration generation |
| HW-CF-06 | 参数部分失败 | partial/unknown可见且不伪造成功代次 |
| HW-CF-07 | Buffer寿命 | 厂商回收后不能读取旧载荷 |
| HW-CF-08 | 队列满 | 按声明策略处理且产生指标/事件 |
| HW-CF-09 | Preview慢/停/断 | Production Pool等待与吞吐保持等价 |
| HW-CF-10 | 触发关联 | exact/inferred/unavailable与事实一致 |
| HW-CF-11 | 多设备失锁 | 同步质量下降显式可见 |
| HW-CF-12 | 发送后确认丢失 | 无回查能力时返回effect unknown且不盲重发 |
| HW-CF-13 | Deadline外溢 | 超时不被记录为“动作未发生” |
| HW-CF-14 | Actuation后录制失败 | 产生RequiredEvidenceGapAfterActuation |
| HW-CF-15 | 掉电与恢复 | 当前Run结果、资源和新Run边界正确 |
| HW-CF-16 | Provider崩溃 | Runtime按隔离等级存活或显式失败，无虚假成功 |
| HW-CF-17 | 跨平台能力缺失 | 部署前给出结构化诊断 |
| HW-CF-18 | 关闭竞态 | 停止后迟到回调不能访问已释放资源 |
| HW-CF-19 | 敏感诊断 | Manifest、日志和诊断包无禁止字段 |
| HW-CF-20 | 独立实现者 | 只凭候选公开Profile/SDK实现Mock Provider，无Runtime私有头 |

## 13. 开放项

| ID | 开放问题 | 推荐起点 | 冻结时点 |
|---|---|---|---|
| HW-OD-01 | R-DEVICE独立模块还是R-PLUGIN内部子服务 | 独立R-DEVICE | 首个设备服务Work Item前 |
| HW-OD-02 | DeviceSelector允许哪些站点匹配规则 | 默认稳定ID；降级需人工确认 | C-PROJECT设备绑定条款前 |
| HW-OD-03 | 不支持原子参数设备的回滚责任 | 不伪造回滚；partial后要求恢复/重开 | 首个真实Adapter前 |
| HW-OD-04 | 进程内设备Adapter认证门 | 官方/Certified且通过专项测试 | Plugin SDK 1.0前 |
| HW-OD-05 | 远程网段发现和配置是否进入首版 | 首版只做目标Runtime本地发现 | Gate C前 |
| HW-OD-06 | 多设备硬同步Profile的最小误差表达 | 版本化同步质量Profile | 多相机参考应用前 |

## 14. 提升条件

本候选只有在以下条件同时满足后才能成为C-PLUGIN下的批准Profile：

1. C-PLUGIN基础候选明确Manifest、Host/Plugin版本、隔离、生命周期和错误所有权；
2. DC/DM相关条款批准并完成逐条回看；
3. C-WORKFLOW/C-PROJECT/C-PROTOCOL为Device Session、Binding、事件和诊断留出明确引用面；
4. Replay、Mock I/O和Fault Provider通过HW-CF最小集合；
5. 一个无法访问Runtime私有源码的实现者完成Provider；
6. 独立Reviewer无P0/P1 BLOCK；
7. Human Contract Owner签署带源文档哈希的Decision Record。

在这些条件完成前，任何C ABI、IDL或SDK头文件都只能是可替换实验接口，不得对外承诺兼容。
