# WI-PEP7-B2-CONTROLLED-BUILD-001 — 受控真实构建与来源证明

| 项目 | 内容 |
|---|---|
| 状态 | **IMPLEMENTED · HUMAN-APPROVED ROLE WAIVER · BUILDER SELF-VERIFIED** |
| 授权 | [DR-PEP-013](../../decisions/DR-PEP-013.md)、[DR-PEP-014](../../decisions/DR-PEP-014.md)；PEP7-B2 |
| 输入基线 | `main@7891bb9`（PEP7-B1 已合并） |
| Builder / Integrator / 自验证 | Codex；依据 DR-PEP-014，本结论不得称为独立 Reviewer PASS |

## 1. 目标

以不可变 `qivision.build-input/v1`、`qivision.build-profile/v1` 和
`qivision.build-execution-request/v2` 驱动一个固定 .NET Adapter，在每次全新受控工作区中启动真实子进程，
构建仓库内零业务 Reference Product；所有输出、诊断和 `qivision.build-provenance/v1` 只能经
`IStagingArtifactStore` 进入后续 Package。Definition、CLI、Workbench 和执行请求均不得携带 executable、
shell、任意参数、宿主绝对路径、继承环境或秘密。

本卡不宣称支持任意 .NET 工程、C++、Qt、相机 SDK 或第三方 Build Task；Reference Product 只证明真实
编译/发布链路，不是正式子产品。

## 2. 写集

```yaml
write_set:
  - docs/work-items/WI-PEP7-B2-CONTROLLED-BUILD-001.md
  - docs/work-items/README.md
  - docs/pep/README.md
  - pep-dotnet/contracts/build-input/v1/**
  - pep-dotnet/contracts/build-profile/v1/**
  - pep-dotnet/contracts/build-execution-request/v2/**
  - pep-dotnet/reference-products/QiVision.ReferenceProduct/**
  - pep-dotnet/src/QiVision.Pep.ControlledBuild/**
  - pep-dotnet/tests/QiVision.Pep.ControlledBuild.Conformance/**
  - pep-dotnet/src/QiVision.Pep.Pipeline/PipelineModels.cs
  - pep-dotnet/src/QiVision.Pep.Pipeline/PipelineJson.cs
  - pep-dotnet/src/QiVision.Pep.Pipeline/DerivationCoordinator.cs
  - pep-dotnet/src/QiVision.Pep.Application/ForgeHost.cs
  - pep-dotnet/src/QiVision.Pep.Application/ForgeHostOptions.cs
  - pep-dotnet/src/QiVision.Pep.Application/QiVision.Pep.Application.csproj
  - QiVisionPlatform.sln
read_only:
  - decisions/DR-PEP-013.md
  - decisions/DR-PEP-014.md
  - pep-dotnet/contracts/qivision-build-provenance/v1/**
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/src/QiVision.Pep.Storage/**
protected:
  - product-dotnet/**
  - pep-dotnet/src/QiVision.Pep.Package/**
  - pep-dotnet/src/QiVision.Pep.Publish/**
  - pep-dotnet/src/QiVision.Pep.Provenance/**
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/**
  - decisions/**
```

## 3. 实施语义

1. Build Input capture 对完整文件闭包做规范相对路径、Windows 大小写碰撞、reparse、内容摘要和大小验证；
   manifest 与 blob 都不可变、内容寻址，读时重新验证。
2. Build Profile 锁定 `qivision.reference-dotnet-fdd@1.0.0`、`windows-x64`、固定 Adapter、当前 `dotnet`
   executable 摘要/SDK 版本、禁网策略、排序后的环境白名单和五项输出闭包。
3. v2 请求只引用精确 Plan/Input/Profile 摘要；出现命令、宿主路径或额外字段立即失败。
4. `ForgeHostOptions.ControlledBuild` 是唯一生产组合入口；未配置时旧 internal-pilot Mock 行为逐字节保留，
   配置后 Pipeline 生成 v2 请求并由 `ControlledBuildExecutor` 消费，不创建第二套 Coordinator。
5. Adapter 直接启动固定 `dotnet publish`，`UseShellExecute=false`；参数由代码封闭生成；工作区使用空 NuGet
   source、无自定义 package/build task 的批准 Reference Product，并清空宿主环境后只注入白名单值。
6. stdout/stderr、五项产品输出和来源证明均进入 Staging；输出闭包失配以固定失败码和 failed provenance
   收口，不把声明外文件带入 Package。
7. cancel、整棵进程终止、PID+启动刻精确身份和陌生实例恢复沿用 PEP-3 已批准纪律。

“network_policy=disabled”在本 Adapter 中精确表示：空 NuGet/Audit sources、固定无 PackageReference、
无自定义 Build Task 的 Reference Product、固定无 URL 参数和清空后的环境。它不宣称已提供通用恶意源码的
操作系统级网络沙箱；任何允许自定义工程/Task 的后续 Adapter 必须另行批准并补 OS 隔离。

## 4. Builder 自验证

- Controlled Build Conformance：`8/8 PASS`：机器正负向量、双工作区真实构建确定性、源码变更传导、
  未声明/reparse 输入拒绝、Profile/工具链/命令边界、取消、陌生实例精确进程恢复、ForgeHost v2 纵向闭环；
- Reference Product 由真实 `dotnet publish` 子进程产生五件框架依赖制品；同 Input/Profile/Toolchain 的五项
  subject 摘要一致；Program 源码变化使 Build Input 与 DLL 摘要同时变化；
- 实际 Host 派生达到 `succeeded`，公开 Build Record 出现 `bin/QiVision.ReferenceProduct.exe`；没有自动发布；
- 根解决方案 Release 构建 `0 warning / 0 error`；24 个正式测试程序全部退出成功，合计 `284/284 PASS`；
- 四个改动项目的格式验证通过；UTF-8、Markdown 本地链接、围栏、写集与 `git diff --check` 均通过；
- 未推送远程。

以上仅是 DR-PEP-014 允许的 Builder 自验证，不是独立 Reviewer PASS。

## 5. 停止条件与保留项

- executable/shell/任意参数/宿主绝对路径或秘密进入 v2 请求；
- 输入路径逃逸、reparse、大小写碰撞、额外输出或工具链漂移仍继续 Package；
- stdout/stderr 或 provenance 写入 Staging 以外的业务通道；
- 用本 Reference Adapter 宣称支持任意源码、C++/Qt/第三方 SDK 或 SLSA Level。

PEP7-C1 仍须关闭 self-contained Windows 安装包与 Authenticode；PEP7-D 才执行完整生产候选 Evidence Pack。
