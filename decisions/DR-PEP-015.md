# DR-PEP-015 — PEP-8 组件驱动产品组装边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-015` |
| Status | **APPROVED · PEP8-S AND PEP8-A AUTHORIZED** |
| Candidate input | `3e3953a2aa17ee923efb18486eeba47ff8f32834`（规范性候选：架构、Work Item、DRAFT DR 与索引） |
| Effective baseline | `49eb8a181437770504de5812b221e3344b4f359c`；PEP-7 修复对象尚不因本记录自动合并 |
| Human Approver / role | `zqfly` / QiVision Architecture Owner |
| Decided at | `2026-08-25T11:37:42.4252233Z`（批准转录时间） |
| Relation | 候选 additive 扩展 DR-PEP-001/010/013；不修改其既有批准；PEP-7 角色 Waiver 不延伸 |

## 1. 候选结果

| # | 候选 | Outcome |
|---|---|---|
| 1 | PEP-8 采用组件驱动的产品组装，但 Product Component 与 Runtime Workflow Node 严格分域 | **APPROVED** |
| 2 | Product Parameter Schema 驱动普通控件；Editor Hint 只影响呈现；复杂类型使用受控专用编辑器 | **APPROVED** |
| 3 | 工程属性编辑器与客户 Product UI Composition 分离；客户 UI 只用封闭模板/Widget 和公开绑定 | **APPROVED** |
| 4 | Product Definition v0.1/身份 Golden 不变；新能力使用新 Schema/投影版本和显式迁移 | **APPROVED** |
| 5 | CommunityToolkit.Mvvm、Nodify、JsonSchema.Net、AvalonDock 仅作为隔离评估候选，不因本 DR 自动采用 | **APPROVED** |
| 6 | PEP8-S→A→B/C→D→E→F→G 波次和 A/D/F 三个完整审查里程碑 | **APPROVED** |
| 7 | 最终验收为零业务 Reference Product；正式 Camera Viewer 与其他子产品继续锁定 | **APPROVED** |

完整语义、对象、边界、Conformance、不批准项与停止条件以：

- [QiVision PEP 组件驱动产品组装架构 v0.1](../docs/pep/QiVision_PEP_组件驱动产品组装架构_v0.1.md)；
- [WI-PEP8-START-CLOSURE-001](../docs/work-items/WI-PEP8-START-CLOSURE-001.md)

为准。

## 2. 候选批准效果

若 Human Architecture Owner 批准本记录：

1. 解锁 PEP8-S 隔离第三方 Spike；不得进入生产依赖；
2. 解锁 PEP8-A 单一 Contract Editor，范围只限候选六类对象、新 Product Definition/投影版本、迁移与 Conformance；
3. PEP8-B/C 必须等待 A 完成；C 还必须消费 S 的明确采用结论；
4. D/E/F/G 继续按 Work Item 的依赖顺序锁定；
5. 不授予 Builder/Integrator/Reviewer 合并 Waiver；若需要必须另行精确批准。

## 3. 不批准

- PEP Workbench 执行 Runtime Workflow、算法或设备 SDK；
- 修改/批准 C-WORKFLOW、C-PLUGIN、Project/Recipe、Platform Protocol、Data Contract；
- Camera Viewer、2D、DNN、3D 或 OEM 正式产品代码；
- Product Definition v0.1、既有身份投影或 Golden 的原地修改；
- 任意 XAML、脚本、命令、反射类型、未签程序集或 secret literal；
- 正式 Product UI/Studio Extension SDK；
- 正式 License、自动更新、商业签名/HSM、远程 Forge、长期数据库/制品库；
- 采购、锁定或在生产项目引用任一第三方包；
- 将 Spike、Reference Product 或 Builder 自验证称为独立 Reviewer PASS/商业产品证据；
- 远程推送。

## 4. 依据与代价

普通参数自动形成控件、复杂参数使用专用编辑器、标准组件无代码组装和特殊能力编程扩展，是 Cognex、MERLIC 与 NI 等成熟视觉平台共同采用的分层机制。PEP 的产品边界更宽，因此不能简单复制其检测工程模型：PEP 必须继续拥有 Product Definition、Plan、Build Record、Distribution、签名和生命周期；Runtime Workflow 则继续由 Platform Core 契约拥有。

代价是 PEP-8 包含新的机器契约和 UI/运行纵向链，不能作为“小页面优化”直接编码。先做契约与可替换 Spike 会增加一个前置波次，但能避免后续由第三方控件或 UI 行为反向定义产品格式。

## 5. Human Approval

Human Architecture Owner 在 Builder 会话中对精确候选提交发出以下明确批准：

> 我批准 DR-PEP-015，批准输入为 commit 3e3953a2aa17ee923efb18486eeba47ff8f32834；批准范围、实施波次、Conformance、第三方依赖隔离验证、Product Component 与 Runtime Workflow 分域及不批准项，以 WI-PEP8-START-CLOSURE-001 和 PEP 组件驱动产品组装架构候选为准。批准人 zqfly，角色 QiVision Architecture Owner。

本批准只按 §2 解锁 PEP8-S 和 PEP8-A，不自动采用任何第三方包，不解锁 PEP8-B～G，也不授予角色合并 Waiver、合并或远程推送权限。
