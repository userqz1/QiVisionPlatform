# WI-PEP-UML2-4PLUS1-VIEWS-001 — PEP UML 2.0 4+1 架构视图

| 项目 | 内容 |
|---|---|
| 状态 | **COMPLETED · 待合并** |
| 输入 | `codex/docs-uml2-migration-001@fdb446a195dbe6395ec9c00d3c1711823b42c03c`；用户要求按 UML 提倡的架构思想形成可直接阅读的分层视图 |
| 目标 | 在不改变 PEP 规范语义的前提下，补齐用例驱动的 4+1 总览与跨视图追踪 |
| write_set | `docs/pep/QiVision_PEP_UML2_4加1架构视图_v1.0.md`、`docs/pep/README.md`、`docs/architecture/QiVision_UML2_图示规范_v1.0.md`、本文件、`docs/work-items/README.md` |
| protected | `decisions/**`、`contracts/**`、`pep-dotnet/**`、`docs/pep/examples/**`、既有 PEP 规范正文与机器 Golden |

## 1. 交付

1. 新增 `+1` 用例图，覆盖六类内部角色与九类目标；
2. 新增逻辑类图，集中表达 PEP 核心资产、Candidate、Record 与 Release Binding；
3. 新增开发组件图，表达唯一 Application API、Forge Host、十个领域/Application 模块及 Port/Adapter 边界；
4. 新增三张进程时序图：正常派生+显式发布、取消与成功提交线性化、崩溃恢复与 attested takeover；
5. 新增物理部署图，表达内部产品工程环境与客户现场零依赖边界；
6. 建立用例→公共 API→Owner→动态/状态→验证方向的追踪表；
7. UML 图示规范增加用例图规则和 4+1 视图纪律。

## 2. 非范围

- 不新增 Application API、领域对象、状态、阶段、错误码或存储 Port；
- 不改变任何批准状态、Decision Record、Schema、Golden 或实现范围；
- 不把第一阶段同进程 Host、文件 Store 或 Mock 工具链升级为长期部署承诺；
- 不为形式完整而补齐 UML 2.0 全部图种。

## 3. 验收

- 七张新图的 PlantUML 源必须以 UTF-8 通过真实解析器；
- 4+1 五个视图必须全部存在，且用例视图不得描述模块调用；
- 追踪表中的 Application 操作必须来自既有契约；
- 图中 Product Definition、Plan、Candidate、Record、Distribution 与 Binding 关系必须与资产模型/Application Contract 一致；
- Workbench/CLI 只能依赖统一 Application API；F-PIPELINE 不得依赖 F-PUBLISH；客户现场不得依赖 PEP/Forge；
- Markdown 本地链接、UTF-8、围栏和文档索引检查必须通过。

## 4. 结果

- 新增七张图：用例 1、类 1、组件 1、时序 3、部署 1；4+1 五个视图全部覆盖；
- 官方 PlantUML `1.2025.4` 以 UTF-8 对仓库 67 张活动图执行真实语法检查：`UML2_DOCUMENTATION_PASS diagrams=67 files=23 parser=True`；
- 七张新图分别真实渲染为 SVG/PNG 并完成中文与布局目检；
- Markdown 本地链接、UTF-8 读取、PlantUML 围栏和 `git diff --check` 全部通过；
- 写集未触碰 Decision Record、机器契约、PEP 实现、Schema、Golden 或既有规范正文。

本工作项只形成导航性架构视图，不构成人类架构批准或 PEP 阶段解锁。
