# WI-RWORKFLOW-MOD-001 · R-WORKFLOW 模块候选

| 字段 | 值 |
|---|---|
| Work Item | `WI-RWORKFLOW-MOD-001` |
| 风险等级 | L3 · 契约/并发/调度/外部副作用 |
| Builder | Codex root；仅生成候选与 Builder 证据 |
| Reviewer | 待独立 Sol XHigh 一次语义审查；Reviewer PASS 不构成 Human Approval |
| 基线 | `main@70700dd` |
| 状态 | Active；候选设计中 |
| 产品实现授权 | 无；不授权 A-203 或其他 A-2xx |

## 1. 目标

在不修改 C-WORKFLOW/DC/DM、不冻结公共 ABI/IDL 且不创建产品代码的前提下，为 R-WORKFLOW 建立可独立评审的 MODULE 候选，明确 Inspection DAG 调度、Run/Node 生命周期、有界 Edge、多输入、观察端口与外部副作用的责任边界。

## 2. 非目标

- 不设计 Studio 节点画布、Job Orchestration、Project 文件或 Protocol DTO。
- 不发现/加载插件，不调用设备、算法或厂商 SDK。
- 不实现 C++、CMake Target、线程池、队列、持久化、Preview 或 Recording。
- 不批准 DC-1～14、DM-1～16、WF 条款或 RWF-OD-01～10。
- 不为关闭候选文档评审索取 Windows/Linux、性能或30分钟运行证据；这些属于 A-203 实现完成。

## 3. 输入与权威依据

| 输入 | 用途 |
|---|---|
| C-WORKFLOW最小预候选 WF-001～091、WF-CF-01～14 | 执行语义与Conformance靶点 |
| C-DATA候选 DC-9/10/13/14 | 时间、多输入、lineage与等价边界 |
| 数据管理候选 DM-1～6、DM-9/10/14～16 | 引用/Pool/交付/副作用/DataPublication边界 |
| 模块边界与依赖规则 | R-WORKFLOW允许依赖、禁止反向依赖和组合根规则 |
| R-BASE MODULE候选 | Clock/Deadline/Cancellation/Status/诊断机制边界 |
| R-BUFFER MODULE候选 | Lease/View、四类Pool与跨进程安全边界 |

所有来源均按当前候选消费，不得把推荐值描述成 Approved。

## 4. 写集

```yaml
write_set:
  - docs/modules/R-WORKFLOW/**
  - docs/work-items/WI-RWORKFLOW-MOD-001_RWorkflow_Module_Candidate.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-RWORKFLOW-MOD-001/**
read_only:
  - AGENTS.md
  - docs/architecture/**
  - docs/modules/R-BASE/**
  - docs/modules/R-BUFFER/**
protected:
  - AGENTS.md
  - docs/architecture/**
  - docs/contracts/**
  - docs/decisions/**
  - runtime-cpp/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - tools/governance/**
  - ci/**
```

## 5. 必须保持的不变量

- R-WORKFLOW只执行Inspection DAG，不吸收Job循环、Studio编辑或Project持久化。
- R-PLUGIN/R-DEVICE/R-PROTOCOL/Preview/Recording/RunStore只通过注入端口交互，不成为调度器依赖。
- 每条Edge有界；Inspection不静默丢失，Preview慢/断不反压Production。
- 每次Node调用冻结实际输入；不同stream不得按sequence_id直接配对。
- Run与Node终态不可覆盖；取消/超时/迟到完成只有一个线性化结果。
- DataObject发布后不可变；热路径使用受控Lease/View，不保存裸指针或经过数据库。
- 调度临界区不执行插件代码、压缩、IPC、网络或磁盘I/O。
- Actuation默认不等待持久化；unknown不盲目重发；Evidence Gap是独立正式事实。

## 6. 验收

1. MODULE完整覆盖目的、非目标、公共边界、依赖、内部分区、生命周期、并发、所有权、错误、资源、兼容、安全和开放项。
2. 六个逻辑端口均有唯一责任与禁止事项，不冒充已批准接口。
3. Engine Service、Run、Node Execution三个生命周期不混淆，终态不可复活。
4. 有界Edge、Pool预算、Lease责任和Preview/Recording隔离可判定。
5. 多输入、取消、Deadline、重试和External Effect不使用私有默认语义。
6. RWF-CF-01～18覆盖WF-CF-01～14及模块防御场景。
7. RWF-OD-01～10均有推荐候选和决定时点，但未被Builder批准。
8. MODULE候选完成与A-203产品实现完成被明确分开，不要求第三次文档全文复审或实现证据。
9. 实际改动严格位于写集，不修改架构、契约、治理或产品代码。

## 7. 必须验证

```text
Markdown UTF-8/fence/local-link validation: REQUIRED
MODULE required-section and boundary assertion scan: REQUIRED
WF-CF-01..14 -> RWF-CF traceability: REQUIRED
RWF-CF-01..18 and RWF-OD-01..10 uniqueness/count: REQUIRED
Forbidden dependency/term scan: REQUIRED
Governance write-set/protected-path validation: REQUIRED
Evidence Manifest audited-HEAD binding: REQUIRED
Independent L3 semantic review: REQUIRED before merge consideration
Product build/performance/platform evidence: NOT APPLICABLE to candidate design
```

## 8. Evidence Pack

```yaml
artifacts:
  - artifacts/evidence/WI-RWORKFLOW-MOD-001/validate.ps1
  - artifacts/evidence/WI-RWORKFLOW-MOD-001/validation-summary.md
  - artifacts/evidence/WI-RWORKFLOW-MOD-001/evidence-manifest.json
required_fields:
  - builder_commit
  - artifact_sha256
  - required_checks
  - acceptance_mapping
  - independent_review_status
```

机械验证不能替代独立语义 Reviewer；候选 Reviewer 也不需要复跑 A-203 的实现期 Conformance、双平台或性能 Gate。

## 9. 停止条件

- 需要修改 C-WORKFLOW、DC/DM、公共 Error Model、R-BUFFER接口或根构建才能使候选自洽；
- 出现 R-WORKFLOW 直接依赖插件、设备、协议、UI或持久化实现；
- 需要在无证据时写死线程/队列/阈值或传输实现；
- 发现终态可覆盖、活跃Lease被强制复用、外部副作用被猜测或磁盘进入Actuation Deadline；
- 同一 BLOCK 根因连续两轮未关闭。

## 10. Done

- [ ] 写集、UTF-8、链接、围栏、ID计数和依赖扫描通过
- [ ] Evidence Manifest绑定Builder提交
- [ ] 一次独立L3语义审查无未解释P0/P1
- [ ] P2已修复或明确登记为实现期输入
- [ ] 状态保持Proposed，未授权A-203产品实现
