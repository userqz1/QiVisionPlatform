# WI-PEP4-CLI-001 — F-CLI 公共 API 命令前端

| 项目 | 内容 |
|---|---|
| 状态 | **Claude 独立审查 PASS；已合入本地 main，未推送** |
| Builder | Codex（本卡唯一写者） |
| 基线 | `main@8025a9de69679cbeca594878cea939e2531e7f03` |
| 分支 | `codex/pep4-cli-001` |
| 批准依据 | [DR-PEP-009](../../decisions/DR-PEP-009.md)、[WI-PEP4-START-CLOSURE-001](WI-PEP4-START-CLOSURE-001.md) §3 |

## 1. 写集

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Cli/**
  - pep-dotnet/tests/QiVision.Pep.Cli.Conformance/**
  - docs/work-items/WI-PEP4-CLI-001.md
read_only:
  - pep-dotnet/src/QiVision.Pep.Application/**
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - docs/pep/**
protected:
  - QiVisionPlatform.sln
  - pep-dotnet/contracts/**
  - decisions/**
  - pep-dotnet/src/QiVision.Pep.{Domain,Catalog,Validator,Resolver,Pipeline,Storage,Package,Publish,Provenance,Materializer,Conformance,MockBuildExecutor}/**
  - spikes/**
  - Workbench 写集
```

根解决方案登记由 Integrator 在 PEP4-D/合并阶段统一执行，本卡不并行写受保护文件。

## 2. 交付语义

- 独立 `qivision-pep` 可执行项目；生产代码直接引用仅 `QiVision.Pep.Application`（正式 Host）与
  `QiVision.Pep.Contracts`（公共 DTO/API）；
- 覆盖 `IForgeApplication` 全部 21 项操作；`resolve` 必须由调用者显式提供
  `catalog_snapshot_id`，不得查询或改绑隐式 current；
- 修改命令必须显式提供 actor 与 idempotency key；CLI 不创建产品配置、Resolver、状态机、
  Catalog Snapshot、发布规则或 Operation 历史台账；
- `--json` 与人类输出从同一 `CliResponse` 渲染。退出码固定为 0 成功、1 业务/终态失败、2 用法或
  API validation 类错误；只依赖 disposition、稳定 error category 和公开 Operation 终态，绝不按
  message 文本分支；
- CLI 只读取用户明确指定的 Definition 输入文件，不读取或轮询 Store 目录；派生不会自动发布；
- 第一阶段 CLI 在进程内拥有正式 Host；`derive start` 因此等待该 durable Operation 进入终态后才退出，
  防止 CLI 退出触发 Host 的安全停机取消。其他 CLI/Workbench 仍可按返回的同一 Operation ID 观察进度；
- Host 的数值是第一阶段 CLI 可替换运行策略，不进入 Application Contract，不构成性能承诺。

## 3. 必需验收

1. 21 项 API 均有命令入口，引用图无 Store、F-* 或 Spike；
2. resolve 缺失精确 Snapshot 时在触碰 API 前失败；
3. 修改命令缺 actor/idempotency 时在触碰 API 前失败；
4. JSON 与人类输出来自同一响应对象，标量使用公共 `PepContractJson`；
5. 退出码矩阵对 message 文本变化不敏感；
6. CLI 独立 Release 构建 0 警告/0 错误，新 Conformance 全通过，既有 PEP 回归保持通过。
7. `derive start` 不得在 Host 安全停机前遗留一个刚接受即被停机取消的 Operation；必须观察到 durable
   终态再退出。
8. 至少一条测试必须跨三个正式 Host 生命周期执行 Definition create→list→open，证明 CLI 使用真实组合根
   与持久公共模型，而非只在命令代理上自洽。

Builder 完成不等于 Reviewer PASS、合并授权、PEP4-D 或 PEP-5 开工授权。

后续状态：Claude 对精确差异完成独立只读审查，Verdict=`PASS`；随后以 `--no-ff` 合入本地
main（merge `a54043f`）。该结论不解锁 PEP-5。

## 4. Builder 验证记录

- CLI 与独立 Conformance Release 构建：`0 warning / 0 error`；
- CLI Conformance：`9/9 PASS`，包含 21 API 命令覆盖、显式 Snapshot、修改命令元数据、
  durable Derivation 终态等待、同一响应双渲染、退出码、无 Host 帮助、真实 Host 跨生命周期和引用图；
- 根解决方案 Release：`0 warning / 0 error`；
- 全部 17 个 PEP 测试程序：`194/194 PASS`（既有 16 套 `185/185` + CLI `9/9`）；
- CLI 两个项目 `dotnet format --verify-no-changes`：PASS；
- 本卡未登记根解决方案，未修改公共契约、Host、F-*、Store、Spike 或 Workbench 写集。
