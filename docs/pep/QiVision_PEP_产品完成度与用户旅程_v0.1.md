# QiVision PEP 产品完成度与用户旅程 v0.1

| 项目 | 内容 |
|---|---|
| 状态 | **PEP-7 PRODUCTION ENGINEERING CANDIDATE · NOT COMMERCIAL RELEASE** |
| 日期 | 2026-08-25 |
| 范围 | 只评估 PEP 母产品和零业务 Reference Product；Camera Viewer 及其他正式子产品暂停 |
| 外部审查 | ChatGPT Pro 对 `e0a3a1a6bbd9593c94ccbd2e5fb3b5f170176019` 给出 `BLOCK`（8×P1）；修复按 [WI-PEP7-PRO-REVIEW-CLOSURE-001](../work-items/WI-PEP7-PRO-REVIEW-CLOSURE-001.md) 收口 |
| 验收对象 | 每次正式验收必须由脚本以 `-ExpectedCommit` 锁定干净 HEAD，从 `git archive` 构建；静态文档不预填未来提交 |
| 验证入口 | `tools/pep7-production-candidate/Invoke-Pep7ProductionCandidate.ps1` 与闭包验证器 `Test-Pep7EvidenceArchive.ps1` |

## 1. 当前结论

QiVision PEP 已形成两套可安装的 Windows x64 产品边界：

- **PEP Authoring**：Workbench、CLI、唯一 Forge Host，以及签名 Host Profile 下的受控 Reference Product 构建、校验、派生、发布与导出；
- **Product Lifecycle Kit**：目标机信任引导、不可变安装、显式激活、升级、回滚与离线 launcher。

正式验收不再把“测试中手工组装的正式链”“安装后的 Mock 链”和“MSI 成功路径”分开证明。package-only
旅程只能使用两套 MSI 安装后的入口，完成 Host Profile 验签、受控构建、签名、发布、导出、Trust Root
bootstrap、产品安装、激活及离线启动。Reference Product 只证明母产品的真实软件生成链，不是 Camera Viewer 或商业子产品。

这仍不是商业发布就绪：商业证书/HSM、RFC 3161、正式 License、C-PLUGIN、真实业务资产、独立 clean VM、
支持的 Windows 矩阵、系统服务/驱动和自动更新均未批准或未验证。

## 2. 实际用户旅程

| 用户旅程 | 当前结果 | 边界与证据 |
|---|---|---|
| 启动 Workbench/CLI | 可安装运行 | self-contained win-x64；Authoring MSI package-only 冒烟 |
| Definition/Catalog/Validate/Resolve | 可用 | 精确 Catalog Snapshot；stale 失败关闭；示例 Catalog 仍为 Mock 资产 |
| 九阶段派生 | Reference Product 路径真实 | accepted 时冻结 Build Input/Profile/Adapter/toolchain；恢复不得改绑 |
| 构建工具授权 | Reference .NET adapter 可用 | Adapter 程序集和 SDK/MSBuild/Roslyn/targets/packs 完整闭包在进程启动前验证 |
| Conformance | 框架可用、Provider 为候选检查集 | 不冒充正式 Camera/Plugin/Product Conformance |
| Manifest/Record/追溯 | 可用 | 类型化查询、稳定身份、Candidate/Distribution/Record 交叉绑定 |
| 显式 Publish/Export | 可用 | 目标机信任与 Distribution 签名分离；无自动发布 |
| Trust bootstrap/status/update | acceptance 范围可用 | `productctl` 显式命令；Root 不从待安装 Distribution 自举 |
| 安装/升级/回滚 | per-user MSI 候选可用 | 两产品分别打包；同一 Windows Installer 事务的小更新回滚；版本五面一致 |
| PEP 离线后启动 | Reference Product 可用 | launcher 等待 `qivision.product-ready/v1` 并验证产品/Distribution 身份 |
| Evidence 移交 | 可独立复算 | 外层 ZIP 含源码快照、25 项固定测试清单、MSI、构建/签名/安装/启动原始证据 |

## 3. 已实现的母产品能力

- 单一 Forge Host、Workbench 与 CLI；
- Definition/Catalog/Validate/Resolve/Plan 的确定性身份链；
- 文件型 Operation、Record、Candidate、Release、Event、Idempotency 与 durable outbox；
- 九阶段编排、取消线性化、owner fence、显式接管和崩溃恢复；
- Manifest/Record/Publication/Export 的交叉绑定与篡改失败关闭；
- 受签 Host Profile、不可变 Build Input/Profile、固定 Adapter 与完整 .NET 工具链闭包；
- OS 证书存储内不可导出 acceptance key、目标机 2-of-2 信任与显式信任管理；
- 两套 self-contained Windows MSI，安装/修复/升级/单事务回滚/卸载；
- Product Ready 协议、独立 Lifecycle launcher 与零 PEP 依赖 Reference Product；
- 固定提交、清空输出、`git archive` 源码、25 项闭合集、逐文件摘要与可下载 Evidence Archive。

## 4. 仍为 Mock、候选或未验证

| 项目 | 当前性质 | 不得宣称 |
|---|---|---|
| Product Catalog | `qivision.reference-product` 配套的候选/示例资产 | 正式 2D、相机、DNN、3D 产品资产 |
| Build Adapter | 只批准固定 .NET Reference Product adapter | 任意命令、C++/Qt/相机 SDK 或通用构建云 |
| Conformance Provider | 固定可审计检查 | 正式 Platform/Plugin/业务产品 Conformance |
| Signer/Trust | acceptance 自签名、目标机本地策略 | 商业证书链、生产 Root ceremony、HSM、RFC 3161 |
| License | feature 映射边界 | 正式 License 服务或现场激活 |
| Reference Product | 零业务、真实编译和 readiness 探针 | Camera Viewer 或可销售子产品 |
| Windows 交付 | 当前用户、当前机器实测 | all-users、企业分发、所有 Windows/EDR/Unicode/长路径环境 |

## 5. 下一阶段缺口

1. 一个真实 Product Definition、Platform Release、Capability Package 与业务 Conformance；
2. 商业代码签名、Artifact signing、正式 Root ceremony、轮换/吊销与 RFC 3161；
3. 独立 CI/不可变 Release artifact、SBOM、许可证与漏洞扫描、受保护 release tag；
4. clean VM 和支持矩阵下的安装、升级、修复、回滚、卸载及突然断电验证；
5. 正式 License、C-PLUGIN、自动更新、服务/驱动等各自独立 Decision Record；
6. 更多工具链 Adapter 必须逐个授权，不得从 Reference .NET adapter 外推。

## 6. 正式验收定义

PEP-7 某一精确提交只有同时满足以下条件，才可称为“生产工程候选自验证通过”：

1. HEAD 等于显式 `-ExpectedCommit`、工作树干净，并从该提交的 `git archive` 构建；
2. `out/pep7-d` 在验收前被安全清空，禁止复用旧 build/publish 输出；
3. 根解决方案 Release 0 警告/0 错误，固定清单中的 25 个测试程序全部通过；
4. package-only 旅程只调用 MSI 安装后的 Workbench、CLI、productctl 与 launcher；
5. accepted 构建绑定、Adapter/toolchain 预授权、正式签名、Trust bootstrap、显式发布与离线启动全链成立；
6. 两套产品的 MSI 版本、manifest、注册表、marker、载荷闭包一致，升级/单事务回滚只留下旧完整或新完整；
7. 临时 acceptance 证书和私钥容器在成功/失败清理后与运行前清单完全相同；
8. Evidence Archive 包含源码、测试、构建、签名、MSI、安装树和 launcher 原始字节，并由只读验证器从零复算。

角色结论必须写成 **Human-approved waiver 下的 Builder/Integrator self-verification**，不得称为独立 Reviewer PASS。
