# Gate A 生产实现入口状态

| 项目 | 值 |
|---|---|
| 状态快照 | 统一集成基线；精确版本以当前Git HEAD为准 |
| 日期 | 2026-08-12 |
| 用途 | 记录全局治理门和A-201～A-212局部门的可恢复证据；不取代契约批准、Work Item审查或Gate退出 |

本页只陈述当前统一基线事实。未合并分支均是候选，不得用于把入口标记为`SATISFIED`或把工作项标记为`READY`。

## 全局治理门

| 全局门 | 来源入口 | 状态 | 可恢复证据 / 关闭条件 |
|---|---:|---|---|
| G-01 仓库与Bootstrap | #4 | **SATISFIED** | [P-002 Bootstrap Evidence](../P-002/P-002_BOOTSTRAP_EVIDENCE.md)；根`AGENTS.md`、CMake/.NET/CI骨架和Git历史存在 |
| G-02 治理机制 | #5（机制部分） | **SATISFIED** | 根`AGENTS.md`、Work Item/Review/Evidence模板、治理器和worktree机制存在；具体任务角色、写集和Evidence仍逐项检查 |
| G-03 Review Eval | #12 | **NOT_VERIFIED** | main尚无首批种子缺陷的闭合证据及至少一次干净Reviewer dry-run；不阻塞A-2xx实现，Gate A退出前必须关闭 |

## 局部入口来源状态

来源状态只说明证据是否存在；是否阻塞由具体工作项是否消费该入口决定。

| # | 入口 | main来源状态 | 局部适用规则 / 关闭证据 |
|---:|---|---|---|
| 1 | Data Contract DC-1～14 | **SATISFIED** | `DR-DC-S-001`、`DR-DC-T-001`与Data Contract v1.0；直接消费者仍须引用机器可消费投影，A-202明确依赖A-101 |
| 2 | DM-1～16 | **SATISFIED** | `DR-DM-L-001`、`DR-DM-E-001`、`DR-DM-S-001`逐项覆盖16项；OD-1开放且不授权生产自动删除 |
| 3W | Workflow Gate A范围 | **SATISFIED** | `DR-WORKFLOW-GATEA-001`及绑定Schema/向量；只约束Workflow消费者 |
| 3J | Project/Recipe Gate A范围 | **SATISFIED** | `DR-PROJECT-GATEA-001`及绑定Schema/向量；只约束Project/Artifact/Replay消费者 |
| 3P | Platform Protocol Gate A范围 | **SATISFIED** | `DR-PROTOCOL-GATEA-001`及绑定Registry/向量；只约束Protocol消费者 |
| 5 | 具体任务角色、写集与Evidence | **PER_WORK_ITEM** | 每项Work Item必须登记唯一Builder、独立Reviewer、精确写集、停止条件和Evidence路径 |
| 6 | MODULE与Work Item | **PER_WORK_ITEM / NOT_READY** | R-BASE、R-BUFFER、R-DEVICE、R-WORKFLOW已进入统一基线；尚无A-201～A-212生产Work Item，其他模块仍须在对应实现前补齐 |
| 7 | 目标平台环境 | **PER_WORK_ITEM / NOT_VERIFIED** | Windows已有P-002工具链事实；main没有登记Linux x64实际执行证据。Windows-only项不等待Linux，跨平台Runtime项必须双平台验证 |
| 8 | 标准Replay、摘要、许可与哈希 | **PER_WORK_ITEM / NOT_VERIFIED** | P-004单一Registry与派生Readiness已存在，但当前2D Replay仍为`NOT_VERIFIED`、大点云与独立复核仍未齐；只阻塞A-208及实际消费该数据的下游任务 |
| 9 | 性能目标机与报告格式 | **NOT_VERIFIED** | 只阻塞A-302及明确作出性能承诺的工作项；对不作性能承诺的A-201～A-212为`NOT_APPLICABLE` |
| 10 | 3D样本、目标机与观测工具 | **NOT_VERIFIED** | 只阻塞A-303/D8-B；对A-201～A-212为`NOT_APPLICABLE` |
| 11 | D8-A | **SATISFIED** | `DR-D8-A-001`；仅A-211的Viewer/Preview边界及A-303/D8-B适用 |

## A-201～A-212 当前准入

G-03不再参与A-2xx开工状态聚合。下表只依据G-01/G-02、直接依赖和局部门列出当前状态。Applicability闭包中的`D`、`I`、`NA`分别表示直接适用、经直接依赖继承、按消费关系证明为`NOT_APPLICABLE`；`NA`不表示对应来源已完成，也不得覆盖真实消费关系。

| WI | 直接依赖 | 当前状态 | Applicability闭包 | 本项主要未决条件 |
|---|---|---|---|---|
| A-201 | P-002 | **BLOCKED** | #1=NA;#2=NA;#3W=NA;#3J=NA;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | #5、#6、Windows/Linux #7 |
| A-202 | **A-101、A-201** | **BLOCKED** | #1=D;#2=D;#3W=NA;#3J=NA;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | A-101机器投影、A-201、#5、#6、Windows/Linux #7 |
| A-203 | A-102、A-201、A-202 | **BLOCKED** | #1=D;#2=D;#3W=D;#3J=NA;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | A-102已关闭；A-201/A-202、#5、#6、Windows/Linux #7未齐 |
| A-204 | A-104、A-201 | **BLOCKED** | #1=NA;#2=NA;#3W=NA;#3J=NA;#3P=D;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | A-104已关闭；A-201、#5、#6、Windows/Linux #7未齐 |
| A-205 | A-104 | **BLOCKED** | #1=NA;#2=NA;#3W=NA;#3J=NA;#3P=D;#5=D;#6=D;#7=D(W);#8=NA;#9=NA;#10=NA;#11=NA | A-104已关闭；#5、#6、Windows #7未齐 |
| A-206 | A-203、A-204、A-208、A-209、A-210、A-211、A-212 | **BLOCKED** | #1=I;#2=I;#3W=I;#3J=I;#3P=I;#5=D;#6=D;#7=D(W+L);#8=I;#9=NA;#10=NA;#11=I | 全部直接依赖、#5、#6、Windows/Linux #7 |
| A-207 | P-002、A-205、A-206 | **BLOCKED** | #1=I;#2=I;#3W=I;#3J=I;#3P=D;#5=D;#6=D;#7=D(W);#8=I;#9=NA;#10=NA;#11=I | P-002已关闭；A-205/A-206、#5、#6、Windows #7未齐 |
| A-208 | P-004、A-103、A-202、A-203 | **BLOCKED** | #1=D;#2=D;#3W=D;#3J=D;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=D;#9=NA;#10=NA;#11=NA | A-103已关闭；权威Replay Registry、A-202/A-203、#5、#6、Windows/Linux #7、#8未齐 |
| A-209 | A-203、A-210、A-212 | **BLOCKED** | #1=D;#2=D;#3W=D;#3J=D;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | Project契约#3J显式适用；直接依赖、#5、#6、Windows/Linux #7未齐 |
| A-210 | A-201、A-103 | **BLOCKED** | #1=NA;#2=D;#3W=NA;#3J=D;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | A-103已关闭；A-201、#5、#6、Windows/Linux #7未齐 |
| A-211 | A-102、A-104、A-202 | **BLOCKED** | #1=D;#2=D;#3W=D;#3J=NA;#3P=D;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=D | A-102/A-104与#11已关闭；A-202、#5、#6、Windows/Linux #7未齐 |
| A-212 | A-102、A-202、A-210 | **BLOCKED** | #1=D;#2=D;#3W=D;#3J=D;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA | Project契约#3J显式适用；A-102已关闭；A-202/A-210、#5、#6、Windows/Linux #7未齐 |

当且仅当某一行的G-01/G-02、全部适用局部门和直接依赖都有可恢复证据时，该行才可改为`READY`。其他行未就绪不阻塞它；任何条件失效则回到`BLOCKED`。G-03独立跟踪，并在Gate A退出前关闭。

## 未合并候选盘点

| 候选 | 当前观察 | main处理 |
|---|---|---|
| `claude/wi-p003-001@d7c252c` | P-003候选，落后当前main；已有dry-run材料但未在当前main闭合 | 作为#12输入候选重新基于main审查，不计为已满足 |
| `claude/wi-p004-001@dc25990` | P-004环境候选；Windows观察存在，Linux/目标机事实缺失 | 先确定权威分支并补真实环境证据 |
| `claude/wi-p004-002-clean@5afceeb` | P-004数据候选；有smoke生成物，大规模/真实数据仍缺 | 与其他Registry候选收敛为单一权威后再审 |
| `claude/wi-p004-002@9e9cd40` | 较旧且非clean的数据候选 | 不作为权威或准入证据 |
| `codex/wi-gatea-env-data-001@af48ace` | 环境/数据模板候选，与P-004存在权威重叠 | 先解决单一权威，不并行维护两套Registry |
| `codex/rem-009-p004-authority@5a75fca` | P-004权威收敛计划候选，尚未独立审查 | 审查通过后才能指导P-004收敛 |
| `codex/d8b-viewer-spike-001@21b5821` | D8-B功能候选；无目标GPU/目标机/完整airspace证据 | 仅用于A-303/D8-B准备，不阻塞A-2xx |
| `codex/r-workflow-module-design@a8d5d62` | R-WORKFLOW MODULE候选，落后main且未独立审查 | 更新批准快照引用并独立审查后，才可参与A-203的#6判定 |

## 最近可执行收敛顺序

1. 为不依赖Replay、性能目标机或3D目标机的首批A-201/A-204/A-205/A-210分别建立任务包，并按其直接依赖判定是否可开工；
2. 显式完成A-101机器投影后再准入A-202；A-202不得仅凭Data Contract v1.0 Markdown启动；
3. P-003 Review Eval与实现并行闭合，最迟在Gate A退出前形成G-03独立可恢复证据；
4. 收敛P-004单一Replay Registry后再准入A-208；#9留给A-302/性能承诺，#10留给A-303/D8-B；
5. 任何Linux、GPU、目标工控机、真实数据或性能事实必须由实际环境/数据的人类Owner提供或见证，不得由文档推断。
