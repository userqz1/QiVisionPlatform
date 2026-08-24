# ADR-PEP7-C0-INSTALLER-001 — PEP-7 Windows 安装技术选择

| 项目 | 内容 |
|---|---|
| 状态 | **ACCEPTED IMPLEMENTATION DECISION · HUMAN-APPROVED ROLE WAIVER · BUILDER SELF-VERIFIED** |
| 上游授权 | [DR-PEP-013](../../../decisions/DR-PEP-013.md)、[DR-PEP-014](../../../decisions/DR-PEP-014.md) |
| 决定 | PEP7-C1 的 PEP Authoring 与 Product Lifecycle Kit 均使用 **MSI / WiX 5**；首版为两个独立的 per-user Windows x64 安装包 |
| 证据 | [安装器选择 Spike](../../../spikes/pep7-installer-selection/README.md)、[静态证据](../../../spikes/pep7-installer-selection/evidence/selection-result.json)、[MSI 生命周期证据](../../../spikes/pep7-installer-selection/evidence/msi-lifecycle-result.json) |
| 结论性质 | 依据 DR-PEP-014 的 Builder 自验证作出的 PEP-7 实施选择；不是独立 Reviewer PASS，也不是商业发布批准 |

## 1. 背景与驱动因素

PEP7-C0 必须对同一份 PEP Authoring（82 文件）和 Product Lifecycle Kit（14 文件）内容比较 MSIX 与
MSI/WiX。选择必须同时考虑：离线安装、企业侧载、CLI 可发现性、per-user/no-admin、升级、修复、显式回滚、
卸载残留、签名、日志，以及未来服务/驱动边界。自动更新、系统服务和驱动本身不在 PEP-7 范围内。

本决定不把“较现代”或“文件更小”当成架构依据。优先级是当前内部工程工具可验证、可恢复、可审计的安装生命周期。

## 2. 实测矩阵

| 维度 | MSIX | MSI / WiX 5 |
|---|---|---|
| 同一输入的静态内容闭包 | 两包均构建；解包后分别 `82/82`、`14/14` 路径/大小/SHA-256 一致 | 两包均构建；反编译 File 表分别 `82/82`、`14/14`；真实安装后业务文件逐项一致 |
| 当前用户离线安装 | 未形成可复现生命周期证据；无签名可执行包受 Publisher/OID、管理员或证书信任前置约束 | 非提升权限进程中，两产品均静默安装成功 |
| CLI/Workbench 可发现性 | 可通过 Manifest Alias 或 Package API 设计，但本 Spike 未验证；物理根由 Windows 管理 | 稳定安装根内的 CLI、Workbench、productctl、launcher 均实测存在；C1 再加机器可读产品登记 |
| 修复 | OS 包完整性机制存在，但本 Spike 未形成显式 repair 命令证据 | `/fa` 删除后精确恢复受管文件，两产品均通过 |
| 升级 | 支持版本更新，但签名身份和真实升级在本机保持 `NOT_VERIFIED` | `1.0.0 → 2.0.0` Major Upgrade，两产品均通过且业务内容不漂移 |
| 回滚 | `ForceUpdateFromAnyVersion` 等机制受 OS/策略影响，本 Spike 未验证 | 显式卸载 v2 后安装 v1，两产品均恢复 v1 版本标记与精确业务内容 |
| 卸载残留 | 原生卸载能力存在，未形成本轮可复现结果 | 两产品卸载后安装根不存在 |
| 日志 | AppxDeployment 事件/ActivityId | 每一步使用 `msiexec /l*v`，日志路径由验收装置持有 |
| 单用户/全用户 | signed per-user 与 provisioning/all-users 具有不同信任/权限路径，首轮未闭合 | 当前 per-user/no-admin 已闭合；dual-purpose/all-users 留作后续独立决定 |
| 服务/驱动演进 | MSIX 服务受 OS 版本与权限约束，驱动安装不受支持 | WiX 可继续作为未来 Bootstrapper 输入；但服务/驱动仍须新 DR，不能借本决定提前解锁 |

MSIX 没有被判为“不安全”或“不可用”。它的隔离、干净卸载和 Windows 包身份仍有价值；本轮不选择它，是因为
PEP-7 的两个内部工程产品更依赖稳定 CLI 根、显式 repair/rollback、详细 MSI 日志和可在当前机器上复现的
per-user/no-admin 生命周期。微软也明确区分了 unsigned executable MSIX 的管理员/特殊 OID 前置、MSIX 功能的
OS 版本矩阵，以及服务/驱动限制：

- [Create an unsigned MSIX package](https://learn.microsoft.com/en-us/windows/msix/package/unsigned-package)
- [MSIX features and supported platforms](https://learn.microsoft.com/en-us/windows/msix/supported-platforms)
- [MSIX Packaging Tool known issues](https://learn.microsoft.com/en-us/windows/msix/packaging-tool/tool-known-issues)
- [Windows Installer `msiexec` repair and logging](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/msiexec)
- [Windows Installer per-user selection](https://learn.microsoft.com/en-us/windows/win32/msi/single-package-authoring)

## 3. 对 PEP7-C1 的约束

1. 必须产出两个 MSI，产品代码与安装根不得混用：`qivision-pep-authoring` 与
   `qivision-product-lifecycle-kit`。
2. 首版固定 per-user、无需提升权限；安装根必须位于用户本地应用数据下的稳定 QiVision 产品目录。
3. 每个产品必须有稳定 `UpgradeCode`；每个版本使用不同 `ProductCode`；Component GUID 必须对同一路径稳定。
4. 必须写入机器可读的 HKCU 产品登记：product code、version、install root、CLI/Workbench/tool entry path；不得默认修改 PATH。
5. 必须支持静默安装、`/fa` 修复、Major Upgrade、显式 v2→v1 回滚流程和卸载，并保留逐步 verbose log。
6. C1 的正式输入必须是 `win-x64 --self-contained` 干净构建，不得复用本 C0 的 framework-dependent Pilot ZIP。
7. 全部适用 PE 与 MSI 必须分别执行 Authenticode 签名和验证；MSI 签名不得代替 PEP Manifest trust。
8. Acceptance/self-signed 根只能标记 acceptance；真实商业证书链、RFC 3161 时间戳和 all-users 安装继续
   `NOT_VERIFIED`。
9. WiX ICE 本机因 `WIX0217` 保持 `NOT_VERIFIED`；C1 的干净环境验收必须重新执行并关闭，不能继承本轮空白。
10. 安装器只能安装 Authoring 或 Lifecycle Kit 自身；不得携带 Forge 到派生产品根，也不得解锁自动更新、服务或驱动。

## 4. 结果与复查触发器

选择 MSI/WiX 会增加组件 GUID、升级代码、日志和 Windows Installer 规则的维护成本；回报是当前所需生命周期已能
机械验证。出现以下任一情况时必须新建 ADR，不得原地把本结论改成“MSIX”：

- 商业分发要求 Microsoft Store/MSIX 企业策略或 Windows 包身份成为硬门；
- 目标产品不再需要稳定外部 CLI 根与显式 MSI repair；
- signed MSIX 在干净环境完成与本矩阵等价的安装、升级、回滚和诊断证据；
- 需要系统服务、驱动、all-users provisioning 或自动更新。
