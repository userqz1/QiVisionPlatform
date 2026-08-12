# WI-D8A-SCOPE-001 · D8-A Transport 范围一致性修复

| 字段 | 值 |
|---|---|
| Work Item | `WI-D8A-SCOPE-001` |
| 风险等级 | L3 · 架构批准范围 |
| Builder | Codex root |
| Reviewer | 原 D8-A 独立 Reviewer 做范围有限复核 |
| 基线 | `main@70700dd` |
| 状态 | Active |
| 产品实现授权 | 无；不批准D8-A/D8-B，不授权3D产品实现 |

## 1. 目标

消除总体架构、3D专题、模块边界和D8-A批准清单对`Viewer3D.Transport`责任归属的不一致：把Transport的独立责任边界纳入D8-A，同时明确排除所有具体传输技术和物理部署选择；并关闭`RV-D8A-001/RV-002`指出的控制接口与`RenderSnapshotDescriptor`混称问题。

## 2. 非目标

- 不选择GPU API、渲染库、WPF宿主形态或独立进程。
- 不选择共享内存、网络、序列化、压缩、零拷贝或GPU共享资源。
- 不修改D8-B指标和测试矩阵。
- 不创建或签署Decision Record，不冒充Human Approval。

## 3. 权威依据

- 总体架构D8-A已经包含“独立Transport”；
- 模块边界把V3D-TRANSPORT定义为宿主中立模块；
- 3D专题§5.3已定义Transport职责，但§1.1与§15遗漏该批准索引；
- RV-D8A-001/RV-001要求范围单一且可逐项批准。
- RV-D8A-001/RV-002要求区分Host/Core控制接口与Transport内部`RenderSnapshotDescriptor`，避免把两类边界混为一个批准对象。

## 4. 写集

```yaml
write_set:
  - docs/architecture/QiVision_3D_Viewer架构与验证方案_v0.1.md
  - docs/architecture/QiVision_Gate_A_实施准备与任务依赖_v0.1.md
  - docs/architecture/AGENTS.md
  - docs/architecture/README.md
  - docs/work-items/WI-D8A-001_Independent_Review.md
  - docs/work-items/WI-D8A-SCOPE-001_Transport_Scope_Consistency.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-D8A-SCOPE-001/**
read_only:
  - docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md
  - docs/architecture/QiVision_模块边界与依赖规则_v0.1.md
protected:
  - contracts/**
  - runtime-cpp/**
  - studio-dotnet/**
  - viewer-native/**
  - CMakeLists.txt
  - CMakePresets.json
  - tools/governance/**
```

该写集只授权本次范围一致性修复；不能借此改变总体架构、模块归属或D8-B结论。

## 5. 实现约束

- 只修改批准范围的表达与直接计数，不改变Host/Core/Transport现有模块归属。
- Transport的“独立”表示职责与可替换边界，不预设必须是独立进程或独立发布物。
- 所有具体技术名只能出现在明确排除项，不能被写成推荐或默认实现。
- 原Review Report和Decision Record草稿保持历史，不原地伪造已经复核；更新由原Reviewer产生新证据。

## 6. 验收

1. D8-A形成6项正向责任边界+1项明确排除，共7项。
2. Transport只作为独立、宿主中立、可替换的数据面边界被纳入，不冻结实现。
3. Host/Core控制接口只表达小命令与小事件；大数据经Transport/Render Snapshot路径到达Core，不进入WPF托管对象图。
4. 总体架构、3D专题、模块边界、Gate计数和评审Work Item不再冲突。
5. Gate索引从36更新为37，DC/DM计数保持14/16不变。
6. 原六项Review/DR必须更新源哈希并只对Transport范围与术语分离做有限复核，不重审D8-B。
7. 没有Human Approval、技术选型或产品代码改动。

## 7. 必须验证

```text
UTF-8/fence/local-link validation: REQUIRED
D8-A 7-item/count consistency scan: REQUIRED
Forbidden transport-implementation decision scan: REQUIRED
Governance write-set/protected-path validation: REQUIRED
Independent limited scope review: REQUIRED before approval
Product build: NOT APPLICABLE
```

## 8. Evidence Pack

- 变更前后范围矩阵；
- 3D专题源SHA-256；
- 7项索引与37总数机械报告；
- 治理报告；
- 独立有限复核报告。

## 9. 停止条件

- 修复需要选择Transport技术、宿主或GPU后端；
- 总体架构或模块归属需要变化；
- 独立Reviewer认为Transport责任本身不应属于D8-A；
- 同一BLOCK根因连续两轮未关闭。

## 10. Done

- [ ] 7项D8-A索引与37总数一致
- [ ] 具体Transport机制仍明确排除
- [ ] 源哈希和有限复核可重新生成
- [ ] 无批准事实或产品实现
