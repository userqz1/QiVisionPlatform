# WI-DOC-VIS-001 — Architecture Visualization

| 项目 | 内容 |
|---|---|
| Work Item | `WI-DOC-VIS-001` |
| 标题 | 为三份架构文档增加辅助理解的 Mermaid 导航图，不改变任何架构语义 |
| 状态 | Closed（已合入 `main@5d4909a`；语义复审 PASS；真实 Mermaid 渲染按 §8.2 Waiver 保持 NOT_VERIFIED） |
| Builder | Claude（单一独立任务会话） |
| Reviewer | Codex（Round 3 有限语义复审，与 Builder 隔离） |
| 依赖 | 无；不消费任何待批准决策 |
| 风险等级 | Documentation |

## 1. 目标

为总体架构、模块边界与数据管理三份文档补充 Mermaid 导航图，降低新读者的入门成本。图只复述既有条款与表格已经确定的关系，**不新增、不合并、不重述任何规范性结论**。

## 2. 非目标

- 不改变任何架构语义、产品边界、条款含义或决策编号。
- 不改变任何批准状态；DC、DM、D8-A 等候选项在图中必须标注为候选/待批准。
- 不新增实现细节、性能数值、协议编码、GPU API、线程模型或第三方技术选型。
- 不为同一规则制造第二张权威图；已有权威图的位置只做链接引用。
- 不生成 PNG/SVG 二进制附件。
- 不修改 `AGENTS.md`、`contracts/**`、3D Viewer 文档、Gate A 文档、Decision Record、代码、构建文件或任何 `MODULE.md`。

## 3. 输入与权威依据

| 输入 | 用途 |
|---|---|
| `AGENTS.md` | 权威顺序、架构不变量、写集规则（只读） |
| `docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md` | 产品/进程/契约/流量/阶段的规范来源 |
| `docs/architecture/QiVision_模块边界与依赖规则_v0.1.md` | 模块、允许与禁止依赖的规范来源 |
| `docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md` | 身份、资源池、Lease 状态、持久化事实的规范来源 |
| `docs/architecture/QiVision_Gate_A_实施准备与任务依赖_v0.1.md` | 阶段与开工边界（只读，不修改） |

## 4. 写入范围

```yaml
write_set:
  - docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md
  - docs/architecture/QiVision_模块边界与依赖规则_v0.1.md
  - docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md
  - docs/work-items/WI-DOC-VIS-001_Architecture_Visualization.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-DOC-VIS-001/**
read_only:
  - AGENTS.md
  - docs/architecture/QiVision_Gate_A_实施准备与依赖_v0.1.md
  - docs/architecture/**
protected:
  - AGENTS.md
  - contracts/**
  - decisions/**
  - docs/architecture/QiVision_3D_Viewer架构与验证方案_v0.1.md
  - docs/architecture/QiVision_Gate_A_实施准备与任务依赖_v0.1.md
  - docs/modules/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
```

## 5. 实现约束

- 每张图必须能逐条追溯到同文档的既有条款或表格；无对应条款的关系不得入图。
- 每张图 8–15 个核心节点；关系复杂时拆图，不画蜘蛛网。
- 含中文、空格、括号或标点的节点文本必须使用引号。
- 不依赖颜色表达唯一语义；状态与分类靠文字与结构表达。
- 每张图下必须有「阅读说明」，声明该图是导航摘要，规范性结论以对应条款和表格为准。
- 候选/待批准项在图中必须带明确标记，不得画成已批准事实。
- 若请求的图与既有权威图重复，**不新增第二张**，在报告中说明并指向既有图。
- 若请求的图需要引入本文档未定义的状态或模块，**停止并报告**，不得自行补入。

## 6. 验收场景

1. 三份文档新增图全部渲染有效，围栏成对，节点 ID 合法。
2. `git diff` 中不存在对既有正文、表格、条款编号、批准状态的修改；新增内容只有 Mermaid 图块与其阅读说明。
3. 每张新增图可指出其依据条款/表格位置。
4. 候选项在图中带候选标记。
5. 无重复权威图。

## 7. 必须运行

```text
UTF-8 decode check: REQUIRED
Markdown local link check: REQUIRED
Mermaid fence pairing check: REQUIRED
Mermaid node-id and diagram-type syntax check: REQUIRED
git diff --check: REQUIRED
Governance write_set / protected / Evidence Manifest check: REQUIRED
Product build: NOT APPLICABLE
Mermaid visual rendering on a real renderer: NOT VERIFIED（无渲染环境）
```

## 8. 完成证据

- 新增图清单与其依据条款位置；
- 语义未改动的证明（正文行级 diff 说明）；
- 各项机械检查原始输出；
- 被拒绝的重复图与被拒绝的越界图清单及理由。

证据目录：`artifacts/evidence/WI-DOC-VIS-001/`。该目录受 `.gitignore` 排除，不随分支流转，因此这里只记录路径而不建立必须在干净 worktree 中可解析的 Markdown 链接；复现方式见下方 §8.2 与任务交接证据。

## 8.1 审查轮次

| 轮次 | Review ID | 结论 | 处置 |
|---|---|---|---|
| 1 | `RV-DOC-VIS-001` | **BLOCK**，`RV-DOCVIS-001`~`009` 为 P1，`010`、`011` 为 P2 | Builder 已完成一轮修复；九项 P1 经核对全部属实，无一项以改标题或改范围方式关闭。`011` 无渲染器，继续记为 `NOT_VERIFIED` |
| 2 | 有限语义复审 | **仍不合并**：`001`、`003`、`004`、`005`、`006`、`008`、`010` 实质关闭，`002` 的方向问题关闭；`009`、`007` 未关闭，新增 `RV-DOCVIS-012` | Builder 已完成第二轮严格限定修复，只改这三张图与其阅读说明；另按 Reviewer 指示在《模块边界》新增 §17 文档绘图约定，不新建 Decision Record，不翻转 §10 权威 DAG |
| 3 | `RV-DOC-VIS-001` 有限语义复审 | **PASS**：`RV-DOCVIS-007`、`009`、`012` 实质关闭，无新增产品语义 Finding | 复审严格限定于 §1.1、数据模型 §7.1、模块边界 §7.1/§9.1；§17 已收窄为不追溯否定既有无歧义图；机械门与 Evidence Manifest 绑定复跑通过 |

Finding ID 全程沿用，不重编号。修复轮次不重置审查轮次。

## 8.2 RV-DOCVIS-011 非阻塞 Waiver

| 项目 | 内容 |
|---|---|
| Finding | `RV-DOCVIS-011` · Mermaid 真实渲染未执行 |
| 状态 | `NOT_VERIFIED`，**已接受非阻塞 Waiver**，不升级为 PASS |
| 授予人 | Human Owner 指示收口；Reviewer 在 Round 3 确认其仅为展示风险且保持 `NOT_VERIFIED` |
| 范围 | 仅限 `WI-DOC-VIS-001` 在当前环境的本次交付 |

**Waiver 正文**：接受 `WI-DOC-VIS-001` 在当前环境未执行真实 Mermaid 渲染；已完成 22 个图块的静态语法、围栏、节点 ID、标签引号、本地链接与变异验证。若目标文档渲染器发现兼容问题，作为**纯展示缺陷**修复，不改变任何规范语义。

依据：本分支只修改文档；真实渲染不影响契约与 Runtime；静态检查覆盖较完整；展示问题可低成本恢复；不值得为此安装整套 Chromium。

**Waiver 不覆盖的内容**：本项不改变 `RV-DOCVIS-011` 的 `NOT_VERIFIED` 记录，不构成对其他任何 Finding 的豁免，也不适用于后续工作项。

## 9. 停止条件

- 需要引入本文档未定义的模块、状态或术语；
- 需要修改任何规范性文字、表格或决策状态；
- 需要触碰受保护路径；
- 请求的图与既有权威图冲突且无法用链接解决。

## 10. Done Checklist

- [x] 图全部可追溯到既有条款
- [x] 规范语义零改动
- [x] 机械检查全部通过
- [x] 重复/越界请求已如实登记
- [x] 独立 Reviewer 语义 PASS；`RV-DOCVIS-011` 按 §8.2 Waiver 保持 `NOT_VERIFIED`
