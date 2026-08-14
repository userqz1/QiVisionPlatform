# DR-PEP-002 — QiVision PEP-1 开工边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-002` |
| Status | **APPROVED** |
| Decision scope | PEP-1 的 F-CATALOG、F-VALIDATOR、F-RESOLVER 实现与受控增量制品 |
| Human Approver | `zqfly` |
| Approver role | `QiVision Architecture Owner` |
| Decided at | `2026-08-14T03:07:55Z` |
| Effective baseline | Git commit `5f295cf172a66a57b6443ac5cfec79f85e23d42d` |
| Supersedes / superseded by | 仅取代 `DR-PEP-001` §4 中 `PEP-1 解锁门 = BLOCKED` 的状态；`DR-PEP-001` 其余决定保持不变 |

## 1. 被批准的不可变输入

| 字段 | 值 |
|---|---|
| PEP-0 public contract | Git commit `5f295cf172a66a57b6443ac5cfec79f85e23d42d` |
| Immutable source snapshot | 上述 Git commit；其包含经独立语义审查通过的 PEP-0 Domain、Contracts、机器 Schema、Registry、Golden 与 Conformance |
| PEP-0 verification | Release 构建 `0 warning / 0 error`；Conformance `39/39 PASS`；`RV-PEP0-P1-01`、`RV-PEP0-P1-02` 均已关闭 |
| Approval evidence | Human Architecture Owner 在 Codex 任务中明确批准本记录第 2～4 节所列范围与条件 |

## 2. 逐项决定

| Decision ID | Outcome | Approved value | Conditions |
|---|---|---|---|
| PEP1-SCOPE | APPROVED | 只实现 `F-CATALOG`、`F-VALIDATOR`、`F-RESOLVER` | 三模块只消费 PEP-0 公共契约；不得启动 PEP-2/PEP-3 |
| PEP1-PARALLEL | APPROVED | 三模块允许在独立分支实现，并分别接受实质语义审查 | Builder 为 Codex；Claude 为独立只读 Reviewer；三者齐备后才做集成验收 |
| PEP1-ERROR-ADDITIVE | APPROVED | Error Registry 允许 additive 新增 | 既有条目零修改、零删除；新增理由进入所属模块 Work Item，并由独立 Reviewer 裁定；`error_registry_is_unique` 必须持续通过 |
| PEP1-PLAN-SCHEMA | APPROVED | F-RESOLVER 新增 `pep.plan-core/v1` 机器 Schema 与正/负向量 | 只增加制品；必须遵守 Identity Contract §3，不得改变既有投影实现或版本 |
| PEP1-INTEGRATION | APPROVED | 三模块经同一 Forge Engine API 组合，对批准 fixture 生成冻结 Plan digest | 必须逐字节复现 `sha256:070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e` |

## 3. 冻结面

以下 PEP-0 制品在 PEP-1 中 **零修改、零删除**：

- 公共 DTO 与全部 Port；
- `CanonicalJson`、`PepIdentityProjection` 与全部投影版本；
- Product Definition v0.1 Schema 及其正/负向量；
- Application v0.1 Schema；
- canonicalization Golden；
- Projection Registry；
- Error Registry 的全部既有条目。

任何模块若不能在该冻结面内正确实现，必须停止并提交新的契约/架构批准请求；不得在模块内部复制或分叉公共定义。

## 4. 明确未批准

- PEP-2、PEP-3 与其任何业务模块；
- PEP Workbench；
- 正式 2D、相机、DNN、3D 子产品；
- Production/Trusted Signer、正式密钥与 License；
- 对 Platform Core、Runtime、Studio 的任何修改；
- 对 PEP-0 冻结面的修改，或未经批准的新身份投影版本。

## 5. 验收与合并边界

1. F-CATALOG、F-VALIDATOR、F-RESOLVER 各有独立 Work Item、写集、测试与 Review Verdict。
2. 模块分支不得因本记录而直接宣称合并；独立 Reviewer 的 `PASS` 仍不等于人类架构批准，但满足既定模块合并门。
3. 三模块合并前分别通过自身单元/Conformance；合并后运行 PEP-1 纵向集成验收。
4. 集成验收必须使用已批准的 capability catalog 与 Product Definition fixture，并通过公共 Forge Engine API 得到冻结的 Plan digest。
5. 本记录只解除 PEP-1 开工阻塞，不授权后续波次。

## 6. 人类批准声明

```text
我批准启动 QiVision PEP-1，范围仅包括 F-CATALOG、F-VALIDATOR、F-RESOLVER。

唯一输入：main@5f295cf 的 PEP-0 公共契约。
冻结面（零修改、零删除）：公共 DTO、全部 Port、身份投影实现、Product Definition v0.1、
Application v0.1、canonicalization Golden、Projection Registry，以及 Error Registry 的全部既有条目。
Error Registry 只允许 additive 新增；F-RESOLVER 交付 pep.plan-core/v1 Schema 与正/负向量。
三模块允许独立分支实现，分别实质语义审查，最后复现冻结 Plan digest。

Approver: zqfly
Role: QiVision Architecture Owner
UTC timestamp: 2026-08-14T03:07:55Z
Approval reference/signature method: Codex 任务中由 Human Architecture Owner 发出的明确批准消息
```

## 7. 后续替代

本记录发布后不原地改写。纠正、撤销或扩展 PEP-1 范围时创建新的 Decision Record，并显式 `supersedes` 本记录。
