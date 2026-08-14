# DR-PEP-003 — QiVision PEP-2 开工边界（草稿）

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-003` |
| Status | **DRAFT · NOT APPROVED** |
| Decision scope | CM-3 两项公共语义修订 + PEP-2（F-MATERIALIZER、F-PROVENANCE、文件型 Store 组）实现边界 |
| Human Approver | （待批准，不得预填） |
| Decided at | （待批准，不得预填） |
| Effective baseline | 候选基线 `main@53ccbb7`（PEP-1 于 `2a7f611` 收口：Release 0 warning / 0 error；66/66 Conformance PASS） |
| Supersedes / superseded by | 批准后仅解除 PEP-2 开工阻塞；不改变 `DR-PEP-001`、`DR-PEP-002` 任何既有决定 |

> 本文件是供 Human Architecture Owner 审批的候选。批准前不解锁任何 PEP-2 实现；批准时由批准人补写批准声明、时间与精确基线，不得由 AI 预填或伪造。

## 1. 输入事实（已验证，非本 DR 批准对象)

- PEP-0 完成（`5f295cf`，独立审查两项 P1 关闭，39/39）；
- PEP-1 完成（`2a7f611`：F-CATALOG、F-VALIDATOR、F-RESOLVER 各自 PASS，CM-1/CM-2 有限复审 CLOSED，真实文件目录通路复现冻结 Plan digest `sha256:070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e`）；
- CM-3 两项公共契约缺口在 PEP-1 各 WI 与审查报告中登记，候选值见 [WI-PEP2-START-CLOSURE-001](../docs/work-items/WI-PEP2-START-CLOSURE-001.md) §2/§3。

## 2. 批准候选范围（批准后允许）

| ID | 范围 | 边界 |
|---|---|---|
| PEP2-CM3 | CM-3 两项公共语义修订：ConditionalSave 三态结果（含 `PEP.DEFINITION.NOT_FOUND` additive 错误码）；License mapping Owner 冻结（Validator 查存在性 / Resolver 唯一判闭包归属） | 精确候选值以 WI-PEP2-START-CLOSURE-001 §2/§3 为准；由单一 Contract Editor 实施；Error Registry 仅 additive |
| PEP2-MAT | **F-MATERIALIZER**：从 Resolved Plan 生成封闭清单内的声明式组合物 | 不生成业务代码；清单收窄需评审 |
| PEP2-PROV | **F-PROVENANCE**：Build Record 草稿→事实累积→定稿生命周期 | 遵守既有 `pep.build-record/v1` 投影与四终态 Golden |
| PEP2-STORE | 文件型 **PlanBlobStore / OperationStore / RecordStore / CandidateStore** | 实现既有冻结 Port；语义以 PEP-0 内存替身 + Port 契约测试为基准（含 outbox 两崩溃窗口、append-once、原子可见）；OD-PEP-02 仓库内受管目录形态 |
| PEP2-CONF | PEP-2 模块级与纵向集成 Conformance | 含 WI §3 的 `license_owner_split_is_observable` 跨模块场景；集成必须经真实文件存储 |

## 3. 明确不批准

- **F-PIPELINE**（含 Operation Coordinator 编排）；
- **Mock Build Executor**；
- **F-CONFORMANCE**；
- **F-PACKAGE**；
- **F-PUBLISH**；
- PEP-3～PEP-5 任何范围；
- PEP Workbench；
- 正式 2D/相机/DNN/3D 子产品；
- 正式 Signer/密钥/证书；
- License 服务与真实授权校验；
- 长期数据库或制品库存储选型；
- 对 Platform Core、Runtime、Studio 的任何修改；
- 对 PEP-0/PEP-1 冻结面（公共 DTO、Port、身份投影、Schema、向量、Golden、Projection Registry、Error Registry 既有条目）的任何修改——**唯一例外**是 PEP2-CM3 批准范围内的精确候选。

## 4. 建议实施顺序（批准后生效）

| 波次 | 内容 | 依赖 |
|---|---|---|
| PEP2-A | CM-3 公共契约修订（三态结果 + Port 签名 + 内存替身/文件实现同步 + additive 错误码 + License Owner 冻结落档），由**单一 Contract Editor** 完成并**先行合并** | 无（第一波） |
| PEP2-B | F-MATERIALIZER | 仅在 A 合并后启动 |
| PEP2-C | F-PROVENANCE | 仅在 A 合并后启动 |
| PEP2-D | Plan/Operation/Record/Candidate 文件型 Store | 仅在 A 合并后启动 |
| PEP2-E | 真实文件存储纵向集成（B/C/D 汇合 + PEP2-CONF 全量） | B、C、D 齐备后最后集成 |

B/C/D 允许并行独立分支（一卡一 Builder 一独立 Reviewer，写集互斥）；E 由单一 Integrator 收口。任何波次不得提前消费未合并的 A。

## 5. 待批准声明（占位）

```text
（由 Human Architecture Owner 在批准时亲自填写：批准范围、基线 commit、批准人、角色、UTC 时间与批准方式。
本草稿不含任何预填批准内容。）
```

## 6. 后续替代

本记录批准发布后不原地改写；纠正、撤销或扩展 PEP-2 范围时创建新的 Decision Record 并显式 `supersedes`。
