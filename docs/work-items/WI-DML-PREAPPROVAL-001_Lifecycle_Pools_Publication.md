# WI-DML-PREAPPROVAL-001 · DM-L 生命周期、资源池与观察端口批准前修订

| 字段 | 值 |
|---|---|
| Work Item | `WI-DML-PREAPPROVAL-001` |
| 风险等级 | L3 · 生命周期 / 跨进程内存 / Workflow公共面 |
| Builder | Codex root |
| 状态 | Completed · 候选已由DR-DM-L-001批准 |
| 基线 | `main@a1f32bb` |

## 1. 目标

在Human Architecture Owner审批DM-1～DM-5、DM-14、DM-16前，关闭四处会导致实现分叉或内存安全误读的语义：区分Payload Seal与DataObject Publish；禁止把仍可能被远端映射的会话区域称为可复用；给共享Allocator增加Production容量举证责任；禁止DataPublicationPort在调度线程内联执行订阅者工作。

## 2. 非目标

- 不批准任何DM项，不代填Human Approval；
- 不批准DM-6的`delivery_profile`取值域；
- 不冻结Buffer ABI、状态枚举编码、线程实现、队列容量、超时数值或共享内存布局；
- 不修改DM-E、DM-S推荐值；
- 不授权A-2xx生产实现。

## 3. 输入

- [Data Contract v1.0](../architecture/QiVision_Data_Contract_Specification_v1.0.md)；
- [数据模型与数据管理架构候选](../architecture/QiVision_数据模型与数据管理架构_v0.1.md)；
- [Workflow Contract最小预候选](../architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md)；
- [R-BUFFER模块候选](../modules/R-BUFFER/MODULE.md)。

## 4. 写集

```yaml
write_set:
  - docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md
  - docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_模块边界与依赖规则_v0.1.md
  - docs/work-items/WI-DML-PREAPPROVAL-001_Lifecycle_Pools_Publication.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-DML-PREAPPROVAL-001/**
read_only:
  - docs/architecture/QiVision_Data_Contract_Specification_v1.0.md
  - docs/modules/R-BUFFER/MODULE.md
protected:
  - contracts/**
  - runtime-cpp/**
  - studio-dotnet/**
  - viewer-native/**
  - CMakeLists.txt
```

## 5. 修订约束与候选范围

1. 物理Payload Seal与逻辑DataObject Publish必须是两个可判定冻结点；Seal后未发布必须有显式放弃、归因与安全回收路径；
2. 只有确认进程终止且映射关闭后才可复用同一物理区域；废弃会话区只能换新region/epoch恢复服务；
3. 共享Allocator若不能证明Production保留容量不被碎片、缓存、隐藏reserve或quarantine侵蚀，必须采用物理分区、Production预分配或独立Export区域；
4. 调度线程上的发布动作必须有界、非阻塞，不得内联调用订阅者任意工作；
5. DM-16批准端口存在与职责边界，不提前批准DM-6的Profile分类。

### 5.1 候选审批范围

| 决策 | 候选批准值 | 本批明确不批准 |
|---|---|---|
| DM-1 | Payload Seal冻结载荷；DataObject Publish冻结完整逻辑对象；AbandonedBeforePublish不构成输出并在归因后安全回收 | Buffer ABI、Copy-on-write实现 |
| DM-2 | data_id、buffer_handle、artifact_id、content_hash严格分离 | ArtifactIdentityDescriptor规范编码（留给DM-8） |
| DM-3 | 受控引用沿有界Workflow Edge传递；不经全局DataManager/数据库 | 队列实现和容量数值 |
| DM-4 | Lease/View有限作用域；仅在安全证明后复用；超时先隔离 | 状态枚举编码、超时数值、共享内存协议 |
| DM-5 | 四类逻辑资源预算/队列/指标隔离；共享Allocator承担Production容量举证责任 | 强制四个物理Allocator、具体守恒字段 |
| DM-14 | Preview非阻塞、独立池、latest-wins；压缩/IPC不持有Production Lease | LOD算法、帧率、编码和Transport |
| DM-16 | C-WORKFLOW拥有窄DataPublicationPort；调度发布有界非阻塞且不内联订阅者 | DM-6 Profile取值、IDL/ABI和线程实现 |

## 6. 验收

1. DM-1明确两类冻结点和AbandonedBeforePublish出口，且与R-BUFFER的SealedBufferOwner边界兼容；
2. DM-4不存在“未确认映射关闭却复用旧区域”的路径，并拒绝仅PID身份；
3. DM-5对共享Allocator给出举证责任和安全退路；
4. DM-16与WF-060、WF-CF-10、模块边界对调度线程限制一致，并登记对DM-6的前向回看；
5. 七项仍保持未批准，等待Human Owner绑定最终commit与SHA-256。

## 7. 必须验证

```text
UTF-8 / local links / Markdown fences: REQUIRED
Unsafe session-region reuse wording absent: REQUIRED
Sealed-before-publish abandonment is explicit and attributed: REQUIRED
DM-16 no-inline-subscriber rule cross-document consistent: REQUIRED
Preapproval snapshot has DM-L approved count zero before Human Approval: REQUIRED
Governance write-set/protected-path check: REQUIRED
Product build: NOT APPLICABLE
```

## 8. Evidence Pack

- 修订前后语义差异；
- R-BUFFER安全边界交叉核对；
- DM-16与WF-060/模块边界一致性扫描；
- 最终候选commit、Data Management文档SHA-256及机械验证结果。

## 9. 停止条件

- 修订暗中批准DM-6或冻结IDL/ABI/线程实现；
- 同一物理区域在远端映射仍可能存在时被描述为reclaimed/reused；
- 逻辑池隔离被误写为必须使用四个物理Allocator；
- Workflow候选或模块边界获得超出一致性同步的语义变化。

## 10. Done Checklist

- [x] 四项批准前修订完成；
- [x] 直接关联文档语义一致；
- [x] 必须验证取得真实结果；
- [x] 候选commit与三份SHA-256已冻结；
- [x] Human Owner已通过[DR-DM-L-001](../architecture/decisions/DR-DM-L-001.md)逐项批准。
