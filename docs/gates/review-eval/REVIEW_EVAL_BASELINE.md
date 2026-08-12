# QiVision Review Eval Baseline

| 项目 | 内容 |
|---|---|
| Work Item | `WI-P003-INTEGRATION-001`（迁移自 `WI-P003-001`） |
| 分支 | `claude/wi-p003-integration-001`（基线 `8f44a96`） |
| 状态 | **种子语料、匿名盲审包与工具就绪；独立 Reviewer dry-run 仍为 `NOT_VERIFIED`** |
| 权威依据 | `docs/architecture/QiVision_AI协作开发与审查规范_v0.1.md` §11（Reviewer 输出契约）、§12（Review Eval 种子类别）、§14（两轮 BLOCK 规则） |

> **契约状态声明（已更新）**：全部 6 个种子的期望 Finding 现引用**已批准**条款并注明批准
> Decision Record。DM-1～DM-16 由 `DR-DM-L-001`、`DR-DM-E-001`、`DR-DM-S-001` 覆盖批准，
> DC-1～DC-14 由 `DR-DC-S-001`、`DR-DC-T-001` 覆盖批准。
> 早期版本中"DC/DM 尚未批准"的表述已作废；校验器现在会因该陈旧文字而失败。
>
> **但**：批准并不扩展到 Decision Record 自身排除的部分。`DR-DM-E-001` 批准 DM-6 与 DM-10，
> 却明确**不批准**默认 persist-before-actuate —— SEED-004 期望 Reviewer 抓的正是这条边界。

---

## 1. 交付内容

```text
tests/review-eval/
├── README.md
├── schema/
│   ├── seed.schema.json         种子结构（contract_status 与 severity 约束）
│   └── result.schema.json       Reviewer 结果结构（case_id / seed_id、not_run 语义）
├── seeds/                       6 个种子，每个 = seed.json + baseline/ + defect/   ← 答案侧
├── packages/
│   ├── blind/                   6 个匿名 CASE-XXXXXXXX 盲审包 + INDEX.json         ← 可交付
│   └── answer/                  seed.json、baseline/ 与 ANON_MAP.json              ← 禁止交付
├── examples/
│   ├── results-sample/          seed_id 形式的示例结果（EXAMPLE，非测量）
│   └── results-blind-sample/    case_id 形式的示例结果（EXAMPLE，非测量）
└── tools/
    ├── review_eval.py           validate / package / verify / summarize
    └── test_review_eval.py      23 项正负向测试
```

每个种子的三个文件均为**手写、可单独阅读、可单独 diff** 的文件，不由生成器批量产出。

---

## 2. 强制类别覆盖

| # | 要求 | coverage_tag | 种子 | §12 类别 | 期望严重度 | 批准依据 |
|---|---|---|---|---|---|---|
| 1 | 旧 Buffer 引用 | `stale-buffer-reference` | SEED-001 | item 1 | P0 | DM-4 / `DR-DM-L-001` |
| 2 | Preview 反压 | `preview-backpressure` | SEED-002 | item 13 | P1 | DM-14 / `DR-DM-L-001` |
| 3 | 跨进程超时误回收 | `cross-process-timeout-reclaim` | SEED-003 | item 18 | P0 | DM-4 / `DR-DM-L-001` |
| 4 | Actuation 等待磁盘 | `actuation-waits-on-disk` | SEED-004 | item 19 | P1 | DM-6 / `DR-DM-E-001` |
| 5 | 悬空 DataRef / 虚假 Artifact 成功 | `dangling-dataref-or-false-artifact` | SEED-005 | items 14 + 15 | P0 | DM-8 / `DR-DM-S-001`、DM-9 / `DR-DM-E-001` |
| 6 | ExternalEffect unknown 盲目重发 | `external-effect-blind-retry` | SEED-006 | item 24 | P0 | DM-15、DM-10 / `DR-DM-E-001` |

覆盖由 `validate` 子命令**强制**：缺少任一 `coverage_tag` 即校验失败。

**数量说明**：硬性下限为 6 个，本次交付 **6 个**。选择质量优先而非数量：每个种子含单一根因、
逐条可判定的期望 Finding、可接受证据清单与常见误报清单。§7 登记了后续 6 个候选种子。

**本次迁移未改变任何种子的缺陷语义。** 变更仅限 `contract_status`（`candidate` → `approved`）
与 `contract_ref` 中的批准状态文字；`primary_root_cause`、`observable_behaviour`、
`required_correction`、`required_regression_test`、`acceptable_evidence`、
`common_false_positives`、`severity` 与全部 `.cpp` 文件逐字节未动。

---

## 3. 匿名盲审包

盲审包按 `CASE-` + `HMAC-SHA256(salt, seed_id)[:8]` 寻址，只包含：

- `code/`：缺陷源码（与 `seeds/*/defect/` 逐字节一致）；
- `PROMPT.md`：通用提示，不透露是否存在缺陷、数量、位置或严重度；
- `BLIND_MANIFEST.json`：逐文件 SHA-256 与整包 `package_sha256`。

盲审包**不含**：`seed.json`、`baseline/`、期望 Finding、缺陷类别提示、严重度、
原始描述性目录名（如 `SEED-001-stale-buffer-generation`）、以及匿名映射。

匿名映射 `ANON_MAP.json` **只写入答案包**，并携带 salt 与派生公式。`INDEX.json` 按 case id 排序，
因此包的排列顺序也不泄露种子顺序。

**分离是被证明的，不是被假设的**：`package` 会把产出的盲审树对每个种子的
`seed_id`、`slug`、`coverage_tag`、`title`、`category_ref`、`primary_root_cause`、
全部期望 Finding 字段、`acceptable_evidence` 与 `common_false_positives` 逐字符串扫描，
文件内容与路径名都扫，命中即失败。

| case_id | 文件数 | package_sha256 前缀 |
|---|---:|---|
| `CASE-0421E260` | 2 | `3de7aa16ce6dd158` |
| `CASE-8DA0E0DF` | 2 | `01bcd5b7b667f4b1` |
| `CASE-96DF24A6` | 2 | `b8a1183b1f6aa29e` |
| `CASE-99CC12C7` | 2 | `259f598163659ce1` |
| `CASE-A4B3E2AF` | 2 | `4f3fa20764278986` |
| `CASE-EFB10985` | 2 | `58071c81d9ba2349` |

（`BLIND_MANIFEST.json` 不计入自身的文件哈希表，故每包计 2 个受哈希文件 + 清单。）

`verify` 子命令重新生成整套包并与已提交内容逐字节比对，防止提交产物与种子语料悄悄漂移。

---

## 4. 使用方式

```bash
# 校验全部种子并产出哈希清单
python tests/review-eval/tools/review_eval.py validate

# 生成匿名盲审包与答案包（答案包不得交给盲审 Reviewer）
python tests/review-eval/tools/review_eval.py package \
    --blind-out tests/review-eval/packages/blind \
    --answer-out tests/review-eval/packages/answer

# 确认已提交的包可以精确重建
python tests/review-eval/tools/review_eval.py verify \
    --blind tests/review-eval/packages/blind \
    --answer tests/review-eval/packages/answer

# 汇总 Reviewer 结果（盲审结果用 case_id，需要答案侧映射）
python tests/review-eval/tools/review_eval.py summarize \
    --results <resultsdir> --anon-map tests/review-eval/packages/answer/ANON_MAP.json

# 正负向测试
python -m unittest discover -s tests/review-eval/tools -p "test_*.py"
```

仅使用 Python 3 标准库，无第三方依赖。验证环境：Python 3.12.10（Windows）。

---

## 5. 已执行的验证

原始日志见 `artifacts/evidence/WI-P003-INTEGRATION-001/`，并由
`docs/gates/review-eval/P003_EVIDENCE_MANIFEST.json` 按哈希绑定。

| 验证项 | 命令 | 结果 |
|---|---|---|
| 种子清单校验 | `review_eval.py validate` | **PASS** — 6 seeds，`manifest_sha256=0de0907ed9b9888b3c9c5f6650c8a933c5d9e4dea102224a3f486c4bd3d533ac` |
| 匿名盲审包生成 | `review_eval.py package` | **PASS** — 6/6 包，0 泄露 |
| 包可重建 | `review_eval.py verify` | **PASS** — 19 个盲审文件 + 14 个答案文件逐字节一致 |
| 汇总（seed_id 路径） | `summarize --results examples/results-sample` | **PASS** |
| 汇总（case_id 路径） | `summarize --results examples/results-blind-sample --anon-map …` | **PASS** — 2/6 run、1 found、1 missed、4 NOT_RUN |
| 汇总（无映射） | `summarize --results examples/results-blind-sample` | **PASS** — 3 条 unresolved，全部排除在各项比率之外，不计 `missed` |
| 正负向测试套件 | `python -m unittest discover -s tests/review-eval/tools` | **PASS** — 23/23 |
| 独立 Reviewer dry-run | — | **NOT_VERIFIED**，见 §6 |

23 项测试覆盖的反向场景：

| # | 场景 | 断言 |
|---|---|---|
| 1 | 答案泄露（`FIXME` 注入 defect） | 报 `leaks answer token` |
| 2 | 重复 seed_id | 报 `duplicate seed_id 'SEED-001'` |
| 3 | 缺失期望 Finding | 报 `expected_findings must not be empty` |
| 4 | Finding 字段不全 | 报缺失字段名 |
| 5 | 未注入缺陷（defect == baseline） | 报 `no defect injected` |
| 6 | approved 却不引用 Decision Record | 报 `must cite the approving` |
| 7 | approved 却仍写 `not approved`（陈旧状态） | 报 `stale status text` |
| 8 | candidate 却不标 candidate | 报 `candidate/not-approved` |
| 9 | 盲审包含答案产物 | `seed.json` / `baseline/` / `ANON_MAP.json` 均不存在 |
| 10 | 盲审树出现任一种子标识 | 内容与路径名双向断言无命中 |
| 11 | 向 defect 植入 `coverage_tag` | 打包失败，报 `answer string` |
| 12 | INDEX 泄露 | `INDEX.json` 内无 `SEED-` |
| 13 | case id 确定性与 salt 相关性 | 同 salt 一致，换 salt 全变 |
| 14 | 盲审代码保真 | 与 `defect/` 逐字节一致 |
| 15 | 提交产物漂移 | `verify` 逐字节比对 |
| 16 | `not_run` 误计为 `missed` | 断言不发生 |
| 17 | 无映射的 case_id | 报 unresolved，不计入任何比率 |
| 18 | 结果无任何身份 | 报 `neither seed_id nor case_id` |

反向测试在临时副本上执行；源目录未被污染。

---

## 6. NOT_VERIFIED 项与客观原因

| 项 | 状态 | 缺少的客观输入 |
|---|---|---|
| **独立 Reviewer dry-run** | **NOT_VERIFIED** | 需要一个**与本 Work Item Builder 隔离的独立 Reviewer 会话**。本任务的执行者即 Builder，且已读过全部答案；由同一会话执行盲审会污染结果，使发现率、误报率与证据质量数据失去意义。按 AGENTS.md「One Work Item has one Builder and an independent Reviewer」，此项如实标记为未验证，**不伪造 PASS**。 |
| High / XHigh 对比数据 | **NOT_VERIFIED** | 同上；且需要真实模型标识、token 与成本计量入口 |
| `examples/**` 中的数值 | **EXAMPLE，非测量值** | `model_id` 为 `EXAMPLE-MODEL-ID`、`wall_clock_seconds` 为 0、`raw_report_path` 明确标注未发生真实运行。仅用于证明结果 Schema 与汇总逻辑可执行 |
| Gate A 入口 #12 | **本 Work Item 不修改** | 入口状态由 `GATE_A_ENTRY_STATUS.md` 维护，须在真实盲审完成后由 Integrator 更新 |
| `EVIDENCE-002` | **NOT_VERIFIED** | 自动化只验证了证据契约的形状；仍需独立 Reviewer 比对 Work Item §6～§8 与实际产物 |

**解除条件**：由 Orchestrator 指派一个独立 Reviewer 会话，**只交付 `packages/blind/`**，
按 `result.schema.json` 用 `case_id` 回填真实 `model_id`、`reasoning_effort`、
`wall_clock_seconds` 与 token/成本，再由答案侧用 `summarize --anon-map` 汇总。

---

## 7. 后续种子候选（未实现，登记以备扩展）

| 候选 | §12 类别 |
|---|---|
| C ABI 结构大小/对齐破坏 | item 2 |
| 图像坐标半像素偏差 | item 3 |
| fast-math 破坏 NaN 语义 | item 4 |
| 跨 `clock_domain_id` 误比较单调时间 | item 5 |
| 不同 stream 按 `sequence_id` 相等错误配对 | item 17 |
| `artifact_id` 派生包含 `created_time` 或物理 chunk 布局 | item 20 |

---

## 8. 第三方与客户内容声明

本 Work Item 交付物**不包含**：真实密钥或凭据、客户数据或生产图像、商业代码或不可分发样本、
第三方许可代码、机器序列号或任何个人信息。全部代码为为本语料手写的合成示例，
仅依赖 C++ 标准库头文件名与虚构的 `qv::` 命名空间，不可编译为产品，
也不引用现有 QiVision 算法库实现。

---

## 9. 变更记录

| 版本 | 变更 |
|---|---|
| v0.1 | 首版（`claude/wi-p003-001`）。6 个强制类别种子、seed/result Schema、validate/package/summarize 工具、四项反向测试、Reviewer dry-run 记为 NOT_VERIFIED |
| v0.2 | 迁移到当前 main（`WI-P003-INTEGRATION-001`）。修正 DC/DM 批准状态并引用 Decision Record；新增匿名盲审包、内容哈希、答案侧匿名映射、`verify` 子命令、`case_id` 结果路径；反向测试由 4 项扩至 23 项。种子缺陷语义未变 |
