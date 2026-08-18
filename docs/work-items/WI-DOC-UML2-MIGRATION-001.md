# WI-DOC-UML2-MIGRATION-001 — 全仓图示迁移为 UML 2.0

| 项目 | 内容 |
|---|---|
| 状态 | **IMPLEMENTED · 待本地合并** |
| 人类指令 | `全部文档`：将现有文档图示改为 UML 2.0 |
| 输入基线 | `main@d08e9a09ce447c4b5550e676bee6bf6702cedeac` |
| 目标 | 将 `docs/**` 的 60 个实际 Mermaid 图块迁移为 UML 2.0/PlantUML，同时保持全部规范语义不变 |

## 1. 写集

- `docs/architecture/**/*.md` 中实际图块、索引和当前验证规则；
- `docs/modules/**/*.md` 中实际图块；
- `docs/pep/**/*.md` 中实际图块；
- `docs/architecture/QiVision_UML2_图示规范_v1.0.md`；
- `tools/governance/Test-Uml2Documentation.ps1`；
- 本 Work Item 与直接索引。

`contracts/**`、`decisions/**`、机器 Schema/向量、产品代码、测试代码、Golden 与批准正文全部受保护。
历史 Work Item 中对 Mermaid 交付、检查或 Waiver 的陈述保持原样。

## 2. 迁移分类

| 原图 | UML 2.0 目标 |
|---|---|
| 系统上下文、模块、依赖与禁止关系 | Component/Package Diagram |
| 进程、机器、客户现场和安装边界 | Deployment Diagram |
| 产品对象、身份与版本关系 | Class Diagram |
| 派生、升级、回收和业务动作 | Activity Diagram |
| 生命周期与页面导航 | State Machine Diagram |
| 跨模块消息与并行路径 | Sequence Diagram |
| 工作项 DAG | Artifact Dependency Diagram，构造型 `<<work item>>` |

迁移后实际构成为：25 张组件图、9 张部署图、5 张活动图、11 张状态机、7 张时序图、2 张类图与
1 张 Work Item 依赖图，合计 60 张。每张图在源内声明图种，禁止以通用 `flowchart` 继续承载未声明语义。

## 3. 不变量

1. 每张迁移图保留原节点或参与者、关系方向、边标签、状态名称和禁止关系；
2. 普通虚线辅助关系不得被误标为 `<<forbidden>>`；
3. 活动图必须使用 Activity/Decision/Fork/Partition，不得以 Component `<<activity>>` 伪装；
4. Mermaid 颜色和样式可以移除，因为它们不是规范语义；
5. 不修改正文条款、表格、接口、状态定义、批准状态、版本号与变更记录；
6. 新规范只约束图示编码，不创建第六项长期契约或新的架构批准门。

## 4. 验证

```text
实际 Mermaid 图块残留：0
PlantUML 图块：60
独立 .puml 图：不在本基线；后续由同一验证器覆盖
PlantUML @startuml/@enduml 与围栏：必须成对
PlantUML 官方解析器 -charset UTF-8 -checkonly：必须全 PASS
60 张 SVG 真实渲染与中文标签抽样目检：必须 PASS
UTF-8 / Markdown 本地链接 / git diff --check：必须 PASS
规范性正文、contracts、decisions、代码与 Golden 差异：必须为 0
```

真实渲染用于证明图源与中文编码可用，但不把具体布局、颜色或像素外观升级为架构语义。目标 Markdown
平台不内嵌 PlantUML 时仍可查看版本化源；自动嵌图属于后续展示层任务。

## 5. 审查重点

- UML 图种是否与所表达语义一致；
- 部署图是否意外冻结 Transport/存储/平台；
- 活动图是否意外引入事务、失败分支或并行语义；
- 状态机是否与权威状态表一致；
- 禁止依赖与普通辅助关系是否被正确区分；
- 历史证据是否保持不可改写。
