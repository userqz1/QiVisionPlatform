# QiVision Product Launch、Development Run 与本地监督协议 v0.1

| 项目 | 内容 |
|---|---|
| 状态 | **PROPOSED · 未批准 · 不得用于生产实现** |
| 日期 | 2026-08-24 |
| 所有者 | QiVision PEP / Product Runtime Boundary |
| 适用范围 | PEP 对已验证 Product Distribution 的发布前解析、启动、观察、停止和运行记录 |
| 不适用范围 | Studio↔Runtime Platform Protocol、设备协议、Plugin ABI、远程运行、生产服务管理、断点调试 |

## 1. 修订原因

原候选用一个 `Product Run Profile` 同时表达客户交付入口和 PEP 开发机运行配置。成熟平台对照表明，这会把
产品事实、本机工具链、用户覆盖和会话状态混成一个不稳定对象。依据
[成熟开发平台机制对照](./QiVision_PEP_成熟开发平台机制对照与收敛_v0.1.md)，本候选改为六个对象：

| 对象 | 是否进入客户 Distribution | 职责 |
|---|---:|---|
| `qivision.product-launch/v1` | 是，签名 Payload | 固定产品入口、目标和可用监督能力 |
| `pep.engineering-kit/v1` | 否 | 构建/运行设备、工具链、运行时与调试器能力的版本化快照 |
| `pep.development-run-config/v1` | 否 | 团队/用户对运行模式和允许覆盖的选择 |
| `pep.resolved-run-plan/v1` | 否 | 启动前解析出的精确、可复核、不可变计划 |
| `pep.run-session-record/v1` | 否 | 每次运行的 desired/observed state、进程身份、退出和清理事实 |
| `pep.local-supervision/v1` | 否，协议 | PEP Host 与产品顶层进程之间的生命周期消息 |

它们只管理**产品工程运行生命周期**。产品内部客户端与 Runtime 的握手、能力、命令、状态、错误和 Preview
继续由 Platform Protocol 拥有。任何实现不得用本协议复制 Runtime 业务命令。

## 2. Product Launch Descriptor

每个支持独立启动的 Distribution 必须包含：

```text
config/qivision-product-launch.json
```

该文件作为普通 Payload 进入 Payload Manifest；内容变化自然传导到 Distribution/Candidate 身份和签名投影，
不新增第二套身份公式，也不修改既有 Manifest Golden。

```json
{
  "schema": "qivision.product-launch/v1",
  "launch_id": "camera-viewer.desktop",
  "product_id": "qivision.camera-viewer",
  "product_version": "0.1.0",
  "target": "windows-x64",
  "entrypoint": {
    "relative_path": "bin/qivision-camera-viewer.exe",
    "fixed_arguments": []
  },
  "supervision": {
    "protocols": ["pep.local-supervision/v1"],
    "bootstrap_profile": "windows-inherited-duplex/v1"
  },
  "required_runtime_capabilities": ["windows-desktop", "dotnet-desktop-10"]
}
```

约束：

1. 一个 Distribution 必须恰有一个路径为 `config/qivision-product-launch.json`、类型为
   `product-launch-descriptor`、媒体类型为 `application/vnd.qivision.product-launch+json` 的 Descriptor；
2. Descriptor 的 product ID/version/target 必须与 Distribution Manifest 一致；不得内嵌 Candidate/Distribution ID，
   避免形成身份计算循环；
3. 入口必须是 Manifest 中的规范相对路径和允许的 executable Payload；不得引用宿主绝对路径；
4. 固定参数是产品事实；Development Run Configuration 不得替换入口、加入任意参数或调用 shell；
5. Descriptor 不得含开发机路径、用户设置、密钥、调试器、端口、临时目录、自动安装或提权动作；
6. Descriptor 可被 Product Lifecycle Kit/OS 启动器在 PEP 离线时消费；产品不得依赖 PEP 在线；
7. Mock 签名不等于受信任签名；使用 Mock Signer 的 Distribution 只允许内部开发模式。

## 3. Engineering Kit 与配置作用域

`pep.engineering-kit/v1` 借鉴 Kit 思路，但使用 QiVision 自己的机器模型。它至少拥有：

- `kit_id/version` 及由规范内容计算的 `kit_snapshot_digest`；摘要值不进入自身摘要投影；
- target OS/architecture 与运行设备身份；
- build facet：编译器/SDK/Qt/.NET/CMake 等精确版本与来源（不适用项显式为 absent）；
- run facet：受支持运行时、进程启动能力、监督 Transport、权限和资源能力；
- debug facet：可用 Debug Adapter 身份（v1 仅登记，未批准使用）；
- clean environment policy 与允许的 typed injection slots。

配置优先级固定为：

```text
signed Product Launch facts
    > approved team Development Run Configuration
    > local-user allowed overrides
    > session-generated endpoints/secrets/workspace
```

低优先级只能填充上层声明为可变的 slot，不得改 product/distribution identity、entrypoint、trust、签名、target
或权限上限。团队配置与本机覆盖是带 `scope=team|user` 的独立规范文档，Resolved Run Plan 按顺序绑定每份摘要，
不得把合并后的非规范对象冒充来源。团队配置可以入 PEP 资产库；本机覆盖和 secret values 不得提交、打包或进入
日志。只允许保存 secret reference，实际值由宿主运行时注入并脱敏。

## 4. Resolved Run Plan

任何启动前必须先执行 `ResolveRun`，生成 canonical `pep.resolved-run-plan/v1`。Plan 至少绑定：

- Candidate/Distribution/Payload Manifest 精确摘要；
- Product Launch Descriptor 规范字节摘要；
- Development Run Configuration 与 Engineering Kit snapshot 摘要；
- `launch_owned` 所有权模式（v1 唯一允许值）；
- workspace/session namespace/监督端点的分配策略与资源上限（不含本次具体值）；
- effective environment slot names（不含 secret values）、权限上限、资源/日志预算 profile；
- stop/cleanup/restart policy；v1 的 automatic restart 必须为 `disabled`。

Workbench/CLI 必须先展示或机器输出该 Plan，再由用户显式 Start。相同输入产生相同计划身份；具体端点、nonce、
绝对临时路径等动态值在 Start 时进入 Run Session execution material，不得污染可复算的计划身份。验证失败不得
降级启动。

```plantuml
@startuml
' UML 2.0 activity diagram
title Resolve Before Local Run
start
:Select sealed Candidate;
:Load signed Product Launch Descriptor;
:Select Development Run Configuration;
:Resolve exact Engineering Kit snapshot;
:Verify target, runtime, permissions and typed slots;
if (All inputs compatible?) then (yes)
  :Create immutable Resolved Run Plan;
  :Review / machine output;
  if (Explicit start?) then (yes)
    :Create new Run Session Record;
    :Materialize isolated workspace and launch;
  else (no)
    :No process side effect;
  endif
else (no)
  :Return stable conflict/finding set;
endif
stop
@enduml
```

## 5. Run Session 与所有权

每个 Start 命令必须携 idempotency key 和规范 request digest：同 key+同 digest 重试返回同一 `session_id`，同 key
异 digest 冲突；用户显式“重新运行”必须使用新 key 并创建新 Session，不得改写旧记录。Run Session Record 持久保存：Plan digest、desired state、
observed state、generation、精确进程身份、startup/readiness/liveness observations、stop request、exit code、
cleanup outcome 和有界诊断引用。内存队列/Channel 只能唤醒处理器，持久 Session 才是恢复权威。

Session Store 必须使用单调 owner epoch + 不可猜 token 形成 fence。observed state、generation、进程身份、退出和
cleanup 的每次 CAS 都必须携当前未过期 fence，并与 outbox/观察事件原子提交；旧 fence 零生效且结局可判定。
desired state 从 running 收紧为 stopped 可以由 API Host 原子持久化而无需 owner fence，但不得借此写 observed state、
推进 generation 或宣告退出。普通 acquire 不得抢占任何现有 owner（包括已过期 owner）。

Windows v1 的 `launch_owned` 必须把 App 加入 PEP 创建的 Job Object，启用 `KILL_ON_JOB_CLOSE` 并禁止 breakaway；
Host 异常退出时 OS 负责终止该 Session 的整个进程树。过期 owner 只能经显式 takeover：Store 权威时钟确认 lease
过期、observed epoch/version 匹配，并且恢复者用 PID+启动时间及 Job/进程退出证据确认旧树不存在后，才可原子换发
新 epoch/token；随后只能把 Session 收口为带 `host_lost/process_lost` reason 的 Failed/Exited/Cleaned，不得把它
伪装成正常完成或自动重启。无法确认进程树不存在时保持非终态并返回 `awaiting_recovery_evidence`。

v1 只允许 `launch_owned`：PEP 启动并拥有根产品 Session，可以按精确身份请求顶层 App 停止，并在最终清理时关闭
该 Session 创建的整个 OS Job/进程树；PEP 不单独寻址、收养或控制树内 Runtime/Helper。
`attach_observed`、调试 attach、远程 attach 均留待后续；未来 attach 默认不得停止或杀死目标进程。

Camera Viewer App 的产品内部 Supervisor 拥有 Debug Runtime 的逐进程生命周期；DNN 等多进程产品也应在顶层
产品边界内管理自己的进程图。PEP 只拥有根 Session/Job 的整体收口权，不解析私有服务依赖或业务 readiness。

## 6. Local Supervision Protocol

`pep.local-supervision/v1` 是逻辑消息协议，控制通道必须与 stdout/stderr 分开。首个 Windows 物理 Profile 候选为
`windows-inherited-duplex/v1`：Host 创建只向目标子进程继承的双向 handles，使用有界 length-prefixed UTF-8
canonical JSON 帧；frame 上限由版本化 Profile 给出，超长、截断、重复必需字段和非规范编码必须失败关闭。
stdout/stderr 均为独立有界诊断流，不得承担协议帧或 secret/bootstrap value。

每条信封至少含 `schema/type/session_id/generation/sequence/occurred_utc`：

| 方向 | 消息 | 必需语义 |
|---|---|---|
| Product→Host | `hello` | 协议、产品/Distribution、PID+启动时间+nonce 与 Plan 绑定 |
| Product→Host | `startup_complete` | 产品静态初始化完成；不等于 ready |
| Product→Host | `readiness` | `accepting/not_accepting` + stable reason IDs；可以反复变化 |
| Product→Host | `liveness_observation` | 产品自报进展观察；不是 OS 进程死亡证明 |
| Product→Host | `status` | `healthy/degraded/stopping` + stable reason IDs；只用于观察 |
| Product→Host | `log` | level/category/event_id/message；有界保存，不按 message 分支 |
| Host→Product | `stop_request` | request_id/reason/deadline hint；按 request_id 幂等、允许至少一次投递 |
| Product→Host | `stop_accepted` | 接管停止请求；不等于已停止 |

startup、readiness、liveness observation、业务 degraded 和 OS process fact 必须分开。任何超时只能形成
`unresponsive/unknown`，不得单凭超时宣告进程死亡、重用身份或自动重启。进程死亡只由 OS 句柄/精确
PID+启动时间等事实确认。

## 7. 状态与停止

```plantuml
@startuml
' UML 2.0 state machine
title Product Local Run Session
[*] --> Planned
Planned --> Preparing : explicit Start
Preparing --> Starting : package/kit/workspace verified
Preparing --> Failed : verification/materialization failure
Starting --> Started : exact process identity captured
Started --> Ready : hello + startup_complete + readiness(accepting)
Started --> Unresponsive : observation budget elapsed
Ready --> NotReady : readiness(not_accepting)
NotReady --> Ready : readiness(accepting)
Ready --> Degraded : status(degraded)
Degraded --> Ready : status(healthy) + accepting
Ready --> StopRequested : explicit desired_state=stopped
NotReady --> StopRequested : explicit desired_state=stopped
Degraded --> StopRequested : explicit desired_state=stopped
Unresponsive --> StopRequested : explicit operator stop
StopRequested --> Exited : OS confirms exit
Ready --> Exited : process exits independently
NotReady --> Exited : process exits independently
Degraded --> Exited : process exits independently
Exited --> Cleaned : workspace/process resources closed
Cleaned --> [*]
Failed --> [*]
@enduml
```

`StopRequested` 不是终态。停止预算是一个共享 grace budget：先持久化 desired state，再至少一次发送幂等
stop_request；预算耗尽后只可终止仍能以 Job + 精确进程身份证明属于本 Session 的进程树。自动重启 v1 禁用。
Host 崩溃必须由 Job close 收口进程树；新 Host 只在进程缺席证据成立后接管 Session 记录并失败收口，不得按 PID
或 lease 超时猜测死亡，也不得收养仍存活的旧树。

## 8. 协议所有权

```plantuml
@startuml
' UML 2.0 component diagram
title Run, Debug and Product Protocol Boundaries
component "PEP Workbench / CLI" as UI
component "Run Planner" as PLAN
component "Local Runner" as RUN
component "Derived Product App" as APP
component "Product Runtime Host" as RT
component "Debug Adapter\n(future)" as DAP
component "Device Adapter" as DEV
UI --> PLAN : resolve run inputs
PLAN --> RUN : immutable Run Plan
RUN --> APP : Launch Descriptor + Local Supervision
UI ..> DAP : debug UI protocol
DAP ..> APP : launch/attach debug target
APP --> RT : Platform Protocol
RT --> DEV : Device/I/O Profile
note bottom of RUN
Owns top-level lifecycle only.
No Runtime/Preview/device commands.
end note
@enduml
```

Local Supervision 不得增加 breakpoints/threads/stack/variables/REPL；这些语义未来只能通过独立 Debug Adapter
进入。Build、Deploy/Install、Run 和 Debug 是四个操作，不得为了按钮方便合并成一条不可审计路径。

## 9. Conformance 门

正式实现至少必须证明：

- 六对象 Schema/向量、版本和 projection registry；只有唯一 Launch Descriptor 出现在 Distribution，且其产品事实
  与 Manifest 一致、不形成身份循环；
- Launch Descriptor/入口变化传导到 Candidate，Kit/用户配置/Session 不污染 Distribution 身份；
- Run Plan 确切绑定 Candidate、Descriptor、Config 和 Kit，Dry Run 零进程副作用；
- 配置优先级、非法 override、任意参数/环境、secret value 持久化与日志泄漏全部拒绝；
- 路径越界、reparse、Manifest 外入口、shell/解释器、宿主绝对路径全部拒绝；
- hello/startup/readiness/liveness/status 与 OS process fact 不互相冒充；session/generation/sequence/identity 严验；
- 控制通道与 stdout/stderr 分离，日志有界，消息文本不控制行为；
- Run Session 跨 Host 重启可读、重跑产生新身份、旧 generation 消息零生效；
- Start 同 key 同 digest 回放同一 Session、异 digest 冲突；Session owner fence、单调 epoch、旧 owner 零写入；
- Host crash 时 Job Object 收口整个树；无缺席证据不接管，有证据后只按 host/process lost 失败收口；
- stop 至少一次、幂等、grace/forced/exit/cleanup 结局可区分；错误身份不得终止任何进程；
- 本地运行不创建 Release binding、不导出、不安装、不激活、不自动重启。

## 10. 明确未批准

本候选不批准任意脚本/命令、attach、Debug Adapter、断点/热重载、远程监督、容器、OS 安全沙箱、服务注册、
生产看门狗、自动重启、仍存活孤儿进程的收养/重绑、真实签名/密钥、License、自动发布/安装，以及任何 Platform Protocol
或 Device Profile 业务语义变更。Engineering Kit 的长期远程设备/工具链供应链格式也不在本轮冻结。
