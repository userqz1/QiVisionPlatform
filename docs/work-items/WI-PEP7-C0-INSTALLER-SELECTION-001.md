# WI-PEP7-C0-INSTALLER-SELECTION-001 — Windows 安装器比较与选择

| 项目 | 内容 |
|---|---|
| 状态 | **IMPLEMENTED · HUMAN-APPROVED ROLE WAIVER · BUILDER SELF-VERIFIED** |
| 输入基线 | `main@e2d2f4fac2a6dc13240bef803cf136e8fc838d53`；PEP7-A/B1/B2 已本地合并 |
| 授权 | [DR-PEP-013](../../decisions/DR-PEP-013.md)、[DR-PEP-014](../../decisions/DR-PEP-014.md)；PEP7-C0 |
| 输出 | [ADR-PEP7-C0-INSTALLER-001](../architecture/decisions/ADR-PEP7-C0-INSTALLER-001.md)：C1 选择 MSI/WiX 5 per-user 双包 |
| 自验证性质 | Codex Builder/Integrator 自验证；不是独立 Reviewer PASS；未推送远程 |

## 1. 写集

```yaml
write_set:
  - spikes/pep7-installer-selection/**
  - docs/architecture/decisions/ADR-PEP7-C0-INSTALLER-001.md
  - docs/work-items/WI-PEP7-C0-INSTALLER-SELECTION-001.md
  - docs/work-items/README.md
  - docs/pep/README.md
read_only:
  - decisions/DR-PEP-013.md
  - decisions/DR-PEP-014.md
  - docs/work-items/WI-PEP7-PRODUCTION-CANDIDATE-START-CLOSURE-001.md
protected:
  - pep-dotnet/src/**
  - product-dotnet/**
  - contracts/**
  - decisions/**
  - QiVisionPlatform.sln
```

## 2. 执行结果

1. 输入只接受源提交 `478dcc0` 的 Authoring/Lifecycle Pilot ZIP，先核对固定 SHA-256；
2. Windows SDK MakeAppx 与 WiX 5.0.2 对相同输入各构建两种格式；MSIX 解包内容 `82/82`、`14/14`
   精确一致，MSI File 表计数精确一致；
3. 新增可重复 MSI 生命周期探针，在**非提升权限进程**中对两个产品分别执行：
   `install v1 → exact repair → upgrade v2 → explicit rollback v1 → uninstall`；
4. 两产品每个阶段均对原始业务文件按路径、大小、SHA-256 比对；升级/回滚用安装器私有版本标记判定，标记不算入
   原始内容闭包；
5. 两个安装根卸载后均不存在；全部生命周期日志只留在未跟踪的临时输出目录；
6. MSIX 的无签名安装被 Windows 以 Publisher/unsigned namespace 拒绝；临时签名侧载未形成稳定证据，故保持
   `NOT_VERIFIED`，没有把它升级为 MSIX 产品缺陷；
7. WiX ICE 因本机 Windows Installer 验证服务返回 `WIX0217` 保持 `NOT_VERIFIED`；构建与真实安装本身通过。

## 3. Builder 自验证

- 选择 Spike：`PEP7_INSTALLER_SELECTION_SPIKE_PASS`；
- MSI 双产品生命周期：`PEP7_MSI_LIFECYCLE_PROBE_PASS`；
- 证据 JSON 可解析，输入、工具和所有包均有 SHA-256；
- MSI 实际流程发生在 current-user、non-elevated 上下文；测试包和安装根在脚本 `finally` 中清理；
- 临时 MSIX 证书探针结束后确认：测试 Appx 包不存在、临时证书计数为 0；
- 不修改 PEP 代码、公共契约、Golden、正式 Product Lifecycle 或根解决方案；
- 不声称商业签名、MSIX Certification、clean VM、all-users 或服务/驱动已验证。

以上是 DR-PEP-014 允许的 Builder 自验证，不是独立 Reviewer PASS。

## 4. C1 解锁边界

C0 只选择安装技术。PEP7-C1 现在可按 ADR 实现 self-contained 双 MSI 与 Authenticode；它不得复用本 Spike
的 Pilot 二进制、临时身份、固定绝对工具路径或 package hash，也不得提前宣称商业发布。
