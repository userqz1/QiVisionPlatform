# DR-PEP-016 — PEP8-B/C Product Assembly 模型与 Workbench Composer 开工边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-016` |
| Status | **DRAFT · NOT APPROVED** |
| Candidate input | 待候选提交形成后由 Human Approval 绑定精确 commit；不得预填批准对象 |
| Effective baseline | `main@2496ee4c22555e4e188300d874f2a435171ace59` |
| Human Approver / role | **未填写** |
| Decided at | **未填写** |
| Relation | 候选仅在 DR-PEP-015 的 PEP8-B/C 范围内细化公共契约桥、模型与 Workbench；不修改 PEP8-A 或解锁 D～G |

## 1. 候选决定

| # | 候选 | Outcome |
|---|---|---|
| 1 | PEP8-A 独立有限复审 PASS 与本地合并满足 B/C 的上游条件 | **PROPOSED** |
| 2 | 先实施单写者 `PEP8-BC0`，建立 Catalog Snapshot v2、原子 Product Assembly Revision Bundle DTO/Port/Schema；不向 `IForgeApplication` 放入无实现方法 | **PROPOSED** |
| 3 | Catalog Snapshot v1、Product Definition v0.1、PEP8-A 对象/Golden 与 Plan Core v1 保持冻结 | **PROPOSED** |
| 4 | PEP8-B 分为 Component Catalog、Composition Validator、Composition Resolver 和 Application Adapter；六项 API 与真实实现同提交落地 | **PROPOSED** |
| 5 | PEP8-C 等待 B 合并，只经公共 Application API 建 Product Composer；普通参数自动控件，Product UI 使用封闭 Widget/Binding | **PROPOSED** |
| 6 | 本轮零新增第三方包；明确不采用 JsonSchema.Net/Nodify/AvalonDock，CommunityToolkit 建议留待独立采用卡 | **PROPOSED** |
| 7 | BC-0→B→C 顺序执行；B/C 通过后仅允许 BC 集成，不自动解锁 PEP8-D | **PROPOSED** |

完整职责、公共面、写集、Conformance、停止条件和不批准项以 [WI-PEP8-BC-START-CLOSURE-001](../docs/work-items/WI-PEP8-BC-START-CLOSURE-001.md) 为准。

## 2. 候选批准效果

若 Human Architecture Owner 批准本记录：

1. 先仅解锁 `PEP8-BC0` 单一 Contract Editor；
2. BC-0 经独立实质审查 PASS 并合并后，只解锁 PEP8-B；
3. B 经独立审查 PASS 并合并后才解锁 PEP8-C；每个合并点必须可构建，不得用临时 stub 填补公共接口；
4. B/C 都通过后只解锁 `PEP8-BC Integration`；
5. PEP8-D～G、Camera Viewer、第三方包采用和远程推送继续锁定。

## 3. 架构不变量

- Product Component 是构建期产品组成单元，不是 Runtime Workflow Node；
- PEP8-A Domain Parser、身份投影和 Golden 是唯一机器语义源；
- Catalog Snapshot 新资产集合必须使用 v2，不能静默改变 v1 身份域；
- Catalog Snapshot v2 只增加 Component Manifest 与 Parameter Schema；Composition/UI 属于原子 Assembly Revision Bundle，Editor Hint 只作呈现，三者均不得污染 Resolver Snapshot 身份；
- Assembly Save 必须由单一 Repository 在同一临界区条件提交完整 Revision Bundle；不得先发布可枚举资产再做 Definition CAS，也不得要求跨 Port 事务；
- `ListProductComponents` 必须经公共 API 返回与 Snapshot v2 绑定的完整 Manifest/Parameter Schema，以及精确指向该 Schema、但不参与 Snapshot 身份的可选 Hint 只读内容，使 Workbench 无需访问 Catalog/Store；
- Workbench 不持有 Store、Validator、Resolver 或文件目录；
- 默认值必须在 Resolution 全量展开，组件/Schema/参数变化必须沿身份链传播；
- Editor Hint 不参与语义身份，secret-reference 不得暴露到 Operator UI；
- 本波不触碰 Plan Core/Build/Run/Materializer/Package/Publish。

## 4. 不批准

- 任何第三方生产包或商业采购；
- PEP8-D～G、Development Product Host、Product UI Materialization、Reference Product；
- Camera Viewer、2D、DNN、3D 或 OEM 产品代码；
- Runtime Workflow、C-WORKFLOW、C-PLUGIN、Project/Recipe、Platform Protocol 或 Data Contract 修改；
- 任意 XAML、脚本、命令、反射类型、未签程序集、secret literal；
- Builder/Reviewer 角色合并 Waiver；
- 合并、远程推送或发布。

## 5. Human Approval

**尚未批准。** 本节必须在 Human Architecture Owner 对精确候选 commit 发出明确批准后，按原文转录；Reviewer PASS 不得替代批准。
