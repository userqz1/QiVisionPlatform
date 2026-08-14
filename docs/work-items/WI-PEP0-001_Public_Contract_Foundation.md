# WI-PEP0-001 — PEP 公共契约与 F-MODEL 基础

| 项目 | 内容 |
|---|---|
| 状态 | READY FOR INDEPENDENT REVIEW |
| 授权 | [DR-PEP-001](../../decisions/DR-PEP-001.md) |
| 单一写者 | Codex（PEP-0 public contract owner） |
| 目标 | 把已批准的 PEP 逻辑契约变为唯一可编译、可执行的机器契约，然后才解锁 PEP-1 |

## 范围

```yaml
write_set:
  - pep-dotnet/**
  - QiVisionPlatform.sln
  - docs/work-items/WI-PEP0-001_Public_Contract_Foundation.md
  - docs/work-items/README.md
  - docs/pep/examples/**
read_only:
  - docs/pep/**
  - decisions/DR-PEP-001.md
protected:
  - contracts/**
  - decisions/**
  - runtime-cpp/**
  - studio-dotnet/**
  - docs/architecture/**
```

## 产出

1. `QiVision.Pep.Domain`：F-MODEL 身份、JCS/SHA-256、路径/源修订和状态不变量；
2. `QiVision.Pep.Contracts`：Application DTO、Error Registry 类型、全部获批 Port 的唯一 C# 投影；
3. Product Definition v0.1 JSON Schema、正负向向量、Projection/Error Registry；
4. `QiVision.Pep.Testing`：Port 共用契约测试和必要内存替身；
5. `QiVision.Pep.Conformance`：无第三方测试框架的可执行验收入口。

## 非目标

- 不实现 F-CATALOG/VALIDATOR/RESOLVER/PIPELINE/PACKAGE/PUBLISH 业务；
- 不实现 Workbench、CLI、正式签名、License、真实存储适配器；
- 不修改 Platform Core 契约、Runtime 或 Studio 代码。

## 完成门

- Product Definition v0.1 Schema 与正/负向向量可由同一 Parser 判定；
- JCS/SHA-256 Golden 从真实字节重算，不比较手写字符串；
- DTO/Port/Error/State 仅存在一份公共定义；
- outbox 两个崩溃窗口和终态不可逆由可执行测试证明；
- `dotnet build` 与 Conformance 入口通过后才能创建 PEP-1 Work Item。

## 实现结果

- 已建立 `QiVision.Pep.Domain`、`QiVision.Pep.Contracts`、`QiVision.Pep.Testing` 与 `QiVision.Pep.Conformance`，并接入根解决方案；
- Product Definition v0.1 Schema、Application DTO Schema、Projection/Error Registry 与旧 `schema_hint` 负向向量已经形成机器制品；
- `product-definition.example.yaml` 已迁移到 v0.1，Plan/Distribution/Candidate/四类 Build Record 的下游 Golden 已从真实字节重新计算；
- durable outbox 直接持有唯一 `OperationEvent`，不再维护第二份可漂移的事件 JSON；
- Publish `committing` 的终态由 Release binding 可见性决定：可见后只能成功，不可见时才允许失败；
- Release 构建为 0 warning / 0 error，Conformance 通过后本工作项才可合并；合并前 PEP-1 仍保持阻塞。
