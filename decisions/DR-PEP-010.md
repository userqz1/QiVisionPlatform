# DR-PEP-010 — PEP-5 可安装 Mock Distribution 端到端收口

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-010` |
| Status | **DRAFT · NOT APPROVED** |
| Candidate input | 本 DRAFT 所在候选 commit；由后续批准声明绑定其完整 SHA |
| Effective baseline | `main@17ecde6af617114581df6e8ebf6f87da0d89c6ab` |
| Human Approver / role | 待 Human Architecture Owner 明确批准 |
| Decided at | 待批准 |
| Relation | 候选：在 DR-PEP-001/005～009 与已完成 PEP-4 之上 additive 解锁 PEP-5；其余决定不变 |

## 1. 候选结果

| # | 候选 | Outcome |
|---|---|---|
| 1 | additive 增加只导出公开 binding 精确 Candidate 的第 22 项 Application API | **PENDING** |
| 2 | 由共享导出适配器验证内部包并原子物化安装目录；CLI/Workbench 不私建导出器 | **PENDING** |
| 3 | 用真实可执行、零 PEP 依赖的 Mock Fixture 替换伪 `MZ` launcher | **PENDING** |
| 4 | CLI 与 Workbench分别提供显式 Export 入口，禁止自动发布、自动导出与覆盖 | **PENDING** |
| 5 | 两个独立测试根各完成一次全链，PEP root 离线后安装物仍能自检 | **PENDING** |
| 6 | 篡改、路径逃逸、目标冲突、崩溃重放与前端引用图必须有负向 Conformance | **PENDING** |
| 7 | PEP5-A→B1/B2→C1/C2→D 的写者隔离和审查/Waiver 纪律 | **PENDING** |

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

尚未发生。候选 commit、批准人、UTC 时间、逐项 Outcome、附加条件和任何角色 Waiver 均不得由
Builder 预填。
