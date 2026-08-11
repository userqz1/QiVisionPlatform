# WI-HW-ARCH-001 — Hardware Integration Architecture Candidate

| 项目 | 内容 |
|---|---|
| Work Item | `WI-HW-ARCH-001` |
| 标题 | 补齐通用设备与工业I/O集成边界及Profile最小候选 |
| 状态 | Review |
| Builder | Codex / Architecture Builder |
| Reviewer | 待指定，必须独立于Builder |
| 依赖 | 总体架构、Data/DM候选、第三方插件体系与模块边界 |
| 风险等级 | Contract |

## 1. 目标

在不绑定客户或厂商的前提下，定义设备长期生命周期、Capability组合、Session/重连代次、参数、采集Buffer、触发/同步、工业I/O外部效果、诊断和部署边界，并形成C-PLUGIN下的Profile最小评审靶子。

## 2. 非目标

- 不冻结Plugin ABI/IDL或创建第六项长期契约。
- 不实现R-DEVICE或任一厂商Adapter。
- 不选择首个相机、PLC、运动卡或厂商SDK。
- 不承诺安全、硬实时、伺服或轨迹插补。
- 不批准HD/HW条款。

## 3. 输入与权威依据

| 输入 | 用途 |
|---|---|
| 总体架构v0.4 | 六层结构、产品边界和阶段C参考应用 |
| 第三方插件体系 | 插件类型、隔离、生命周期、外部效果 |
| Data Contract与DM候选 | 数据、Buffer、时间、ExternalEffect、RunRecord |
| 模块边界 | R-PLUGIN/R-ADAPTER/R-WORKFLOW/DeviceCtl现有责任 |

## 4. 写入范围

```yaml
write_set:
  - docs/architecture/QiVision_硬件集成层架构_v0.1.md
  - docs/architecture/QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md
  - docs/architecture/README.md
  - docs/architecture/QiVision第三方插件体系设计_v0.1.md
  - docs/work-items/WI-HW-ARCH-001_Hardware_Integration_Candidate.md
  - docs/work-items/README.md
read_only:
  - docs/architecture/**
protected:
  - contracts/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - runtime-cpp/**
```

## 5. 实现约束

- Profile只引用上游语义，不重复定义DC/DM/Workflow/Project/Protocol。
- 设备能力不足由Adapter转换/降级/不支持，不改变平台契约。
- 明确设备跨Run长期生命周期由谁拥有，不能落入节点私有对象。
- Actuation确认必须与ExternalEffect一致，不能以传输成功冒充物理成功。
- R-DEVICE作为待评审候选，不提前修改模块主干或仓库目录。

## 6. 验收场景

1. 相机、采集卡、IO、触发、光源、运动、PLC和机器人均可由Capability组合表达。
2. Session重连后旧epoch数据/回调/请求不可进入新连接。
3. 参数部分失败、队列满、设备掉电和动作确认丢失都有显式语义。
4. Studio/Linux DeviceCtl无需加载厂商SDK即可读取同一Runtime诊断事实。
5. Profile不定义ABI且明确未批准和上游依赖。

## 7. 必须运行

```text
Clause ID uniqueness: REQUIRED
Conformance/open-item counts: REQUIRED
Markdown link/fence validation: REQUIRED
Cross-document terminology review: REQUIRED
Independent Reviewer: REQUIRED before approval
Product build: NOT APPLICABLE
```

## 8. 完成证据

- 架构候选与Profile候选；
- HW条款唯一性统计；
- 20项Conformance和6项开放项覆盖；
- 本地链接/围栏检查；
- 独立Review Report与待决Finding。

## 9. 停止条件

- 需要更改已批准契约；
- 需要以具体厂商或客户定义公共语义；
- 无法确认唯一权威归属；
- 需要直接创建公共ABI或实现模块；
- 同一根因两轮仍未关闭。

## 10. Done Checklist

- [x] 硬件集成层架构候选
- [x] Device/I/O Profile最小候选
- [x] HW条款与Conformance机械核验
- [ ] 跨文档独立审查
- [ ] Human Contract Owner逐项决定

