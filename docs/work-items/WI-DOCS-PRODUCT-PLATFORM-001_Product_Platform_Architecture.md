# WI-DOCS-PRODUCT-PLATFORM-001 — 产品平台架构候选与文档整合盘点

| 项目 | 内容 |
|---|---|
| Work Item | `WI-DOCS-PRODUCT-PLATFORM-001` |
| 标题 | 产品平台与产品派生 L2 架构候选 + 现有设计文档整合盘点 |
| 状态 | 二轮有限复审仅 RV-PP-001 仍 BLOCK；封套化修复已提交，待 Codex 复核 `01c7d63..HEAD` 差异（002/003/004 已 CLOSED，不再重审） |
| Builder | Claude（本卡） |
| Reviewer | Codex，架构语义审查；与 Builder 隔离 |
| 依赖 | 总体架构 v0.4、模块边界 v0.1、五项契约现状、已批准 DR；旧目录只读参考 |
| 风险等级 | L2（新增候选文档，零现有文件修改） |

## 1. 目标

1. 形成 L2 子系统架构候选《QiVision_产品平台与产品派生架构_v0.1》：产品平台定位（Domain/Product Engineering、Platform Core / Product Factory / Products 三层、客户依赖边界）、七个派生对象及身份纪律、与七类既有对象的边界、十阶段派生流水线、四种开发方式的单一权威规则、UI 组合与 WPF 隔离、变化管理、四个参考产品、三阶段建设、非目标与失败模式。
2. 形成《现有设计文档整合盘点》草案：对 main 现有设计文档逐份/逐组登记权威职责、重复、过期、Keep/Modify/Merge/Archive/Delete Candidate 建议、目标权威与需保留证据；登记旧目录与 main 的全部冲突。

## 2. 非目标

- 不是完整接口规格、实现设计或 Product Definition 机器 Schema；
- 不删除、移动、重命名任何现有文档；不改任何批准状态；
- 不修改 Data/Workflow/Project/Protocol/Plugin 契约语义；
- 不新增 Gate 或治理流程；不实现代码；
- 不在旧目录形成第二套权威（旧目录只读）。

## 3. 输入与权威依据

| 输入 | 用途 |
|---|---|
| `main@07881cc6dbdecfc35aa72fc786221c284f1cd2f8` | 唯一规范来源与盘点快照 |
| 总体架构 v0.4 §13/§15/§17/§18、模块边界 v0.1、插件体系 §9/§12、README 目标客户原则 | 产品平台架构的既有词汇与边界 |
| DM-2 / P-004 身份纪律、Evidence v2 | 对象身份与追溯设计的既有先例 |
| 旧目录《架构文档体系与设计交付规范_v0.1》§2/§3（未入库草案，只读） | 定位与对象区分的先行思考，吸收并登记冲突 |

## 4. 写入范围

```yaml
write_set:
  - docs/architecture/QiVision_产品平台与产品派生架构_v0.1.md
  - docs/architecture/drafts/QiVision_现有设计文档整合盘点.md
  - docs/work-items/WI-DOCS-PRODUCT-PLATFORM-001_Product_Platform_Architecture.md
read_only:
  - docs/architecture/**
  - docs/gates/**
  - docs/modules/**
  - docs/work-items/**
  - contracts/**
protected:
  - contracts/**
  - docs/architecture/decisions/**
  - docs/gates/preparation/GATE_A_ENTRY_STATUS.md
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - Directory.Build.props
  - global.json
  - cmake/**
  - ci/**
  - AGENTS.md
  - README.md
```

## 5. 实现约束

- 产品平台是组合机制，不是 Runtime 第七层；组合物只是平台安全/授权机制的输入，永远不是旁路；
- 四种开发方式共用同一 Product Definition，图形化配置器只是编辑器；
- WPF 类型不进入 Product Definition 与 Runtime 契约；
- 客户产品只依赖版本化 Platform Release，不依赖在线 Factory；
- 盘点只登记与建议，不执行；旧目录冲突以 main 为事实；
- 不虚构未批准的产品功能；参考产品仅用组合差异表达。

## 6. 验收场景

1. 架构候选覆盖任务书列出的全部十项内容与全部要求制品（上下文图、构建期流程、运行期结构、身份关系表、字段分类示例、契约/模块依赖、L3/L4 清单、开放项）。
2. 七类既有对象（Project/Recipe/Deployment/Plugin/Workflow Node/Template/License Feature）逐项与 Product Definition 区分，且不与已批准契约冲突。
3. C-PLUGIN 空缺被如实登记为依赖风险而非被绕过。
4. 盘点对 main 全部设计文档有逐份或逐组结论，每条建议附目标权威与需保留证据；本轮零执行。
5. 旧目录 17 份顶层文件与 main 的哈希对比结论、两份孤本的处置建议完整登记。
6. 相对 main 的改动恰为 3 个新增文件，无任何现有文件被修改。

## 7. 必须运行

```text
Write-set audit (exactly 3 added files, 0 modified): REQUIRED
Markdown fence/link integrity of the two deliverables: REQUIRED
Old-directory vs main hash comparison (evidence for inventory §8): REQUIRED
Governance scope check: REQUIRED
Review-fix scope audit (RV-PP-001..004 touch only the architecture doc and this
Work Item; inventory byte-identical; no authoritative doc touched): REQUIRED
Product build: NOT APPLICABLE (documentation-only)
Codex limited re-review of the fix diff only: REQUIRED before merge
```

### 审查修复记录

| Finding | 处置 |
|---|---|
| RV-PP-001（一轮） | 新增 Platform Capability / Product Extension Package 两类资产、显式晋升机制；同步 §1/§2/§4/§5/§7/§8/§11 与 OD-PP-08 |
| RV-PP-001（二轮封套化） | Extension Package 定性为**产品域通用包封套**：封套只统一 extension_id/版本、目标兼容约束、内容摘要与完整性、发布者签名、Plan 精确绑定五要素；载荷分 Runtime Plugin（归 C-PLUGIN）/ Studio UI Contribution（归 Studio Contribution API 与扩展加载器，不入 Runtime ABI）/ Template（归 Template Schema，默认无代码执行）三类；Conformance 分封套层与 Payload 专用层；装载/信任裁决按 Payload 收窄；封套兼容归产品平台规范、Payload API 兼容归各 Owner；§13 拆分登记 envelope 规范、Studio UI Contribution API、Template Package 格式，Runtime Plugin Payload 继续依赖 C-PLUGIN |
| RV-PP-004（措辞澄清） | "一次事务"改为**原子可见性语义**：Record 持久化闭合后 Distribution 才公开可见；同库事务/提交屏障/发布指针均可实现，L2 不锁定存储实现 |
| RV-PP-002 | Release 范围声明与精确解析分离；新增 Resolved Product Plan（六项绑定）；`variant_id` 改由规范化 Plan 摘要派生 |
| RV-PP-003 | 新增签名 Distribution Manifest（最小非敏感集 + Record 内部定位符；非 Definition、不依赖 Factory） |
| RV-PP-004 | Build Record 草稿起建 → 签名后定稿 → 与 Distribution 原子发布；发布前对外不可见 |
| 附带 | 删除"定义之外全部是运行期对象"总断言；对象表增加生命周期列 |

## 8. 完成证据

- 两份交付物与本卡（write_set 全集）；
- 盘点 §8 的哈希对比表（命令输出已在会话记录，数值写入文档）；
- 治理检查输出（提交后由 Reviewer 复跑核对）。

## 9. 停止条件

- 需要修改任何现有文档才能完成表述；
- 需要新增 Gate、治理流程或机器 Schema；
- 发现两份交付物之间或与已批准契约的语义冲突无法在候选层表达。

## 10. Done Checklist

- [x] 架构候选十项内容与全部要求制品
- [x] 七对象边界表与身份纪律
- [x] 派生流水线与失败处理
- [x] 四种开发方式单一权威规则
- [x] 非目标与失败模式十条
- [x] 盘点逐份/逐组登记与五热点
- [x] 旧目录冲突登记（哈希对比 + 两孤本）
- [x] 零现有文件修改（相对 main；审查修复仅改本卡与架构文档两份新增文件）
- [x] RV-PP-001～004 修复（对象模型/流水线/开发方式/变化管理/参考产品同步；总断言删除；生命周期列）
- [ ] Codex 有限复审（只审修复差异）
