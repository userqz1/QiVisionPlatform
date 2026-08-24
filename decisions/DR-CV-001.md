# DR-CV-001 — QiVision Camera Viewer MVP 与通用本地运行边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-CV-001` |
| Status | **APPROVED · CV-A1a ONLY** |
| Candidate input | `f9cc7a9b9a7e383486287775ebb3b0e5daeeb4da`（成熟平台机制对照及运行所有权/恢复收口后的规范性候选快照） |
| Effective baseline | `main@47cd31526d00168c3f51a9bf9b63c8789fc06249` |
| Human Approver / role | zqfly / QiVision Architecture Owner |
| Decided at | `2026-08-24T11:45:20Z` |
| Relation | 启动 DR-PEP-011 §3.5 的首个真实子产品入口；不修改 DR-PEP-001～012 |

## 1. 候选结果

| # | 候选 | Outcome |
|---|---|---|
| 1 | 选择 `qivision.camera-viewer` 作为首个正式子产品纵向试点 | **APPROVED** |
| 2 | 产品交付入口与工程运行模型拆分：只有 `qivision.product-launch/v1` 是签名 Payload | **APPROVED** |
| 3 | Engineering Kit、Development Run Configuration、Resolved Run Plan、Run Session 留在 PEP 内部 | **APPROVED** |
| 4 | `pep.local-supervision/v1` 独立于 stdout/stderr；`launch_owned` 使用 fenced Session、Windows Job crash containment 与证据化恢复，不自动重启 | **APPROVED** |
| 5 | Camera Viewer App/Runtime 始终分进程；PEP 拥有 App，产品内 Supervisor 拥有 Runtime | **APPROVED** |
| 6 | Windows local-pipe 控制面 + 独立 Preview Pool/共享内存数据面作为首个 Transport Profile 方向 | **APPROVED AS DIRECTION; CV-A2 REMAINS LOCKED** |
| 7 | MVP 先用 Replay/Simulator Provider；真实厂商相机另行选择和批准 | **APPROVED AS MVP BOUNDARY; PRODUCT CODE REMAINS LOCKED** |
| 8 | CV-A1a→A1b→A2→B→C→D→E 顺序、Conformance、停止条件和不批准项 | **APPROVED; ONLY CV-A1a UNLOCKED** |

候选细节以 [开工收口 Work Item](../docs/work-items/WI-CAMERA-VIEWER-MVP-START-CLOSURE-001.md)、
[Product Run 协议候选](../docs/pep/QiVision_Product_Run_Profile与本地监督协议_v0.1.md)和
[Camera Viewer 产品架构候选](../docs/products/camera-viewer/QiVision_Camera_Viewer_MVP_产品与架构候选_v0.1.md)为准。

候选的外部机制证据见
[成熟开发平台机制对照](../docs/pep/QiVision_PEP_成熟开发平台机制对照与收敛_v0.1.md)。该证据文件不是独立批准对象，
其结论只有进入上述规范候选和本记录后才具约束力。

## 2. 为什么不是直接开始写 Camera Viewer

现有 PEP 固定 Mock Profile 不能表达其他产品，而且把客户启动入口、开发机配置和运行会话隐含在同一实现中；
Platform Protocol 只有 Gate A 逻辑语义，没有本机物理 Transport；Device Profile 也尚未选择真实厂商 Adapter。
直接编码会迫使 App、Runtime 和 PEP 各自发明 Kit、启动、会话、消息、Preview 和错误形状，形成多套不可复用
事实。本候选先关闭公共边界，再用 Camera Viewer 验证。

## 3. 不批准

本记录不批准生产代码、真实厂商相机、驱动/SDK、完整 C-PLUGIN、真实签名/License、远程 Runtime、
Linux/ARM64、Production Service、商业安装器、自动更新、多相机/录制/算法/DNN/3D、正式性能承诺、任意
脚本/命令、attach、Debug Adapter、断点调试/热重载、自动重启、仍存活孤儿进程收养/重绑，以及对既有身份 Golden、
Manifest 投影或 Platform Protocol 业务语义的改写。

## 4. 审查与批准门

本候选为 `F3`。Reviewer PASS 不能替代 Human Approval。批准本记录先解锁 CV-A1a；A1a 独立通过后才可启动
CV-A1b，A1b 通过后才可启动 CV-A2；CV-A2 的机器 Transport 制品必须经独立实质审查后才解锁 CV-B。任何
Builder/Integrator/Reviewer 角色合并必须由 Human Architecture Owner 另行给出精确 Waiver，
DR-PEP-010/012 的旧 Waiver 不沿用。

## 5. Human Approval

批准消息由 Human Architecture Owner 在 Builder 会话中明确发出，并逐字记录如下：

> 我批准 DR-CV-001，批准输入为 commit f9cc7a9b9a7e383486287775ebb3b0e5daeeb4da；批准范围、实施波次、Conformance、运行所有权与不批准项，以 WI-CAMERA-VIEWER-MVP-START-CLOSURE-001、Product Launch/Development Run 协议候选和 Camera Viewer MVP 架构候选为准。
> 本次仅解锁 CV-A1a 机器契约；不解锁 CV-A1b、CV-A2 或 Camera Viewer 产品代码。
> 批准人 zqfly，角色 QiVision Architecture Owner。

本批准不授予 Builder/Integrator/Reviewer 角色 Waiver，不授权合并或远程推送。
