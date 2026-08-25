# WI-PEP7-PRO-REVIEW-CLOSURE-001 — 外部 Pro 审查缺口收口

| 项目 | 内容 |
|---|---|
| 状态 | **IMPLEMENTED · FORMAL ACCEPTANCE IS COMMIT-SPECIFIC** |
| 输入 | ChatGPT Pro 对 `e0a3a1a6bbd9593c94ccbd2e5fb3b5f170176019` 的 `BLOCK`：P0=0、P1=8 |
| 授权 | [DR-PEP-013](../../decisions/DR-PEP-013.md) 范围；[DR-PEP-014](../../decisions/DR-PEP-014.md) Builder/Integrator/self-validation waiver |
| 角色声明 | 本卡只可报告 Builder 自验证，不得称为独立 Reviewer PASS |

## 1. 八项 Finding 与关闭条件

| ID | 实质问题 | 实施结论 | 机器关闭条件 |
|---|---|---|---|
| P1-01 | 已安装入口未接正式 Host/Trust | CLI/Workbench 必须验签独立 Host Profile；productctl 提供 trust bootstrap/status/update | 只用安装包入口完成 Build→Sign→Publish→Export→Trust→Install→Activate→Launch |
| P1-02 | accepted 后可换 Build Input/Profile | accepted request、request digest、`/derivation` fact 同时冻结 input/profile/adapter/toolchain 四摘要 | 重启 Host 配置漂移时失败关闭且不产生输出 |
| P1-03 | Adapter/工具链仅事后记录 | Build Profile 事前绑定 Adapter assembly 与 SDK/MSBuild/Roslyn/targets/tasks/packs 完整闭包 | 任一授权字节变化在启动子进程前拒绝；WiX/SignTool 显式传入并记录摘要 |
| P1-04 | 两事务卸载/重装不是回滚 | 同一 ProductCode 的 Windows Installer 小更新恢复旧业务载荷 | 提交前注入 1603 保留新完整；成功回滚为旧完整；无“零版本”窗口 |
| P1-05 | v2 MSI 内 manifest 仍为 1.0.0 | 每个版本独立生成 package manifest | MSI/ProductCode/HKCU/manifest/marker/载荷闭包一致 |
| P1-06 | launcher 与产品参数/身份不兼容 | 冻结 `--manifest [--self-test]` 与 `qivision.product-ready/v1` | launcher 等待 Ready，并精确核对 product/distribution；禁止测试直跑绕过 |
| P1-07 | Evidence Pack 不封闭 | 外层 ZIP 收纳 source archive、固定测试集、MSI、构建/签名/安装/启动原始证据 | 独立验证器复算全部文件、测试项目、身份关系与 package-only 链 |
| P1-08 | 删除证书未证明私钥零残留 | 显式删除证书和 CNG key；封口前后枚举证书与 `certutil -user -key` | 成功/失败清理后两份清单逐字节零差异，否则验收失败 |

## 2. 额外吸收的外部 P2

- Reference Product 与 Definition 统一为 `qivision.reference-product`；
- 固定 25 项 `test-program-manifest.json`，动态发现结果必须精确相等；
- 正式脚本强制 `-ExpectedCommit` 且要求完全干净的工作树；
- Reference Product 进入 self-contained 双包，离线启动不依赖预装 .NET；
- 输出目录在验收开始时清空，源码由 `git archive` 产生，不复用工作树 build 输出。

## 3. 正式证据

正式命令：

```powershell
tools/pep7-production-candidate/Invoke-Pep7ProductionCandidate.ps1 `
  -ExpectedCommit <exact-clean-head> `
  -RuntimePackCache <offline-cache> `
  -Wix <explicit-wix-path> `
  -SignTool <explicit-signtool-path>
```

验收产出 `pep7-d-evidence-<commit>.zip`、SHA-256 receipt 和 `evidence-pack.json`。归档只在只读验证器
`Test-Pep7EvidenceArchive.ps1` 通过后才报告 PASS。精确提交、测试总数、包摘要和归档摘要以该次生成证据为准，
不得在提交生成前伪填。

## 4. 保持 NOT_VERIFIED

- 商业证书链/HSM/生产 Root ceremony/RFC 3161；
- 独立 clean VM、all-users、企业策略、EDR、多 Windows 版本、Unicode/长路径矩阵；
- 真实突然断电后的 NTFS 元数据持久性；
- 正式业务子产品、License、C-PLUGIN、自动更新、服务和驱动；
- 独立 Reviewer PASS。

## 5. 写集与保护面

本卡只允许 PEP-7 已批准的 Host Profile、受控构建、Reference Product、Windows delivery、Lifecycle、
Evidence 与直接状态文档。不得修改 Camera Viewer、正式业务契约、License、C-PLUGIN、Platform Core、Runtime 或 Studio。

## 6. 精确提交正式验收加固

正式验收必须从 `git archive` 的无 Git 元数据源码副本执行。该路径额外暴露并关闭两项仅在隔离归档中可复现的问题：

- Windows delivery 不得在归档内调用 `git rev-parse`；源码提交身份只接受正式脚本注入的
  `QIVISION_PEP7_SOURCE_COMMIT`，缺失时失败关闭；
- Operation 终态可在 durable outbox 完全重放到 Event Store 之前短暂可见。PEP4 纵向验收必须按
  `NextEventSequence - 1` 经公共 API 等待事件流收敛，再比较 CLI 与 Workbench 的事件和制品身份；
  不得把短暂滞后误判为身份漂移，也不得放宽 durable outbox 产品语义。
- package-only 安装与离线启动通过后，Evidence Pack 必须在清除实时 export 和生命周期临时根之前，
  保存完整的已验证导出树及不可变已安装版本树；封闭验证器按 Distribution Manifest 逐载荷复算两侧
  SHA-256，命令回执或文件清单不得替代实际字节。
- Evidence Pack 同时保存证书 Store 与用户私钥容器清理前后的四份原始清单，并要求逐字节相等；
  六个 MSI 的版本化 package manifest 也独立归档并核对 installer version、payload version 与版本载荷文件，
  不接受仅在汇总 JSON 中声明通过。

第二项修复经相同 PEP4 Integration 套件连续 10 次复跑通过。最终正式结果仍只以冻结提交生成的外部 Evidence Pack
及其 SHA-256 receipt 为准，本节不预填尚未生成的提交或制品摘要。

## 7. 外部复审第二轮五项开放 P1 的关闭实现

ChatGPT Pro 对 `40821b830f370443c0d0d6c9a2747cc0d8ea2042` 的复审确认 P1-05、P1-06、P1-08
关闭，并将 P1-01、P1-02、P1-03、P1-04、P1-07 保持为开放。本轮仅处理这五项实质缺口：

| ID | 关闭实现 | 必须由新正式验收证明的结果 |
|---|---|---|
| P1-01 | 已安装 CLI 与 Workbench 通过统一 `ProductionHostLaunchPolicy` 要求“签名 Host Profile”或显式 `--internal-pilot` 二选一；生产包携带策略并禁止 internal pilot | 无 Profile 和显式 internal pilot 两种安装入口调用均失败；归档实际使用的 Host Profile、Build Profile、closure、trust root、signer pin 与 launch policy |
| P1-02 | `/derivation` 四摘要绑定在读取 Definition、Validate、Resolve、写 Plan 或 Materialize 前立即校验；后续 Build Request 只复用已校验绑定 | input/profile/adapter/toolchain 四种漂移分别失败，且无 Plan、staging、stage-output、workspace 或子进程副作用 |
| P1-03 | Adapter 外的 trusted bootstrap 先验签 Host Profile，再按签名 Build Profile/closure 对 Adapter、dotnet executable、固定 SDK 与全部必需根逐文件核验，之后才构造 Adapter；WiX 与 SignTool 由仓库内授权策略在首次执行前验摘要 | 篡改 Adapter、closure 或未验证 dotnet stub 均在执行前失败；正式日志记录并核对 WiX/SignTool 固定摘要与版本 |
| P1-04 | Authoring 与 Lifecycle Kit 的 v1/v2 包分别携带运行时实际读取的 `runtime-behavior.json`；v1 与 v2 的行为和摘要不同，rollback 包恢复 v1 字节 | 安装 v1 报告 v1；升级后报告 v2；注入 1603 后仍报告 v2；成功 rollback 后报告 v1；两产品均保存原始观察 JSON |
| P1-07 | Evidence Pack 增加包含目标提交及历史对象的 Git bundle，并由验证器从 bundle 重建 `git archive` 与源码 ZIP 对账；保留正式 flow 原始输入并复算 Host Profile 签名、Build/Profile/closure 摘要和 Distribution threshold signatures | 归档验证器可在隔离临时 clone 中解析目标 commit、tree 与父链；正式输入字节齐备；runtime pack cache 明确为外部构建依赖，不再声称 ZIP 可脱离该依赖从零重建 |

上述实现不得被称为独立 Reviewer PASS。关闭结论仍以新冻结提交执行完整 Windows 正式验收、只读归档验证器通过，
以及外部 Reviewer 对精确可取得提交和新 Evidence Pack 的复审为准。
