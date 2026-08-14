# WI-PEP-MOTHER-PRODUCT-V1-001 — QiVision PEP 母产品最终文档候选

| 项目 | 内容 |
|---|---|
| Work Item | `WI-PEP-MOTHER-PRODUCT-V1-001` |
| 标题 | 一次性建立以 QiVision PEP 为母产品的最终文档候选；文档阶段收口，进入实际生产实现 |
| 状态 | **COMPLETED**；语义审查 PASS，已由 [DR-PEP-001](../../decisions/DR-PEP-001.md) 批准并执行权威迁移 |
| Builder | Claude（本卡） |
| Reviewer | Codex（独立） |
| 基线 | `main@097c53b`（统一基线） |
| 输入资料 | `claude/docs-product-platform-001@fd9dbb6` 三份产品平台候选（冻结，只读，不合并）；main 上总体架构/实现架构/模块索引/批准契约/README/全部 Decision Record（只读） |
| 风险等级 | L2（母产品定位与文档权威迁移） |

## 1. 目标

按最终裁定者指令确立唯一产品关系（PEP 母产品 / Workbench 图形界面 / Forge Engine 生成核心 / 五类受管资产 / Distribution 输出 / 四条未来子产品线 / OEM 派生维度 / 第一阶段最小纵向闭环含最小 Workbench），形成完整候选文档集与一条 Mock 示例闭环，并给出文档迁移执行方案。

## 2. 非目标

- 本轮不修改旧权威文档、契约、Decision Record、Gate、MODULE、根 AGENTS 和代码；
- 不开发 2D/相机/DNN/3D 正式子产品（Mock 仅为测试夹具）；
- 不把 Platform Core 写成母产品，不把 Forge 写成独立母产品，不把 PEP 写成无界面 CI 脚本集合；
- 不让 UI/CLI/SDK 维护三套模型；不发明已批准状态；不追究纯格式细节；不以文档数量掩盖模块与接口缺失；
- 不执行任何删除/迁移动作（迁移方案只列动作清单）。

## 3. 输入与权威依据

裁定者指令全文（唯一产品关系十条 + 五个文档的强制内容清单）；`AGENTS.md`；main 文档集；`fd9dbb6` 输入资料。外部结构参考（软件产品线：核心资产+产品定义+生产计划→产品；交互式产品开发平台+可部署应用生成）仅作结构参考，不照抄任何厂商内部实现。

## 4. 写入范围

```yaml
write_set:
  - docs/pep/README.md
  - docs/pep/QiVision_PEP_总体架构_v1.0_Candidate.md
  - docs/pep/QiVision_PEP_产品功能与Workbench设计_v0.1.md
  - docs/pep/QiVision_Forge_引擎模块与接口_v0.1.md
  - docs/pep/QiVision_PEP_资产模型与产品派生_v0.1.md
  - docs/pep/examples/README.md
  - docs/pep/examples/product-definition.example.yaml
  - docs/pep/examples/capability-catalog.example.yaml
  - docs/pep/examples/product-extension.example.yaml
  - docs/pep/examples/resolved-product-plan.example.json
  - docs/pep/examples/distribution-manifest.example.json
  - docs/pep/examples/build-record.example.json
  - docs/pep/examples/expected-distribution-tree.md
  - docs/architecture/drafts/QiVision_PEP_文档迁移执行方案_v0.1.md
  - docs/work-items/WI-PEP-MOTHER-PRODUCT-V1-001.md
read_only:
  - docs/**
  - contracts/**
  - decisions/**
  - spikes/**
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

（protected 逐类覆盖 `docs/architecture/` 下全部既有文件——顶层 `*.md`、`decisions/`、`templates/`、`reviews/` 与既有草案盘点文件；唯一放行的是裁定者指令指定路径的新增文件 `docs/architecture/drafts/QiVision_PEP_文档迁移执行方案_v0.1.md`。治理工具通配不支持排除语法，故以枚举实现"保护全部既有、放行一份受命新增"。）

## 5. 实现约束

- 术语以 PEP 总体架构 §1 命名表为规范（沿用裁定：PEP / PEP Workbench / Forge Engine / 五类资产 / Distribution）；
- 所有"已实现/已批准"表述必须有 main 上的文件依据，否则标注候选/规划/Mock；
- 示例七文件互相引用一致，每份头部声明"非正式 Schema、非商业子产品、Mock 测试夹具"；
- 与 `fd9dbb6` 输入的语义冲突（如 Workbench 时机）必须显式登记为"本候选取代"而非静默矛盾。

## 6. 验收场景

1. 五份正文覆盖裁定者各自的强制内容清单，无缺项。
2. 唯一产品关系十条在文档集内一致且无第二种表述。
3. Mock 示例形成 Definition→Catalog→Extension→Plan→Manifest→Record→输出树 的一致闭环，交叉引用可核对。
4. 迁移方案对 main 每份相关文档给出处置动作，本轮零执行。
5. 相对 main 的差异恰为本卡写集 15 个新增文件，零修改既有文件。
6. 六条资产边界澄清（Definition≠Project/Recipe、DNN 不扩张 C-PROJECT、Platform Protocol 非 Forge 总线、C-PLUGIN 不管理全部载荷、Standalone Service 需独立 Profile、共享先验证后晋升）逐条落实。

## 7. 必须运行

```text
Write-set audit (exactly 15 added files, 0 modified): REQUIRED
Markdown fence/link integrity: REQUIRED
Example cross-reference consistency check (ids/hashes/versions): REQUIRED
Term-consistency sweep (PEP/Workbench/Forge Engine, no second naming): REQUIRED
Governance scope check: REQUIRED
Product build: NOT APPLICABLE (documentation-only)
Codex architecture semantic review: REQUIRED before merge/migration
```

## 8. 完成证据

15 个新增文件；示例一致性核对输出；治理输出；最终报告（母产品定义/功能清单/模块清单/页面清单/第一阶段代码范围/Mock 输入输出/迁移清单/待人类决定项/commit+diff）。

## 9. 停止条件

- 需要修改任何受保护文件才能表达候选；
- 与已批准契约语义冲突且无法以"候选+开放项"表达；
- 裁定十条之间出现无法调和的矛盾。

## 10. Done Checklist

- [x] 五份正文 + 示例闭环 + 迁移方案 + 本卡
- [x] 唯一产品关系十条落实
- [x] 六条资产边界澄清落实
- [x] 相对 main 零修改既有文件
- [ ] Codex 架构语义审核
