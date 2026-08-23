# WI-PEP6-B-STORAGE-HEALTH-001 — 存储故障失败关闭与 Host 健康

| 项目 | 内容 |
|---|---|
| 状态 | **IMPLEMENTED · BUILDER SELF-VERIFIED**；待本地集成 |
| Builder | Codex（DR-PEP-012 人类批准角色豁免） |
| Reviewer | 无独立 Reviewer；证据仅为 Builder 自验证，不称 Reviewer PASS |
| 风险 | F3：I/O 故障、错误注册表、恢复可观察性 |

## 1. 目标

真实锁竞争继续等待取消或锁释放；永久 I/O 故障立即以稳定资源错误返回。Host 提供无副作用健康快照，
让内部试用人员区分“业务拒绝”“等待恢复”和“存储不可用”。

## 2. 非目标

不定义监控平台、日志后端、告警阈值、自动修复、清理策略、远程健康端点或性能 SLO。

## 3. 候选行为

- `AcquireLockAsync` 只捕获原生 sharing/lock contention；其他 `IOException` 保留根因并立即抛出；
- Registry additive 增加 `PEP.STORAGE.IO_FAILURE`：`execution / PEP6-HOST / after_external_change`；
- 应用映射保留稳定 code，细分根因进入 `rule_id`，默认 message 不含绝对路径；
- `GetForgeHealth` 返回 `pep.forge-health/v1`：lifecycle、storage_checks、nonterminal_counts、pending_outbox_count、warnings、observed_utc；
- Publish 非终态数量只消费 PEP6-A 已批准的 `IPublishOperationStore.ListNonTerminalAsync`，不得扫描目录；
- 健康检查只执行受控只读探测，不创建文件、不取得 lease、不推进恢复。

## 4. 写集

```yaml
write_set:
  - pep-dotnet/contracts/application/v0.1/**
  - pep-dotnet/contracts/registries/error-registry.json
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/src/QiVision.Pep.Storage/**
  - pep-dotnet/src/QiVision.Pep.Application/**
  - pep-dotnet/tests/QiVision.Pep.Storage.Conformance/**
  - pep-dotnet/tests/QiVision.Pep.Application.Conformance/**
  - docs/work-items/WI-PEP6-B-STORAGE-HEALTH-001.md
read_only:
  - decisions/DR-PEP-011.md
  - pep-dotnet/src/QiVision.Pep.Catalog/CatalogFileOperations.cs
protected:
  - decisions/**
  - contracts/**
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/**
  - docs/pep/examples/**
```

## 5. 约束

锁竞争识别必须与 Catalog 已验证的原生错误集合一致；不得引入固定总超时。健康计数可以短暂陈旧，必须带
`observed_utc`，不得被安全、接管或发布判定消费。

## 6. 验收

1. 两 Host 真实锁竞争中败者等待，锁释放后成功；取消立即终止等待；
2. 注入永久 `IOException` 后不重试且映射为 `PEP.STORAGE.IO_FAILURE`；
3. 健康查询对正常、只读可达、损坏和无权限根给出稳定状态；
4. 查询前后 Operation/Record/Candidate/binding/outbox 逐字节不变；
5. message 与健康快照不泄露绝对路径、payload、Definition 或密钥；
6. 既有恢复、fence、发布原子性和 228/228 基线回归不退化。

## 7. 必须运行

```text
REQUIRED controlled contention and permanent-I/O probes
REQUIRED error-registry uniqueness and schema vectors
REQUIRED storage/application conformance
REQUIRED root Release build and full regression
```

## 8. 完成证据

原生错误探针、重试次数、取消结果、无副作用字节对比、敏感信息扫描、Registry additive diff 与全回归。

### 8.1 2026-08-23 Builder 自验证

- 锁原语受控探针证明：永久 native code 5 仅调用一次并立即抛出；native code 32 竞争重试后成功；
  真实互斥锁等待可由取消令牌终止；
- `GetForgeHealthAsync` 位于唯一 `ForgeHost`，不扩张 26 项 `IForgeApplication` 业务面；快照固定为
  `pep.forge-health/v1`，生命周期、12 个稳定存储检查、两类非终态计数、pending outbox 总数与稳定 warning
  均只从 Port/受控目录观察得到；
- 查询前后全部持久文件名与字节逐项相等；损坏 Operation 信封返回 `corrupt` 与
  `storage_corrupt:operations`，不泄露根路径或损坏载荷；
- `PEP.STORAGE.IO_FAILURE` 对 Registry 仅 additive，映射为
  `execution / PEP6-HOST / after_external_change`，对外消息不复用可能含绝对路径的原始异常文本；
- Application Schema 新增 health query/snapshot 及 2 正向、2 负向向量；PEP-0 Registry/Schema 场景保持通过；
- Release 根解决方案构建：0 warning / 0 error；21 个顶层 Conformance/Integration 程序合计
  **246/246 PASS**（Storage 23/23、Application 10/10、Product Lifecycle 11/11 均包含）；
- 本卡三处 C# 写集的 scoped `dotnet format --verify-no-changes` 通过。根级 format 仍被基线既有
  `QiVision.Pep.Pep5.Integration/Program.cs` 空白差异阻断，该机械项不在本卡写集且不影响构建或测试；
- 未推送远程；未扩大 DR-PEP-011；本结论为 **Human-approved role waiver + Builder self-verification**，
  不是独立 Reviewer PASS。

## 9. 停止条件

用固定超时假定故障类型；吞掉永久错误；健康查询触发写入/恢复；需要把内部路径或异常栈暴露为公共字段。

## 10. Done Checklist

- [x] DR-PEP-011 与 A 已完成
- [x] 锁与错误映射有旧行为敏感测试
- [x] 健康查询无副作用
- [x] 精确 Human Waiver（DR-PEP-012）+ Builder 自验证
- [x] 无远程推送
