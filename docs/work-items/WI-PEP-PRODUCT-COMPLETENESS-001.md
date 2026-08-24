# WI-PEP-PRODUCT-COMPLETENESS-001 — PEP 产品完成度与真实用户旅程收口

| 字段 | 值 |
|---|---|
| 状态 | IMPLEMENTED · BUILDER SELF-VERIFIED |
| 日期 | 2026-08-24 |
| Builder / Integrator | Codex（本轮证据不得称为独立 Reviewer PASS） |
| 分支 | `codex/pep-product-completeness-001` |
| 基线 | `main@e7b825724ddbae7bff47cc0b13352ebdcfe2771c` |

## 1. 目标

从使用者而非模块清单出发，实际运行 PEP 的首次使用、定义、分析、派生、发布、导出、安装/激活/回滚、
离线运行与发布前 Local Run；把结果分为“可用、Mock、缺失、优化”，并只修复不改变公共契约的 PEP
入口和构建集成问题。Camera Viewer 产品代码与 CV-A1b/A2 不在本卡范围。

## 2. write_set

- `QiVisionPlatform.sln`（Integrator：只登记已合并 Product Run Conformance）；
- `pep-dotnet/README.md`；
- `pep-dotnet/Invoke-PepProductAcceptance.ps1`；
- `pep-dotnet/src/QiVision.Pep.Workbench/ViewModels/PipelineViewModel.cs`；
- `pep-dotnet/src/QiVision.Pep.Workbench/Views/PageTemplates.xaml`；
- `pep-dotnet/tests/QiVision.Pep.Workbench.Conformance/Program.cs`；
- `README.md`；
- `docs/pep/README.md`；
- `docs/pep/QiVision_PEP_产品完成度与用户旅程_v0.1.md`；
- `docs/work-items/README.md`；
- `docs/work-items/WI-PEP-PRODUCT-COMPLETENESS-001.md`。

## 3. protected / zero-change

- `contracts/**`、`decisions/**`、公共 DTO/Port/API、身份投影、Schema/Golden、Error Registry；
- Forge 业务模块、状态机、租约/outbox、存储、签名与发布语义；
- Camera Viewer、Platform Core、Runtime、Studio；
- 远程内容在提交和验证完成前不得修改。

## 4. 发现与处置

| ID | 级别 | 发现 | 处置 |
|---|---|---|---|
| PC-01 | P1 usability | `pep-dotnet/README.md` 仍声称 CLI/Workbench/业务模块未实现，使用者会按错误状态操作 | 重写为当前快速开始、验收和真实边界 |
| PC-02 | P1 build integration | Product Run Conformance 已合并但未进入根解决方案，根构建不会生成，统一验收直接失败 | 仅登记该测试项目，不改契约或源码 |
| PC-03 | P1 operability | 没有单一命令证明真实用户旅程并产出可运行 PEP 包，模块测试数字无法直接转为试用入口 | 新增一键验收/发布/渲染/机器摘要脚本 |
| PC-04 | P2 status clarity | 可用、Mock、缺失和优化事实散落在多个 PEP-0～6 Work Item | 新增集中完成度报告并链接入口 |
| PC-05 | P1 first-run usability | 发布后的 Workbench 在全新数据根下，空页面的键盘门会失败；Pipeline 也不会在 Definition 打开后刷新“开始派生”可用性 | 空页显式声明无操作/条件标记；Pipeline 订阅会话 Definition 变化；增加空根渲染和命令激活回归 |
| PC-06 | P2 test determinism | Workbench 验收在 Operation 先报 succeeded、终态 Record 随后加载的正常窗口立即断言 Candidate，重复验收可偶发误报 | 等待终态事实在 10 秒上限内可见；真缺失仍然失败，不放宽生产语义 |

## 5. 验收

- [x] 根解决方案 Release 构建 0 warning / 0 error；
- [x] 六组产品旅程 77/77 通过；
- [x] 发布目录 CLI smoke 通过；
- [x] 发布目录 Workbench 在全新数据根下 10 页 Light 渲染门通过；
- [x] ZIP 与 `pep-package.json` 生成且明确 internal pilot / Mock / framework-dependent；
- [x] UTF-8、Markdown 链接、PlantUML 围栏与 `git diff --check` 通过。

GitHub 上传是本工作项提交后的 Integrator 动作；最终交接必须单独报告
`origin/main` 与本地 `main` 的精确一致性，不在提交前预填“已上传”。

附加回归：根解决方案登记的 23 个测试程序共 267/267 PASS；
`dotnet format --verify-no-changes` PASS。这些是 Builder 自验证，不写成独立 Reviewer PASS。

## 6. 非目标

- 不实现真实 Builder、Signer、License 或正式子产品；
- 不把固定 Mock Local Run 扩成通用 Run Planner；
- 不实现商业安装器、自包含 Runtime 或自动更新；
- 不以本轮自验证替代安全/公共契约的独立审查。
