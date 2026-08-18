# QiVision UML 2.0 图示规范 v1.0

| 项目 | 内容 |
|---|---|
| 状态 | **ACTIVE · 文档表达规范** |
| 生效范围 | `docs/**` 中新增或实质修改的架构图、契约图、模块图和工作项图 |
| 源格式 | PlantUML；Markdown 使用 `plantuml` 围栏，独立图源使用 `.puml` |
| 语义边界 | 只规范图示表达，不修改产品语义、公共契约、批准状态或实现范围 |
| 迁移工作项 | [WI-DOC-UML2-MIGRATION-001](../work-items/WI-DOC-UML2-MIGRATION-001.md) |

## 1. 核心规则

1. 图必须选择与语义一致的 UML 2.0 图种，不得用通用流程框冒充全部关系；
2. 系统、模块、接口及依赖使用组件图；物理进程、设备和安装边界使用部署图；
3. 领域对象与静态关系使用类图；用户或系统流程使用活动图；生命周期使用状态机；
4. 跨参与者消息顺序使用时序图；工作项、制品和批准输入之间的先决关系可以使用带明确构造型的
   Artifact/Dependency 图；
5. 图只重述同文档中已经存在的条款、表格、接口和状态定义。图与正文冲突时，编号条款、机器 Schema、
   接口定义和 Decision Record 优先；
6. 不得因迁移图示而新增模块、合并职责、改变箭头方向、删除边标签、冻结物理实现或修改批准结论。

## 2. 关系与箭头

| UML 图种 | 允许关系 | 本仓库解释 |
|---|---|---|
| 组件/包图 | `..>` Dependency、`-->` 有向可导航关系、`<-->` 双向关系 | 必须由边标签或紧邻正文说明是依赖、控制、数据或公开接口 |
| 部署图 | Node/Artifact/Component 之间的 Communication Path 或 Dependency | 只表示文档已声明的进程、机器和安装边界，不自动承诺 Transport |
| 类图 | Association、Dependency、Composition | 身份、版本、所有权与内容关系必须与对象表一致 |
| 活动图 | Control Flow、Decision/Merge、Fork/Join、Partition | 表示动作顺序与分支，不表示跨 Store 分布式事务 |
| 状态机 | Transition、Initial/Final、Composite State | 守卫与动作只来自同文档状态表或契约 |
| 时序图 | 同步/异步消息、Return、Alt/Par | 消息先后不自动等同于持久化原子性，除非条款明确规定 |

禁止关系使用 Dependency 并标注 `<<forbidden>>`；普通可选、best-effort、事实发布或辅助关系不得误标为
禁止。自定义构造型（例如 `<<work item>>`）只帮助阅读，不创建新的 UML 元模型或产品对象。

## 3. PlantUML 编码

- 每个 Markdown 图块必须恰有一个 `@startuml` 与一个 `@enduml`；
- 图块首部必须以注释声明 UML 图种，例如 `' UML 2.0 component diagram`；
- 组件图使用 `skinparam componentStyle uml2`；状态、活动和时序不得用组件图元素替代动作或状态；
- 标题、别名与边标签必须稳定、可读，不得把颜色或形状作为唯一语义通道；
- 展示样式不是架构事实。删除旧 Mermaid 的 `style`/`classDef` 不改变语义；
- PlantUML 源必须由真实解析器以 `-charset UTF-8 -checkonly` 执行，并至少抽样真实渲染中文标签。
  缺少渲染器时只能标记 `NOT_VERIFIED`，不得宣称语法或中文显示通过。

## 4. 历史记录

历史 Work Item、Review Report 或 Waiver 中出现“Mermaid”时，它描述的是当时的真实交付与验证工具，
不得为了术语统一而回写历史。迁移只替换实际 `mermaid` 图块，并更新当前有效的验证入口。
