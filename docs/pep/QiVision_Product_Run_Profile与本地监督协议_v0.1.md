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
  "product_id": "qivision.camera-viewer",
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

1. 入口必须是 Manifest 中的规范相对路径和允许的 executable Payload；不得引用宿主绝对路径；
2. 固定参数是产品事实；Development Run Configuration 不得替换入口、加入任意参数或调用 shell；
3. Descriptor 不得含开发机路径、用户设置、密钥、调试器、端口、临时目录、自动安装或提权动作；
4. Descriptor 可被 Product Lifecycle Kit/OS 启动器在 PEP 离线时消费；产品不得依赖 PEP 在线；
5. Mock 签名不等于受信任签名；使用 Mock Signer 的 Distribution 只允许内部开发模式。

## 3. Engineering Kit 与配置作用域

`pep.engineering-kit/v1` 借鉴 Kit 思路，但使用 QiVision 自己的机器模型。它至少拥有：

- `kit_id/version/snapshot_digest`；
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
或权限上限。团队配置可以入 PEP 资产库；本机覆盖和 secret values 不得提交、打包或进入日志。只允许保存
secret reference，实际值由宿主运行时注入并脱敏。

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

每次 Start 创建新的 `session_id`，重跑不得改写旧记录。Run Session Record 持久保存：Plan digest、desired state、
observed state、generation、精确进程身份、startup/readiness/liveness observations、stop request、exit code、
cleanup outcome 和有界诊断引用。内存队列/Channel 只能唤醒处理器，持久 Session 才是恢复权威。

v1 只允许 `launch_owned`：PEP 启动并拥有顶层产品进程树，可以按精确身份请求停止和最终强制终止。
`attach_observed`、调试 attach、远程 attach 均留待后续；未来 attach 默认不得停止或杀死目标进程。

PEP 只拥有顶层 Product App。Camera Viewer App 通过产品内部 Supervisor 拥有 Debug Runtime；DNN 等多进程产品也应
在顶层产品边界内管理自己的进程图，PEP 不解析其私有服务依赖或业务 readiness。

## 6. Local Supervision Protocol

`pep.local-supervision/v1` 是逻辑消息协议，控制通道必须与 stdout/stderr 分开。首个 Windows 物理 Profile 候选为
`windows-inherited-duplex/v1`：Host 创建受限的双向继承通道，只向目标子进程传递最小 bootstrap handles；
stdout/stderr 均为有界诊断流，不得承担协议帧。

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
stop_request；预算耗尽后只可终止仍能以精确身份证明属于本 Session 的进程树。自动重启 v1 禁用。Host 崩溃后
可恢复 Session 记录，但“重新收养或终止孤儿进程”仍为 `NOT_VERIFIED`，不得按 PID 猜测。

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

- 六对象 Schema/向量、版本和 projection registry；只有 Launch Descriptor 出现在 Distribution；
- Launch Descriptor/入口变化传导到 Candidate，Kit/用户配置/Session 不污染 Distribution 身份；
- Run Plan 确切绑定 Candidate、Descriptor、Config 和 Kit，Dry Run 零进程副作用；
- 配置优先级、非法 override、任意参数/环境、secret value 持久化与日志泄漏全部拒绝；
- 路径越界、reparse、Manifest 外入口、shell/解释器、宿主绝对路径全部拒绝；
- hello/startup/readiness/liveness/status 与 OS process fact 不互相冒充；session/generation/sequence/identity 严验；
- 控制通道与 stdout/stderr 分离，日志有界，消息文本不控制行为；
- Run Session 跨 Host 重启可读、重跑产生新身份、旧 generation 消息零生效；
- stop 至少一次、幂等、grace/forced/exit/cleanup 结局可区分；错误身份不得终止任何进程；
- 本地运行不创建 Release binding、不导出、不安装、不激活、不自动重启。

## 10. 明确未批准

本候选不批准任意脚本/命令、attach、Debug Adapter、断点/热重载、远程监督、容器、OS 安全沙箱、服务注册、
生产看门狗、自动重启、孤儿进程收养/终止、真实签名/密钥、License、自动发布/安装，以及任何 Platform Protocol
或 Device Profile 业务语义变更。Engineering Kit 的长期远程设备/工具链供应链格式也不在本轮冻结。
