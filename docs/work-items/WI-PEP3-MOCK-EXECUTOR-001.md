# WI-PEP3-MOCK-EXECUTOR-001 — PEP3-C1 固定夹具 Mock Build Executor

| 项目 | 内容 |
|---|---|
| 状态 | **Builder 完成；待独立 Reviewer** |
| Builder | Codex（本卡唯一写者） |
| 基线 | `main@0711fd0695929057a328ec4391bfd8ae1272eddf`；PEP3-A/B 已合入 |
| 批准依据 | [DR-PEP-005](../../decisions/DR-PEP-005.md) 的 `PEP3-EXEC` |

## 1. 写集

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.MockBuildExecutor/**
  - pep-dotnet/src/QiVision.Pep.MockBuildRunner/**
  - pep-dotnet/tests/QiVision.Pep.MockBuildExecutor.Conformance/**
  - docs/work-items/WI-PEP3-MOCK-EXECUTOR-001.md
read_only:
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/src/QiVision.Pep.Storage/**
  - pep-dotnet/contracts/build-execution-request/**
  - decisions/DR-PEP-005.md
  - docs/pep/**
protected:
  - QiVisionPlatform.sln
  - pep-dotnet/contracts/**
  - pep-dotnet/fixtures/**
  - docs/pep/examples/**
  - decisions/**
```

## 2. 交付边界

本卡只实现 `mock.fixed-fixture@1` 的仓库随附执行器。它解析 `pep.build-execution-request/v1`，启动固定 Runner 及其固定子进程树，把两件固定输出与 stdout/stderr 真实字节写入 `IStagingArtifactStore`，并通过现有 `IBuildExecutor` 返回引用。

它不接受命令、脚本、工作目录、环境变量、网络端点或任意可执行路径；Product Definition 和 Plan 不能改变 Runner 行为。`UseShellExecute=false`，取消先发协作信号，等待调用方配置的窗口，未退出时终止整个固定进程树。窗口值是构造输入，不在本卡冻结默认数值。

本卡不实现真实编译器、测试框架、远程执行、F-PIPELINE、F-CONFORMANCE、F-PACKAGE、F-PUBLISH 或第二套 Forge API。固定输出不是正式子产品，模块不声称真实工具链能力。

## 3. 可观察语义

1. 同一 `operation_id` 与相同规范请求重放返回同一 Handle；同 operation 请求漂移拒绝，不启动第二进程树；
2. 请求必须严格匹配 v1 字段集，`staging_scope_id == operation_id`，Plan URI/投影/摘要互相绑定，且 profile/target 恰为 `mock.fixed-fixture@1/windows-x64`；
3. Runner 协议只接受固定的两条输出路径；每件实际字节计算真实 SHA-256 后进入 staging；
4. stdout/stderr 也以真实字节进入同一 operation staging，但不冒充构建产物；
5. 取消后不得返回成功输出，父子进程均须可确认退出；超时本身不冒充退出证明；新 Executor 实例可凭持久化 Handle 中的 PID 与创建时刻精确匹配并终止仍存活的固定进程树，但不能恢复已经丢失的输出流；
6. Handle 绑定不可复用的 process-tree identity；伪造 Handle 不能取消或取得结果；
7. Result 终态在 Executor 实例内不可改写，staging 的同路径异字节仍由 Store 拒绝。

## 4. Error Registry additive 提案

本模块没有修改冻结 Registry。若 PEP3-D 需要把异常映射进公共应用结果，应按 additive 流程登记：

| Code | Category | Owner | Retryability | 理由 |
|---|---|---|---|---|
| `PEP.MOCK_EXECUTOR.INVALID_REQUEST` | validation | F-EXEC | never | 请求不满足批准的机器形状或绑定 |
| `PEP.MOCK_EXECUTOR.UNSUPPORTED_PROFILE` | validation | F-EXEC | never | profile/version/target 不在固定闭包 |
| `PEP.MOCK_EXECUTOR.OPERATION_CONFLICT` | conflict | F-EXEC | never | 同 operation 的请求身份漂移 |
| `PEP.MOCK_EXECUTOR.UNKNOWN_EXECUTION` | not_found | F-EXEC | after_external_change | Handle 不属于当前执行器或身份损坏 |
| `PEP.MOCK_EXECUTOR.RUNNER_PROTOCOL_FAILURE` | integrity | F-EXEC | new_operation | 固定 Runner 未满足私有闭合协议 |

## 5. 验收

- Release 构建 0 warning / 0 error；
- 独立 Conformance 覆盖固定成功输出、批准向量拒绝、同 operation 幂等、并发 start、父子进程树取消、跨 Executor 恢复取消、伪造 Handle、Result 与 staging 不可变；
- PEP-0、Storage 及既有 PEP-1/2 回归保持通过；
- 独立 Reviewer 只读审查并给出实质语义 Verdict。

Reviewer PASS 不是 Human Approval，也不解锁 PEP3-D/E 或 PEP-4。

## 6. Builder 验证结果

- 根解决方案 Release：0 warning / 0 error；
- C1 模块与 Conformance Release：0 warning / 0 error；
- C1 Conformance：8/8 PASS，重复执行 5 轮均通过；
- 本分支 PEP-0～2 与 PEP3-B 基线回归：112/112 PASS；连同 C1 为 120/120；
- `dotnet format --verify-no-changes` 与 `git diff --check` 通过；
- 未修改根 solution、公共契约、Schema、Golden、Error Registry 或其他业务模块。

本卡不自宣 Reviewer PASS。
