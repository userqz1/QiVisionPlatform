# WI-RDEV-MOD-001 — R-DEVICE Module Candidate

| 项目 | 内容 |
|---|---|
| Work Item | `WI-RDEV-MOD-001` |
| 标题 | 把硬件集成专题落成可独立评审的R-DEVICE模块候选 |
| 状态 | Active |
| Builder | Codex / Module Architecture Builder |
| Reviewer | 待指定，必须独立于Builder |
| 依赖 | WI-HW-ARCH-001候选、模块边界、五项契约预候选 |
| 风险等级 | Contract / Concurrency |

## 1. 目标

在不批准HD-1、不冻结ABI/IDL且不实现产品代码的前提下，为候选`R-DEVICE`建立完整`MODULE.md`，使Human Owner和独立Reviewer能够判定它是否应成为长期独立模块，以及后续Builder能否在不访问厂商SDK和Runtime私有边界的情况下实现。

## 2. 非目标

- 不批准R-DEVICE、C-PLUGIN Profile或任何DC/DM条款。
- 不创建C++ target、公共头、IDL、Schema或厂商Adapter。
- 不选择相机、控制卡、PLC、机器人或第三方库。
- 不修改总体架构主干中的已冻结决策。
- 不给性能、恢复次数或队列容量编造硬件无关数值。

## 3. 输入与权威依据

| 输入 | 版本/条款 | 用途 |
|---|---|---|
| 总体架构 | v0.4六层/产品/进程边界 | 限制R-DEVICE不得成为新产品层 |
| 硬件集成层架构 | v0.1 HD-1~HD-6候选 | 模块责任与未决归属 |
| Device/I/O Profile | v0.1 HW条款/HW-CF/HW-OD | 设备公共语义和Conformance |
| 模块边界 | v0.1模块判据/依赖规则 | MODULE结构与禁止依赖 |
| C-DATA/DM/Workflow/Project/Protocol | 当前未批准候选 | 只引用上游语义，不重定义 |

发生冲突时记录Finding，不自行改写长期契约。

## 4. 写入范围

```yaml
write_set:
  - docs/modules/R-DEVICE/**
  - docs/work-items/WI-RDEV-MOD-001_RDevice_Module_Candidate.md
  - docs/work-items/README.md
  - docs/architecture/QiVision_模块边界与依赖规则_v0.1.md
  - docs/architecture/README.md
  - docs/architecture/AGENTS.md
read_only:
  - docs/architecture/**
  - docs/modules/**
  - docs/work-items/WI-HW-ARCH-001_Hardware_Integration_Candidate.md
protected:
  - docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md
  - docs/architecture/QiVision_Data_Contract_Specification_v0.1.md
  - docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md
  - contracts/**
  - runtime-cpp/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
```

## 5. 实现约束

- MODULE必须明确标记Proposed并绑定HD-1/HW-OD-01，不得写成已批准。
- 公共边界只定义端口角色和权威归属，不复制或发明ABI字段。
- R-DEVICE不得链接厂商SDK，不得吸收R-PLUGIN、R-WORKFLOW、R-BUFFER或Project Store职责。
- 设备状态跨Run；旧session epoch、回调、Buffer与ExternalEffect恢复必须可判定。
- Conformance必须先覆盖Replay、Mock I/O和Fault Provider，再允许真实Adapter定义事实。
- Studio/DeviceCtl只通过Platform Protocol消费同一Runtime事实。

## 6. 验收场景

1. MODULE完整回答目的、非目标、端口、依赖、生命周期、线程/所有权、错误、资源、测试、兼容和未决问题。
2. R-DEVICE与R-PLUGIN/R-ADAPTER/R-WORKFLOW/R-BUFFER/R-PROTOCOL的每条责任只有一个Owner。
3. 断线重连后旧epoch请求、回调和Buffer不能进入新Session。
4. 配置partial/unknown、队列满、Provider崩溃/挂起和关闭竞态都有明确测试入口。
5. ExternalEffect发送后确认丢失能够表达unknown且不盲重发；Actuation关键路径不等磁盘。
6. Replay、Mock I/O和Fault Provider可以在不访问Runtime私有头的前提下验证Profile。
7. 模块索引将R-DEVICE标记为Proposed，没有把候选提升为批准事实。
8. 未修改任何受保护契约、产品实现或根构建文件。

## 7. 必须运行

```text
Markdown UTF-8/local-link/fence validation: REQUIRED
Module required-section coverage: REQUIRED
Dependency-owner and forbidden-dependency terminology scan: REQUIRED
HW-CF/RDEV open-item traceability review: REQUIRED
Governance write-set/protected-path check: REQUIRED
Independent L3 Reviewer: REQUIRED before merge consideration
Product build: NOT APPLICABLE
```

## 8. 完成证据

- `R-DEVICE/MODULE.md`及章节覆盖报告；
- 模块边界、README和AGENTS候选状态索引；
- 上游条款与Conformance映射；
- 本地链接、围栏、写集和受保护路径报告；
- 独立Review Report。

## 9. 停止条件

- 必须修改五项长期契约才能完成边界；
- 需要把HD-1或任何HW条款写成已批准；
- R-DEVICE与R-PLUGIN/R-WORKFLOW之间无法得到唯一Owner；
- 需要创建公共ABI或依赖具体厂商SDK；
- 同一根因两轮仍未关闭。

## 10. Done Checklist

- [ ] MODULE章节完整、候选状态准确
- [ ] 相邻模块Owner唯一
- [ ] 生命周期/并发/Buffer/ExternalEffect可测试
- [ ] 参考Provider与Conformance路径完整
- [ ] 索引和依赖图同步
- [ ] Evidence Pack完整
- [ ] 独立Reviewer PASS

