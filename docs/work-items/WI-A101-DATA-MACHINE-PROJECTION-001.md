# WI-A101-DATA-MACHINE-PROJECTION-001 · Data机器投影

| 字段 | 值 |
|---|---|
| Work Item | `WI-A101-DATA-MACHINE-PROJECTION-001` |
| 风险等级 | L3 · 公共数据语义/缓冲生命周期 |
| Builder | Codex root；唯一Builder |
| Reviewer | A-101领域最终独立有限复审PASS，`RV-A101-R2-P2-01`已CLOSED；Evidence v2封装仍待原Reviewer有限复审；Builder不是Reviewer |
| 基线 | Evidence v2 `f24d9c747e7b16f187a5ba35598ee2f20419d6f8`；已审A-101来源`8e92e09c8e96929a5fc4dfb0de80fb29e39df8af` |
| 分支 | `codex/wi-a101-v2-envelope-001` |
| 状态 | A-101领域复审已通过；audited subject与Evidence v2封装候选构建中，不等于Human Approval |

## 1. 目标

实现A-101 Data logical types、DataTypeId唯一Registry、BufferView候选机器投影与Conformance，使A-202不再需要自行发明公共数据/缓冲语义。

## 2. 非目标

- 不定义或冻结C/C++ ABI、结构体大小/对齐/字段顺序、指针布局、共享内存句柄、Transport、Plugin ABI、Platform Protocol或Recording Format。
- 不修改已批准Data Contract v1.0、DM条款、Decision Record或长期架构。
- 不实现R-BUFFER产品代码、分配器、引用计数、跨进程回收或Workflow策略。
- 不宣称Human Approval、完整Data ABI v1.0或A-202完成。

## 3. 输入快照

| 输入 | 本Work Item消费范围 |
|---|---|
| `docs/architecture/QiVision_Data_Contract_Specification_v1.0.md` | DC-1～DC-14的单位、坐标、无效值、时间、lineage、结构/数值等价 |
| `docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md` | 已批准DM对不可变性、Lease/View、generation、Pool与回收的逻辑职责 |
| `docs/modules/R-BUFFER/MODULE.md` | A-202必须消费的Handle/Lease/View职责与开放实现边界 |
| `docs/architecture/QiVision_Gate_A_实施准备与任务依赖_v0.1.md` | A-101写集、A-202入口和停止条件 |

## 4. 写集

```yaml
write_set:
  - contracts/data/**
  - tests/contract/data/**
  - docs/work-items/WI-A101-DATA-MACHINE-PROJECTION-001.md
  - artifacts/evidence/WI-A101-DATA-MACHINE-PROJECTION-001/**
read_only:
  - AGENTS.md
  - docs/architecture/**
  - docs/modules/R-BUFFER/**
  - contracts/workflow/**
  - tests/contract/workflow/**
  - tools/**
protected:
  - runtime-cpp/**
  - CMakeLists.txt
  - CMakePresets.json
  - .github/**
  - ci/**
  - contracts/workflow/**
  - contracts/project-schema/**
  - contracts/platform-protocol/**
  - docs/architecture/**
  - docs/decisions/**
  - tools/**
```

Evidence目录由本Work Item明确授权；除生成的Evidence外，Builder不得越出前三项写集。

## 5. 必须保持的不变量

- `contracts/data/data-type-registry.json`是Gate A逻辑`DataTypeId`值的唯一权威；Schema模式只约束词法，不构成第二Registry。
- DataHeader的身份、时间、frame、producer、直接输入lineage与metadata职责可验证；metadata不得遮蔽核心字段。
- Pixel与Metric类型不混用；Depth无效值只用NaN；有序点云无效点按XYZ全NaN，无序点云省略无效点。
- `T_target_source`与列向量、mm/rad、float64逻辑精度保持可追踪。
- 跨平台结构按规范化逻辑结构严格相等；数值等价只能引用预绑定、版本化、内容哈希绑定的`ComparisonProfile`，不得有平台全局隐式容差。
- `BufferHandle`不是访问权，`BufferView`必须处于有效Lease作用域；generation/runtime epoch不匹配必须拒绝；已发布数据只读。
- 所有未批准物理编码记录在`open-encodings.json`，不得由Schema或样本暗中冻结。
- 每个sample-backed向量必须走同一条“受控JSON Schema子集 + 全部语义规则”管线；不得以跳过Schema伪造mutation敏感性。
- 受控Schema实现只覆盖本候选实际使用的本地`$ref`、`oneOf`、类型/常量/枚举、对象/数组结构和数值/字符串边界关键字；不得宣称通用JSON Schema实现能力。

## 6. 验收条件

1. Registry包含唯一且词法有效的DataTypeId，并覆盖Replay→Mock→Sink样本引用的所有类型。
2. DataHeader、DataRef、shape、logical layout、metadata、PayloadRef、Transform、ReplayOrigin与ComparisonProfile具有可解析JSON Schema机器投影。
3. BufferHandle、Lease、BufferView只表达已批准逻辑职责、作用域与验证字段，未冻结ABI、指针、共享内存句柄或Transport。
4. Registry和Schema对Pixel/Metric、单位、坐标、NaN、Depth、Frame/Transform、时间、lineage与ComparisonProfile可追踪到DC-1～DC-14。
5. 每个reject的原始候选同时执行受控Schema验证和全部语义规则，并且只产生一个目标根因。
6. 禁用目标规则后必须重新执行其余Schema约束及全部其余语义规则；Schema拥有的目标必须执行窄范围真实Schema mutation，完整结果翻转为accept。
7. 23个sample-backed向量单独统计为7 accept + 16 reject，16/16 reject完成mutation翻转；13项是Schema合法的语义目标，3项是可验证的Schema mutation目标。
8. 4个无sample的meta向量由独立机器检查执行并报告4/4，不进入16个reject的mutation分母。
9. 跨平台结构严格等价，数值仅经预绑定ComparisonProfile判定，不存在全局容差；未决定的物理编码保持OPEN。
10. 实际改动严格位于write_set，且根构建、CI、其他contracts、长期架构与Decision Records无修改。

## 7. 必需验证命令

```text
node tests/contract/data/validate-data-contract.mjs: REQUIRED
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/contract-validation/Test-GateAContractCandidates.ps1: REQUIRED
powershell.exe -NoProfile -ExecutionPolicy Bypass -File <absolute-worktree>/tools/governance/Invoke-QiVisionGovernanceCheck.ps1 -RepositoryRoot <absolute-worktree> -BaseRef f24d9c747e7b16f187a5ba35598ee2f20419d6f8 -WorkItemPath docs/work-items/WI-A101-DATA-MACHINE-PROJECTION-001.md: REQUIRED
UTF-8、Markdown本地链接、Mermaid围栏与JSON解析检查: REQUIRED
git diff --check与受保护路径检查: REQUIRED
Evidence v2 Manifest、audited commit、纯Evidence envelope与HEAD Git blob哈希: REQUIRED
Independent L3 semantic review: REQUIRED（已审来源`8e92e09`为PASS，迁入后领域字节必须保持一致）
Independent Evidence v2 envelope review: REQUIRED before merge
```

## 8. 证据

```yaml
artifacts:
  - artifacts/evidence/WI-A101-DATA-MACHINE-PROJECTION-001/v2-migration-integrity.log
  - artifacts/evidence/WI-A101-DATA-MACHINE-PROJECTION-001/v2-data-validation.log
  - artifacts/evidence/WI-A101-DATA-MACHINE-PROJECTION-001/v2-contract-candidates.log
  - artifacts/evidence/WI-A101-DATA-MACHINE-PROJECTION-001/v2-repository-integrity.log
  - artifacts/evidence/WI-A101-DATA-MACHINE-PROJECTION-001/v2-subject-governance.log
artifact_count: 5
manifest: artifacts/evidence/WI-A101-DATA-MACHINE-PROJECTION-001/evidence-manifest.json
manifest_schema: qivision.evidence-manifest/2
required_check_count: 8
acceptance_mapping_count: 10
required_fields:
  - audited_commit
  - HEAD Git blob artifact_sha256
  - required_checks
  - acceptance_mapping
```

Builder机械检查只证明候选的边界与可执行性，不替代Evidence v2 envelope独立Reviewer或Human Contract Owner。原工作树中被Git忽略的v1 Evidence只作为历史执行输入，不迁入、不作为当前权威；当前唯一权威是上述canonical v2 Manifest。

### 8.1 第一轮Finding修复口径

- Finding ID保持`RV-A101-P1-01`，仍属于第一轮；本次不创建新Work Item、不重置计数。
- 修复前：16个reject中有13个还会被未纳入统计的Schema拒绝；4个meta被混入“27个全部mutation敏感”的总数。
- 修复后：13个语义目标在原始Schema下合法；3个Schema目标以真实Schema mutation关闭目标约束；16/16完整mutation重跑为accept。
- 4个meta以`execution=meta-check`和`check_id`绑定独立机器检查，单独报告4/4。
- Reviewer复审前不得把Builder修复状态写成Reviewer PASS。

### 8.2 Round 2 Evidence台账机械修复

- Finding ID保持`RV-A101-R2-P2-01`；仍属同一Work Item的第二次Builder修复，不新建Work Item、不改Finding编号。
- Work Item、最终治理报告与Manifest统一登记5个artifact、7个required checks和10个acceptance mappings。
- 本次只修复Evidence台账与最终commit/hash绑定，不修改Schema、Registry、Conformance向量或验证语义。
- 原Reviewer最终有限复审已将`RV-A101-R2-P2-01`标记CLOSED并给出A-101领域PASS；该结论作为本次迁移的外部输入，不由Builder重新声明。

### 8.3 Evidence v2迁移边界

- 本候选从`codex/wi-evidence-manifest-v2-001@f24d9c747e7b16f187a5ba35598ee2f20419d6f8`建立，完整迁入`codex/wi-a101-machine-projection-001@8e92e09c8e96929a5fc4dfb0de80fb29e39df8af`的A-101主体与两轮修复；除本Work Item的证据状态同步外，DataTypeId、Schema、validator、vector和sample字节必须保持不变。
- audited subject包含全部A-101领域内容与本状态同步；其后只能有一个单父纯Evidence envelope提交，且所有路径必须位于`artifacts/evidence/WI-A101-DATA-MACHINE-PROJECTION-001/**`。
- canonical Manifest固定为该Evidence根下的`evidence-manifest.json`，使用`qivision.evidence-manifest/2`并对envelope HEAD中的Git blob字节取SHA-256。
- 原A-101领域独立复审PASS不自动覆盖新的v2 envelope；最终`EVIDENCE-002`及envelope复审在原Reviewer实际执行前保持`NOT_VERIFIED`。

## 9. 停止条件

立即停止并升级，如果：

- 已批准DC/DM不能唯一决定某项逻辑语义，且继续需要Builder自行发明；
- 需要修改其他公共Registry、Error Registry、公共IDL、根构建或长期架构；
- A-202必须依赖未在本候选标为OPEN的ABI、句柄、共享内存或Transport选择；
- Conformance负向样本不能做到单规则命中或关闭目标规则后仍被拒绝；
- Registry与现有Workflow端口引用发生无法在本写集内解决的冲突。

## 10. Done

- [x] §6第1～10项均有Evidence映射
- [x] §7 Builder可执行检查全部PASS；独立Reviewer保持NOT_VERIFIED直至实际审查
- [x] 原A-101领域独立有限复审PASS，`RV-A101-R2-P2-01`已CLOSED
- [ ] Evidence v2 Manifest绑定audited subject及envelope HEAD Git blob哈希
- [x] 无写集外修改；不合并、不push
- [x] 候选状态未被误写为Human Approved或完整Data ABI v1.0
- [ ] 原Reviewer完成Evidence v2 envelope有限复审并外部关闭`EVIDENCE-002`
