# DR-PEP-010 — PEP-5 可安装 Mock Distribution 端到端收口

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-010` |
| Status | **APPROVED** |
| Candidate input | `87d4f5becb59469fa3baf0b3f24f98a60d557bf3` |
| Effective baseline | `main@17ecde6af617114581df6e8ebf6f87da0d89c6ab` |
| Human Approver / role | `zqfly` / QiVision Architecture Owner |
| Decided at | `2026-08-23T15:50:48Z`（批准转录时间） |
| Relation | 候选：在 DR-PEP-001/005～009 与已完成 PEP-4 之上 additive 解锁 PEP-5；其余决定不变 |

## 1. 候选结果

| # | 候选 | Outcome |
|---|---|---|
| 1 | additive 增加只导出公开 binding 精确 Candidate 的第 22 项 Application API | **APPROVED** |
| 2 | 由共享导出适配器验证内部包并原子物化安装目录；CLI/Workbench 不私建导出器 | **APPROVED** |
| 3 | 用真实可执行、零 PEP 依赖的 Mock Fixture 替换伪 `MZ` launcher | **APPROVED** |
| 4 | CLI 与 Workbench分别提供显式 Export 入口，禁止自动发布、自动导出与覆盖 | **APPROVED** |
| 5 | 两个独立测试根各完成一次全链，PEP root 离线后安装物仍能自检 | **APPROVED** |
| 6 | 篡改、路径逃逸、目标冲突、崩溃重放与前端引用图必须有负向 Conformance | **APPROVED** |
| 7 | PEP5-A→B1/B2→C1/C2→D 的写者隔离和审查/Waiver 纪律 | **APPROVED WITH ROLE WAIVER** |

详细范围、机器可判定验收、实施顺序和不批准项以
[WI-PEP5-START-CLOSURE-001](../docs/work-items/WI-PEP5-START-CLOSURE-001.md)为准。
UML 2.0 图是信息性重述，不扩大本记录的规范范围；编号条款、接口结构和验收断言保持权威。

## 2. 不批准

不批准正式子产品、真实签名/License/Plugin、商业安装/升级/卸载、自动发布或导出、自包含运行时与
跨平台安装承诺、长期存储/远程服务，或对 Platform Core、Runtime、Studio、长期契约、身份 Golden、
Manifest 投影及 PEP-3 发布原子性的修改。批准本记录也不等于批准任何未经所需审查或明确 Human
Waiver 的 PEP5-A～D 实现。

## 3. 审查角色条件

快速审查规则只允许继承精确已审基线、停止重复审核未变化语义；本候选涉及公共 API、部署边界与阶段
解锁，固定为 `F3`。若 Codex 同时承担 Builder、Integrator 与回归，Human Architecture Owner 必须在
批准消息中明确接受角色合并；记录只能写“Human-approved role waiver + Builder self-verification”，
不得写成独立 Reviewer PASS。

## 4. Human Approval

Human Architecture Owner 在 Builder 会话中明确批准，原文为：

> 我批准 DR-PEP-010@87d4f5becb59469fa3baf0b3f24f98a60d557bf3，并批准 Codex 在 PEP-5 中承担 Builder、Integrator 与自验证角色 Waiver。

批准严格绑定上述候选 commit。角色 Waiver 仅适用于 PEP-5；Codex 可以连续承担实现、集成和完整回归，
但其证据必须标为 **Human-approved role waiver + Builder self-verification**，不得冒充独立 Reviewer PASS。
本批准不解锁第 2 节列出的任何非范围，也不授权远程推送。
