# WI-PEP4-ARTIFACT-DIGEST-001 — 持久事件 Artifact 摘要往返闭合

| 项目 | 内容 |
|---|---|
| 状态 | **实现与自检完成；待本地集成，不推送** |
| Builder / Integrator | Codex（用户因 Reviewer 额度不足明确要求接管剩余工作） |
| 基线 | `main@a41bb5c32c8f3f8795418f1d4a7c74051b71ffec` |
| 分支 | `codex/pep4-artifact-digest-fix-001` |
| 来源 | F-CLI 独立审查的非阻塞上游观察；PEP4-D 同模型验收前置修复 |

## 1. 写集

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Storage/FileStoreOperations.cs
  - pep-dotnet/src/QiVision.Pep.Storage/FileEventStore.cs
  - pep-dotnet/tests/QiVision.Pep.Storage.Conformance/Program.cs
  - pep-dotnet/tests/QiVision.Pep.Pep3.Integration/Program.cs
  - docs/work-items/WI-PEP4-ARTIFACT-DIGEST-001.md
protected:
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/contracts/**
  - decisions/**
  - Golden 与身份投影
```

## 2. 缺陷与边界

`OperationEvent.ArtifactRefs` 经文件 Store 持久化时，默认 JSON 反序列化无法重建只读
`Sha256Digest`，重启后会得到默认值并从公共 API 输出非法的 `sha256:`。CLI 与 Workbench 原样消费
公共结果是正确边界；不得由任一前端自行补算摘要。

本卡只修持久化机器往返：

- 文件 Store 对 `Sha256Digest` 写入规范 tagged string；
- 读取兼容既有 `{hex, tagged}` 对象形状，字段不一致或缺失时失败关闭；
- Event Store 拒绝默认摘要，不把损坏事件投影成合法公共对象；
- 不修改公共 DTO、Schema、Identity Golden 或事件顺序语义。

## 3. 验收

1. Event Store 重启后摘要逐字节一致，公共 `PepContractJson` 可双向往返；
2. 旧对象形状可恢复，默认/损坏摘要必须拒绝；
3. 真实 PEP-3 纵向链路经 Operation outbox → Event Store → `IForgeApplication` 后仍返回有效摘要；
4. Storage 与 PEP-3 Integration Release 构建零警告、相关套件全通过。

## 4. 验证记录

- Storage Conformance：`20/20 PASS`；
- PEP-3 Integration：`4/4 PASS`；
- 两项目 Release 构建：`0 warning / 0 error`；
- 首次严格校验暴露 Operation Store outbox 同样使用默认序列化；修复因此落在共享文件 Store
  序列化边界，而不是只修最终 Event Store，真实纵向测试由失败转为通过。

本卡没有独立 Reviewer PASS；用户已明确要求 Codex 继续完成剩余编码与集成。该角色合并事实必须保留，
不得在后续记录中改写为独立双人审查。
