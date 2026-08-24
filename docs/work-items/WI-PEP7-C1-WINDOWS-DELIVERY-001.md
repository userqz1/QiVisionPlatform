# WI-PEP7-C1-WINDOWS-DELIVERY-001 — Windows 自包含双包与安装生命周期

| 项目 | 内容 |
|---|---|
| 状态 | **IMPLEMENTED · BUILDER SELF-VERIFIED · MERGE PENDING** |
| 授权 | [DR-PEP-013](../../decisions/DR-PEP-013.md)、[DR-PEP-014](../../decisions/DR-PEP-014.md) |
| 安装技术 | [ADR-PEP7-C0-INSTALLER-001](../architecture/decisions/ADR-PEP7-C0-INSTALLER-001.md)：MSI / WiX 5、Windows x64、per-user |
| 基线 | `main@8058edceec328036ea950876f78b5ff5780bf0c5` |
| 角色说明 | Codex Builder/Integrator 自验证；不是独立 Reviewer PASS |

## 1. 交付范围

本卡只关闭 PEP7-C1：用受控本地 runtime pack 缓存干净发布四个 `win-x64 --self-contained` 应用，形成
PEP Authoring 与 Product Lifecycle Kit 两个独立 MSI，并验证签名、安装、修复、升级、显式回滚、卸载和离线入口。
不包含商业证书、RFC 3161 时间戳、all-users、自动更新、服务、驱动或真实子产品。

正式入口：

- `tools/pep7-windows-delivery/Invoke-Pep7SelfContainedBuild.ps1`
- `tools/pep7-windows-delivery/Invoke-Pep7WindowsDelivery.ps1`
- `tools/pep7-windows-delivery/runtime-pack-provenance.json`

## 2. 构建与来源闭包

1. SDK 固定 `10.0.302`，RID 固定 `win-x64`，runtime pack 固定 `10.0.10`。
2. 三个 NuGet runtime pack 必须同时通过文件大小、SHA-256 和 NuGet Author/Repository 签名验证；来源清单记录官方
   flat-container URL。CRL 服务器离线造成的撤销状态 warning 不冒充在线撤销证明。
3. restore 只允许显式本地缓存源；输出根先验证位于仓库 `out/` 后清空，不复用旧发布物。
4. CLI/Workbench 的可执行 ProjectReference 发布冲突通过“RID build 后同一图 `--no-build` publish”关闭，不关闭重复输出错误门。
5. 最终自包含闭包为 1054 个文件；Authoring 必含 CLI、Workbench 与两处 Mock Build Runner，Lifecycle Kit 必含
   productctl 与 launcher。每个安装载荷内的 `package-manifest.json` 记录逐文件路径、大小与 SHA-256。

## 3. 安装与签名不变量

- 两产品使用不同 ProductCode、UpgradeCode、安装根与 HKCU 登记；v1/v2 ProductCode 不同，同路径 Component GUID 稳定。
- 安装根固定在 `%LOCALAPPDATA%\QiVision\<product-id>`，不默认修改 PATH。
- HKCU 登记必须给出产品 ID、ProductCode、版本、安装根及所属 CLI/Workbench/tool 入口。
- 只签 QiVision 自有 PE；Microsoft/.NET 文件保持原厂字节。临时 acceptance 私钥不可导出，只存在
  `CurrentUser\My`，完成或失败均由 `finally` 删除。
- SignTool 对 Unicode MSI 路径存在 ANSI 行为，因此仅将待签文件复制到 ASCII 临时目录签名，再逐字节回写；临时目录必删。
- acceptance 自签不宣称商业信任链。每个产物必须回读精确 signer thumbprint；PE 另以单字节篡改得到
  `HashMismatch` 的负向控制证明摘要门真实生效。
- 标准 ICE 全部执行。仅抑制 ICE38/ICE64/ICE91：本卡明确固定 LocalAppData per-user，且真实卸载已证明文件、目录和
  HKCU 登记零残留；这些规则面向可漫游 profile 或可能切换 per-machine 的假设不适用于本包。

## 4. Builder 自验证结果

| 验收 | 结果 |
|---|---|
| 三个 runtime pack 大小/SHA-256/NuGet 双签名 | PASS |
| 离线-only restore 与四应用自包含发布 | PASS，1054 文件 |
| PEP Authoring 安装/内容/登记/CLI/Workbench 十页渲染 | PASS |
| Product Lifecycle Kit 安装/内容/登记/双入口启动 | PASS |
| 两产品 `/fa` 精确修复 | PASS |
| 两产品 Major Upgrade `1.0.0 → 2.0.0` | PASS |
| 两产品显式回滚 `remove v2 → install v1` | PASS |
| 两产品卸载后安装根与 HKCU 登记 | PASS，零残留 |
| QiVision 自有 PE + 四个 MSI acceptance Authenticode | PASS；商业链 NOT_VERIFIED |
| Component GUID 稳定、标准 ICE（限定三项抑制） | PASS |
| 临时 acceptance 证书残留 | 0 |
| 根解决方案 Release | 0 warning / 0 error |
| 24 个正式测试程序 | 284/284 PASS |

精确包哈希与工具哈希见 [C1 证据](../evidence/pep7-c1/windows-delivery-evidence.json)。本地 `out/` 中的 MSI
是可删除构建产物，不提交 Git；证据与脚本足以从受控 runtime pack 缓存重建。PEP7-D 必须在隔离验收环境重新生成，
不得把本次工作树产物直接冒充 clean-machine 证据。

## 5. 停止条件与后续

PEP7-C1 完成后只解锁 PEP7-D。以下保持 `NOT_VERIFIED`：商业证书链、时间戳、all-users、自动更新、服务、驱动以及
真正 clean VM。任何一项需要扩大范围时必须新建 Decision Record；不得借 C1 暗中解锁。
