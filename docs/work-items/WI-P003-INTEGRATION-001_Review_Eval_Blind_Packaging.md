# WI-P003-INTEGRATION-001 — Review Eval 迁移与可执行盲审包

| 项目 | 内容 |
|---|---|
| Work Item | `WI-P003-INTEGRATION-001` |
| 标题 | 把 P-003 Review Eval 种子、Schema 与工具迁移到当前 main，并产出匿名盲审包 |
| 状态 | P1-02/P2-01/P2-02 已有限复审关闭；Evidence v2 封装待原 Reviewer 复审，独立盲审未执行 |
| Builder | Claude（本卡） |
| Reviewer | 独立 Reviewer，必须与 Builder 隔离；**本卡执行者不得充当盲审 Reviewer** |
| 依赖 | `WI-P003-001` 候选（`claude/wi-p003-001@d7c252c`）；`DR-DM-L-001`、`DR-DM-E-001`、`DR-DM-S-001`、`DR-DC-S-001`、`DR-DC-T-001` |
| 风险等级 | L2（评估语料与盲审完整性） |

## 1. 目标

1. 把 6 个 Review Eval 种子、Schema 与工具安全迁移到当前 `origin/main`；
2. 修正"DC/DM 尚未批准"等陈旧状态描述，改为引用已批准的 Decision Record；
3. 在**不改变种子缺陷预期语义**的前提下完成上述迁移；
4. 为 6 个种子生成匿名盲审包，并为盲审包生成内容哈希与匿名映射；
5. 补齐答案泄露、重复 ID、缺失 Finding、未注入缺陷等反向测试。

## 2. 非目标

- **不执行独立盲审**；本卡执行者已读过全部答案，充当 Reviewer 会污染评估；
- 不宣称 Reviewer PASS，不宣称 `EVIDENCE-002` 完成；
- 不修改正式契约以迁就种子；
- 不修改 Gate A 总状态（`GATE_A_ENTRY_STATUS.md`）；
- 不修改根构建文件与共享索引。

## 3. 输入与权威依据

| 输入 | 精确分支/提交 | 处置 |
|---|---|---|
| Review Eval 候选 | `claude/wi-p003-001@d7c252c` | 迁移种子、Schema、工具、示例与 Gate 文档 |
| DM 批准记录 | `DR-DM-L-001`（DM-1~5、14、16）、`DR-DM-E-001`（DM-6、9、10、15）、`DR-DM-S-001`（DM-7、8、11~13） | 逐条替换陈旧 candidate 状态 |
| DC 批准记录 | `DR-DC-S-001`、`DR-DC-T-001` | 契约状态陈述依据 |

迁移前后 `validate` 均可运行；迁移前的 `manifest_sha256` 为 `a054145…`，
状态修正后为 `0de0907…`，差异仅来自 `contract_status` 与 `contract_ref`。

## 4. 写入范围

```yaml
write_set:
  - tests/review-eval/**
  - docs/gates/review-eval/**
  - docs/work-items/WI-P003-INTEGRATION-001_Review_Eval_Blind_Packaging.md
  - artifacts/evidence/WI-P003-INTEGRATION-001/**
read_only:
  - docs/architecture/**
  - contracts/**
  - AGENTS.md
protected:
  - contracts/**
  - docs/architecture/**
  - docs/gates/preparation/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - Directory.Build.props
  - global.json
  - cmake/**
  - ci/**
  - tests/contract/**
  - tools/governance/**
  - tools/contract-validation/**
```

## 5. 实现约束

- 种子缺陷语义不变：只允许改动 `contract_status` 与 `contract_ref` 中的批准状态文字；
- `approved` 必须引用批准 Decision Record，且不得残留 `CANDIDATE` / `not approved`；
- 盲审包不得包含 `seed.json`、`baseline/`、期望 Finding、缺陷类别提示或原始描述性目录名；
- 匿名映射只进入答案包；
- 分离必须由扫描证明，不得只靠代码写法保证；
- 已提交的盲审/答案包必须可逐字节重建。

## 6. 验收场景

1. 迁移后 `validate` 在当前 main 上通过，且 6 个强制 `coverage_tag` 全覆盖。
2. 全部种子 `contract_status = approved` 并引用批准 Decision Record；残留 `not approved` 文字会被校验器拒绝。
3. 种子缺陷语义未变：根因、可观察行为、要求修正、回归测试与源码逐字节未动。
4. 6 个盲审包均以匿名 `CASE-XXXXXXXX` 寻址，且不含任何种子标识（内容与路径双向）。
5. 盲审包携带逐文件与整包内容哈希；匿名映射只出现在答案包。
6. 反向测试覆盖答案泄露、重复 ID、缺失 Finding、未注入缺陷。
7. `summarize` 能用 `case_id` + 匿名映射解析结果；无映射时报 unresolved 且不计 `missed`。
8. 已提交的盲审与答案包可逐字节重建（`verify`）。

## 7. 必须运行

```text
Seed corpus validation (schema + coverage + leak scan): REQUIRED
Contract status migration check (approved must cite a DR): REQUIRED
Anonymised blind packaging with leak scan: REQUIRED
Replayable shipped-tree blind leak sweep: REQUIRED
Committed package reproducibility (verify): REQUIRED
Summarize over seed_id results: REQUIRED
Summarize over case_id results with the anonymisation map: REQUIRED
Summarize without the map must not silently score: REQUIRED
Review Eval negative + positive test suite: REQUIRED
Governance scope and markdown check: REQUIRED
Evidence v2 final-envelope validation: REQUIRED, externally attested after envelope commit
Independent blind review: REQUIRED, NOT PERFORMED BY THIS WORK ITEM
Product build: NOT APPLICABLE (P-002 Bootstrap)
```

## 8. 完成证据

- 迁移后的种子语料与 Schema：`tests/review-eval/seeds/**`、`tests/review-eval/schema/**`；
- 工具：`tests/review-eval/tools/review_eval.py`（validate / package / verify / summarize）；
- 匿名盲审包：`tests/review-eval/packages/blind/**`（含 `INDEX.json` 与逐包 `BLIND_MANIFEST.json`）；
- 答案包：`tests/review-eval/packages/answer/**`（含 `ANON_MAP.json`，禁止交付）；
- 反向测试：`tests/review-eval/tools/test_review_eval.py`（34 项）；
- Gate 文档：`docs/gates/review-eval/REVIEW_EVAL_BASELINE.md`；
- 当前权威 Evidence v2 envelope：
  `artifacts/evidence/WI-P003-INTEGRATION-001/evidence-manifest.json` 及其声明的同根 artifacts；
- `docs/gates/review-eval/P003_EVIDENCE_MANIFEST.json` 是只绑定旧迁移提交
  `960e616` 的 historical v1 记录；旧日志（包括 `repair-*.NOT_VERIFIED.log`）只保留历史，
  不得作为最终 audited subject 或 v2 envelope 的当前权威证据。

## 9. 停止条件

- 需要修改正式契约才能让种子成立；
- 需要由 Builder 充当盲审 Reviewer；
- 需要把未运行的盲审记为 PASS 或把 `EVIDENCE-002` 记为完成；
- 需要直接修改本卡写集外文件；
- 同一根因两轮仍未关闭。

## 10. Done Checklist

- [x] 6 个种子、Schema 与工具迁移到当前 main
- [x] 陈旧 DC/DM 批准状态已修正并引用 Decision Record
- [x] 种子缺陷预期语义未改变
- [x] validate / package / verify / summarize 全部运行
- [x] 6 个匿名盲审包，无答案产物、无类别提示、无原始目录名
- [x] 盲审包内容哈希 + 答案侧匿名映射
- [x] 答案泄露 / 重复 ID / 缺失 Finding / 未注入缺陷反向测试
- [x] 领域修复 P1-02/P2-01/P2-02 已有限复审关闭
- [ ] Evidence v2 envelope 绑定最终 audited subject 并经原 Reviewer 复审
- [ ] 独立盲审执行（**不由本卡完成**）
- [ ] 独立 Reviewer PASS

## 11. RV-P003-INTEGRATION-001 交叉修复

本次修复只处理 `P1-02`、`P2-01`、`P2-02`，不处理 Evidence 提交绑定
`P1-01`，也不修改治理规范：

- `review_eval.py` 必须实际加载并执行 `seed.schema.json` 与
  `result.schema.json`。标准库实现只覆盖当前 Schema 使用的受控关键字子集，
  遇到未支持关键字必须闭门失败，不宣称通用 Draft 2020-12 实现；
- `summarize` 必须在解析身份及进入任何统计前完成整份 result Schema 验证；
  无效文件必须排除并使命令非零退出；
- 负向测试必须证明 seed/result 的 `additionalProperties`、`required` 和类型
  规则具备目标敏感性：删除对应 Schema 约束后，同一候选必须从 reject 翻转为 accept；
- `SEED-004.notes` 恢复迁移前的 `Exactly one primary root cause.`，因此种子值
  差异继续严格限于 `contract_status` 与 `contract_ref`；
- 独立盲包泄漏扫描的可重放命令为：

  ```text
  python -B tests/review-eval/tools/review_eval.py leak-sweep --blind tests/review-eval/packages/blind
  ```

本 repair commit 的 Evidence 状态保持 `NOT_VERIFIED`，等待独立治理 v2 任务完成
最终提交绑定。这里不得把旧 Evidence Manifest 的历史 PASS 冒充为 repair commit 的
绑定证据，也不得宣称关闭 `P1-01`。

## 12. Evidence v2 重建边界

本分支从已通过独立安全审查的 Evidence Manifest v2 基线重建 P-003。最终
`audited_commit` 必须包含迁移主体、Schema/工具修复、整数/number 兼容修复以及本状态同步；
其后只允许一个纯 `artifacts/evidence/WI-P003-INTEGRATION-001/**` envelope 提交。

- RV-P003 的 P1-02、P2-01、P2-02 有限复审结论为 CLOSED，可作为外部审查输入登记；
- P1-01 只能由原 Reviewer 对最终 v2 envelope 的复审关闭，Builder 不得自行关闭；
- 独立真实盲审仍未执行，Gate A 入口 #12、整体 EVIDENCE-002、检测率和 Reviewer PASS
  均保持 `NOT_VERIFIED`；
- envelope 内的最终 HEAD 治理只能由提交后的外部 Reviewer/CI attestation 记录，
  不得递归写回同一 envelope。
