# WI-PEP5-IMPLEMENTATION-001 — 可安装 Mock Distribution 实施与离线验收

| 项目 | 内容 |
|---|---|
| 状态 | **COMPLETE；Human-approved role waiver + Builder self-verification PASS；已合并本地 `main@91becb9e74bfdc132ea9e1b0f48acbf622a2bf17`，未推送** |
| 批准输入 | [DR-PEP-010](../../decisions/DR-PEP-010.md)；candidate `87d4f5becb59469fa3baf0b3f24f98a60d557bf3` |
| 实施基线 | `main@9f23f6e16a08c244a509a8c5d535bb9f5ca22325` |
| 角色 | Codex Builder + Integrator + 自验证；Human-approved role waiver |
| 审查表述 | 只能写 **Human-approved role waiver + Builder self-verification**，不得写独立 Reviewer PASS |

## 1. 范围

按 `PEP5-A → B1/B2 → C1/C2 → D` 落地第 22 项 Export API、共享原子导出器、零 PEP
依赖的真实 Mock Camera Viewer、CLI/Workbench 显式导出入口，以及两个独立根的离线启动验收。

## 4. 写集（机器可读）

```yaml
write_set:
  - QiVisionPlatform.sln
  - pep-dotnet/contracts/application/v0.1/**
  - pep-dotnet/contracts/registries/error-registry.json
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/src/QiVision.Pep.Application/**
  - pep-dotnet/src/QiVision.Pep.Deployment/**
  - pep-dotnet/src/QiVision.Pep.MockBuildExecutor/**
  - pep-dotnet/src/QiVision.Pep.MockBuildRunner/**
  - pep-dotnet/src/QiVision.Pep.Cli/**
  - pep-dotnet/src/QiVision.Pep.Workbench/**
  - pep-dotnet/fixtures/QiVision.Pep.MockCameraViewer/**
  - pep-dotnet/tests/QiVision.Pep.MockBuildExecutor.Conformance/**
  - pep-dotnet/tests/QiVision.Pep.Application.Conformance/**
  - pep-dotnet/tests/QiVision.Pep.Cli.Conformance/**
  - pep-dotnet/tests/QiVision.Pep.Workbench.Conformance/**
  - pep-dotnet/tests/QiVision.Pep.Pep5.Integration/**
  - docs/pep/**
  - docs/work-items/WI-PEP5-START-CLOSURE-001.md
  - docs/work-items/WI-PEP5-IMPLEMENTATION-001.md
  - docs/work-items/README.md
read_only:
  - contracts/**
  - decisions/DR-PEP-001.md
  - decisions/DR-PEP-005.md
  - decisions/DR-PEP-006.md
  - decisions/DR-PEP-007.md
  - decisions/DR-PEP-008.md
  - decisions/DR-PEP-009.md
  - decisions/DR-PEP-010.md
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/**
  - docs/pep/examples/**
protected:
  - contracts/**
  - decisions/**
  - docs/pep/examples/**
```

## 5. 实质交付

1. `ExportDistributionAsync` 只消费精确公开 binding、期望 Candidate 和绝对目的目录；目的目录进入幂等摘要。
2. `FileDistributionExporter` 复用 `PackagedDistributionCodec.ReadVerified`，只物化 verified payload 与
   `distribution-manifest.json`；同级 pending 目录逐文件 WriteThrough/fsync/重读后原子改名。
3. 已存在目录只接受逐字节相同 Distribution；其余情况不覆盖、不合并、不删除。规范路径、大小写碰撞、
   根逃逸与 reparse 全部失败关闭。
4. `mock-camera-viewer.exe` 是真实 .NET apphost，零 `QiVision.Pep.*` 引用；离线自检 Manifest、产品配置、
   每个 payload 的长度与 SHA-256。
5. CLI 与 Workbench 只经同一 Application API 显式导出；派生和发布均不会自动触发 Export。
6. 双根 E2E 在 Dispose Host、移动 PEP root 后启动安装物；另有篡改与目标冲突负向验证。

## 6. 验证摘要

- 根解决方案 Release 构建：**REQUIRED**。
- 20 个 PEP 测试程序逐项执行并全部通过：**REQUIRED**。
- CLI 与 Workbench 双入口导出、关闭 Host、移走 PEP 数据根后启动安装物：**REQUIRED**。
- 篡改输入与不匹配目标目录必须失败关闭且零覆写：**REQUIRED**。
- UML 2.0 图使用官方 PlantUML 解析器执行 `-checkonly`：**REQUIRED**。
- PEP5 Integration：`3/3 PASS`（CLI 离线链、Workbench 离线链、篡改/不覆写负向）。
- Mock Build Executor：真实程序五件输出 + 两份日志；`8/8 PASS`。
- 根解决方案 Release：`0 warning / 0 error`。
- 20 个 PEP 测试程序：`228/228 PASS`，20 个进程退出码全部为 0。
- UML 2.0：官方 PlantUML `-checkonly`，`70 diagrams / 26 files / parser=True`。
- 所有结果性质：**Human-approved role waiver + Builder self-verification**。

## 7. 非范围保持

未实现正式产品、真实签名/License/C-PLUGIN、商业安装/升级/卸载、自包含 Runtime、自动发布/导出、
Linux/ARM64 安装承诺、远程 Forge 或长期制品库；未修改 Platform Core、Runtime、Studio、身份 Golden、
Manifest 投影或既有发布原子性。

## 8. 完成证据（Evidence Pack）

- 精确实现对象：`codex/pep5-implementation-001`，父提交
  `main@9f23f6e16a08c244a509a8c5d535bb9f5ca22325`；实现提交由本卡收口记录引用。
- 构建证据：根解决方案 Release 构建退出码为 0，`0 warning / 0 error`。
- 行为证据：20 个 PEP 测试程序逐个退出码为 0，合计 `228/228 PASS`；其中 PEP5 Integration
  `3/3 PASS`，覆盖 CLI 离线链、Workbench 离线链和篡改/不覆写负向链。
- 独立运行证据：关闭 Host 并移走 PEP 数据根后，导出的 `mock-camera-viewer.exe` 仍能仅依赖安装目录
  完成 Manifest、产品配置与全部 payload 长度/摘要自检。
- 架构文档证据：官方 PlantUML 解析器以 `-checkonly` 验证 `26` 份文件中的 `70` 个 UML 2.0 图。
- 审查性质：以上均为 **Human-approved role waiver + Builder self-verification**，不是独立 Reviewer PASS；
  未提供独立 Evidence Manifest 的项目保持 `NOT_VERIFIED`，不扩大已验证主张。

## 9. 停止条件

- Export 产生隐式发布、自动导出或覆盖/删除不匹配目标；
- Fixture 依赖 PEP 程序集、网络、Definition/Catalog/Plan/Record 或 PEP root；
- 路径、reparse、身份、签名或摘要验证可被绕过；
- 为通过测试修改身份 Golden、Manifest 投影或 PEP-3 发布原子性；
- 将角色 Waiver 下的自验证写成独立 Reviewer PASS。

## 10. Done Checklist

- [x] PEP5-A/B1/B2/C1/C2/D 生产面与测试面落地
- [x] 两个前端分别通过公开 API 完成显式导出
- [x] PEP root 离线后真实 Product Distribution 自检通过
- [x] 篡改与已有目录冲突失败关闭且零覆写
- [x] 根解决方案与全套回归完成
- [x] 状态索引、UML 追踪与本地 main 合并完成
- [x] 无远程推送
