# QiVision PEP 成熟开发平台机制对照与收敛 v0.1

| 项目 | 内容 |
|---|---|
| 状态 | **RESEARCH NOTE · 决策证据，不单独授权实现** |
| 日期 | 2026-08-24 |
| 目标 | 检查 PEP 从“能生成/能启动”走向可长期演进的内部产品工程平台还缺哪些机制 |
| 规范落点 | Product Launch/Development Run 候选、Camera Viewer MVP 候选和后续 Work Item |

## 1. 结论

PEP 已经具备产品定义、求解、物化、构建、Conformance、打包、发布和安装/激活/回滚主链，但“开发一个
产品”的工作面仍不能只用一个 Run Profile 表达。成熟平台普遍把下列对象分开：

1. 要生成什么产品；
2. 用哪套目标、工具链和运行设备；
3. 如何构建、部署、运行和调试；
4. 本次执行前解析出的不可变计划；
5. 实际会话、进程身份、状态和历史；
6. 客户交付物中的启动事实与开发机私有配置。

因此 QiVision 不照搬任何一家产品，而是吸收这些稳定边界，形成自己的 Product Engineering Model。

## 2. 官方机制对照

| 参照 | 官方机制 | 对 QiVision 的直接启示 |
|---|---|---|
| [Qt Creator Kits](https://doc.qt.io/qtcreator/creator-preferences-kits.html) | Kit 绑定设备、编译器、Qt、调试器、sysroot、构建/运行环境 | 新建 PEP Engineering Kit；目标、工具链、运行设备和调试器不得散落在 Definition/脚本中 |
| [Qt Creator 项目配置](https://doc.qt.io/qtcreator/creator-configuring-projects.html) | Build、Deploy、Run 设置分开，且按 Kit 产生配置 | Forge Build、部署/安装、Local Run 和 Debug 必须是相邻但独立的操作 |
| [Qt Creator 项目环境](https://doc.qt.io/qtcreator/creator-how-set-project-environment.html) | 可共享配置与本机用户配置分开，构建/运行环境分开 | 产品资产、团队运行配置、本机覆盖和密钥必须有明确作用域与优先级 |
| [Eclipse 产品配置](https://help.eclipse.org/latest/topic/org.eclipse.pde.doc.user/guide/tools/editors/product_editor/editor.htm) | 产品内容、配置、品牌、许可、更新集中建模 | Product Definition 继续做产品选择权威；运行/调试不能反向成为第二份产品定义 |
| [Eclipse Product 概念](https://help.eclipse.org/latest/topic/org.eclipse.pde.doc.user/concepts/product.htm) | 产品是可独立运行的完整交付，开发配置不是运行时依赖 | 客户产品只携带最小 Product Launch Descriptor，不携带 PEP 开发配置、Kit 或 Run Session |
| [Eclipse p2](https://help.eclipse.org/latest/topic/org.eclipse.platform.doc.isv/guide/p2_api_overview.htm) | 先解析可检查的 provisioning plan，再执行动作 | Local Run 也必须先产生可预览的 Resolved Run Plan，再启动进程 |
| [VS Code 调试配置](https://code.visualstudio.com/docs/debugtest/debugging-configuration) | launch 与 attach 分开；配置有 workspace/user 作用域；支持复合配置和前后任务 | 启动所有权必须显式；attach 不得终止已有进程；Debug Profile 独立于运行监督 |
| [Debug Adapter Protocol](https://microsoft.github.io/debug-adapter-protocol/overview) | UI 与具体调试器由语言中立 Debug Adapter 解耦 | 断点、线程、栈、变量不得进入 Local Supervision；未来通过可替换 Debug Adapter 接入 |
| [Kubernetes Probes](https://kubernetes.io/docs/concepts/workloads/pods/pod-lifecycle/#container-probes) | startup、readiness、liveness 是不同信号，触发不同动作 | “进程存在、启动完成、可接受操作、业务降级”必须分开；超时不能自动等价为进程死亡 |
| [Docker Compose 启停顺序](https://docs.docker.com/compose/how-tos/startup-order/) | 依赖可以等待 started、healthy 或 completed，不把 running 当 ready | 多进程产品的依赖条件必须机器化；PEP 默认只监督产品顶层进程，产品内部监督器管理其进程图 |
| [Backstage Software Templates](https://backstage.io/docs/features/software-templates/) | 模板有参数 Schema、顺序动作、执行前复核、独立任务历史和结果链接 | PEP Product Archetype 需要 Owner、版本、输入 Schema、Dry Run/Review 和不可变派生任务记录 |

## 3. 收敛后的对象模型

```plantuml
@startuml
' UML 2.0 class diagram
title PEP Product Engineering and Run Model
class ProductDefinition <<build-time>>
class EngineeringKit <<engineering>>
class DevelopmentRunConfiguration <<engineering>>
class ResolvedProductPlan <<build-time>>
class ProductDistribution <<delivery>>
class ProductLaunchDescriptor <<delivery>>
class ResolvedRunPlan <<engineering>>
class RunSessionRecord <<engineering>>
class DebugProfile <<engineering, future>>

ProductDefinition --> ResolvedProductPlan : resolve
ResolvedProductPlan --> ProductDistribution : build/package
ProductDistribution *-- ProductLaunchDescriptor : signed payload
DevelopmentRunConfiguration --> ProductLaunchDescriptor : select
DevelopmentRunConfiguration --> EngineeringKit : run facet
ProductDistribution --> ResolvedRunPlan : exact identity
DevelopmentRunConfiguration --> ResolvedRunPlan : typed choices
EngineeringKit --> ResolvedRunPlan : exact snapshot
ResolvedRunPlan --> RunSessionRecord : start creates new session
DebugProfile ..> ResolvedRunPlan : optional adapter binding
@enduml
```

CV-A1 只消费 Engineering Kit 的 run facet。未来是否把 build facet 绑定进 Build Record、而不是改变已冻结的
Resolved Product Plan 身份，必须另行裁定；本候选不修改现有 Plan 投影。

对象边界：

- **Product Launch Descriptor**：客户交付物的一部分，只描述受签名保护的固定启动入口和可声明的运行能力；
- **Engineering Kit**：PEP 内部目标/工具链/运行设备/调试器能力快照，不进入客户产品；
- **Development Run Configuration**：团队或本机选择，不进入客户产品，不得改变签名入口或产品身份；
- **Resolved Run Plan**：启动前生成的不可变事实，绑定精确 Distribution、Launch Descriptor、Kit 和资源分配；
- **Run Session Record**：每次运行的新身份和历史；重跑产生新 Session，不改写旧 Session；
- **Debug Profile**：未来经 Debug Adapter 使用；不属于 Local Supervision v1。

## 4. 还必须具备的横切机制

| 机制 | 规则 | 首次落点 |
|---|---|---|
| 配置作用域 | Distribution 事实 > 团队运行选择 > 本机允许覆盖 > Session 动态分配；低层不得改写高层身份/信任事实 | CV-A1a |
| Run Plan/Dry Run | 启动前显示精确制品、入口、Kit、权限、资源、端点和清理策略；验证失败不得启动 | CV-A1a/A1b |
| 会话持久化 | desired/observed state、进程身份、generation、exit/cleanup、诊断引用可恢复；内存 Channel 只作提示 | CV-A1b |
| 所有权 | `launch_owned` 与 `attach_observed` 分开；v1 只批准前者；attach 默认不得停止目标 | 后续候选 |
| 健康语义 | OS process fact、startup、readiness、liveness observation、degraded 分开；自动重启默认关闭 | CV-A1a/A1b |
| 环境与密钥 | clean environment + 类型化 allowlist；只保存 secret reference，不保存值；日志必须脱敏 | CV-A1a/A1b |
| 资源/端点分配 | Session 命名空间分配 pipe/shared-memory/temp/log；冲突、配额和清理可判定 | CV-A1b/A2 |
| 产品内部进程图 | PEP 监督顶层 Product App；App 的产品内 Supervisor 拥有 Runtime/Helper 的顺序、readiness 与停止 | CV-B |
| Debug Adapter | Local Supervision 只管生命周期；断点/线程/变量/REPL 走独立 Debug Adapter | 后续候选 |
| 模板治理 | Archetype 的 Owner、版本、输入 Schema、动作版本、Dry Run 和 Task History | PEP 后续增强 |
| 安装/更新 | 继续使用已批准 Product Lifecycle Kit；解析与执行分开，不由 Local Run 旁路安装 | 已有/后续增强 |

## 5. 本轮不照搬的内容

- 不把 PEP 做成通用容器编排器或操作系统服务管理器；
- 不把 Qt Kit 文件、VS Code `launch.json`、Eclipse `.product` 或 Docker Compose 格式直接作为公共契约；
- 不允许任意命令、脚本、环境变量替换或未审查的模板 Action；
- 不在 Camera Viewer MVP 中提前批准 attach、断点调试、热重载、远程运行或自动重启；
- 不让开发运行配置进入客户产品，也不让客户启动依赖 PEP 在线。

## 6. 决策影响

原“一个 Product Run Profile 作为签名 Payload”的候选应当被拆分。随产品交付并受签名保护的是
`Product Launch Descriptor`；PEP 的 Development Run Configuration、Engineering Kit、Resolved Run Plan 和
Run Session Record 均为内部工程对象。它们通过摘要和 Session 事实绑定到 Distribution，但不进入客户 Payload。
这一修改仍处于未批准候选期，不修改既有 Manifest 身份公式和 Golden。
