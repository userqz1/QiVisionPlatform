# WI-RBUFFER-MOD-001 · R-BUFFER模块候选

| 字段 | 值 |
|---|---|
| Work Item | `WI-RBUFFER-MOD-001` |
| 风险等级 | L3 · 并发/内存/跨进程安全 |
| Builder | Codex root；仅生成候选与Builder证据 |
| Reviewer | 独立Sol XHigh三轮有限复审PASS；不构成Human Approval |
| 基线 | `main@2fd49d7` |
| 状态 | 独立Reviewer已PASS；Human未批准；仅候选文档可考虑合入 |
| 产品实现授权 | 无 |

## 1. 目标

在不冻结ABI/IDL、不选择分配器库且不创建产品代码的前提下，为既有`R-BUFFER`建立完整MODULE候选，明确大载荷存储、Lease/View、generation、资源池隔离和跨进程安全回收边界。

## 2. 非目标

- 不修改或批准DC/DM、SDK Interface、Plugin ABI、Platform Protocol。
- 不创建C++、CMake、共享内存实现、性能数字或产品Target。
- 不设计Workflow、Preview、Plugin、Recording或Viewer业务策略。
- 不修改长期架构、AGENTS、Decision Record或治理工具。

## 3. 输入快照

| 输入 | 消费约束 |
|---|---|
| C-DATA §4 | 不可变、有限View、自描述、陈旧检测、Storage Domain明确失败 |
| 数据管理 §4/§6/§18～20 | 四类Pool隔离、跨进程超期不等于死亡、Gate A故障注入 |
| C-WORKFLOW候选 | DataPublication不延长载荷生命，边策略不归Buffer |
| C-PROTOCOL候选 | Viewer/Transport不持Production Lease，Preview/Export会话隔离 |
| 插件与硬件候选 | 隔离插件走Staging；厂商生命周期不足时复制 |
| 模块边界 | R-BUFFER依赖C-DATA/R-BASE，不反向依赖消费者 |

以上均按当前候选消费，不得将待批条款伪装成Approved。

## 4. 写集

```yaml
write_set:
  - docs/modules/R-BUFFER/**
  - docs/work-items/WI-RBUFFER-MOD-001_RBuffer_Module_Candidate.md
read_only:
  - docs/architecture/**
  - docs/contracts/**
  - docs/modules/R-BASE/**
  - docs/modules/R-DEVICE/**
protected:
  - AGENTS.md
  - docs/architecture/**
  - docs/contracts/**
  - docs/decisions/**
  - runtime-cpp/**
  - CMakeLists.txt
  - CMakePresets.json
  - tools/governance/**
  - ci/**
```

写集由Orchestrator在本任务中明确授予；Builder不得扩写中央README或自授架构修改权。

## 5. 必须保持的不变量

- Handle不是访问权，View不能脱离Lease；Owner释放不得撤销已经取得的合法ReadLease。
- Seal后只读；旧generation不得读到新对象。
- generation只在安全回收后推进，不能撤销活读者或静默回绕。
- Production/Preview/Recording/Plugin Export预算与指标隔离；quarantine同时记录故障预算与原属池物理容量损失，互斥容量分类保持守恒。
- 心跳超时先suspect；确认死亡/解绑前不得复用，否则quarantine。
- Viewer与普通隔离插件不跨进程持有Production Lease。
- Descriptor的尺寸/stride/plane/offset计算防溢出越界。
- Required策略、Run终态、LOD、持久化和进程监督不归R-BUFFER。

## 6. 验收条件

1. MODULE包含目的、非目标、边界、依赖、状态机、线程/所有权、错误、性能、构建测试、兼容、安全、Agent写集、完成定义和未决问题。
2. BufferHandle、WriteLease、SealedBufferOwner、ReadLease、BufferView与DataRef/ArtifactRef职责不混淆。
3. 本地与跨进程生命周期分别设计，心跳超时不作为内存安全证明。
4. 四类Pool的用途、预算、满时机械结果与业务Owner明确。
5. Descriptor、共享内存Capability、残留数据、PID复用和Runtime重启风险均有防线。
6. 外部/厂商Buffer默认复制，Import需独立证明。
7. 26项Conformance覆盖正常、并发、容量、崩溃、挂起、跨平台、Owner提前释放、Lease/map线性化、quarantine容量守恒和30分钟稳态。
8. 未写死分配器、对齐、generation宽度、GPU API或虚构性能阈值。
9. 所有未决边界有ID、推荐候选和决定时点，且明确未批准。
10. 实际改动严格位于写集，无产品/契约/架构/治理修改。

## 7. 必需验证命令

```text
Markdown UTF-8/fence/local-link validation: REQUIRED
MODULE section and boundary assertion scan: REQUIRED
BUF-CF-01..26 and RBUF-OD-01..08 traceability: REQUIRED
Protected-path/write-set validation: REQUIRED
Evidence Manifest hash and audited-HEAD binding: REQUIRED
Independent L3 semantic review: REQUIRED
Product build: NOT APPLICABLE (documentation-only work item)
```

## 8. 证据

```yaml
artifacts:
  - artifacts/evidence/WI-RBUFFER-MOD-001/validate.ps1
  - artifacts/evidence/WI-RBUFFER-MOD-001/validation-summary.md
  - artifacts/evidence/WI-RBUFFER-MOD-001/evidence-manifest.json
required_fields:
  - builder_commit
  - artifact_sha256
  - required_checks
  - acceptance_mapping
  - independent_review_status
```

Builder机械检查不得替代独立Reviewer。Reviewer PASS不得转换为Human APPROVED。

## 9. 停止条件

立即停止并升级，如果：

- 需要修改DC/DM/SDK/Plugin/Protocol才能使候选自洽；
- 出现第二套BufferRef/DataRef定义或跨进程安全规则；
- 需要在无证据时选择共享内存/GPU/Allocator实现；
- Reviewer发现generation回收可能在活读者上复用；
- 同一BLOCK理由连续两轮未关闭。

## 10. Done

- [ ] 写集、链接、UTF-8、围栏与条款计数机械通过
- [ ] Evidence Manifest绑定Builder提交
- [ ] 独立L3 Reviewer逐项映射§6～§8
- [ ] 无未解释P0/P1 Finding
- [ ] 仍保持Proposed且未授权A-202产品实现
