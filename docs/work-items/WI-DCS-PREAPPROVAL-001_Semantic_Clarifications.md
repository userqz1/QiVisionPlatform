# WI-DCS-PREAPPROVAL-001 · DC-S 审批前语义澄清

| 字段 | 值 |
|---|---|
| Work Item | `WI-DCS-PREAPPROVAL-001` |
| 风险等级 | L3 · 长期 Data Contract 候选正文 |
| Builder | Codex root |
| Reviewer | Human Contract Owner 审批前核对；正式批准另建 Decision Record |
| 基线 | `main@ca46f6f` |
| 状态 | Candidate frozen at `2f1fe55`；Human approval published by `WI-DCS-APPROVAL-001` |
| 产品实现授权 | 无；DC-1～DC-14仍为候选 |

## 1. 目标

在 DC-S 人类签署前关闭四类可产生双重实现的歧义：物理长度与像素坐标的范围冲突、相机/非中心投影模型原点未定义、organized 点云无效占位不完整、四元数合法性与 DC-14 容差依赖未声明。

## 2. 非目标

- 不改变 DC-S 十项推荐方向；
- 不批准 DC-S 或 DC-T；
- 不冻结 C ABI、内存布局、序列化或插件接口；
- 不为远心、正交或非中心模型虚构投影中心；
- 不自行选择四元数归一化容差。

## 3. 契约快照与依据

- Data Contract：`QiVision_Data_Contract_Specification_v0.1.md`，DC-1～DC-14 全部未批准；
- DC-S 范围：DC-1～8、DC-11～12；
- DC-12 的数值容差机制前向依赖 DC-14；本修订只登记依赖，不提前批准 DC-14。

## 4. 写集

```yaml
write_set:
  - docs/architecture/QiVision_Data_Contract_Specification_v0.1.md
  - docs/work-items/WI-DCS-PREAPPROVAL-001_Semantic_Clarifications.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-DCS-PREAPPROVAL-001/**
read_only:
  - docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md
  - docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md
  - docs/architecture/AGENTS.md
protected:
  - docs/architecture/decisions/**
  - contracts/**
  - runtime-cpp/**
  - studio-dotnet/**
  - viewer-native/**
  - CMakeLists.txt
```

## 5. 实现约束

- DC-1 只拥有物理长度单位，像素与角度分别交叉引用 DC-3、DC-2；
- 中心投影相机固定光心原点，非中心模型显式定义模型原点/参考平面，不以 metadata 代替；
- organized 点云写入规则严格、读取规则保守，辅助属性不得复活无效位置；
- 四元数非法输入可确定拒绝，数值容差不得绕过 DC-14；
- 修改后全部清单仍为未批准状态。

## 6. 验收

1. DC-1 不再声称像素坐标使用 mm；
2. 中心与非中心投影模型都有唯一、版本化的原点解释；
3. organized 点云的写入、读取和辅助属性规则均可判定；
4. DC-12 明确非有限/零范数输入，并登记 DC-14 前向依赖；
5. Conformance 表分别覆盖三项新增语义；
6. DC-1～DC-14 仍未被标记为批准。

## 7. 必须验证

```text
UTF-8 / local links / Markdown fences: REQUIRED
DC decision count and unapproved-state scan: REQUIRED
Ambiguous old wording scan: REQUIRED
Governance write-set/protected-path check: REQUIRED
Product build: NOT APPLICABLE
```

## 8. Evidence Pack

- 规范差异与条款位置；
- 14项决策计数与未批准状态；
- 旧冲突措辞零残留报告；
- UTF-8、链接、围栏、治理与 Git diff 结果；
- 最终候选 commit、SHA-256 与行数。

## 9. 停止条件

- 修订需要改变十项推荐方向；
- 非中心模型无法在现有 Projection/Calibration 语义中表达；
- 必须提前批准 DC-14 才能表达 DC-12；
- 修改波及 ABI、协议或其他长期契约正文；
- 同一根因连续两轮不能关闭。

## 10. Done Checklist

- [x] 三处正文澄清与两条实施约束落地；
- [x] Conformance 与 §7 清单同步；
- [x] 候选冻结时所有决策保持未批准；
- [x] 必须验证取得真实结果；
- [x] 最终 commit 与 SHA-256 已供 Human Owner 签署。
