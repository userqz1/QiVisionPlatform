# WI-PEP-PILOT-PACKAGE-CLOSURE-001 — 内部试用制品证据与可移交包收口

| 字段 | 值 |
|---|---|
| 状态 | IMPLEMENTED · BUILDER SELF-VERIFIED |
| 日期 | 2026-08-24 |
| Builder / Integrator | Codex（证据不得称为独立 Reviewer PASS） |
| 分支 | `codex/pep-pilot-package-closure-001` |
| 起点 | `main@f59e5070da1dd297b67bc561b243884388581dca` |

## 1. 目标

关闭外部 Pro 对 PEP 内部试用交付的两项可复现缺口：验收制品未与精确干净源码树绑定，以及单一 ZIP
不包含目标机安装/激活/回滚/离线启动所需的 Lifecycle Kit。本卡不处理正式信任链。

## 2. write_set

- `pep-dotnet/Invoke-PepProductAcceptance.ps1`；
- `pep-dotnet/Invoke-PepPackageOnlyAcceptance.ps1`；
- `pep-dotnet/tests/QiVision.Pep.Pep6.Integration/Program.cs`；
- `product-dotnet/lifecycle/src/qivision-productctl/Program.cs`；
- `product-dotnet/lifecycle/src/qivision-product-launcher/Program.cs`；
- `pep-dotnet/tests/QiVision.ProductLifecycle.Conformance/Program.cs`；
- `README.md`、`pep-dotnet/README.md`、`docs/pep/README.md`；
- `docs/pep/QiVision_PEP_产品完成度与用户旅程_v0.1.md`；
- `docs/work-items/README.md`、本 Work Item。

## 3. protected / zero-change

- `contracts/**`、`decisions/**`、公共 PEP DTO/Port/API、身份投影、Schema/Golden、Error Registry；
- Forge 求解/派生/发布/导出语义与 Lifecycle 原子安装/激活状态机；
- 正式 Signer、trust root、密钥/撤销/轮换、License、正式子产品；
- 不推送远程。

## 4. 实质收口

1. 正式验收强制 `ExpectedCommit == HEAD`，前后工作树干净，记录 commit 与 tree SHA；
2. 每次删除并重建独立 OutputRoot，执行 solution clean + non-incremental CI build，删除 `-SkipBuild`；
3. 六组用户旅程分别记录测试数与原始日志；
4. 生成 `qivision-pep-authoring-pilot.zip` 与 `qivision-product-lifecycle-kit-pilot.zip`；
5. 包级 manifest 记录每个 payload 文件的相对路径、长度与 SHA-256，外层 manifest 再绑定包级 manifest 与 ZIP SHA-256；
6. PEP-6 真实链路保留已验证 v1/v2 Export，不另造一套候选产物；
7. 解压两个 ZIP，仅使用解压工具完成 Authoring 冒烟和 Lifecycle v1/v2 安装、激活、离线回滚/启动；
8. `productctl` 和 launcher 的所有现场操作支持显式 `--root`，工具不必复制到 managed root。

## 5. 验收

- [ ] 正式验收对 dirty 工作树、错误 commit 和旧 OutputRoot 失败关闭；
- [ ] 根解决方案 Release clean build 0 warning / 0 error；
- [ ] 六组用户旅程全部 PASS；
- [ ] Product Lifecycle Conformance 新增外置 Kit + 显式 root 场景通过；
- [ ] 两个 ZIP 及逐文件哈希 manifest 生成；
- [ ] package-only Authoring 冒烟与 Lifecycle v1/v2/回滚/离线 launcher 通过；
- [ ] 根回归、format、Markdown/PlantUML/本地链接与 `git diff --check` 通过。

## 6. 不批准/后续

当前 Lifecycle `ExportVerifier` 仍仅接受 Mock trust profile。正式产品前必须独立设计签名 envelope、生产签名端、
目标机 trust policy/信任根、密钥轮换与撤销、以及跨 PEP/Lifecycle golden vectors。不得把本卡描述为正式信任链已完成。
