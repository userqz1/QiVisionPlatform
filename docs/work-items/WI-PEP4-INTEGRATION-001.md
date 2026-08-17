# WI-PEP4-INTEGRATION-001 — CLI / Workbench 同一模型纵向验收

| 项目 | 内容 |
|---|---|
| 状态 | **实现与全量自检完成；待本地合并，不推送** |
| Builder / Integrator | Codex（用户因 Claude 额度不足明确要求接管剩余工作） |
| 基线 | `main@7708e1e1bcb171860f53132b7f7330b35ecdd373` |
| 分支 | `codex/pep4-integration-001` |
| 批准依据 | [DR-PEP-009](../../decisions/DR-PEP-009.md)、[PEP-4 开工卡](WI-PEP4-START-CLOSURE-001.md) §5 |

## 1. 写集

```yaml
write_set:
  - QiVisionPlatform.sln
  - pep-dotnet/tests/QiVision.Pep.Pep4.Integration/**
  - docs/work-items/WI-PEP4-INTEGRATION-001.md
  - docs/work-items/WI-PEP4-START-CLOSURE-001.md
  - docs/work-items/WI-PEP4-CLI-001.md
  - docs/work-items/WI-PEP4-WORKBENCH-001.md
  - docs/work-items/README.md
  - docs/pep/README.md
protected:
  - pep-dotnet/contracts/**
  - decisions/**
  - pep-dotnet/src/**
  - identity Golden
```

根解决方案只做项目登记；本卡不修改 CLI、Workbench、Application、F-*、Store 或公共契约生产代码。

## 2. 同一模型验收

1. CLI 创建 Definition，CLI 与 Workbench 对同一文件根读取相同 source revision、semantic digest
   与 Catalog snapshot；
2. 两端 validate/resolve 的输入摘要、Finding、冲突集、Plan 摘要与规范字节逐项一致；
3. Workbench 启动派生，CLI 与 Workbench 读取同一 Operation、完整 EventId 序列、类型化 Record、
   Candidate 与 Manifest；全部公开 Artifact 摘要为可往返的 64 位十六进制摘要；
4. 派生后 Distribution 仍为空；只有显式 Publish 才出现 binding。同一 idempotency key 从另一前端
   重放得到相同 OperationId / PublicationId，binding 逐字段一致；不新增 Receipt DTO；
5. Processor 停止期间接受派生后，Workbench 持久化取消请求并关闭；重新打开同一根时仍观察
   `cancel_requested`，不得把关闭冒充成功；
6. 对 CLI 与 Workbench 产品程序集同时检查 AssemblyReference 与 TypeReference，禁止 F-*、Storage
   或 Spike Mock 依赖。

## 3. 根解决方案登记

Integrator 统一加入：

- `QiVision.Pep.Cli` 与 `QiVision.Pep.Cli.Conformance`；
- `QiVision.Pep.Workbench` 与 `QiVision.Pep.Workbench.Conformance`；
- `QiVision.Pep.Pep4.Integration`。

## 4. 验证记录

- 根解决方案 Release：`0 warning / 0 error`；
- PEP4-D：`4/4 PASS`；
- 全部 19 个 PEP 测试程序：`225/225 PASS`；
- 其中 Workbench：`26/26 PASS`，包含 20 张真实离屏渲染、10 页键盘声明门、两个受控负向门
  与 1000 项虚拟化测量；
- CLI：`9/9 PASS`；Storage：`20/20 PASS`；PEP-3 纵向回归：`4/4 PASS`。

## 5. 角色与批准边界

F-CLI 的精确候选已由 Claude 独立审查 PASS。Workbench 原实现由 Codex 发现三项 P1，随后 Codex
按用户指令实施修复；由于 Claude 额度不足，本轮没有把 Codex 的修复自检伪装成独立 Reviewer PASS。
用户随后明确要求 Codex 完成全部剩余编码，因此本卡由同一 Codex 会话承担 Builder、Integrator 与
最终回归执行者。此例外不改变长期双人审查规范，也不解锁 PEP-5。

PEP-4 完成只表示内部母产品第一阶段的 Host、CLI、Workbench 与批准 Mock 链路闭环；真实签名、
License、C-PLUGIN、真实构建工具链、正式子产品与 PEP-5 均保持未批准。
