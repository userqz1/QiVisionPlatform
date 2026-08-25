# WI-PEP8-START-CLOSURE-001 — 组件驱动产品组装开工收口

| 项目 | 内容 |
|---|---|
| 状态 | **APPROVED BY DR-PEP-015 · PEP8-S AND PEP8-A AUTHORIZED · IMPLEMENTATION NOT STARTED** |
| Builder | Codex |
| Reviewer | 待指派；第一轮只读 |
| 输入基线 | `49eb8a181437770504de5812b221e3344b4f359c`；PEP-7 外部 Pro Finding 修复闭合对象，尚未因本卡自动合并或推送 |
| 目标 | 记录 PEP-8 产品范围、第三方采用纪律、机器契约候选、波次、Conformance 与快速审查规则；不提交生产代码或包依赖 |
| 风险等级 | F3-Contract：Product Definition 新版本、身份投影、第三方供应链、进程边界和生成产品安全 |
| 决策 | [DR-PEP-015](../../decisions/DR-PEP-015.md) 已批准精确候选 `3e3953a2aa17ee923efb18486eeba47ff8f32834`；只解锁 PEP8-S/A |

## 1. 背景与真实缺口

PEP-7 已证明受控构建、签名、安装、升级/回滚和离线 Reference Product，但当前 Product Definition v0.1 只选择 Platform Release、Capability、Extension、Template、Brand 和 License Feature。它没有产品组件实例、产品级参数、产品 UI 组成或 Schema 驱动的属性编辑。

若直接从现有页面开始写节点画布，会产生四种错误：

1. 把 PEP Product Composition 与子产品 Runtime Workflow 混成一个模型；
2. 在 Workbench 私建参数、端口和冲突语义；
3. 让第三方画布/属性表类型泄漏进 Product Definition；
4. 把工程属性表直接当作客户操作界面。

本卡先关闭这些边界，再允许实现。

## 2. 交付物

1. [PEP 组件驱动产品组装架构](../pep/QiVision_PEP_组件驱动产品组装架构_v0.1.md)；
2. 本 Work Item 的写集、波次、Conformance 和停止条件；
3. [DR-PEP-015](../../decisions/DR-PEP-015.md) 批准记录，逐字转录 Human Architecture Owner 对规范候选的批准；
4. `docs/pep/README.md` 与 `docs/work-items/README.md` 索引更新。

## 3. 写集

```yaml
write_set:
  - docs/pep/QiVision_PEP_组件驱动产品组装架构_v0.1.md
  - docs/pep/README.md
  - docs/work-items/WI-PEP8-START-CLOSURE-001.md
  - docs/work-items/README.md
  - decisions/DR-PEP-015.md
read_only:
  - AGENTS.md
  - decisions/DR-PEP-001.md
  - decisions/DR-PEP-010.md
  - decisions/DR-PEP-013.md
  - decisions/DR-PEP-014.md
  - docs/pep/**
  - docs/architecture/QiVision第三方插件体系设计_v0.1.md
  - docs/architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md
  - docs/work-items/WI-STUDIO-UI-ARCH-001_Studio_UI_Node_Editor_Architecture.md
  - pep-dotnet/contracts/product-definition/v0.1/**
  - pep-dotnet/src/QiVision.Pep.Workbench/**
protected:
  - pep-dotnet/**
  - product-dotnet/**
  - contracts/**
  - decisions/DR-PEP-001.md
  - decisions/DR-PEP-010.md
  - decisions/DR-PEP-013.md
  - decisions/DR-PEP-014.md
  - QiVisionPlatform.sln
  - Directory.Build.props
  - global.json
  - ci/**
```

本卡不授权新增 `PackageReference`、下载依赖、修改生产项目或创建 Product Definition v0.2。后续每个波次必须单独 Work Item。

## 4. 候选决定

1. PEP-8 只组装软件产品组件，不成为第二套 Runtime Workflow Engine；
2. 子产品 Studio 的 Node Parameter Editor 可以复用无 WPF 的 Schema Core，但其节点语义 Owner 保持 Platform Core；
3. Product Parameter Schema 与 Editor Hint 分离，客户 Product UI Composition 与工程属性表分离；
4. Product Definition v0.1 和既有身份 Golden 保持冻结；新能力通过新 Schema/投影版本和显式迁移进入；
5. 第三方库只经 Adapter 承担通用 UI/Schema 机制，不拥有 QiVision 产品语义；
6. 首个纵向验收是零业务 Reference Product，不是 Camera Viewer；
7. PEP-8 完成后才重新评估正式 Camera Viewer 产品代码。

## 5. 波次与单写者

| 波次 | 唯一写者 | 写入范围摘要 | 解锁条件 |
|---|---|---|---|
| PEP8-S | Spike Builder | `spikes/pep8-component-ui/**`；只读生产代码 | DR-PEP-015 批准 |
| PEP8-A | Contract Editor | 新机器 Schema/DTO/Projection/Golden 与 v0.1→新版本迁移 | DR-PEP-015 批准 |
| PEP8-B | Model Builder | Component Catalog/Validator/Resolver/Plan | A 审查通过 |
| PEP8-C | Workbench Builder | Product Composer、Schema Property Editor、Canvas Adapter | A 通过；S 有采用结论 |
| PEP8-D | Run Builder | Development Product Host 和公共观察入口 | B+C 通过 |
| PEP8-E | UI/Materializer Builder | Product UI Composition、封闭 Widget 与 Forge 输出 | D 通过 |
| PEP8-F | Integrator | Reference Product、MSI、离线启动、升级/回滚 Evidence | E 通过 |
| PEP8-G | 只读外部 Reviewer | 精确提交和闭合 Evidence Archive | F 完成 |

未经另行 Human Waiver，每个模块必须 Builder 与 Reviewer 分离；当前 PEP-7 Waiver 不延伸到 PEP-8。

## 6. PEP8-S 第三方 Spike 验收

- 只使用隔离项目，不进入根解决方案和生产依赖图；
- 锁定候选 package/version/source/license/hash/transitive closure；
- 离线 restore/build 可复现；
- Canvas 验证选择、缩放、连线、1000 节点虚拟化、键盘、高 DPI 与主题；
- Schema 验证受控子集、错误位置、未知字段、引用循环和恶意输入；
- 替换第三方实现后 Product Composition 测试向量逐字节不变；
- 结论允许 `ADOPT / REJECT / DEFER`，不得为了证明已有投入而强选。

## 7. PEP8-A 契约验收

1. 六类候选对象有 `additionalProperties:false`、正负向量和规范字节；
2. Product Component 与 Runtime Node Descriptor 不能互相冒充；
3. v0.1 Definition/Projection/Golden 逐字节不变；
4. 新 Product Definition 身份绑定精确 Composition/UI Composition 摘要；
5. 默认值在 Plan 中显式展开，Manifest 版本变化可观察；
6. Secret literal、绝对路径、任意命令、XAML、脚本和反射类型拒绝；
7. Editor Hint 改变不改变产品语义摘要；Schema/参数变化必须改变；
8. 迁移只生成新 Revision，不原地覆盖；未知必需字段失败关闭；
9. Error Registry 只 additive；公共 DTO/Port 单一定义；
10. 同一机器向量由 Domain、Validator 和 Workbench Core 复用，不复制规则。

## 8. PEP8-F 最终验收

- 产品工程师不修改子产品源码即可选择组件、编辑产品参数和配置 Product UI；
- Workbench/CLI 使用同一公共模型，CLI 无需复刻画布但可对同一 Composition 进行 validate/resolve/build；
- 本地运行启动独立产品进程，PEP Workbench 不执行 Runtime 节点；
- Forge 产出的 Plan、Record、Manifest、Distribution 与 Product UI/组件闭包交叉绑定；
- 安装后的 Reference Product 在 PEP/Forge 离线时运行；
- 同输入重放身份稳定，参数/Schema/组件字节变化沿身份链传播；
- 升级不自动改绑旧 Composition，回滚只留下旧完整或新完整；
- Evidence Archive 含固定源码、依赖 SBOM、许可证、构建、UI 行为、安装和启动原始证据。

## 9. 快速审查门

- A、D、F 做完整审查；S/B/C/E 做精确范围和直接消费者审查；
- P0/P1 必须有条款、位置和可复现失败路径；P2 不阻断；
- 第三方依赖、公共 Schema/DTO、身份、进程边界、安全与发布自动升级为完整审查；
- 文档格式、标题、截图数量和个人视觉偏好不得升级为 Finding；
- PEP8-G 只在 F 完成后调用外部 Pro；中间提交不反复外审。

## 10. 停止条件

- 需要修改 C-WORKFLOW、C-PLUGIN、Data、Project/Recipe 或 Platform Protocol；
- PEP Workbench 开始调度 Camera/Algorithm Runtime 节点；
- 需要把第三方 UI 类型写进公共契约；
- 需要允许任意 XAML、程序集、脚本或命令；
- 需要正式 Camera Viewer、商业签名、License 或自动更新；
- 同一根因完成一次修复并经第二次审查仍为 BLOCK；
- 与未合并的 PEP-7 修复发生写集或基线冲突。

## 11. 本轮验证

- UTF-8 strict decode；
- Markdown 本地链接；
- PlantUML 围栏成对；
- 候选/批准措辞扫描；
- `Product Component` / `Runtime Node` / `Operator Widget` 术语冲突扫描；
- write_set/protected 审计；
- Git diff/check 与干净提交；
- 产品构建：`NOT APPLICABLE`（纯候选文档，无生产代码或依赖变化）。

## 12. 完成定义

- [x] PEP 与子产品 Studio/Runtime 的两类组件图边界明确；
- [x] 参数自动控件和 Product UI Composition 分开；
- [x] 第三方依赖候选有可替换/离线/许可证门；
- [x] PEP8-S～G 波次、单写者、Conformance 和停止条件完整；
- [x] Camera Viewer 和长期契约保持锁定；
- [ ] 独立架构语义审查；
- [x] Human Architecture Owner 批准 DR-PEP-015。
