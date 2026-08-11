# QiVision MODULE Template

> 复制到未来代码仓库 `docs/modules/<module-id>/MODULE.md` 后填写。删除所有提示文字，不保留未知的公共语义。

| 项目 | 内容 |
|---|---|
| Module ID | `<R-BUFFER>` |
| 名称 | `<Buffer Service>` |
| 状态 | Proposed / Ready / Implemented / Deprecated |
| 适用 Gate | `<Gate A>` |
| 契约快照 | `<C-DATA v1.0 ...>` |

## 1. 目的

一句话描述本模块提供的稳定能力。

## 2. 非目标

- 明确列出相邻但不属于本模块的职责。
- 明确列出本阶段不实现的能力。

## 3. 公共边界

| 边界 | 类型 | 版本 | 消费者 |
|---|---|---|---|
| `<name>` | API / ABI / Message / Schema | `<version>` | `<modules>` |

只引用权威定义，不在这里复制函数或 Schema。

## 4. 依赖

### 允许

- `<module/public interface>`：原因。

### 禁止

- `<module/library/type>`：原因和替代交互方式。

## 5. 生命周期与状态

- 创建者：
- 启动/停止：
- 取消与超时：
- 销毁和资源释放：
- Debug/Production 差异：

必要时附状态图。

## 6. 线程与数据所有权

- 线程安全保证：
- 回调/执行线程：
- 可重入性：
- 数据不可变性与视图有效期：
- 数据边Profile（Inspection/Preview/Actuation/Notification/Recording/Telemetry）、背压与丢弃：
- 外部副作用的effect ID、幂等/回查能力、确认语义、unknown与Required Evidence Gap处理：
- 使用的Production/Preview/Recording/Plugin Staging Pool、Lease上限和持久化引用：
- 跨进程Lease的holder/session、Deadline、存活检测、隔离与安全回收：
- 数值输出使用的ComparisonProfile（无则说明为何不比较）：
- 跨进程/跨语言规则：

## 7. 错误与诊断

- 错误分类：
- 可重试规则：
- 日志、指标、Trace：
- 故障注入点：

## 8. 性能与资源

| 指标 | 预算/基线 | 测试环境 | Gate |
|---|---|---|---|
| `<metric>` | 待测/数值 | `<env>` | `<gate>` |

没有目标硬件证据时写“待 Gate A 测量”，不得编造阈值。

## 9. 构建与测试

```text
Build target:
Unit test target:
Conformance target:
Static analysis:
Sanitizer/platform matrix:
```

## 10. 兼容与迁移

- 同 Major 规则：
- 持久化数据影响：
- 升级/降级行为：
- 旧版本测试样本：

## 11. Agent 写集

```yaml
write_set:
  - <module directory>
  - <owned test directory>
read_only:
  - <dependencies>
protected:
  - contracts/**
  - <public files not owned by normal tasks>
```

## 12. 完成定义

- [ ] 公共行为已由自动测试覆盖
- [ ] 错误、取消、超时和释放路径可测试
- [ ] 数据模块的慢消费、断开、池满、消费者崩溃/挂起和持久化失败语义可测试
- [ ] Actuation关键路径未等待磁盘，或显式策略、Deadline与失败动作已批准
- [ ] 依赖规则自动检查
- [ ] 目标平台构建结果有证据
- [ ] 性能基线/预算有证据或明确后续 Gate
- [ ] 无未登记公共语义

## 13. 未决问题

只记录会改变模块公共边界的问题；普通实现 TODO 进入工作项。
