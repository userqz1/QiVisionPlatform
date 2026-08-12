# WI-D8B-SPIKE-001 · Viewer3D Host Comparison Spike

| 字段 | 值 |
|---|---|
| Work Item | `WI-D8B-SPIKE-001` |
| 风险等级 | L3 · Native/WPF/GPU/互操作 |
| Builder | Codex root |
| Reviewer | 待独立Reviewer复核证据与结论 |
| 基线 | `main@70700dd` |
| 状态 | Active · 隔离Spike |
| 产品实现授权 | 无；Spike不得直接合入产品目录 |

## 1. 目标

在`spikes/`隔离目录建立最小可运行原型，以同一D3D11 Native Core和同一合成点云负载比较`HwndHost`原生子窗口与`D3DImage`合成路径，验证编译链、WPF嵌入、airspace、动态更新与基础测量装置是否可行。

## 2. 非目标

- 不选择D8-B最终宿主，不批准D8-A/D8-B。
- 不创建正式Viewer3D API/ABI、Transport、共享内存协议或产品CMake依赖。
- 不引入VTK/Qt/商业库，不据此决定长期渲染库。
- 不把本机合成数据当作真实传感器或目标工控机性能证据。
- 不承诺当前同步调用、线程模型或错误码进入产品。

## 3. 输入与边界

- 3D Viewer专题§11～13：相同Core、两条宿主路径、airspace和动态负载必须可比较。
- Gate A A-303：300万/500万点、1/5/10/30Hz、字段组合和故障注入。
- D8-A候选：WPF只做Host，重型点云由Native Core承担。
- P-002：Spike只能位于隔离目录，不建立根CMake/solution产品依赖。

## 4. 写集

```yaml
write_set:
  - spikes/d8b-viewer-host/**
  - docs/work-items/WI-D8B-SPIKE-001_Viewer_Host_Comparison.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-D8B-SPIKE-001/**
read_only:
  - docs/architecture/**
  - viewer-native/**
  - studio-dotnet/**
protected:
  - AGENTS.md
  - docs/architecture/**
  - contracts/**
  - viewer-native/**
  - studio-dotnet/**
  - runtime-cpp/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - tools/governance/**
```

## 5. 实现约束

- 两条路径复用同一Native Renderer、Shader、点数据生成和统计结构，只替换目标表面适配器。
- WPF不得创建逐点托管对象；合成点云在Native侧生成。
- Point count与动态更新频率显式可选；所有样本标记为synthetic。
- HwndHost与D3DImage并排显示相同Overlay，用可观察方式暴露airspace差异。
- 首轮统计区分CPU点数据生成/上传提交与Render提交；不得冒充GPU时间。
- 任何失败必须显示HRESULT/阶段，不静默降级到另一条路径。

## 6. 验收

1. Standalone Spike不修改根CMake或正式Studio/Viewer目录。
2. Native DLL可由MSVC构建，WPF宿主可由已登记的开发期.NET SDK构建；该TargetFramework不构成D10决定。
3. HwndHost与D3DImage使用同一Native Core并能分别创建、resize、render和destroy。
4. 100万/300万/500万合成点可切换，静态旋转与0/1/5/10/30Hz动态重写可选择。
5. WPF Overlay在两条路径上提供可见的airspace对照。
6. UI显示FPS、render submit、upload和bytes统计，并明确不是最终Gate指标。
7. 构建/启动失败有结构化日志；资源释放后进程可退出。
8. Evidence明确记录硬件、驱动、构建、数据来源与未验证项。

## 7. 必须运行

```text
Standalone CMake configure/build: REQUIRED
WPF dotnet build: REQUIRED
Native export/smoke test: REQUIRED
Manual two-path render/airspace run: REQUIRED when interactive desktop is available
300万/500万 static and 1/5/10/30Hz dynamic capture: REQUIRED for D8-B evidence, not for first scaffold commit
Governance scope/evidence check: REQUIRED
```

## 8. Evidence Pack

- 编译器、SDK、GPU/驱动与显示拓扑；
- 构建命令和原始日志；
- 两条路径截图/录屏与airspace观察；
- 每个负载Profile的原始CSV/JSON和统计口径；
- 失败/设备丢失/resize/关闭记录；
- 未验证项与下一轮动作。

## 9. 停止条件

- 需要修改正式Viewer/Studio/契约或根构建才能继续；
- 两条路径无法复用同一Core而原因未定位；
- 原型引入新的许可证或下载依赖；
- 结果被要求直接升级成产品决定；
- 同一BLOCK根因连续两轮未关闭。

## 10. Done

- [x] 两条路径可编译并完成隐藏功能冒烟
- [x] 相同Core/负载可由代码结构与原始报告证明
- [ ] Overlay/airspace可观察
- [x] 动态Profile与统计可导出；当前仅为非目标机、非GPU计时的功能证据
- [ ] Evidence Pack和独立复审完成
- [x] Spike未进入产品依赖图
