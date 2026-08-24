# QiVision Product Run Profile 与本地监督协议 v0.1

| 项目 | 内容 |
|---|---|
| 状态 | **PROPOSED · 未批准 · 不得用于生产实现** |
| 日期 | 2026-08-24 |
| 所有者 | QiVision PEP / Product Runtime Boundary |
| 适用范围 | PEP 对已验证 Product Distribution 的发布前本地启动、观察与停止 |
| 不适用范围 | Studio↔Runtime Platform Protocol、设备协议、Plugin ABI、远程运行、生产服务管理 |

## 1. 为什么需要独立协议

当前 PEP 只对 `mock.camera-viewer@0.1.0/windows-x64` 使用固定入口和 `STOP` 文本。它证明了
Candidate 可以在发布前独立运行，却不是可供相机、2D、DNN、3D 产品共同消费的契约。

本候选定义两个不同对象：

- `pep.product-run-profile/v1`：Distribution 内的声明式启动资产；
- `pep.local-supervision/v1`：PEP Host 与产品顶层进程之间的本地监督消息。

它们只管理**产品进程生命周期**。产品内部客户端与 Runtime 的握手、能力、启停、状态、错误、日志和
Preview 继续由 Platform Protocol 拥有。任何实现不得用本协议复制 Runtime 业务命令。

## 2. 权威资产与身份绑定

每个支持本地运行的 Distribution 必须包含：

```text
config/qivision-product-run-profile.json
```

该文件必须作为普通 Payload 进入 Payload Manifest；其内容摘要因此传导到 Distribution/Candidate 身份和签名
投影。v1 不为它新增第二套身份公式，也不修改既有 Manifest 投影。

最小逻辑结构：

```json
{
  "schema": "pep.product-run-profile/v1",
  "profile_id": "camera-viewer.desktop",
  "product_id": "qivision.camera-viewer",
  "target": "windows-x64",
  "entrypoint": {
    "relative_path": "bin/qivision-camera-viewer.exe",
    "arguments": ["--pep-local-run"]
  },
  "supervision": {
    "protocol": "pep.local-supervision/v1",
    "transport": "stdio-jsonl",
    "capabilities": ["ready", "structured-log", "health", "stop"]
  }
}
```

约束：

1. `relative_path` 必须是规范相对路径、位于已验证 Payload 集合中，且对应 Payload 的 `type` 必须为
   `executable`、`media_type` 必须在目标平台允许清单中；不得引用宿主绝对路径。
2. Host 必须使用参数数组启动，`UseShellExecute=false`；不得经 shell 拼接命令。
3. Profile 不得声明任意环境继承、脚本解释器、提权、网络端点或安装动作。
4. Host 必须先重验密封 Candidate、Manifest、Profile 和全部 Payload，再物化和启动。
5. Mock 签名不等于受信任签名；使用 Mock Signer 的产品只允许内部开发模式。

## 3. 本地监督消息

v1 采用 UTF-8 JSON Lines：产品 `stdout` 专用于协议信封，`stderr` 是有界诊断流。未知 Major 必须拒绝；
未知可选字段可忽略。每条信封至少含 `schema/type/session_id/sequence/occurred_utc`。

| 方向 | 消息 | 必需语义 |
|---|---|---|
| Product→Host | `hello` | Profile/协议版本、产品与 Distribution 身份、PID、进程启动身份、随机 nonce |
| Product→Host | `ready` | 产品顶层进程已经完成自身静态校验；不代表内部 Runtime 已进入生产运行 |
| Product→Host | `health` | `starting/ready/degraded/stopping` 与稳定 reason IDs；只用于观察 |
| Product→Host | `log` | level/category/event_id/message；Host 以有界缓冲保存，不按 message 分支 |
| Host→Product | `stop_request` | request_id、reason；“已发送”不等于已停止 |
| Product→Host | `stop_accepted` | 只表示产品接管停止请求；最终退出由 OS 进程事实确认 |

Host 配置拥有 ready/停止等待预算，但数值不进入协议 v1。heartbeat/health 超时只能标记
`unresponsive/unknown`，不得单凭超时宣告进程死亡或重用其身份。进程身份至少使用 PID + 启动时间 + nonce；
PID 单独不足以抵御复用。

## 4. 状态机

```plantuml
@startuml
' UML 2.0 state machine
title Product Local Run Session
[*] --> Preparing
Preparing --> Starting : Candidate/Profile/Payload verified
Preparing --> Failed : verification/materialization failure
Starting --> AwaitingReady : process identity captured
Starting --> Failed : process start failure
AwaitingReady --> Running : hello + ready valid
AwaitingReady --> Unresponsive : observation budget elapsed
Running --> Degraded : health(degraded)
Degraded --> Running : health(ready)
Running --> StopRequested : explicit stop_request
Degraded --> StopRequested : explicit stop_request
Unresponsive --> StopRequested : explicit operator stop
StopRequested --> Exited : OS confirms exit
Running --> Exited : process exits independently
Degraded --> Exited : process exits independently
Exited --> [*]
Failed --> [*]
@enduml
```

`StopRequested` 不是成功终态。Host 关闭必须先请求停止；预算耗尽后可以终止其仍能以精确进程身份控制的
进程树。Host 崩溃后的孤儿恢复不属于 v1，必须报告 `NOT_VERIFIED`，不得按 PID 猜测收养或终止。

## 5. 交互时序

```plantuml
@startuml
' UML 2.0 sequence diagram
title Verified Candidate Local Run
actor Engineer
participant Workbench
participant "Forge Local Runner" as Runner
database CandidateStore
participant "Product Process" as Product
Engineer -> Workbench : Start local run(candidate_id)
Workbench -> Runner : explicit start
Runner -> CandidateStore : read sealed content
CandidateStore --> Runner : Candidate bytes + identity
Runner -> Runner : verify package/profile/payloads\nmaterialize isolated workspace
Runner -> Product : start fixed payload entrypoint\n(no shell)
Product --> Runner : hello
Product --> Runner : ready
Runner --> Workbench : running + process identity
Product --> Runner : bounded health/log events
Runner --> Workbench : live observations
Engineer -> Workbench : Stop
Workbench -> Runner : stop_request
Runner -> Product : stop_request
Product --> Runner : stop_accepted
Product --> Runner : OS process exit
Runner --> Workbench : exited + exit code
@enduml
```

## 6. 与其他协议的关系

```plantuml
@startuml
' UML 2.0 component diagram
title Protocol Ownership Boundaries
component "PEP Workbench" as WB
component "Forge Local Runner" as LR
component "Derived Product App" as APP
component "Runtime Host" as RT
component "Device Adapter" as DEV
WB --> LR : Forge Host API
LR --> APP : Product Run Profile\nLocal Supervision
APP --> RT : Platform Protocol\n(local transport profile)
RT --> DEV : Device/I/O Plugin Profile
note bottom of LR
Does not own Runtime commands,
Preview or device semantics
end note
@enduml
```

## 7. Conformance 门

正式实现至少必须证明：

- Schema 正/负向量、未知字段与版本拒绝；
- Profile 文件和入口字节任一变化均传导到 Candidate 身份；
- 路径越界、reparse、Manifest 外入口、shell/解释器和宿主绝对路径全部拒绝；
- hello/ready 身份与实际进程、Candidate、Distribution 逐字段一致；
- stdout 非协议行、重复/倒退 sequence、错误 session/nonce 失败关闭；
- 日志有界，消息文本不控制行为；
- stop 的接受、退出和强制终止可区分；Host dispose 不遗留仍受其控制的进程树；
- 本地运行不创建 Release binding、不导出、不安装、不激活。

## 8. 明确未批准

本候选不批准任意 Run Profile、脚本、调试器/断点、热重载、远程监督、容器、OS 安全沙箱、服务注册、
生产看门狗、崩溃孤儿恢复、真实签名/密钥、License、自动发布/安装，以及任何 Platform Protocol 或 Device
Profile 业务语义变更。
