# WI-CAMERA-VIEWER-MVP-START-CLOSURE-001 — 首个真实子产品与通用运行协议开工收口

| 项目 | 内容 |
|---|---|
| 状态 | **APPROVED · CV-A1a AUTHORIZED · LATER WAVES LOCKED** |
| 输入基线 | `main@47cd31526d00168c3f51a9bf9b63c8789fc06249` |
| 候选产品 | `qivision.camera-viewer` / QiVision Camera Viewer MVP |
| 审查级别 | `F3`：新增协议、跨进程、共享内存、子产品阶段授权 |
| Builder | Codex（仅候选文档；生产实现未启动） |

## 1. 目标

在 PEP-6 试用底座和发布前 Local Run 纵向切片之上，选择 Camera Viewer 作为第一个正式子产品方向，先关闭
通用运行协议和产品内部通信缺口，再开始产品代码。结果必须能回答：谁启动谁、哪个协议管哪段通信、哪些对象
进入 PEP、产品如何脱离 PEP、首版为什么仍不等于真实相机支持。

## 2. 协议现状与裁定

| 通信边界 | 当前事实 | 本候选裁定 |
|---|---|---|
| PEP 产品/工程运行模型 | 一个 Mock 固定入口同时隐含交付入口、开发配置和会话 | 拆成 Launch Descriptor、Engineering Kit、Development Run Configuration、Resolved Run Plan、Run Session |
| PEP/Forge → 派生产品顶层进程 | 只有 Mock 固定入口与 `STOP` 文本 | 新建独立控制通道上的 `pep.local-supervision/v1`；stdout/stderr 只作诊断 |
| 产品 App → Runtime | Platform Protocol Gate A 有语义、无 Transport/Codec | 复用现有业务语义；新建可替换的 `qivision.platform-transport.local-pipe/v1` 物理 Profile |
| Runtime → 相机/图像源 | Device/I/O Profile 候选，尚无首个硬件 Adapter | MVP 先用正式 Replay/Simulator Provider；真实硬件另行选择和批准 |
| Preview 大数据 | 已批准控制/数据面分离，无本机物理 Profile | Named Pipe 只走控制；Preview/Export Pool + 有界共享内存 acquisition reference |

任何一层不得冒充另一层：Product Run 协议不得增加 Runtime 命令；Platform Protocol 不得负责 PEP
派生/发布；Device Profile 不得定义 UI 或产品进程生命周期。

规范输入：

- [Product Run Profile 与本地监督协议](../pep/QiVision_Product_Run_Profile与本地监督协议_v0.1.md)
- [成熟开发平台机制对照与收敛](../pep/QiVision_PEP_成熟开发平台机制对照与收敛_v0.1.md)
- [Camera Viewer MVP 产品与架构候选](../products/camera-viewer/QiVision_Camera_Viewer_MVP_产品与架构候选_v0.1.md)
- [Platform Protocol Gate A最小范围](../architecture/QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md)
- [硬件集成层架构](../architecture/QiVision_硬件集成层架构_v0.1.md)

## 3. 候选批准范围

1. 选择 `qivision.camera-viewer` 作为 PEP6-E 首个正式子产品纵向试点；它是 PEP 输出，不是 PEP/Studio 改名。
2. 批准 Product Launch/Development Run 六对象模型：只有 Product Launch Descriptor 是签名 Payload；Kit、开发配置、
   Run Plan 和 Run Session 均留在 PEP 内部，不改 Manifest 身份投影。
3. 批准 Run 必须先 Resolve/Dry Run；v1 仅 `launch_owned`，自动重启禁用；Start 幂等、Session owner fence、
   Windows Job crash containment、带进程缺席证据的显式 takeover，以及 startup/readiness/liveness/OS 进程事实分开。
4. 批准 App/Runtime 始终分进程，PEP 只监督顶层 App；App 内 Product Supervisor 拥有 Runtime 进程，业务只走
   Platform Client/Protocol。
5. 批准 Windows Named Pipe 控制面与 Preview Pool/共享内存数据面的 Transport Profile 方向；机器 Schema、
   frame 编码和 Conformance 必须由 CV-A2 单一 Contract Editor 落地后再审。
6. 批准 MVP 使用正式 Replay/Simulator Provider 验证公共边界；不把它描述为真实相机支持。
7. 批准 CV-A1a→A1b→A2→B→C→D→E 波次和每波独立写集；A1/A2 未通过前不得开始产品 App/Runtime 生产实现。

## 4. 实施波次与写者边界

| 波次 | 交付物 | 直接前置 | 主要写集 |
|---|---|---|---|
| CV-A1a | 六对象机器 Schema/向量/projection registry、配置作用域、监督逻辑/物理 Profile | Human Approval；Contract Editor | `pep-dotnet/contracts/product-run/**`、公共 DTO/Ports、测试 |
| CV-A1b | Run Planner、文件型 Session Store、通用 Forge Runner、Mock 迁移 | A1a PASS | Application/Storage LocalRun、测试 |
| CV-A2 | Platform local-pipe Transport Profile、控制帧/Preview descriptor、C++/.NET codec、Spike/Conformance | A1b；Contract Editor | `contracts/platform-protocol/transport/local-pipe/**`、独立 transport 模块/测试 |
| CV-B | Camera Viewer WPF App、C++ Runtime Host、Replay/Simulator Provider | A2 PASS | 新 `products/camera-viewer/**`；不改长期契约 |
| CV-C | 发现/会话/参数/采集/Preview/诊断纵向链和故障注入 | B | 产品模块与 Conformance |
| CV-D | Product Definition/Capability/Extension/Template、真实构建节点、PEP 本地运行 | C | PEP 产品资产与构建 Adapter |
| CV-E | 发布/导出/安装/激活/升级/回滚、PEP 离线 E2E | D | 产品/PEP 集成测试，不新增生产语义 |

公共 Schema/Protocol、根 solution、Product Definition 资产和集成测试各自只能有一个写者。CV-B/C 不得在
A2 之前用产品私有 DTO 或直接文件/pipe helper 预演第二套协议。

## 5. 开工 Conformance

### CV-A1a/A1b

- 六对象 Schema/正负向量；只有 Launch Descriptor 随 Distribution，且变化传导到 Candidate；Kit/Config/Session 不传导；
- Run Plan 确切绑定 Candidate/Descriptor/Config/Kit，Dry Run 无进程副作用；
- 配置作用域和 typed override 可判定；任意参数/环境、secret value 持久化或日志泄漏拒绝；
- 固定 Payload 入口、参数数组、no-shell、路径/reparse/宿主绝对路径拒绝；
- hello/startup/readiness/liveness/status/log/stop 的 session/generation/sequence/process identity 验证；
- Run Session 跨重启持久、重跑新 identity、旧 generation 零生效；自动重启禁用；
- Start 幂等回放/冲突、Session owner fence、单调 epoch、旧 owner 零生效与 desired/observed state 分权；
- Job Object `KILL_ON_JOB_CLOSE`/禁止 breakaway；Host crash 后无精确缺席证据不接管，有证据只按 process_lost 收口；
- Host 释放/异常路径进程树收口；本地运行零 Publish/Export/Install。

### CV-A2

- .NET/C++ 对同一机器向量互解；版本/feature/大小上限、重复/乱序/截断/未知必需语义拒绝；
- Named Pipe ACL、server instance/session/request/event 绑定；断线恢复不伪造连续历史；
- Preview shared-memory descriptor 越界、过期、stale generation、恶意长度和慢消费者负向；
- Preview 停滞不降低 Replay/Simulator 采集进度，控制帧永不内联完整图像。

### Camera Viewer E2E

- App/Runtime 两个真实进程，产品引用图无 PEP/Forge/Workbench/Store/F-*；
- PEP 派生的同一 Candidate 在发布前运行、发布后导出、安装、激活并在 PEP 离线后运行；
- 设备状态、会话状态、采集状态、连接状态可判定且不互相冒充；
- 篡改 Profile/Manifest/Payload/共享内存 descriptor/activation 全部失败关闭；
- 资源/性能只报告实测，不预填预算。

## 6. write_set / protected

```yaml
write_set:
  - docs/pep/QiVision_Product_Run_Profile与本地监督协议_v0.1.md
  - docs/pep/QiVision_PEP_成熟开发平台机制对照与收敛_v0.1.md
  - docs/products/camera-viewer/QiVision_Camera_Viewer_MVP_产品与架构候选_v0.1.md
  - docs/work-items/WI-CAMERA-VIEWER-MVP-START-CLOSURE-001.md
  - docs/work-items/README.md
  - docs/pep/README.md
  - decisions/DR-CV-001.md
read_only:
  - docs/architecture/**
  - docs/pep/QiVision_PEP_总体架构_v1.0.md
  - docs/pep/QiVision_Forge_引擎模块与接口_v0.1.md
  - decisions/DR-PEP-001.md
  - decisions/DR-PEP-011.md
  - decisions/DR-PEP-012.md
  - contracts/**
  - pep-dotnet/**
protected:
  - contracts/**
  - pep-dotnet/**
  - runtime-cpp/**
  - studio-dotnet/**
  - product-dotnet/**
  - QiVisionPlatform.sln
  - decisions/DR-PEP-*.md
```

本卡只准备候选与批准输入，零生产代码。后续每个波次必须另建 Work Item；本卡写集不自动继承。

## 7. 不批准项

真实厂商相机/SDK/驱动、完整 Device Plugin ABI、真实签名/密钥、License、远程 Runtime、Linux/ARM64、
Production Service、OS 沙箱、商业安装器、自动更新、多相机同步、Recording、算法/DNN/3D、attach、Debug Adapter、
断点调试/热重载、自动重启、仍存活孤儿进程收养/重绑、
任意脚本/命令以及任何未经批准的长期协议业务扩张均不批准。

## 8. 停止条件

- Human Approval 前修改生产代码、公共 Schema、长期契约或根 solution；
- 把交付入口、开发机配置和运行 Session 重新合成一个 Profile，或让本机覆盖改写签名产品事实；
- 把 Mock `STOP` 文本、产品私有 DTO、stdout 协议帧或文件轮询升级成通用协议；
- 让 WPF 加载厂商 SDK/Runtime Plugin，或让 PEP Local Runner拥有设备/Preview 命令；
- 在未选择真实设备前宣称真实相机已支持；
- 使用超时推断进程死亡、把 Preview 超时当采集失败、把命令 accepted 当 completed；
- 推送远程或把 Builder 自验证写成独立 Reviewer PASS。

## 9. Done Checklist

- [x] 产品事实/工程配置/Run Plan/Session/监督与三类产品协议边界已区分
- [x] 官方成熟平台机制已对照，采纳项与拒绝照搬项已登记
- [x] 产品目标、进程/模块、数据交换、状态与部署已用 UML 2.0 表达
- [x] 实施波次、写者、Conformance、不批准项可判定
- [ ] 独立架构语义审查
- [x] Human Architecture Owner 精确批准（[DR-CV-001](../../decisions/DR-CV-001.md)）
- [ ] CV-A1a 机器契约开工
