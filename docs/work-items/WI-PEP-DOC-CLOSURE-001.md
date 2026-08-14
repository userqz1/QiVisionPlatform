# WI-PEP-DOC-CLOSURE-001 — PEP 母产品候选语义收口

| 项目 | 内容 |
|---|---|
| 状态 | Ready for Human Approval；最终语义输入 `9987503473553976175a058e436a2b2b71c9d1d0` 已经两项独立 ChatGPT Pro 复审 PASS，P0/P1 均为无；Reviewer PASS 不等于 Human Approval |
| 基线 | `claude/pep-mother-product-v1-001@c21d8c2` |
| Builder | Codex |
| 目标 | 只关闭会阻碍第一阶段生产实现的产品层级、对象身份、失败终态、并发责任和 AI 依赖问题；不扩写格式治理 |

## 4. 写入范围

```yaml
write_set:
  - docs/pep/**
  - docs/architecture/drafts/QiVision_PEP_文档迁移执行方案_v0.1.md
  - docs/work-items/WI-PEP-DOC-CLOSURE-001.md
  - docs/work-items/WI-PEP-MOTHER-PRODUCT-V1-001.md
read_only:
  - docs/**
  - contracts/**
  - decisions/**
protected:
  - contracts/**
  - decisions/**
  - docs/architecture/*.md
  - docs/architecture/decisions/**
  - docs/architecture/templates/**
  - docs/architecture/reviews/**
  - docs/architecture/drafts/QiVision_现有设计文档整合盘点.md
  - docs/gates/**
  - docs/modules/**
  - AGENTS.md
  - README.md
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - Directory.Build.props
  - global.json
  - cmake/**
  - ci/**
  - tools/**
  - tests/**
```

`contracts/**`、`decisions/**`、现行架构主干、根构建和产品代码均为只读。本工作项不能批准 PEP 候选，也不能改变现有权威顺序。

## 6. 验收场景

1. Product Definition 的列举、打开、条件保存没有 Repository Owner；
2. `distribution_id` 未绑定实际产物，真实重建可能发生身份碰撞；
3. 失败/取消派生的 Build Record 缺不可变终态；
4. Conformance 的 NOT_APPLICABLE、SKIPPED、required 与 Waiver 未分开；
5. Workbench/Forge 的 UI 线程、长任务、取消、子进程和仓库并发责任未定义；
6. “11 模块均可同时独立交给 AI”忽略公共模型和依赖顺序；
7. 第一阶段 Distribution 没有脱离 PEP 独立启动的可执行验收；
8. PEP Workbench 与未来子产品 Studio 的层级需要显式分开；
9. 十对象表误写为九对象；产品升级、扩展和共享能力晋升缺统一路径。

## 7. 必须运行

- JSON/YAML 示例解析；
- Manifest payload、Build Record outputs 与输出树一致性；
- Markdown 本地链接与围栏；
- 旧身份/终态/AI 并行断言检索；
- `git diff --check` 与治理写集检查。

## 8. 完成证据

- 上述命令的真实输出；
- 本工作项相对 `c21d8c2` 的精确差异；
- 最终候选 commit 与文件 SHA-256；
- Architecture Owner 批准后另建不可变 Decision Record，本卡不预填批准。

## 9. 停止条件

- 修复要求改变已批准 Data/DM/Workflow/Project/Protocol 语义；
- 需要把 Forge 或 PEP 部署进客户现场才能闭环；
- 第一阶段必须开发正式 2D/相机/DNN/3D 子产品才能验收；
- 母产品层级或第一阶段技术取值需要新的 Human Architecture Owner 裁定。

## 10. Done Checklist

- 上述九项在正文、示例和第一阶段验收中有同一语义；
- JSON 示例可解析，Markdown 本地链接存在，Mermaid 围栏成对；
- 不修改任何已批准契约/Decision Record，不执行权威迁移；
- 交付 Architecture Owner 一次性审批；批准后由 Integrator 执行迁移、合并并进入 PEP-0 代码工作项。

## 11. ChatGPT Pro 独立审查闭环

审查输入是 GitHub 私有仓库固定 commit `80d99c78579baebe821c80eb9a330dff78d998c0`，审查对话为 `https://chatgpt.com/c/6a7e01dd-3db4-83ea-a536-8d72baf14805`。首轮 Verdict=`BLOCK`，但明确认可母产品层级、Workbench/Forge/Platform Core/Distribution 关系、部署边界与第一阶段 Mock 纵向闭环，不要求推翻方向。

本轮只关闭其实现阻塞项：

1. P0：新增身份与规范化契约，分离 Definition semantic digest/source revision，拆 Plan Core，Variant 目标中立，Distribution 绑定目标与真实 Payload 摘要，增加真实 Golden；
2. P0：指定 F-PIPELINE 为唯一 Operation Coordinator，统一成功/失败/取消/process_lost 定稿顺序与恢复；
3. P1：统一模块依赖矩阵和 Ports；明确 Resolver 根集合/依赖闭包/tie-break；Plan Blob 进入 Record；文件库跨进程单写者与持久化幂等；第一阶段取消 Waiver、限制单目标；Brand 成为 Template subtype；Workbench 收窄为四个第一阶段工作面；
4. 示例同步：Payload type/size、真实 Plan/Payload/Distribution/Mock 签名摘要、四种 Record Golden、Capability requires 不再误画为冲突。
5. 第二轮有限复审发现成功收口仍有一步顺序窗口：现已固定为 `Seal Candidate → 把 candidate_ref 写入并 FinalizeSucceeded Record → Operation=succeeded`；seal 后定稿前崩溃时隔离 Candidate 并以 `failed/process_lost` 收口，禁止生成假成功。
6. 第三轮有限复审关闭 R2-03/04/05，并把 R2-01/02 收窄为两项：嵌套摘要投影版本与正式发布键绑定。候选现以规范性“外层投影→内层投影”组合版本表唯一固定嵌套摘要版本；正式发布键统一绑定精确 `candidate_id` 并记录 `distribution_id`，同 Distribution 的不同 Candidate 也冲突；示例签名说明同步为只删除 `signature`。
7. 为避免多个 AI 在 PEP-0 自行发明接口，新增 PEP Application Contract 最小候选：只冻结逻辑命令/查询、过程状态、事件、错误、Port、跨存储可恢复提交和 Conformance，不冻结 C# 签名、网络协议或存储产品。PEP-0 单写者先产出机器 Schema/DTO/Golden，之后才解锁 PEP-1 并行。

最终语义输入固定为 commit `9987503473553976175a058e436a2b2b71c9d1d0`，并由两个互不继承答案的 ChatGPT Pro 会话分范围复核：

- 实现核心复审：`https://chatgpt.com/c/6a7e299e-67a8-83ea-886f-4df4903dccbc`，覆盖 Application/Forge/Identity/资产模型；Verdict=`PASS`，`P0=None`、`P1=None`；
- 产品层复审：`https://chatgpt.com/c/6a7e2c95-25b4-83ea-ad63-a47808cb9967`，覆盖总体架构/Workbench/README/迁移/示例边界；Verdict=`PASS`，`P0=None`、`P1=None`。

两份结论共同确认：文档可以提交 Human Architecture Owner 审批；批准后只解锁权威迁移与 **PEP-0 单写者**，不解锁 PEP-1、正式子产品、真实签名、C-PLUGIN 或 Service Payload。Reviewer PASS 不等于 Human Approval。

有限复审只允许检查上述 Finding 是否按根因关闭，以及是否新增 P0/P1；不得因排版、标题或证据封装开启新循环。
