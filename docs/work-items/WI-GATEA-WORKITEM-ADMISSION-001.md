# WI-GATEA-WORKITEM-ADMISSION-001 — Gate A按工作项依赖准入

| 项目 | 内容 |
|---|---|
| Work Item | `WI-GATEA-WORKITEM-ADMISSION-001` |
| 标题 | 将Gate A生产入口改为全局治理门与A-201～A-212工作项局部门 |
| 状态 | Gate准入领域Round2独立Review PASS；Evidence v2封装待有限复审 |
| Builder | Codex / Gate Admission Builder（唯一） |
| Reviewer | 原独立Reviewer已完成Round2并给出PASS；Evidence v2封装仍待该Reviewer有限复审 |
| 基线 | Evidence v2：`codex/wi-evidence-manifest-v2-001@f24d9c747e7b16f187a5ba35598ee2f20419d6f8`；Gate事实比较基线仍为`main@8f44a96bd3506138f5435f74f912cbda17f6b0bc` |
| 分支 | `codex/wi-gatea-admission-v2-envelope-001` |
| 风险等级 | Contract / Concurrency（只改执行准入，不改契约语义） |

## 1. 目标

在不改变已批准DC/DM/Workflow/Project/Protocol语义的前提下，把Gate A生产开工从全局一刀切改为“#4、#5治理机制、#12全局门 + 按A-201～A-212实际消费者绑定的局部门”，并形成可由独立Reviewer逐项判定的直接依赖和`READY`/`BLOCKED`/`NOT_APPLICABLE`矩阵。

## 2. 非目标

- 不修改任何长期契约、Decision Record、批准快照或模块边界。
- 不改变A-201～A-212既有功能DAG语义，不改变Gate A退出条件。
- 不实现产品代码，不创建MODULE候选，不收敛P-003/P-004/D8-B/R-WORKFLOW候选分支。
- 不宣称Human Approval，不伪造Windows/Linux、GPU、目标工控机、真实数据或性能事实。
- 不新增长期架构文档或未来路线图。

## 3. 输入与权威依据

| 输入 | 版本/条款 | 用途 |
|---|---|---|
| 根`AGENTS.md`与`docs/architecture/AGENTS.md` | 基线commit中的当前版本 | 判定Builder/Reviewer、写集、Evidence和文档层级 |
| Gate A实施准备 | `v0.1`，§2、§4、§7、§10 | 保留DAG与退出标准，只修订入口判定 |
| Gate A入口状态 | `main@8f44a96b...`事实 | 同步main证据和未合候选 |
| 已批准Decision Records | DC、DM、Workflow、Project、Protocol、D8-A | 只引用批准事实，不改语义或记录 |
| 模块边界与依赖规则 | `v0.1` | 防止准入矩阵改写模块所有权 |
| 现有MODULE/Work Item与候选分支 | 基线和只读branch refs | 判定#6与未合候选，不能冒充main事实 |

发生冲突时停止并报告，不自行修改受保护权威来源。

## 4. 写入范围

```yaml
write_set:
  - docs/architecture/AGENTS.md
  - docs/architecture/QiVision_Gate_A_实施准备与任务依赖_v0.1.md
  - docs/gates/preparation/GATE_A_ENTRY_STATUS.md
  - docs/work-items/WI-GATEA-WORKITEM-ADMISSION-001.md
  - artifacts/evidence/WI-GATEA-WORKITEM-ADMISSION-001/**
read_only:
  - AGENTS.md
  - docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md
  - docs/architecture/QiVision_模块边界与依赖规则_v0.1.md
  - docs/architecture/decisions/**
  - docs/modules/**
  - contracts/**
  - tools/governance/**
protected:
  - contracts/**
  - docs/architecture/decisions/**
  - docs/modules/**
  - runtime-cpp/**
  - studio-dotnet/**
  - viewer-native/**
  - plugins/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - ci/**
  - tools/governance/**
```

任何新增写路径必须先由Orchestrator更新任务包。

## 5. 实现约束

- #4、#5治理机制和#12必须保持全局门；#5中的具体角色、写集和Evidence必须逐Work Item检查。
- #1～#3、#5任务实例、#6～#8、#11必须按实际消费者局部绑定。
- #9只阻塞A-302及明确性能承诺；#10只阻塞A-303/D8-B；二者不得阻塞无依赖A-2xx。
- A-202必须显式直接依赖A-101；Data Contract v1.0 Markdown不得替代A-101机器投影。
- `READY`必须同时满足全局门、适用局部门和直接依赖；`BLOCKED`必须列出未关闭条件；`NOT_APPLICABLE`必须有消费者边界依据。
- 未合并分支只能登记为候选；状态页事实必须绑定当前main完整commit。
- 不改变DC/DM/Workflow/Project/Protocol、Decision Record、长期模块边界、A-2xx功能DAG或Gate A退出语义。

## 6. 验收场景

1. Given Gate A入口文档，When 检查§2，Then #4、#5治理机制、#12是全局门，其他入口按消费者局部绑定。
2. Given A-201～A-212，When 逐行检查准入矩阵，Then 12项各有模块、直接依赖、适用入口、`NOT_APPLICABLE`入口、当前状态、转`READY`条件和Reviewer等级。
3. Given A-202，When 检查DAG说明和两份矩阵，Then `A-101`均为显式硬直接依赖，且说明Markdown不能替代机器投影。
4. Given #9和#10，When 检查Gate与状态页，Then #9只约束A-302/性能承诺，#10只约束A-303/D8-B，A-201～A-212不被无依赖阻塞。
5. Given状态页，When 与`main@8f44a96bd3506138f5435f74f912cbda17f6b0bc`比较，Then 已批准契约、P-002、现有MODULE和未合候选均被准确区分。
6. Given变更集，When 执行治理范围检查，Then 只有write_set和Evidence路径发生变化，protected路径没有改动。
7. Given修订文档，When 执行UTF-8、Markdown本地链接、Mermaid围栏和旧冲突措辞检查，Then 命令退出码为0且保留原始日志。
8. Given最终Builder commit，When 校验Evidence Manifest，Then commit、命令、退出码、制品SHA-256和未验证Reviewer门可被机器判定。
9. GivenA-201～A-212基线表，When 执行Admission验证，Then 每项原模块、可判定输出和Reviewer等级逐字保留，直接依赖DAG无环，且12个局部门均有唯一Applicability判定。
10. GivenA-209或A-212，When 将#3J误改为`NA`，Then Admission验证必须失败；同样，任何`NA`覆盖已登记的直接或继承消费关系都必须失败。

## 7. 必须运行

```text
REQUIRED UTF-8：powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/evidence/WI-GATEA-WORKITEM-ADMISSION-001/validate.ps1 -Check Utf8
REQUIRED Markdown本地链接：powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/evidence/WI-GATEA-WORKITEM-ADMISSION-001/validate.ps1 -Check Links
REQUIRED Mermaid围栏：powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/evidence/WI-GATEA-WORKITEM-ADMISSION-001/validate.ps1 -Check Mermaid
REQUIRED 准入矩阵与旧冲突措辞：powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/evidence/WI-GATEA-WORKITEM-ADMISSION-001/validate.ps1 -Check Admission
REQUIRED 写集与protected：powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/evidence/WI-GATEA-WORKITEM-ADMISSION-001/validate.ps1 -Check Scope
REQUIRED Governance与Evidence Manifest：powershell -NoProfile -ExecutionPolicy Bypass -File tools/governance/Invoke-QiVisionGovernanceCheck.ps1 -RepositoryRoot . -BaseRef f24d9c747e7b16f187a5ba35598ee2f20419d6f8 -WorkItemPath docs/work-items/WI-GATEA-WORKITEM-ADMISSION-001.md -EvidenceManifestPath artifacts/evidence/WI-GATEA-WORKITEM-ADMISSION-001/evidence-manifest.json
NOT_APPLICABLE 产品构建/单元/性能：本Work Item只修改治理文档；不得生成硬件或性能事实。
```

命令不可运行时标记`NOT_VERIFIED`并说明原因，不得改写为通过。

## 8. 完成证据（Evidence Pack）

- 路径：`artifacts/evidence/WI-GATEA-WORKITEM-ADMISSION-001/`
- 当前权威Manifest：`artifacts/evidence/WI-GATEA-WORKITEM-ADMISSION-001/evidence-manifest.json`，必须使用`qivision.evidence-manifest/2`绑定最终audited subject，并按envelope HEAD Git blob计算制品SHA-256；原分支本地忽略的v1 Evidence只作历史输入，不是当前权威。
- 原始命令日志：UTF-8、链接、Mermaid、准入矩阵、写集及治理报告。
- Scope：只包含第4节write_set。
- Contract：只引用现有批准记录；不产生新批准、契约版本或公共接口。
- Reviewer：Builder证据不得关闭独立Reviewer的`NOT_VERIFIED`。
- Assumptions：未合分支引用只作盘点，可能在审查前被取代。
- Risks/rollback：若矩阵与DAG或批准边界冲突，回退本提交并由架构Owner裁决；不得通过改契约消除冲突。

## 8.1 第一轮Reviewer Finding修复（不重置轮次）

本节继续原Work Item的第一轮审查计数，不新建工作项、不改变Finding编号；以下均为Builder修复，仍等待原Reviewer复审，不能写作Reviewer PASS。

| Finding | Builder关闭动作 | 复审状态 |
|---|---|---|
| `RV-GATEA-P1-01` | 按Orchestrator新增授权同步`docs/architecture/AGENTS.md`，明确G-01～G-03全局门、局部门消费闭包及#9/#10边界 | Round2独立Review CLOSED |
| `RV-GATEA-P1-02` | A-209、A-212显式登记#3J=`D`，并对全部12项执行完整Applicability闭包校验 | Round2独立Review CLOSED |
| `RV-GATEA-P1-03` | 恢复基线每个A-2xx的模块、可判定输出与Reviewer等级原文，只追加依赖、Applicability、状态和`READY`条件 | Round2独立Review CLOSED |
| `RV-GATEA-P2-01` | Admission验证新增闭包、A-209/A-212负向守卫、DAG无环、消费关系与基线输出保留检查；最终Manifest绑定7个最终制品 | Round2独立Review CLOSED；v2重新绑定待有限复审 |

## 9. 停止条件

- 需要修改任何长期契约、Decision Record、批准快照、模块边界或Gate退出条件；
- 需要把未合候选、未执行Linux/目标机/GPU测试或性能推断写成已满足事实；
- 写集与其他Builder冲突，或治理器报告protected路径变更；
- A-202无法在不改变既有DAG语义的情况下恢复A-101依赖；
- Evidence无法绑定最终commit或命令/退出码无法恢复；
- 同一治理失败重复修复仍未收敛。

## 10. Done Checklist

- [x] A-201～A-212准入矩阵和直接依赖已登记
- [x] #9/#10局部边界与A-202→A-101已显式登记
- [x] 状态页绑定当前main并区分未合候选
- [x] Builder REQUIRED检查和Evidence Manifest完整
- [x] Gate准入领域Round2独立Reviewer PASS
- [ ] Evidence v2 envelope有限复审与外部最终HEAD attestation
- [x] 无已知契约、Decision Record、模块边界或退出条件变化
- [ ] Integrator合并与Human Gate Approval（不属于Builder权限）

## 11. Evidence v2重建边界

本合并候选从`codex/wi-evidence-manifest-v2-001@f24d9c747e7b16f187a5ba35598ee2f20419d6f8`建立，并无冲突迁入已通过Round2独立Review的`codex/wi-gatea-workitem-admission-001@6d1e9d0291bfad7dc3fa717e7ac2695befc463a3`。除本Work Item的证据权威与审查状态同步外，四个原Gate制品必须与已审分支保持逐blob等价，不改变Gate准入语义。

- 最终audited subject包含原Gate内容和本节最小状态同步；
- audited subject之后只允许一个单父纯`artifacts/evidence/WI-GATEA-WORKITEM-ADMISSION-001/**` envelope提交；
- canonical v2 Manifest绑定audited commit，artifact哈希以envelope HEAD中的规范Git blob字节计算；
- 原分支未跟踪/忽略的v1 Evidence不得作为当前权威，也不得用于关闭v2封装复审；
- Round2 PASS只覆盖Gate准入领域；最终envelope治理与证据绑定必须由提交后的独立Reviewer/CI外部attestation关闭，Builder不得在同一envelope内递归自证；
- 产品Build、Human Gate Approval及本Work Item未改变的其他Gate事实保持`NOT_APPLICABLE`或`NOT_VERIFIED`，不得由本次封装升级。
