# WI-PEP-LOCAL-RUN-DEBUG-001 — Candidate 本地运行与实时观察纵向切片

| 字段 | 值 |
|---|---|
| 状态 | IMPLEMENTED · BUILDER SELF-VERIFIED |
| 日期 | 2026-08-24 |
| Builder | Codex |
| 分支 | `codex/pep-local-run-debug-001` |
| 基线 | `codex/pep-alpha-usability-001@7ed030cdc0897c2c08f5a2a98809cfe901149d89` |

## 1. 目标

允许工程人员在 Workbench 中对一个已经密封、尚未发布的 Candidate 执行显式本地运行：

1. 以 F-PACKAGE 的冻结校验器重新验证 Candidate 完整身份链；
2. 在 Forge 管理的独立运行目录物化真实 Manifest 与 Payload；
3. 以独立子进程启动子产品，实时观察状态、PID、退出码与标准输出/错误；
4. 显式停止子进程；
5. 证明本地运行不创建 Release binding、不要求 Distribution export，后续显式发布仍绑定同一 Candidate。

## 2. write_set

- `pep-dotnet/src/QiVision.Pep.Application/ForgeLocalRun.cs`
- `pep-dotnet/src/QiVision.Pep.Application/ForgeHost.cs`
- `pep-dotnet/src/QiVision.Pep.Workbench/Composition/WorkbenchHostController.cs`
- `pep-dotnet/src/QiVision.Pep.Workbench/ViewModels/PackagingPublishingViewModel.cs`
- `pep-dotnet/src/QiVision.Pep.Workbench/ViewModels/ShellViewModel.cs`
- `pep-dotnet/src/QiVision.Pep.Workbench/Views/PageTemplates.xaml`
- `pep-dotnet/fixtures/QiVision.Pep.MockCameraViewer/Program.cs`
- `pep-dotnet/tests/QiVision.Pep.Workbench.Conformance/**`
- `docs/work-items/WI-PEP-LOCAL-RUN-DEBUG-001.md`

## 3. protected / zero-change

- `contracts/**`、`decisions/**`、Identity/Canonicalization、Manifest Schema、Golden、Error Registry；
- `IForgeApplication` 及其业务操作；
- F-PIPELINE、F-PACKAGE、F-PUBLISH、Candidate/Release Store 语义；
- Product Lifecycle Kit 的安装、激活、升级和回滚语义；
- Platform Core、Runtime、Studio、根解决方案和远程仓库。

## 4. 第一版边界

1. 本地运行是 Forge Host 管理动作，不是发布、导出、安装或激活。
2. 只允许 `mock.camera-viewer@0.1.0`、`windows-x64` 与固定的
   `bin/mock-camera-viewer.exe --debug-run --manifest distribution-manifest.json`；不得接受任意命令、
   任意参数、宿主绝对路径或其他产品。
3. 运行对象必须来自 `ICandidateStore.ReadSealedContentAsync`，并经
   `PackagedDistributionCodec.ReadVerified` 重新验证；不得从 Staging 或 Workbench 私有数据拼装。
4. 子产品始终是独立进程。Workbench/Forge 不加载其程序集，不把 WPF 或 Forge 依赖带入子产品。
5. “本地运行目录”只表示受控物化和进程监管；第一版不宣称容器、低完整性令牌或 OS 级安全沙箱。
6. 日志缓冲必须有界；停止先发送固定协作指令，超时后才终止进程树。Host 释放不得遗留其仍可控制的子进程。
7. 运行目录不含 `publication-binding.json`，也不得调用 Publish/Export API。
8. 本卡不实现断点调试器协议、热重载、任意产品 Run Profile、远程运行或崩溃后的运行会话恢复。

## 5. 必需验收

- 同一 Candidate 在发布前可启动，出现真实 PID 与 `MOCK_CAMERA_VIEWER_READY`；
- 本地运行期间 Release binding 数仍为 0，运行目录无发布 sidecar；
- 显式停止后进程退出，状态/退出码/日志可观察，重复停止幂等；
- 篡改、未密封 Candidate、错误产品或错误目标失败关闭且不启动进程；
- 后续显式发布绑定的 Candidate ID 与本地运行 Candidate 完全相同；
- Workbench 仍只引用 Application；Release 构建、Workbench Conformance、既有回归通过；
- 不推送远程，不自称独立 Reviewer PASS。

## 6. 实现结果

- `ForgeLocalRunManager` 只从密封 Candidate 读取，复用冻结的
  `PackagedDistributionCodec.ReadVerified`，在 `<forge-root>/local-runs/<run-id>/workspace`
  写入真实 Manifest/Payload；运行目录不生成 publication sidecar。
- 运行配置是封闭常量：只允许 `mock.camera-viewer@0.1.0/windows-x64`，固定启动
  `bin/mock-camera-viewer.exe --debug-run --manifest distribution-manifest.json`；不存在调用方命令注入面。
- Mock 子产品新增独立调试运行模式：完成自身 Manifest/Payload 复验后输出
  `MOCK_CAMERA_VIEWER_READY`，收到固定 `STOP` 后输出 `MOCK_CAMERA_VIEWER_STOPPED` 并以 0 退出。
- Workbench 的 Candidate 页面显示 run session、PID、状态、退出码和 512 行有界日志；Host 释放时停止其可控子进程树。
- 端到端场景证明：发布前运行成功、Release binding 为 0、无导出 sidecar、停止幂等；随后显式发布绑定同一 Candidate。
- 负向场景篡改 Candidate 存储字节，Store 完整性检查在任何物化/进程启动前失败关闭。

## 7. Builder 自验证

- 根解决方案 Release 单节点构建：0 warning / 0 error；首次默认并行构建曾因三个 MSBuild 子节点提前退出而失败，
  无编译诊断；以 `-m:1 --no-restore` 复跑完整成功。
- Workbench Conformance：30/30 PASS（新增本地运行正/负向两场景）。
- 全部 22 套件：257/257 PASS。
- 双主题离屏渲染 20/20、虚拟化 1 项、键盘 10 页、负向控制 2 项均通过。
- Application/Workbench/Workbench Conformance 的 `dotnet format --verify-no-changes` 通过；`git diff --check` 通过。
- 本结果是 Builder 自验证，不是独立 Reviewer PASS；分支未合并、未推送。

## 8. 保留边界

- 运行会话与日志是 Host 生命周期内存状态；Forge 进程崩溃后的孤儿进程证明和会话恢复尚未实现。
- 运行目录作为本轮证据保留，尚无自动清理/保留策略。
- 第一版没有 OS 级隔离、断点调试器协议、热重载或通用 Run Profile；这些不能从 Mock 纵向切片推断为已支持。
