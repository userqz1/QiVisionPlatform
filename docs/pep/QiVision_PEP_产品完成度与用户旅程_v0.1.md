# QiVision PEP 产品完成度与用户旅程 v0.1

| 项目 | 内容 |
|---|---|
| 状态 | **IMPLEMENTED · INTERNAL PILOT READY · NOT COMMERCIAL RELEASE** |
| 日期 | 2026-08-24 |
| 范围 | 只评估和补齐 PEP 母产品；Camera Viewer 及其他正式子产品暂停 |
| 基线 | `main@e7b825724ddbae7bff47cc0b13352ebdcfe2771c` |
| 验证入口 | `pep-dotnet/Invoke-PepProductAcceptance.ps1` |

## 1. 结论

QiVision PEP 已经是一个**可运行的内部试用平台**，不是只有文档或界面样板。当前代码能够从 Workbench/CLI
完成 Mock Product Definition、校验、求解、九阶段派生、Candidate、Manifest/Record、显式发布、导出、
不可变安装、激活、回滚及 PEP 离线运行；发布前还可对固定 Mock Candidate 做独立进程本地运行。

PEP 仍不能被称为“正式软件产品生产平台已经完成”：真实构建节点、正式签名/密钥、正式 License、通用
Product Run、商业安装器以及任何正式 2D/相机/DNN/3D 子产品尚未完成。现阶段可以证明平台机制闭环，
不能证明已经能够生产商业子产品。

## 2. 实际用户旅程

| 用户旅程 | 当前结果 | 性质 | 证据 |
|---|---|---|---|
| 启动 Workbench、查看健康与目录 | 可用 | 真实 Host、文件存储、WPF | Application/Workbench Conformance |
| 全新数据根准备示例 | 可用 | 用户显式动作；8 项 Mock Catalog | `bundled_sample_is_explicit_idempotent...` |
| 创建/保存 Product Definition | 可用 | 正式 Application API 与 revision 并发控制 | Application/CLI/Workbench Conformance |
| Catalog Snapshot、Validate、Resolve | 可用 | 精确 Snapshot 绑定；stale 失败关闭 | PEP-1、CLI、Workbench |
| 九阶段派生 | 可用但含 Mock | Coordinator/Store/恢复真实；Build/Provider 为 Mock | Pipeline、PEP-3/4/6 Integration |
| 查看事件、Plan、Record、Candidate、Manifest、追溯 | 可用 | 类型化查询与稳定身份 | PEP-6、Workbench |
| 发布前本地运行 | 有限可用 | 只允许固定 Mock Camera Viewer；会话仅进程内 | Workbench Local Run 2 场景 |
| 显式 Publish | 可用但签名为 Mock | binding/outbox/幂等/崩溃恢复真实 | Publish/PEP-3/4/6 |
| Export Distribution | 可用 | 原子目录导出、已存在目标失败关闭 | PEP-5/6 |
| 安装、激活、升级并存、回滚 | 内部试用可用 | Product Lifecycle Kit；不是商业安装器 | Product Lifecycle 15 场景 |
| 关闭 PEP 后启动子产品 | 可用 | 零 `QiVision.Pep.*` 依赖的 Mock EXE | PEP-5/6 Integration |
| CLI 自动化 | 可用 | 与 Workbench 共用同一 Host/Application 模型 | CLI 9 场景 |
| Workbench 双主题/键盘/虚拟化 | 机器门通过 | 全新数据根及已填充根均验证；真机读屏、指针体验仍未验证 | Workbench 32 场景/20 页渲染 |

## 3. 真正可用

- 单一 Forge Host、Workbench 与 CLI；
- Definition/Catalog/Validate/Resolve/Plan 的确定性身份链；
- 文件型 Operation、Record、Candidate、Release、Event、Idempotency 与 durable outbox；
- 九阶段编排、取消线性化、owner fence、显式接管和崩溃恢复；
- Manifest/Record/Publication/Export 的交叉绑定与篡改失败关闭；
- 历史 Operation、Publish、Plan、Release Capability 与健康查询；
- 不可变版本安装、显式激活、回滚和离线 launcher；
- 内部试用用的 framework-dependent Workbench/CLI 可执行包。

## 4. 明确为 Mock

| 项目 | 当前 Mock 内容 | 为什么不能冒充正式能力 |
|---|---|---|
| Product Catalog | `mock.camera-viewer`、Mock Capability/Template/Extension | 没有正式产品资产 Owner 与兼容承诺 |
| Build Executor | 固定 Mock Runner | 没有接入真实源码、编译器、SDK 或制品链 |
| Conformance Provider | 固定可审计检查 | 没有真实 Platform/Plugin/Product 检查实现 |
| Signer | 确定性 Mock SHA-256 签名 | `trusted=false`、`production=false`，没有密钥身份与轮换 |
| License | 只校验 feature 映射 | 没有 License 服务、激活或现场执行 |
| 子产品 | 可执行 Mock Camera Viewer fixture | 只证明交付独立性，不提供相机业务功能 |

## 5. 缺失与需要优化

### 5.1 阻止正式产品生产的缺失

1. 真实 Platform Release 与真实 Capability Package 资产；
2. 可配置的真实构建工具链/构建节点，而不是固定 Mock Executor；
3. 正式签名身份、密钥保护、轮换、撤销与离线签名流程；
4. 正式 License 机制；
5. 通用 Run Planner、持久 Run Session、崩溃后的孤儿进程证明与恢复；
6. 首个正式子产品的 Definition、扩展、运行时与业务 Conformance。

这些事项涉及新公共契约、安全或正式产品范围，不能以“完成度优化”名义直接实现。

### 5.2 内部试用后的优化项

- 真机读屏朗读顺序、指针命中、窗口缩放与长时间交互性能；
- 突然断电后的目录元数据持久性；
- Local Run 工作目录保留/清理策略和跨 Host Session 恢复；
- 商业安装器、开始菜单/卸载器、自包含 Runtime、自动更新；
- 大规模 Catalog/Event Store 的索引、分页和性能预算；
- PEP 包版本号、正式发行渠道与受支持升级路径。

## 6. 本轮补齐

- 修正 `pep-dotnet/README.md` 的 PEP-0 过期说明，提供当前真实快速入口；
- 将 Product Run Conformance 纳入根解决方案，避免根构建遗漏已合并机器契约；
- 新增一键产品验收与 framework-dependent Workbench/CLI 打包脚本；
- 修复全新数据根下空页面的键盘审计语义，并用发布后 Workbench EXE 固定验证首次启动；
- 修复打开 Definition 后 Pipeline “开始派生”命令不刷新的会话联动；
- 把可用、Mock、缺失和优化项集中到本报告，停止从零散 Work Item 推断产品状态。

本轮没有修改 Application API、身份投影、Schema/Golden、状态机、发布/签名语义或 Camera Viewer 产品代码。

## 7. 完成定义

PEP 本轮完成度收口通过必须同时满足：

1. 根解决方案 Release 构建 0 警告、0 错误；
2. Host/Application、CLI、Workbench、PEP-6、Product Lifecycle、Product Run 六组用户旅程全部通过；
3. 发布目录中的 CLI 可以独立显示帮助；
4. 发布目录中的 Workbench 可以完成 10 页 Light 主题渲染、键盘和虚拟化门；
5. 生成的机器摘要明确标注 internal pilot、Mock signer 和 framework-dependent；
6. 不把以上结果描述为独立 Reviewer PASS、正式签名、正式产品或商业发布。
