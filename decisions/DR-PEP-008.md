# DR-PEP-008 — Catalog Snapshot 公共查询与 Resolve 绑定

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-008` |
| Status | **APPROVED** |
| Decision scope | PEP3-E 取得 Catalog snapshot 并绑定 Resolve 的唯一公共方法 |
| Human Approver | `zqfly` |
| Approver role | `QiVision Architecture Owner` |
| Decided at | `2026-08-17T05:25:20Z` |
| Approval input | `9c574485d4c025c0db13a7aea6b1eeae6d70d377` |
| Effective baseline | `main@51d158dd9b59dd16eaf5ff17806073b4ab9f0415` |
| Supersedes / superseded by | additive 补充 DR-PEP-001/002/005；其余决定不变 |

## 1. 问题与依据

`ResolveDefinition` 已冻结为必须输入 `catalog_snapshot_id`，但冻结的 `IForgeApplication` 没有
取得该 ID 的操作。完整复现、失败替代方案与最小候选见
[WI-PEP3-E-CATALOG-SNAPSHOT-001](../docs/work-items/WI-PEP3-E-CATALOG-SNAPSHOT-001.md)。

## 2. 候选结果

| # | 候选 | Outcome |
|---|---|---|
| 1 | additive 增加只读 `GetCatalogSnapshot` | **APPROVED** |
| 2 | 冻结 `pep.catalog-snapshot/v1` 的五类资产、排序、JCS 与 SHA-256 投影 | **APPROVED** |
| 3 | Resolve 必须精确匹配当前 snapshot；stale 返回 `PEP.RESOLVER.INPUT_INTEGRITY` | **APPROVED** |
| 4 | 客户端不得复制算法、传隐式 current 或自动升级 stale snapshot | **APPROVED** |
| 5 | 原有 19 个操作、Resolver/Plan/Manifest/Golden 与 Error Registry 不变 | **APPROVED** |

## 3. 实施顺序

1. 独立 Reviewer 只读审查本候选；
2. Human Architecture Owner 批准固定 commit；
3. 单一 Contract Editor 修改 DTO/API/Schema/Conformance；
4. 独立有限复审 PASS 后继续 PEP3-E 组合根与纵向集成；
5. 不以测试 helper 或具体类旁路代替公共 API。

## 4. 不批准

不批准 Catalog 新写路径、隐式 current、长期存储选型、Resolver/Plan/Manifest/Golden 修改、
PEP-4/PEP-5 或正式 Workbench 实现。

## 5. Human Approval

Human Architecture Owner 在 Builder 会话中明确批准：

> 我批准 DR-PEP-008：Catalog Snapshot 公共查询与 Resolve 精确绑定，批准输入为 commit
> 9c574485d4c025c0db13a7aea6b1eeae6d70d377；批准范围、投影规则、Conformance 与不批准项以
> WI-PEP3-E-CATALOG-SNAPSHOT-001 和 DR-PEP-008 候选为准。
>
> `catalog_snapshot_id` 失配继续使用既有 `PEP.RESOLVER.INPUT_INTEGRITY`，并以
> `rule_id=catalog_snapshot_mismatch` 区分，不新增错误码。客户端不得复制 Snapshot 算法、
> 使用隐式 current 或自动升级 stale Snapshot。
>
> 批准人 zqfly，角色 QiVision Architecture Owner。
