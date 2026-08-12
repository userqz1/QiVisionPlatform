# Gate A 准备目录 — 权威导航

本目录区分两类文件：**事实**由采集/生成工具写入并由校验器守护；**派生判断**只引用事实。
两者不得互换，也不得互相复制内容。

## 1. P-004 权威矩阵

| 信息类别 | 唯一权威（事实） | 派生消费者 |
|---|---|---|
| 环境事实 | `docs/gates/environment/manifests/**` + `tools/environment-inventory/**` | `P004_READINESS.md`、性能报告、Gate 证据 |
| 测试数据事实 | `tests/data-manifests/**` + `tools/testdata-generation/**` | `P004_READINESS.md`、Conformance/性能报告 |
| P-004 就绪判断 | `P004_READINESS.md` + `P004_READINESS.json`（生成物） | Gate A 总体入口报告 |

事实层没有第二份 YAML/Markdown 模板。环境事实是 JSON Manifest，测试数据事实是 dataset manifest；
`tools/p004-readiness/p004_readiness.py authority` 会在出现第二份事实模板时失败。

## 2. 本目录文件

| 文件 | 类型 | 谁能写 |
|---|---|---|
| `P004_READINESS.md` | 派生（生成物） | 只由 `p004_readiness.py derive` 写入 |
| `P004_READINESS.json` | 派生（生成物） | 只由 `p004_readiness.py derive` 写入 |
| `P004_REVIEW_ATTESTATIONS.json` | 事实（复核记录） | 独立 Reviewer；Builder 不得为自己的产物写入 |
| `P004_EVIDENCE_MANIFEST.json` | 历史v1证据索引，不是当前合并候选权威 | 保留审计；当前权威为`artifacts/evidence/WI-P004-CONSOLIDATION-001/evidence-manifest.json`（v2） |
| `GATE_A_ENTRY_STATUS.md` | Gate 总体入口状态 | 本 Work Item 不修改 |
| `GATE_A_APPROVAL_PACKAGE.md`、`GATE_A_CANDIDATE_HASHES.md` | 契约批准记录 | Contract Editor / Integrator |

`P004_READINESS.md` 是生成文件。**不要手工编辑**：
`p004_readiness.py check` 会比对重算结果并在漂移时失败。

## 3. 状态词的两个轴

来源事实状态与 Gate 判定状态正交，不能合成一个枚举：

| 轴 | 取值 | 谁写 |
|---|---|---|
| 来源事实状态 | `observed` / `declared` / `not_recorded` / `planned` / `generated` / `real` | 采集器、生成器 |
| 派生 Gate 状态 | `DRAFT` / `BLOCKED` / `NOT_VERIFIED` / `READY` / `NOT_APPLICABLE` | 只由派生投影计算 |

派生状态**不得反写回事实**，特别是不得把 `synthetic` 写成 `real`。
`NOT_APPLICABLE` 必须引用明确的 Gate 范围决定或 Waiver，Builder 不得自行填写。

## 4. 常用命令

```bash
# 校验环境事实（Schema + 敏感字段 + 身份唯一性）
python tools/environment-inventory/validate_manifest.py --dir docs/gates/environment/manifests

# 校验测试数据事实（Schema + 许可/来源 + 哈希）
python tools/testdata-generation/validate_datasets.py \
    --dir tests/data-manifests/smoke --dir tests/data-manifests/large --repo-root .

# 重新生成派生就绪投影
python tools/p004-readiness/p004_readiness.py derive --repo-root .

# 漂移检查 / 交叉引用 / 单一权威
python tools/p004-readiness/p004_readiness.py check     --repo-root .
python tools/p004-readiness/p004_readiness.py xref      --repo-root .
python tools/p004-readiness/p004_readiness.py authority --repo-root .
```

## 5. 边界

P-004 完成只解除 Gate A 的环境/数据入口，不解除 DC/DM、人类角色、D8-A、Review Eval
或其他入口条件。本目录任何文件都不构成架构批准。
