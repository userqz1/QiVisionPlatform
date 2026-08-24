# QiVision Camera Viewer MVP 产品与架构候选 v0.1

| 项目 | 内容 |
|---|---|
| 状态 | **PROPOSED · 未批准 · 不得开始生产实现** |
| 日期 | 2026-08-24 |
| 产品身份候选 | `qivision.camera-viewer` |
| 产品性质 | 经 QiVision PEP 派生的首个正式产品线纵向试点；不是 PEP/Workbench/Studio 的改名 |
| 第一目标平台 | Windows x64 / .NET 10 WPF Client + C++ Runtime Host |
| 直接依赖 | PEP Distribution、Product Launch/Development Run 模型、本机 Platform Protocol Transport Profile、Data Contract、Device/I/O Profile |

## 1. 产品目标与非目标

Camera Viewer MVP 面向视觉工程师和设备集成工程师，解决“发现并连接一个图像源、连续观察图像、调整受支持
参数、保存诊断事实、验证断线恢复”的最小闭环。它必须是 PEP 生成、可本地运行、可安装/激活/回滚、脱离
PEP 独立运行的产品。

MVP 必需功能：

1. 列举 Replay/Simulator Provider，创建会话并启动/停止连续采集；
2. WPF Viewer 显示有界 Preview，不持有 Production Buffer；
3. 显示设备能力、参数 Schema、连接/采集/错误状态和有界日志；
4. 保存/加载产品侧设备配置草稿，应用参数时返回逐字段结果；
5. 显式采集一帧并导出用户选择的图像/诊断包；
6. PEP 生成、发布前本地运行、显式发布、导出、安装、激活与回滚全链闭合。

第一版不承诺真实厂商相机。首个真实硬件 Adapter 必须在用户指定厂商/型号和测试设备后另立卡；不得让某个
厂商 SDK 反向定义公共设备或数据语义。MVP 的 Replay/Simulator 是正式可测试 Provider，不是 PEP Mock
Camera Viewer 夹具。

## 2. 用例视图

```plantuml
@startuml
' UML 2.0 use case diagram
title Camera Viewer MVP Use Cases
left to right direction
actor "Product Engineer" as PE
actor "Vision Engineer" as VE
actor "Support Engineer" as SE
rectangle "QiVision Camera Viewer" {
  usecase "UC1 PEP 派生并本地运行" as UC1
  usecase "UC2 发现并连接图像源" as UC2
  usecase "UC3 连续预览" as UC3
  usecase "UC4 查看/修改参数" as UC4
  usecase "UC5 单帧与显式导出" as UC5
  usecase "UC6 诊断断线与恢复" as UC6
  usecase "UC7 安装/激活/回滚" as UC7
}
PE --> UC1
PE --> UC7
VE --> UC2
VE --> UC3
VE --> UC4
VE --> UC5
SE --> UC6
UC3 .> UC2 : <<include>>
UC4 .> UC2 : <<include>>
@enduml
```

## 3. 进程与组件架构

```plantuml
@startuml
' UML 2.0 component diagram
title Camera Viewer MVP Components
package "Camera Viewer Product" {
  component "CameraViewer.App\nWPF Shell + ViewModels" as APP
  component "QiVision Platform Client" as CLIENT
  component "CameraViewer.RuntimeHost\nC++ Debug/Production Host" as RTH
  component "R-PROTOCOL" as RP
  component "R-DEVICE" as RD
  component "R-PREVIEW" as RPV
  component "Replay/Simulator Provider" as SIM
  APP --> CLIENT
  CLIENT --> RP : Platform Protocol
  RP --> RTH : Runtime Application Port
  RTH --> RD
  RTH --> RPV
  RD --> SIM : Device/I/O Profile
}
component "PEP Forge Local Runner" as PEP
component "CameraViewer Product Supervisor" as SUP
PEP --> APP : Resolved Run Plan + Local Supervision
APP --> SUP : product-internal lifecycle
SUP --> RTH : owns Debug Runtime lifecycle
note right of APP
No vendor SDK or Runtime plugin
in the WPF process
end note
@enduml
```

硬边界：

- App 与 Runtime 始终独立进程；WPF 不加载厂商 SDK、Runtime Plugin 或算法 DLL；
- App 只通过 Platform Client 消费 Runtime 事实；不得扫描 Runtime 文件或共享私有类型；
- R-PROTOCOL 只映射 Runtime Application Port，不直接操作 Provider；
- Preview 使用独立有界资源，慢 UI 只能丢预览，不得阻塞采集；
- PEP 只监督产品顶层进程，不拥有设备/Preview/Runtime 命令；
- Product Supervisor 是 Camera Viewer 产品模块，不是 PEP 的私有旁路。它只拥有 Runtime 子进程的启动顺序、
  精确进程身份、readiness、停止和故障收口；业务命令仍只能经过 Platform Client/Protocol；
- Runtime 启动、Platform Protocol handshake 与设备 Session ready 是三个不同事实，UI 不得用其中一个代替另一个。

## 4. 通用协议复用与缺口

### 4.1 已有语义

Platform Protocol Gate A 已批准的有限语义可直接复用：handshake、capability、session、结构化 error、
start/stop/cancel/status、事件/游标、日志/诊断和 Preview Descriptor。Data Contract v1.0 拥有图像、像素格式、
时间、frame 与 lineage；Device/I/O Profile 候选拥有发现、会话、参数、采集与诊断。

### 4.2 必须先批准的本机 Transport Profile

现有 Platform Protocol 没有选择传输/编码。Camera Viewer 生产代码前必须由单一 Contract Editor 形成并获批：

`qivision.platform-transport.local-pipe/v1`

- Windows Named Pipe 承载控制面，端点使用当前用户/明确服务身份 ACL；
- 有界 length-prefixed UTF-8 消息，逻辑字段来自批准的 Platform Protocol 机器 Schema；
- handshake 前不接受业务请求；每个请求/事件绑定 protocol version、server instance、session 与 request/event id；
- 图像不内联进控制帧。Runtime 从独立 Preview/Export Pool 复制后，以有界共享内存 acquisition reference 暴露；
- Descriptor 必须携带 Data Contract 投影、长度/stride/格式、sequence、expiry 和 gap，Client 验证后复制/上传并及时释放；
- pipe 断开不等于 Runtime 停止；Preview 超时不等于采集失败；不得把共享内存句柄当作持久 DataRef。

这只是 Platform Protocol 的可替换物理 Profile，不创建新的业务协议 Major，也不允许 Camera Viewer 私自增加
设备命令。Linux/远程 Transport 不在本 MVP。

### 4.3 开发运行与产品内部监督

PEP 本地运行先生成 `Resolved Run Plan`，只单独寻址和监督 `CameraViewer.App`。App 内部的 Product Supervisor 再按
固定产品配置启动 Runtime Host，并在 Runtime 进入 Platform Protocol readiness 后才允许连接设备。两层监督
使用不同 Session ID、不同协议和不同 Owner；PEP Session 不得直接收养 Runtime PID。PEP 最终强制清理可以关闭
自己创建的整个 OS Job/进程树，这是根 Session 的整体收口，不等于 PEP 获得 Runtime 的逐进程管理权。

```plantuml
@startuml
' UML 2.0 sequence diagram
title PEP-owned Product Session and Product-owned Runtime Session
participant "PEP Run Planner" as Plan
participant "PEP Local Runner" as Pep
participant "CameraViewer.App" as App
participant "Product Supervisor" as Sup
participant "Runtime Host" as Rt
participant "Platform Client" as Client
Plan -> Pep : immutable Resolved Run Plan
Pep -> App : launch_owned + supervision bootstrap
App --> Pep : hello + startup_complete
App -> Sup : start Runtime from signed product config
Sup -> Rt : launch child; capture exact identity
Rt --> Sup : process started
Client -> Rt : Platform Protocol handshake
Rt --> Client : negotiated session + readiness
App --> Pep : readiness(accepting)
note over Pep,Rt
PEP owns only App.
Sup owns Runtime.
Protocol session owns business commands.
end note
@enduml
```

## 5. 运行时通信时序

```plantuml
@startuml
' UML 2.0 sequence diagram
title Connect, Acquire and Preview
actor Engineer
participant "CameraViewer.App" as App
participant "Platform Client" as Client
participant "Runtime Host" as Runtime
participant "R-DEVICE" as Device
participant "Replay/Simulator" as Provider
participant "Preview Pool" as Preview
Engineer -> App : Connect source
App -> Client : create session + query capabilities
Client -> Runtime : handshake / session / capability
Runtime --> Client : server_instance + negotiated features
Client -> Runtime : start acquisition(command_id)
Runtime -> Device : open session + start
Device -> Provider : start bounded production
Provider --> Device : image frames
Device -> Preview : copy/reduce to independent preview resource
Runtime --> Client : PreviewDescriptor + acquisition reference
Client -> Preview : bounded acquire/copy/release
Client --> App : immutable preview view
App --> Engineer : render image + state
Engineer -> App : Stop
App -> Client : stop(command_id)
Client -> Runtime : stop
Runtime -> Device : stop and close
Runtime --> Client : completed outcome + final state
@enduml
```

## 6. 会话状态

```plantuml
@startuml
' UML 2.0 state machine
title Camera Source Session
[*] --> Disconnected
Disconnected --> Connecting : explicit connect
Connecting --> Ready : session established + capability bound
Connecting --> Faulted : structured failure
Ready --> Acquiring : start accepted then completed
Acquiring --> Ready : stop completed
Acquiring --> Recovering : connection/provider interruption
Recovering --> Acquiring : same session recovery proven
Recovering --> Faulted : recovery rejected/exhausted
Ready --> Disconnecting : explicit disconnect
Faulted --> Disconnecting : explicit close/reset
Disconnecting --> Disconnected : resources released
Disconnected --> [*]
@enduml
```

网络/pipe 连接状态、设备 Session 状态和采集状态必须分开；UI 不得把“窗口还在”显示成设备健康。取消请求、
命令接受和最终完成也必须分开。

## 7. 部署视图

```plantuml
@startuml
' UML 2.0 deployment diagram
title Camera Viewer MVP Deployment
node "PEP Engineering Workstation" as ENG {
  artifact "PEP Workbench + Forge" as PEP
}
node "Windows x64 Product Machine" as HOST {
  artifact "qivision-camera-viewer.exe\nWPF client" as APP
  artifact "qivision-camera-runtime.exe\nC++ runtime host" as RT
  artifact "Replay/Simulator assets" as DATA
  artifact "Product Lifecycle Kit" as KIT
}
PEP --> APP : pre-publish local supervision\n(engineering only)
APP --> RT : local-pipe Platform Protocol
RT --> DATA : Device/I/O Profile
KIT ..> APP : install / activate / rollback
note bottom of HOST
Installed product runs with PEP offline.
No PEP/Forge/Workbench in product payload.
end note
@enduml
```

## 8. PEP 资产映射

| PEP 对象 | Camera Viewer MVP 内容 |
|---|---|
| Product Definition | 产品身份、windows-x64、capability/extension/template 选择 |
| Capability Package | Product Shell、Platform Client、Runtime Host、Preview 基础能力 |
| Product Extension | Camera Viewer 页面、设备面板与产品专属图标/模板 |
| Template | 默认窗口布局、Replay/Simulator 示例配置 |
| Product Launch Descriptor | 随 Distribution 交付的顶层 App 固定入口与可监督能力 |
| Engineering Kit / Development Run Configuration | PEP 内部目标运行时、设备和允许覆盖；不进客户产品 |
| Resolved Run Plan / Run Session Record | 发布前运行的精确计划、进程身份、状态与清理历史；不进客户产品 |
| Product Distribution | App + Runtime + Provider + 配置 + Lifecycle Kit；不含 PEP/Definition/Plan/Build Record 正文 |

## 9. 实施波次与完成定义

1. **CV-A1a**：Launch Descriptor、Engineering Kit、Development Run Configuration、Resolved Run Plan、Run Session、
   Local Supervision 的机器契约与向量；单一 Contract Editor。
2. **CV-A1b**：Run Planner、通用 Forge Local Runner、持久 Session Store 和 Mock 产品迁移；必须消费 A1a，不私建模型。
3. **CV-A2**：本机 Platform Transport Profile、跨语言 Schema/向量、named-pipe 控制面和 Preview shared-memory Spike。
4. **CV-B**：Camera Viewer App Shell、Product Supervisor、Runtime Host、Replay/Simulator Provider，严格进程/依赖边界。
5. **CV-C**：设备发现/会话/参数/采集/Preview/诊断完整纵向链；故障注入与有界资源验证。
6. **CV-D**：PEP 资产、真实构建节点、签名仍可 Mock 但必须真实构建 App/Runtime，派生和本地运行。
7. **CV-E**：发布、导出、安装、激活、升级/回滚，PEP 离线启动；同 Candidate/Distribution 身份贯穿。

MVP 完成必须证明：真实 App 与 Runtime 是独立进程；PEP/App 两层进程 Owner 不混淆；所有产品二进制由 PEP
生成链产出；本地运行先形成可复核 Run Plan 和持久 Session 且不发布；
安装后 PEP 离线仍可运行；1000 次 start/stop 或经批准的等价故障循环无资源泄漏趋势；Preview 慢消费者不阻塞
Provider；篡改 Launch Descriptor/Manifest/Payload/activation 全部失败关闭。没有测量时不得编造帧率或延迟预算。

## 10. 未批准项

真实厂商相机、驱动安装、生产安全、真实签名/密钥、License、完整 C-PLUGIN、远程 Runtime、Linux/ARM64、
多相机同步、录制、算法流程、DNN/3D、自动更新、商业安装器、OS 服务、断点调试/热重载和正式性能承诺均不在
本候选范围。
