# QiVision WORK ITEM Template

| 项目 | 内容 |
|---|---|
| Work Item | `WI-<Gate>-<NNN>` |
| 标题 | `<单一可判定结果>` |
| 状态 | Ready / Active / Review / Blocked / Done |
| Builder | `<唯一 Agent/人员>` |
| Reviewer | `<与 Builder 独立>` |
| 依赖 | `<已完成工作项/契约快照>` |
| 风险等级 | Normal / Contract / Concurrency / Security / Release |

## 1. 目标

用一段话描述完成后新增的可观察行为。

## 2. 非目标

- 本任务明确不解决什么。
- 哪些后续能力不得“顺便”加入。

## 3. 输入与权威依据

| 输入 | 版本/条款 | 用途 |
|---|---|---|
| Contract | `<version + IDs>` | 判定公共语义 |
| MODULE.md | `<revision>` | 判定边界和依赖 |
| ADR | `<ID>` | 判定已选方案 |
| Test data | `<hash/version>` | 验收输入 |

发生冲突时停止并报告，不自行选择解释。

## 4. 写入范围

```yaml
write_set:
  - <exact paths>
read_only:
  - <context paths>
protected:
  - contracts/**
  - <public/root files>
```

任何新增写路径必须先由 Orchestrator 更新任务包。

## 5. 实现约束

- 允许依赖：
- 禁止依赖：
- 生命周期/线程/所有权：
- 数据边Profile、资源池、背压/丢弃、跨进程Lease、ExternalEffect与Artifact/RunRecord影响：
- 结构/数值等价规则与ComparisonProfile：
- 跨平台要求：
- 兼容要求：
- 禁止的临时捷径：

## 6. 验收场景

使用 Given / When / Then 或等价可执行描述：

1. Given ... When ... Then ...
2. 错误路径：
3. 取消/超时：
4. 资源释放：
5. 兼容/旧样本：
6. 数据任务：慢消费、断开、池满、跨进程消费者崩溃/挂起、Actuation磁盘隔离、确认丢失/幂等、Required Evidence Gap、崩溃恢复和无虚假成功引用：

## 7. 必须运行

```text
Configure/build:
Unit tests:
Conformance/integration:
Static analysis/sanitizer:
Performance (if applicable):
```

命令不可运行时标记 `NOT VERIFIED` 并说明原因，不得改写为通过。

## 8. 完成证据（Evidence Pack）

- Scope：
- Contract 条款：
- Changes：
- Commands 与原始报告：
- Tests 与故障模式：
- Performance 环境和结果：
- Compatibility：
- Assumptions：
- Risks/rollback：

## 9. 停止条件

- 需要修改未授权契约/公共 ABI；
- 写集冲突；
- 新增商业依赖或许可证义务；
- 发现数据损坏、安全或不可恢复风险；
- 验收条件在当前环境无法证明；
- 同一失败重复修复仍未收敛。

## 10. Done Checklist

- [ ] 所有验收场景有自动证据
- [ ] L0/L1 通过
- [ ] Evidence Pack 完整
- [ ] 独立 Reviewer PASS
- [ ] 无未登记公共接口变化
- [ ] 集成所需制品/说明已交付
