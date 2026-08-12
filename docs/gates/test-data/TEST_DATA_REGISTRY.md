# QiVision 测试数据事实索引（Gate A P-004）

| 项目 | 内容 |
|---|---|
| 权威类别 | **测试数据事实唯一权威** |
| 事实位置 | `tests/data-manifests/**`（Schema、smoke 载荷、planned Manifest） |
| 工具位置 | `tools/testdata-generation/**` |
| 就绪判断 | 不在本文件。见派生投影 `docs/gates/preparation/P004_READINESS.md` |

> **本文件是实例索引与覆盖摘要，不是判定，也不再维护独立字段定义。**
> 字段语义以 `tests/data-manifests/schema/dataset_manifest.schema.json` 为准；
> 每个数据集的权威内容以其 Manifest 为准。本文摘要仅供人阅读。

---

## 1. 范围限制

- 本目录登记的编码**不是** QiVision Recording Format，**不是**平台数据编码：
  点/图像载荷使用 `interim-test-encoding-v0`，Replay 使用登记专用 `interim-test-replay-index-v0`。
  两者都不得在没有独立规范的情况下被提升。
- 这里生成的**全部数据都是 synthetic**。它永远不得被当作真实设备输出、真实精度证据或真实性能证据。
- 字段语义遵循 Data Contract **候选**条款（DC-1 ~ DC-14），这些条款**尚未批准**。
  每份 Manifest 都带 `revalidation_required: true`。
- Schema 只有一份。`p004_readiness.py authority` 在出现第二份数据事实 Schema 或
  第二份 YAML 数据事实模板时失败。

### 确定性

PRNG 是 `generate_testdata.py` 内显式实现的 SplitMix64，不是 Python `random`。
可复现性只对已登记的生成器版本、参数、seed 和执行环境成立。点云几何使用平台 libm，
Windows/Linux 逐字节一致性在两侧哈希都记录之前保持 `NOT_VERIFIED`。

---

## 2. 已生成数据集（smoke，载荷入 Git）

| dataset_id | 类型 | 组织形式 | 字段 | 存储点/像素 | 字节 | 载荷 sha256 前缀 |
|---|---|---|---|---:|---:|---|
| `smoke-pc-organized-xyz` | PointCloud | organized 64×48 | XYZ | 3 072 | 36 864 | `e31bf7fc2fe00c60` |
| `smoke-pc-unorganized-xyz` | PointCloud | unorganized | XYZ | 2 818 | 33 816 | `ba0eabb2195c8658` |
| `smoke-pc-organized-xyz-rgb` | PointCloud | organized 64×48 | XYZ+RGB | 3 072 | 73 728 | `cbf87aa05ee7c38a` |
| `smoke-pc-organized-xyz-normal-conf` | PointCloud | organized 64×48 | XYZ+Normal+Confidence | 3 072 | 86 016 | `f7f4fd650a3d5ca6` |
| `smoke-img-mono8` | Image2D | — | Mono8 | 12 288 px | 12 288 | `6f05c4dabff2e135` |
| `smoke-replay-2d-mono8` | Replay2D fixture | 5 帧、10 ms 间隔 | Mono8 | 5 × 3 072 px | 5 × 3 072 + 索引 | `f1803a78a8dd374f` |

哈希前缀只是给人核对用的摘要。权威值在 Manifest 的 `payload.content_hash`，
派生投影引用的是 `dataset_id` + Manifest 的规范化 `manifest_hash`，不是这里的前缀。

### 2.1 标准 2D Replay：生成、读取与摘要复算

`smoke-replay-2d-mono8` 不是把单张 `Image2D` 改名为 Replay。它包含 5 个有序帧、
严格递增的相对时间戳、独立 trigger ID、逐帧哈希和字节数，以及：

- `replay_origin_candidate`：合成 recording/run 标识、合成单调时钟域与时间戳语义；
- `comparison_profile`：版本化结构严格比较规则（`qivision.replay-structure/1`，`CANDIDATE`）；
- `expected_structural_summary`：帧数、首末时间、间隔、唯一 ID 和帧格式；
- `format_status`：明确声明索引只是测试夹具，**不是 Recording Format**。

三条能力已分别验证：

| 能力 | 工具 | 结果 |
|---|---|---|
| 生成 | `generate_testdata.py replay2d` | 同参数两次生成得到相同索引哈希与逐帧哈希 |
| 读取 | `read_replay.py` | 从帧字节读回全部 5 帧，逐帧 SHA-256 与字节数一致 |
| 摘要复算 | `read_replay.py` | 帧数/首末时间/间隔/单调性/ID 唯一性/帧格式**由帧字节独立重算**并与记录一致 |

`read_replay.py` 刻意不从 `expected_structural_summary` 取任何值：它只读取有序帧条目和
载荷字节，重算后再比对。因此摘要是独立证据，而不是索引的复述。负向测试覆盖：
篡改帧字节、时间戳非单调、丢帧、以及单张 `Image2D` 冒充 Replay。

### 2.2 DC-7（候选）无效点语义验证

organized 与 unorganized 使用**同一 seed（1001）与同一参数**，因此可直接对照：

| 检查 | 结果 |
|---|---|
| organized 存储点数 = `width × height` | 3 072 = 64 × 48 ✔ |
| organized 中 NaN 占位点数 | 254 |
| organized 无效点的**每个分量**均为 NaN | ✔ |
| 索引对应 `index = row × width + col` | 首个无效点 `index=25 → row=0, col=25` ✔ |
| unorganized **不含** NaN | ✔ |
| unorganized 点数 = organized 有效点数 | 2 818 = 3 072 − 254 ✔ |
| 有效点顺序在两种形式间一致 | ✔ |

这正是 DC-7 候选条款要求的行为：有序点云用 NaN 占位保持像素对应，无序点云直接不含无效点。

---

## 3. 大数据集（planned，载荷不入 Git）

**只登记 Manifest 与字节预算，不生成载荷**。每份 Manifest 的 `content_hash.value` 为 `null`、
`status = not_computed`、`generation_status = planned`，并记录**逐字复现命令**。
校验器强制 planned 数据集不得声称哈希，派生投影强制 planned 必需项为 `BLOCKED`。

| dataset_id | 网格 | 组织形式 | 字段 | 存储点估计 | 载荷预算 |
|---|---|---|---|---:|---:|
| `pc-3m-organized-xyz` | 2000×1500 | organized | XYZ | 3 000 000 | 34.3 MiB |
| `pc-3m-organized-xyz-rgb` | 2000×1500 | organized | XYZ+RGB | 3 000 000 | 68.7 MiB |
| `pc-3m-organized-xyz-normal-conf` | 2000×1500 | organized | XYZ+Normal+Conf | 3 000 000 | 80.1 MiB |
| `pc-3m-unorganized-xyz` | 2000×1500 | unorganized | XYZ | ~2 850 000 | 32.6 MiB |
| `pc-3m-unorganized-xyz-rgb` | 2000×1500 | unorganized | XYZ+RGB | ~2 850 000 | 65.2 MiB |
| `pc-3m-unorganized-xyz-normal-conf` | 2000×1500 | unorganized | XYZ+Normal+Conf | ~2 850 000 | 76.1 MiB |
| `pc-5m-organized-xyz` | 2500×2000 | organized | XYZ | 5 000 000 | 57.2 MiB |
| `pc-5m-organized-xyz-rgb` | 2500×2000 | organized | XYZ+RGB | 5 000 000 | 114.4 MiB |
| `pc-5m-organized-xyz-normal-conf` | 2500×2000 | organized | XYZ+Normal+Conf | 5 000 000 | 133.5 MiB |
| `pc-5m-unorganized-xyz` | 2500×2000 | unorganized | XYZ | ~4 750 000 | 54.4 MiB |
| `pc-5m-unorganized-xyz-rgb` | 2500×2000 | unorganized | XYZ+RGB | ~4 750 000 | 108.7 MiB |
| `pc-5m-unorganized-xyz-normal-conf` | 2500×2000 | unorganized | XYZ+Normal+Conf | ~4 750 000 | 126.8 MiB |

**合计载荷预算约 952 MiB。** `payload.uri` 使用受控占位
`artifact://qivision/testdata/gate-a/...`，**不写本机绝对路径**（校验器强制）。

---

## 4. Gate A 最小矩阵覆盖情况

派生投影按 Gate A 最小矩阵解析数据集。3M 与 5M 是**两个不同的矩阵行**，
一个 500 万点云不会被算作满足 300 万那一行。当前解析结果：

| 矩阵行 | 要求字段集 | 解析到的 dataset_id | 事实状态 |
|---|---|---|---|
| 标准 2D Replay | ≥2 帧 Mono8 | `smoke-replay-2d-mono8` | `generated`（synthetic） |
| 300 万 organized | XYZ | `pc-3m-organized-xyz` | `planned` |
| 300 万 unorganized | XYZ+RGB | `pc-3m-unorganized-xyz-rgb` | `planned` |
| 500 万 organized | XYZ+Normal+Confidence | `pc-5m-organized-xyz-normal-conf` | `planned` |
| 500 万 unorganized | XYZ+RGB+Normal+Confidence | **无匹配** | 覆盖缺口 |

**覆盖缺口（客观）：** 没有任何已登记数据集同时包含 XYZ+RGB+Normal+Confidence。
现有 unorganized 5M 只有 `xyz`、`xyz-rgb`、`xyz-normal-conf` 三种，都不满足该行的完整字段集。

**动态速率缺口（客观）：** 全部点云 Manifest **均未声明** 1/5/10/30 Hz 动态替换序列
（`dynamic_sequence.rates_hz`）。静态旋转不冒充持续替换负载，因此该项不能靠现有 Manifest 满足。

这两项以及 `planned` 状态如何变成 Gate 判定，见 `P004_READINESS.md`，不在本文件。

---

## 5. 来源、许可与 synthetic 属性

每份 Manifest 强制记录，校验器逐项检查：

| 字段族 | 内容 | 强制规则 |
|---|---|---|
| `license` | `spdx_id` = `CC0-1.0`、`holder` = QiVision Platform project、`redistribution`、`third_party_content` = none | 四项缺一即 FAIL；许可不完整的数据集不得进入可用集合 |
| `provenance` | `origin`、`generator_name`、`generator_version`、`algorithm`、`seed`、`acquired_from_device` = false | synthetic 必须记录生成器版本与固定 seed |
| `provenance` 隐私 | `contains_personal_data` = false、`contains_customer_data` = false | 必须为 false |
| `synthetic_disclaimer` | 明确声明不是真实设备输出，不得用于证明传感器精度、噪声或设备性能 | `source_kind = synthetic` 时必填 |
| `candidate_contract_version` | 必须标注 `CANDIDATE` | 缺失即 FAIL |
| `revalidation_required` | 必须为 `true` | 缺失即 FAIL |
| `generation_status` | `generated` 或 `planned`，**必填且必须显式声明** | 缺失即 FAIL；**不得**按缺失推定为 `generated`（RV-P004-P2-01） |

**`generation_status` 不可推定**：Schema `required` 强制该字段，数据校验器与派生投影都只读取显式值。
缺失时校验失败、派生失败，且该 Manifest 不会作为可解析事实出现在投影的事实清单中。
把 `generated` 改成 `planned` 会立即使该数据集回到 `BLOCKED`，即使载荷与哈希仍在磁盘上、
即使已被完整复核。

**synthetic 不可改写为 real：** 若把 `source_kind` 改为 `real` 而 provenance 仍带生成器指纹
（`generator_name` / `generator_version` / `seed`）或仍带 `synthetic_disclaimer`，校验器直接 FAIL。
`real` 另需 `acquired_from_device = true` 与 `device_identifier_class`（设备**类别**，不是序列号）。
当前登记集中 `source_kind = real` 的数据集数量为 **0**。

---

## 6. 客观缺口与关闭责任输入

| # | 项 | 事实状态 | 缺少的客观输入 | 关闭责任 |
|---|---|---|---|---|
| 1 | 12 个大点云载荷 | `planned` | 约 952 MiB 受控存储预算未落实 | Integrator 落实 artifact 存储后按 `reproduce_command` 生成并回填哈希 |
| 2 | 5M unorganized XYZ+RGB+Normal+Confidence | 无此数据集 | 矩阵行要求的字段组合尚未登记 | 补登记该组合的 Manifest 并生成载荷 |
| 3 | 1/5/10/30 Hz 动态序列 | 未声明 | 序列 Manifest 语义未定义 | 定义 `dynamic_sequence` 字段并按内容身份或序列 Manifest 登记 |
| 4 | Windows/Linux 逐字节一致性 | `NOT_VERIFIED` | 未在 Linux 上生成过 | 取得 Linux runner 后两侧生成并比对哈希 |
| 5 | 真实设备数据 | 不存在 | 无真实采集 | 真实设备到位并完成许可/隐私审查后单独登记 |
| 6 | 数值比较容差 | 不在本登记包定义 | `ComparisonProfile` 未批准 | 由对应 Decision Record 冻结，不在此发明全局容差 |

---

## 7. 使用方式

```bash
# 校验全部 Manifest（Schema + 许可/来源 + 哈希 + Replay 语义）
python tools/testdata-generation/validate_datasets.py \
    --dir tests/data-manifests/smoke --dir tests/data-manifests/large --repo-root .

# 读取标准 2D Replay 并从帧字节复算结构摘要
python tools/testdata-generation/read_replay.py \
    tests/data-manifests/smoke/smoke-replay-2d-mono8.json --repo-root .

# 生成器/校验器/读取器回归测试（含负向）
python -m unittest discover -s tools/testdata-generation -p "test_*.py"

# 生成某个大数据集：逐字命令见对应 Manifest 的 reproduce_command 字段
```

---

## 8. 第三方与隐私声明

本目录数据**不包含**个人信息、客户数据、第三方受限内容或真实设备采集。
全部内容由仓库内脚本生成，许可为 `CC0-1.0`，无再分发限制，无商业使用障碍。

---

## 9. 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 / v0.2 | 首版（`claude/wi-p004-002-clean`）。Schema、生成器、校验器、smoke 载荷、Replay 夹具、12 个 planned Manifest |
| v0.3 | 收敛为单一权威（`WI-P004-CONSOLIDATION-001`）。新增 `read_replay.py` 及 5 项 Replay 读取/复算测试；改写为实例索引，删除重复字段定义与就绪规则；显式记录矩阵覆盖缺口与动态速率缺口 |
| v0.4 | 修复 `RV-P004-P2-01`。`generation_status` 提升为 Schema 必填；6 份 smoke Manifest 显式写入 `generated`（12 份 large 保持显式 `planned`）；删除校验器与派生投影中"缺失即视为 generated"的默认行为，缺失改为验证失败；新增 9 项目标敏感负向测试 |
