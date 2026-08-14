# DR-PEP-005 — QiVision PEP-3 开工边界

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-PEP-005` |
| Status | **APPROVED** |
| Decision scope | PEP-3 必需公共契约修订 + Mock Build Executor、F-CONFORMANCE、F-PACKAGE、F-PUBLISH、F-PIPELINE 与单一 Forge Application 纵向闭环 |
| Human Approver | `zqfly` |
| Approver role | `QiVision Architecture Owner` |
| Decided at | `2026-08-14T11:54:59Z`（批准声明由 Human Architecture Owner 在本会话明确发出） |
| Approval input | Git commit `564f228b0c051b2d2c0263de990bcf94e83fe966` |
| Effective baseline | `main@6a5dd76c3511190a73fb4ad7fab72f30fe5c4476` |
| Supersedes / superseded by | 仅在批准后解除 DR-PEP-003/004 对 PEP-3 的阻塞；不改变 PEP-0～2 已批准结论 |

## 1. 已验证输入（不是本 DR 的新批准对象）

- PEP-0/1/2 已合并；PEP2-E 独立审查 PASS，真实文件存储纵向闭环 99/99；
- DR-PEP-004 已冻结 Operation owner 的 attested takeover 与 fence；PEP-3 F-PIPELINE 必须消费它，不得回退到“超时即接管”；
- Workbench UI 分支以 Spike 证据身份合入，不构成 PEP-3/4 实现、视觉冻结或技术栈决定；
- PEP-3 当前公共缺口与精确候选见 [WI-PEP3-START-CLOSURE-001](../docs/work-items/WI-PEP3-START-CLOSURE-001.md)。

## 2. 批准范围

| ID | 候选范围 | 约束 |
|---|---|---|
| PEP3-A | 受管 staging、Build output path、Candidate sealed content read、Release writer fence、PEP-3 Manifest/Conformance/Build Request 机器制品 | 由单一 Contract Editor 先行；既有 Error Registry 只增不改不删；身份投影公式不改 |
| PEP3-EXEC | Mock Build Executor | 固定测试执行器、无 shell/网络/任意脚本；可证明 cancel/process-tree/confirm-exited；不代表真实工具链 |
| PEP3-CONF | F-CONFORMANCE | Plan 驱动检查集；适用 FAIL/SKIPPED 阻断；无 Waiver |
| PEP3-PKG | F-PACKAGE + Mock Signer | 真实 payload 字节与正式 v1 Manifest/身份链；Mock 签名必须 `trusted=false/production=false`；不发布 |
| PEP3-PUB | F-PUBLISH | sealed Candidate + succeeded Record 才可发布；发布幂等、writer fence、binding 原子可见、Receipt 确定性恢复 |
| PEP3-PIPE | F-PIPELINE | 唯一 Derivation Coordinator；有界后台处理；成功/失败/取消/process_lost 可恢复收口；不依赖 F-PUBLISH |
| PEP3-APP | 单一 `IForgeApplication` 与 PEP-3 纵向集成 | Workbench/CLI 后续只消费该门面；不得建立第二套 API |

精确不变量、波次与验收以 WI §3～§6 为批准输入的一部分，不得仅凭本表标题扩大范围。

## 3. 明确不批准

- PEP-4/PEP-5、正式 Workbench/CLI、正式子产品；
- 真实构建工具链、任意脚本/命令执行、远程/云执行器；
- 真实 Signer、密钥、证书、License 服务与授权策略；
- C-PLUGIN、Standalone Service Payload；
- Platform Core、Runtime、Studio 的任何修改；
- 长期数据库、对象存储、CDN、自动清理/保留策略；
- 具体队列容量、并行度、Deadline、租约时长或性能数值；
- F-PIPELINE 依赖 F-PUBLISH，或构建成功后自动发布；
- Mock Signer 被标记为 trusted/production；
- 以 UI Spike、测试装置或示例 Manifest 冒充正式应用、正式 Schema 或发布实现。

## 4. 实施顺序（批准后才生效）

1. PEP3-A 单一 Contract Editor 先行并独立审查；
2. 文件基础设施落地；
3. Mock Executor / F-CONFORMANCE / F-PACKAGE / F-PUBLISH 在写集互斥前提下分支实现；
4. F-PIPELINE 最后消费前三个 derivation 模块，不依赖 F-PUBLISH；
5. 单一 Forge Application 与最终纵向集成最后合并。

任一波次只能消费已经合入主干的上游；Reviewer PASS 不是 Human Approval；同一模块 Reviewer 不得顺手修实现。

## 5. Human Approval（原文转录）

```text
我批准 QiVision PEP-3 开工边界，批准输入为 commit
564f228b0c051b2d2c0263de990bcf94e83fe966；批准范围、实施波次、附加条件与不批准项均以
WI-PEP3-START-CLOSURE-001 和 DR-PEP-005 候选为准。批准人 zqfly，角色
QiVision Architecture Owner。

UTC timestamp (recorded): 2026-08-14T11:54:59Z
Approval reference/signature method: 本仓库会话中由 Human Architecture Owner 发出的明确批准消息，
由 Builder 逐字转录；批准对象是父提交 564f228 的候选语义，后续仅同步批准元数据。
```

## 6. 后续替代

若本记录获批，发布后不原地改写；纠正、撤销或扩展范围时创建新的 Decision Record 并显式 `supersedes`。
