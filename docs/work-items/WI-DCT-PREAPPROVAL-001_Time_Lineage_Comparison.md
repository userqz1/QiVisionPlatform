# WI-DCT-PREAPPROVAL-001 · DC-T 审批前语义闭合

| 字段 | 值 |
|---|---|
| Work Item | `WI-DCT-PREAPPROVAL-001` |
| 风险等级 | L3 · 长期 Data Contract 候选正文 |
| Builder | Codex root |
| Reviewer | Human Contract Owner 审批前核对；正式批准另建 Decision Record |
| 基线 | `main@75f2437` |
| 状态 | Candidate frozen at `6567e0d`；Human approval published by `WI-DCT-APPROVAL-001` |
| 产品实现授权 | 无；完整Data Contract Gate仍关闭 |

## 1. 目标

在 DC-T 签署前关闭四类可产生双重实现的空档：跨时钟域映射不可追溯、时间来源质量与事件含义混用、流重启后序号语义不确定、ComparisonProfile 可事后调参或以 `not_comparable` 冒充通过。

## 2. 非目标

- 不改变 DC-9、DC-10、DC-13、DC-14 的推荐方向；
- 不批准 DC-T，不发布完整Data Contract v1.0；
- 不冻结时钟同步算法、PTP实现、协议编码或具体Profile文件格式；
- 不为滚动快门/线扫设备虚构单一全帧曝光时刻；
- 不创建平台全局浮点容差。

## 3. 契约快照与依赖

- DC-S已由`DR-DC-S-001`批准；
- DC-T范围为DC-9、DC-10、DC-13、DC-14；
- Workflow、Protocol、Project/Recipe和数据管理候选已登记对这些条款的依赖，但字段机器编码仍由下游规格定义。

## 4. 写集

```yaml
write_set:
  - docs/architecture/QiVision_Data_Contract_Specification_v0.1.md
  - docs/work-items/WI-DCT-PREAPPROVAL-001_Time_Lineage_Comparison.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-DCT-PREAPPROVAL-001/**
read_only:
  - docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md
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

- 跨时钟域推导必须引用不可变、版本化的映射事实；
- `time_quality`回答“怎么得到”，`event_time_semantics`回答“代表什么”，两者不得互相替代；
- 非同时曝光数据必须诚实表达已知采集区间；只有声称逐行/逐线时间定位时才必须引用可恢复的时间模型；
- `stream_id`表示一次流实例，任何序号可能重置或连续性不可证明的边界都生成新流；
- ComparisonProfile在执行/验收前绑定不可变内容哈希，`not_comparable`不得算PASS；
- 四元数输入验证与数值等价比较使用同一Profile机制，但必须由`profile_usage`区分用途。

## 6. 验收

1. DataHeader可区分事件含义、时间质量、跨域映射与非均匀采集模型；
2. Runtime/插件/设备重启及重连后的stream/sequence行为唯一；
3. Profile无法在观察结果后静默调宽容差；
4. `not_comparable`只能产生无数值结论，不能贡献PASS；
5. DC-12四元数合法性依赖在DC-14中有可执行字段；
6. DC-T四项仍保持未批准。

## 7. 必须验证

```text
UTF-8 / local links / Markdown fences: REQUIRED
DC-S approved=10 and DC-T unapproved=4 scan: REQUIRED
Required DC-T field/rule scan: REQUIRED
Ambiguous old wording scan: REQUIRED
Governance write-set/protected-path check: REQUIRED
Product build: NOT APPLICABLE
```

## 8. Evidence Pack

- 规范差异与字段/规则定位；
- 10项已批准、4项未批准状态报告；
- 时钟映射、事件语义、流实例与Profile防绕规则扫描；
- UTF-8、链接、围栏、治理与Git结果；
- 最终候选commit、SHA-256与行数。

## 9. 停止条件

- 修订要求改变DC-S批准值；
- 需要选择具体PTP、同步、序列化或测试框架；
- Profile仍允许结果产生后修改或`not_comparable`被计为通过；
- 滚动快门/线扫时间只能靠自由metadata表达；
- 同一根因连续两轮不能关闭。

## 10. Done Checklist

- [x] 四项正文闭合与DataHeader同步；
- [x] Conformance与§7清单同步；
- [x] 候选冻结时DC-S/ DC-T批准状态未被误改；
- [x] 必须验证取得真实结果；
- [x] 最终commit与SHA-256已供Human Owner签署。
