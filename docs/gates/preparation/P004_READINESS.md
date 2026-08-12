# P-004 就绪投影（派生，不是事实来源）

<!-- GENERATED FILE — do not edit by hand.
     Regenerate: python tools/p004-readiness/p004_readiness.py derive --repo-root .
     Drift check: python tools/p004-readiness/p004_readiness.py check --repo-root . -->

| 项目 | 值 |
|---|---|
| Schema | `qivision.p004-readiness/1` |
| Work Item | `WI-P004-CONSOLIDATION-001` |
| 需求规格哈希 | `706aee57b6aaf15c…` |
| **聚合状态** | **BLOCKED** |

本文件由 `tools/p004-readiness/p004_readiness.py` 从已登记事实计算得出。它**不保存**第二份机器配置、数据内容或载荷哈希，只引用 `registry_id` / `machine_id`（环境）与 `dataset_id` + `manifest_hash`（数据）。环境事实的唯一权威是 `docs/gates/environment/manifests/**` + `tools/environment-inventory/**`；测试数据事实的唯一权威是 `tests/data-manifests/**` + `tools/testdata-generation/**`。

派生 Gate 状态取值只有 `DRAFT/BLOCKED/NOT_VERIFIED/READY/NOT_APPLICABLE`，与来源事实状态（`observed/declared/not_recorded/planned/generated/real`）正交，**不得反写回事实**，也**不得把 `synthetic` 转写成 `real`**。

## 1. 状态汇总

| 状态 | 条目数 |
|---|---:|
| `DRAFT` | 0 |
| `BLOCKED` | 11 |
| `NOT_VERIFIED` | 1 |
| `READY` | 0 |
| `NOT_APPLICABLE` | 0 |

聚合规则：任一必需项 `BLOCKED` 则总体 `BLOCKED`；无阻断但存在 `DRAFT`/`NOT_VERIFIED` 时总体不得为 `READY`。当前总体为 **BLOCKED**。

## 2. 就绪投影

| requirement_id | scope | fact_ref | status | reviewed_by | reviewed_utc |
|---|---|---|---|---|---|
| `P004-ENV-WIN-BUILD` | `windows-dev` | `ENV-REG-20260811-0001` / `ENV-M-0001` @ `e1bb790a559d…` | **BLOCKED** | — | — |
| `P004-ENV-LINUX-BUILD` | `linux-builder` | — | **BLOCKED** | — | — |
| `P004-ENV-STUDIO-HOST` | `studio-workstation` | — | **BLOCKED** | — | — |
| `P004-ENV-RUNTIME-TARGET` | `runtime-target` | — | **BLOCKED** | — | — |
| `P004-ENV-VIEWER3D-TARGET` | `viewer3d-target` | — | **BLOCKED** | — | — |
| `P004-ENV-TARGET-IPC` | `target-ipc` | — | **BLOCKED** | — | — |
| `P004-DATA-REPLAY-2D` | `standard-2d-replay` | `smoke-replay-2d-mono8` @ `c67a3a2d75de…` | **NOT_VERIFIED** | — | — |
| `P004-DATA-PC-3M-ORG` | `pointcloud-3m-organized` | `pc-3m-organized-xyz` @ `a0d6f1ee13a7…` | **BLOCKED** | — | — |
| `P004-DATA-PC-3M-UNORG` | `pointcloud-3m-unorganized` | `pc-3m-unorganized-xyz-rgb` @ `2153ffbca149…` | **BLOCKED** | — | — |
| `P004-DATA-PC-5M-ORG` | `pointcloud-5m-organized` | `pc-5m-organized-xyz-normal-conf` @ `6c3973759c41…` | **BLOCKED** | — | — |
| `P004-DATA-PC-5M-UNORG` | `pointcloud-5m-unorganized` | — | **BLOCKED** | — | — |
| `P004-REVIEW-INDEPENDENT` | `all-registered-facts` | — | **BLOCKED** | — | — |

## 3. 阻断原因

### `P004-ENV-WIN-BUILD` — Windows x64 build environment is registered and repeatable

- required field 'toolchain.msvc_cl' is not_recorded (command produced no value)

### `P004-ENV-LINUX-BUILD` — Linux x64 build environment is registered and repeatable

- no registered environment instance declares role 'linux-builder'. A *.template.json shell carries no machine_id and is not a fact.

### `P004-ENV-STUDIO-HOST` — Studio engineering workstation role is resolved

- no registered environment instance declares role 'studio-workstation'. A *.template.json shell carries no machine_id and is not a fact.

### `P004-ENV-RUNTIME-TARGET` — Runtime target machine role is resolved

- no registered environment instance declares role 'runtime-target'. A *.template.json shell carries no machine_id and is not a fact.

### `P004-ENV-VIEWER3D-TARGET` — Viewer3D target machine role is resolved

- no registered environment instance declares role 'viewer3d-target'. A *.template.json shell carries no machine_id and is not a fact.

### `P004-ENV-TARGET-IPC` — Representative target industrial PC is registered with a selection basis

- no registered environment instance declares role 'target-ipc'. A *.template.json shell carries no machine_id and is not a fact.

### `P004-DATA-PC-3M-ORG` — 3 million point organized cloud (XYZ, NaN policy, 1/5/10/30 Hz)

- dataset is 'planned': no payload exists and no content hash can be recomputed
- dynamic replacement rates [1, 5, 10, 30] Hz are not declared by the dataset manifest (dynamic_sequence.rates_hz)

### `P004-DATA-PC-3M-UNORG` — 3 million point unorganized cloud (XYZ+RGB, 1/5/10/30 Hz)

- dataset is 'planned': no payload exists and no content hash can be recomputed
- dynamic replacement rates [1, 5, 10, 30] Hz are not declared by the dataset manifest (dynamic_sequence.rates_hz)

### `P004-DATA-PC-5M-ORG` — 5 million point organized cloud (XYZ+Normal+Confidence, NaN, 1/5/10/30 Hz)

- dataset is 'planned': no payload exists and no content hash can be recomputed
- dynamic replacement rates [1, 5, 10, 30] Hz are not declared by the dataset manifest (dynamic_sequence.rates_hz)

### `P004-DATA-PC-5M-UNORG` — 5 million point unorganized cloud (XYZ+RGB+Normal+Confidence, 1/5/10/30 Hz)

- no registered dataset satisfies {"logical_type": "PointCloud", "nominal_points": 5000000, "organized": false, "required_field_set": ["x", "y", "z", "r", "g", "b", "nx", "ny", "nz", "confidence"]}

### `P004-REVIEW-INDEPENDENT` — Non-Builder review evidence covers every registered P-004 fact

- 0 of 19 registered facts carry a non-Builder review attestation (docs/gates/preparation/P004_REVIEW_ATTESTATIONS.json)

## 4. 备注

- `P004-DATA-REPLAY-2D`: SYNTHETIC: valid as an entry load, never as evidence of real sensor accuracy, noise or device performance；revalidation_required: the Data Contract snapshot this dataset was built against is a CANDIDATE
- `P004-DATA-PC-3M-ORG`: other candidates: pc-3m-organized-xyz-rgb, pc-3m-organized-xyz-normal-conf；SYNTHETIC: valid as an entry load, never as evidence of real sensor accuracy, noise or device performance；revalidation_required: the Data Contract snapshot this dataset was built against is a CANDIDATE
- `P004-DATA-PC-3M-UNORG`: SYNTHETIC: valid as an entry load, never as evidence of real sensor accuracy, noise or device performance；revalidation_required: the Data Contract snapshot this dataset was built against is a CANDIDATE
- `P004-DATA-PC-5M-ORG`: SYNTHETIC: valid as an entry load, never as evidence of real sensor accuracy, noise or device performance；revalidation_required: the Data Contract snapshot this dataset was built against is a CANDIDATE

## 5. 事实清单（只列身份与哈希）

### 5.1 环境实例

| registry_id | machine_id | role | manifest_hash | 路径 |
|---|---|---|---|---|
| `ENV-REG-20260811-0001` | `ENV-M-0001` | `windows-dev` | `e1bb790a559dd7ac…` | `docs/gates/environment/manifests/windows-dev-01.json` |

模板文件（`*.template.json`）不带 `machine_id`/`registry_id`，不是环境事实，也不出现在本表。

### 5.2 数据集

| dataset_id | source_kind | generation_status | manifest_hash |
|---|---|---|---|
| `smoke-img-mono8` | `synthetic` | `generated` | `71190349fe9ddae3…` |
| `smoke-pc-organized-xyz-normal-conf` | `synthetic` | `generated` | `bbea6f879ca0fee4…` |
| `smoke-pc-organized-xyz-rgb` | `synthetic` | `generated` | `b7d4b242516f0e16…` |
| `smoke-pc-organized-xyz` | `synthetic` | `generated` | `9918945bea85ba10…` |
| `smoke-pc-unorganized-xyz` | `synthetic` | `generated` | `89df33a219f5ff4b…` |
| `smoke-replay-2d-mono8` | `synthetic` | `generated` | `c67a3a2d75de20d1…` |
| `pc-3m-organized-xyz-normal-conf` | `synthetic` | `planned` | `c6924146d3b1d1b3…` |
| `pc-3m-organized-xyz-rgb` | `synthetic` | `planned` | `20f1d1ab4df4398c…` |
| `pc-3m-organized-xyz` | `synthetic` | `planned` | `a0d6f1ee13a7341a…` |
| `pc-3m-unorganized-xyz-normal-conf` | `synthetic` | `planned` | `5e3d6c45fa0ceee4…` |
| `pc-3m-unorganized-xyz-rgb` | `synthetic` | `planned` | `2153ffbca14907d8…` |
| `pc-3m-unorganized-xyz` | `synthetic` | `planned` | `8ce7b031d91ec55b…` |
| `pc-5m-organized-xyz-normal-conf` | `synthetic` | `planned` | `6c3973759c41aafa…` |
| `pc-5m-organized-xyz-rgb` | `synthetic` | `planned` | `be0fb6f07bb01cc2…` |
| `pc-5m-organized-xyz` | `synthetic` | `planned` | `0fcacc94b70252ff…` |
| `pc-5m-unorganized-xyz-normal-conf` | `synthetic` | `planned` | `8422605922cf8048…` |
| `pc-5m-unorganized-xyz-rgb` | `synthetic` | `planned` | `9a77b4f508e04bc4…` |
| `pc-5m-unorganized-xyz` | `synthetic` | `planned` | `442c6b1f34c16bd9…` |

## 6. 本文件不能证明什么

- 不宣称 Gate A 入口已满足，也不解除 DC/DM、人类角色、D8-A、Review Eval 等其他入口条件；
- 不把开发机 `observed` 解释为代表性目标工控机 `READY`；
- 不把 `synthetic` 或 `planned` 数据解释为真实设备证据；
- `reviewed_by` / `reviewed_utc` 只记录独立复核发生过，不等于架构批准；
- `NOT_APPLICABLE` 必须来自明确的 Gate 范围决定或 Waiver，Builder 不得自行填写。

