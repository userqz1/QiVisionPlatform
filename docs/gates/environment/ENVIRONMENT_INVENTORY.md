# QiVision 环境事实索引（Gate A P-004）

| 项目 | 内容 |
|---|---|
| 权威类别 | **环境事实唯一权威** |
| 事实位置 | `docs/gates/environment/manifests/**` |
| 工具位置 | `tools/environment-inventory/**` |
| 就绪判断 | 不在本文件。见派生投影 `docs/gates/preparation/P004_READINESS.md` |

> **本文件是实例索引与观测摘要，不是判定。** 它不复制就绪规则，不聚合 Gate 状态，
> 也不宣称任何环境已经满足入口条件。字段值以 Manifest 为准，本文摘要仅供人阅读。
> GPU 型号只作为系统事实记录，**不据型号推断性能**。

---

## 1. 身份模型

| 对象 | 稳定身份 | 规则 |
|---|---|---|
| 环境实例 | `machine_id`（`ENV-M-NNNN`） | 由登记流程分配。不得使用主机名、用户名或硬件型号充当身份 |
| 环境登记版本 | `registry_id`（`ENV-REG-YYYYMMDD-NNNN`） | 每次可审计事实快照唯一。性能报告引用精确 `registry_id` |
| 显示标签 | `machine_label` | 仅供人阅读，**不是引用键**。可以缺省 |
| 模板 | `template_id`（`ENV-TPL-*`） | 模板**不带** `machine_id`/`registry_id`，因此不可能被解析为环境事实 |

`machine_id` 与 `registry_id` 的取值模式是不透明的，主机名或用户名在构造上就无法充当身份。
`manifest_hash` 是 Manifest 对象的规范化 JSON SHA-256，由校验器输出，供派生投影和性能报告引用。

### 隐私设计

采集器**从不读取主机名、用户名、MAC、machine-id、序列号或密钥**。身份由操作者通过
`-MachineId` / `--machine-id` 传入，因此系统中不存在被读取的身份值——这是构造性保证，
不依赖事后过滤。校验器另有敏感字段扫描，命中即 FAIL，且报告对命中值自动脱敏。

---

## 2. 已登记实例

| registry_id | machine_id | role | 采集时间 (UTC) | not_recorded | 文件 |
|---|---|---|---|---:|---|
| `ENV-REG-20260811-0001` | `ENV-M-0001` | `windows-dev` | `2026-08-11T16:11:37Z` | 2 | `manifests/windows-dev-01.json` |

### 2.1 `ENV-M-0001` 观测摘要（display label `dev-win-01`）

普通用户权限采集，无安装、无系统修改。完整字段以 Manifest 为准。

| 字段 | 观测值 |
|---|---|
| OS | Microsoft Windows 11 家庭版 中文版 · `10.0.26200` build 26200 · 64 位 |
| CPU | AMD Ryzen 9 8940HX with Radeon Graphics · 16 核 / 32 逻辑处理器 · 2401 MHz |
| 内存 | 16 334 508 032 B ≈ 15.2 GiB |
| GPU | AMD Radeon(TM) 610M（集成）；NVIDIA GeForce RTX 5070 Ti Laptop GPU（独立）；OrayIddDriver Device（虚拟显示驱动） |
| 显示 | 2560×1600 @ 165 Hz；3840×2160 @ 60 Hz |
| .NET SDK | `10.0.302`（另装 8.0.422、9.0.315） |
| CMake / Git / Python | 4.3.3 / 2.54.0.windows.1 / 3.12.10 |
| 观测工具 | `wpr` 存在；`dotnet-counters`、`dotnet-trace`、`PresentMon`、`tracelog`、`perfview` 均不存在 |

`global.json` 的 `10.0.302` 是**开发期构建基线，不构成 D10 批准**（AGENTS.md「P-002 restrictions」）。

### 2.2 影响后续测量可解释性的三点事实

1. **混合显卡（AMD 集成 + NVIDIA 独立）。** 在此机器上测得的 `HwndHost` 与 `D3DImage` 差异
   可能包含适配器切换成本，与单显卡工控机不可直接比较。任何 3D 报告必须记录实际使用的适配器。
2. **存在虚拟显示驱动 `OrayIddDriver Device`。** 它参与桌面合成，可能扰动 Present 时序与帧率测量。
3. **`PresentMon` 不存在。** 帧时间 P50/P95/P99 目前无常用测量工具，只有 `wpr`。
   本 Work Item 不安装任何软件。

两台显示器为 2560×1600@165Hz + 3840×2160@60Hz，混合分辨率与刷新率，可覆盖多屏/DPI 条件。

---

## 3. 模板（不是事实）

| template_id | role | not_recorded 字段数 | 文件 |
|---|---|---:|---|
| `ENV-TPL-linux-x64-builder` | `linux-builder` | 19 | `manifests/linux-x64-builder.template.json` |
| `ENV-TPL-target-ipc` | `target-ipc` | 22 | `manifests/target-ipc.template.json` |

模板是空壳：不带 `machine_id`/`registry_id`，且校验器禁止模板包含任何 `observed` 字段。
把模板字段填成 `observed` 也不会让它满足任何角色要求——派生投影只读取 `manifest_kind: instance`。

---

## 4. 客观缺口与关闭责任输入

| # | 项 | 事实状态 | 缺少的客观输入 | 关闭责任 |
|---|---|---|---|---|
| 1 | Linux x64 构建环境（19 字段） | `not_recorded` | 不存在可访问的 Linux x64 机器或容器 | 由 Orchestrator/Integrator 提供 Linux x64 runner 后运行 `collect_linux.sh` |
| 2 | 代表性目标工控机（22 字段） | `not_recorded` | 目标工控机尚未选型或采购 | 产品/硬件负责人确定机型后运行对应采集器 |
| 3 | Studio / Runtime / Viewer3D 角色实例 | 无登记实例 | 尚无授权的角色分配记录 | 由 Gate 范围决定指定机器并登记 |
| 4 | `toolchain.msvc_cl` | `not_recorded` | `cl` 仅在 VS 开发者命令提示符内进入 PATH | 在 Developer PowerShell 中重跑采集，或由 CI 记录 MSVC 工具集版本 |
| 5 | `toolchain.ninja` | `not_recorded` | Ninja 不在 PATH | 若 CI 采用 Ninja 生成器需补装；当前 Presets 使用 VS 生成器 |

模板与实例中每个 `not_recorded` 字段都带 `note`，并在 `not_recorded_reasons` 中枚举；
校验器强制二者一致（缺一即 FAIL）。这些缺口如何影响 Gate 判定，见 `P004_READINESS.md`，不在本文件。

---

## 5. 使用方式

```bash
# Windows 采集（普通用户权限）
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/environment-inventory/collect_windows.ps1 \
  -MachineId ENV-M-0001 -RegistryId ENV-REG-20260811-0001 -Role windows-dev \
  -MachineLabel dev-win-01 -OutFile docs/gates/environment/manifests/windows-dev-01.json

# Linux 采集（尚未在 Linux 上执行）
./tools/environment-inventory/collect_linux.sh \
  --machine-id ENV-M-0002 --registry-id ENV-REG-20260811-0002 \
  --role linux-builder --out <manifest.json>

# 校验：Schema + 敏感字段扫描 + 身份唯一性
python tools/environment-inventory/validate_manifest.py --dir docs/gates/environment/manifests
```

---

## 6. 已执行的验证

原始日志见 `artifacts/evidence/WI-P004-CONSOLIDATION-001/`，并由
当前合并候选由`artifacts/evidence/WI-P004-CONSOLIDATION-001/evidence-manifest.json`（Evidence v2）按HEAD Git blob哈希绑定；`docs/gates/preparation/P004_EVIDENCE_MANIFEST.json`只保留为历史v1记录。

| 验证项 | 结果 |
|---|---|
| Manifest Schema 校验（3/3） | PASS |
| 敏感字段扫描（3/3 命中 0） | PASS |
| 身份唯一性（`registry_id` 唯一、`machine_id` 角色一致） | PASS |
| 负向：主机名形状的 `machine_id` | 被拒绝 |
| 负向：`machine_label` 冒充 `machine_id` | 被拒绝 |
| 负向：模板携带 `machine_id` | 被拒绝 |
| 负向：模板改名为实例 | 被拒绝 |
| 负向：重复 `registry_id` | 被拒绝 |
| 负向：一个 `machine_id` 两个角色 | 被拒绝 |
| `collect_linux.sh` 语法检查 | PASS（仅语法，**未在 Linux 上执行**） |
| Linux / 目标工控机实际采集 | **NOT_VERIFIED**，见 §4 |

## 7. 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 | 首版（`claude/wi-p004-001`）。Windows 开发机实测；Linux/目标工控机 `not_recorded` 模板；Schema 校验器与敏感字段扫描 |
| v0.2 | 收敛为单一权威（`WI-P004-CONSOLIDATION-001`）。`machine_label` 降级为显示标签，引入 `machine_id`/`registry_id`/`manifest_kind`/`template_id`；schema `1.1`；新增身份唯一性校验与 6 项身份负向测试；就绪判定移出本文件 |
