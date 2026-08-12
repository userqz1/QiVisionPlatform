# WI-RBASE-MOD-001 — R-BASE Module Candidate

| 项目 | 内容 |
|---|---|
| Work Item | `WI-RBASE-MOD-001` |
| 标题 | 为Runtime稳定叶子建立R-BASE模块详细设计候选 |
| 状态 | 独立Reviewer已PASS；Human未批准；仅候选文档可考虑合入 |
| Builder | Codex / Module Architecture Builder |
| Reviewer | 独立有限复审PASS；不构成Human Approval |
| 依赖 | 模块边界、C-DATA/C-WORKFLOW/C-PROTOCOL预候选、P-002治理器 |
| 风险等级 | Contract / Concurrency |
| 写集授权 | 用户明确要求继续推进模块设计；不授权产品实现、长期架构主干或公共契约修改 |

## 1. 目标

在不冻结ABI/IDL、不选择第三方后端且不实现产品代码的前提下，为既有`R-BASE`建立完整MODULE候选，明确哪些基础机制允许成为所有Runtime模块的稳定依赖，以及如何阻止它演化为无边界`common/utils`。

## 2. 非目标

- 不修改或批准五项长期契约、DC/DM条款和Error Code表。
- 不创建C++实现、CMake依赖、公共头、Schema或生成代码。
- 不选择日志/Metric/Trace/Crash/UUID第三方库。
- 不设计其他Runtime模块内部实现。
- 不把R-BASE内部类型提升为Platform SDK、Plugin SDK或Algorithm C ABI。
- 不编造平台无关性能阈值。

## 3. 输入与权威依据

| 输入 | 用途 |
|---|---|
| 总体架构与模块边界 | R-BASE是稳定叶子、不得依赖业务模块或膨胀为common/utils |
| C-DATA候选DC-9/13/14 | 时钟域、身份/来源和结构/数值等价边界 |
| C-WORKFLOW WF-040～044、WF-091 | 状态、取消、Deadline、重试和结构化错误的上层语义 |
| C-PROTOCOL PP-020～024、PP-300～324、PP-423 | 请求身份、跨机Deadline限制、共享Error Model和事件时间投影 |
| 数据管理DM候选 | 资源池、数据边、ExternalEffect和诊断不是R-BASE职责 |
| MODULE模板 | 生命周期、线程、错误、资源、兼容和完成定义结构 |

来源未批准时只登记依赖和开放项，不把推荐值写成既成事实。

## 4. 写入范围

```yaml
write_set:
  - docs/modules/R-BASE/**
  - docs/work-items/WI-RBASE-MOD-001_RBase_Module_Candidate.md
  - docs/work-items/README.md
read_only:
  - AGENTS.md
  - docs/architecture/**
  - docs/modules/**
  - runtime-cpp/base/**
protected:
  - AGENTS.md
  - docs/architecture/**
  - decisions/**
  - contracts/**
  - runtime-cpp/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - ci/**
  - tools/governance/**
```

## 5. 实现约束

- R-BASE只定义Runtime内部机制，不成为第六项长期契约。
- 每项能力/依赖/内部设施必须提交Admission Record并逐项通过`RB-ADM-01～06`；改名或放入私有实现不豁免。
- Status机械载体不得抢占共享Error Model的规范性Owner。
- Deadline只基于同一Clock Domain单调时钟；UTC不用于等待间隔。
- 取消只表达请求，不冒充终止、释放或副作用回滚。
- Log/Metric/Trace不得成为正式业务事实的唯一存储，也不得同步等待远程/磁盘I/O。
- 不允许线程池、事件总线、文件系统、JSON、网络、Buffer、业务重试或第三方类型进入公共边界。

## 6. 验收场景

1. MODULE完整回答目的、非目标、准入规则、公共边界、Owner、依赖、生命周期、并发、错误、资源、测试、兼容和未决问题。
2. 每个R-BASE候选能力均明确“机制归R-BASE、业务语义归契约/消费模块”。
3. R-BASE没有依赖任何R-*、D-*、Studio、Vendor SDK、Protocol/Serialization或Telemetry后端。
4. UTC回拨、Clock Domain不匹配、时间溢出、Deadline/取消竞争可被确定性测试。
5. 取消回调、Sink关闭和异常边界没有use-after-free、异常穿透或无界等待。
6. Log/Metric/Trace慢、断、异常不改变业务结果，正式业务事实不只存在观察面。
7. StrongId内部类型安全与跨契约Wire编码Owner分离，没有用裸字符串/整数伪造统一ID模型。
8. RB-CF-01～12覆盖运行时语义，RB-ARC-01～08覆盖common/utils渗入负向路径。
9. RBAS-OD-01～06没有被Builder偷批或用实现选择掩盖。
10. 没有修改长期架构、公共契约、产品代码、根构建或治理工具。

## 7. 必须运行

```text
Markdown UTF-8/local-link/fence validation: REQUIRED
MODULE required-section and template-topic coverage: REQUIRED
Admission Record RB-ADM-01..06 schema/required-field validation: REQUIRED
R-BASE public-type/dependency/global/thread/queue negative fixtures RB-ARC-01..08: REQUIRED
Architecture Report inputs/hashes/status and rejected-fingerprint index validation: REQUIRED
RB-CF-01..12 / RB-ARC-01..08 / RBAS-OD-01..06 traceability check: REQUIRED
Governance write-set/protected-path check with non-ASCII fix: REQUIRED
Independent L3 Reviewer: REQUIRED before merge consideration
Product build: NOT APPLICABLE
```

## 8. 完成证据

- `docs/modules/R-BASE/MODULE.md`及章节/模板主题覆盖报告；
- Admission Record、RB-ADM逐项证据、Owner裁决与拒绝/supersedes索引；
- 公共头类型来源、依赖白名单、global/Singleton、线程/队列/后端负向Fixture；
- RB-CF、RB-ARC与RBAS-OD追踪结果；
- UTF-8、链接、围栏、写集、受保护路径与Bootstrap隔离报告；
- 哈希绑定Evidence Manifest；
- 独立Review Report。

## 9. 停止条件

- 必须修改五项契约或Error Model才能完成MODULE边界；
- R-BASE与C-PROTOCOL/C-WORKFLOW对Error/Deadline/取消形成双重权威；
- 某能力只有一个消费者或必须依赖业务模块；
- 需要把未批准推荐值写成公共ABI/IDL；
- 同一根因两轮仍未关闭。

## 10. Done Checklist

- [ ] MODULE章节与模板主题完整
- [ ] RB-ADM准入记录、Owner和拒绝流程可审计
- [ ] 相邻Owner唯一，无第六项契约
- [ ] 时间/取消/Status/诊断故障路径可测试
- [ ] RB-CF、RB-ARC与RBAS-OD追踪完整
- [ ] Evidence Pack完整
- [ ] 独立Reviewer PASS
