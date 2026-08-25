# WI-PEP7-PRODUCTION-CANDIDATE-START-CLOSURE-001 — PEP 生产候选开工收口

| 项目 | 内容 |
|---|---|
| 状态 | **PEP-7 IMPLEMENTED · EXTERNAL PRO P1 REMEDIATION COMPLETE · ACCEPTANCE IS COMMIT-SPECIFIC** |
| 输入基线 | `main@4e89618e63893a5816d01cc2f6d8f46b1c5b9f68`；内部 Pilot 双包、package-only 验收与 `269/269` 全回归已闭合 |
| 目的 | 把 PEP 从“Mock 内部试用就绪”推进到 Windows x64、离线可验证、可安装的生产工程候选；不开始 Camera Viewer 或其他正式子产品 |
| 审查级别 | `F3-Security`：公共机器契约、密钥边界、构建隔离、供应链来源、安装信任和故障恢复 |
| 审批卫生 | [DR-PEP-013](../../decisions/DR-PEP-013.md) 批准范围；[DR-PEP-014](../../decisions/DR-PEP-014.md) 授权 A～D 的 Builder/Integrator 自验证。外部 Pro 对 `e0a3a1a…` 的 8 项 P1 由 [WI-PEP7-PRO-REVIEW-CLOSURE-001](./WI-PEP7-PRO-REVIEW-CLOSURE-001.md) 收口；证据不得称为独立 Reviewer PASS |

## 1. 为什么 PEP-7 是下一步

PEP-6 与随后 package-only 收口已经证明：PEP Authoring 和 Product Lifecycle Kit 能被独立移交，两个 Mock
Distribution 可以安装、切换、回滚并在 PEP 离线时启动。它尚不能证明“可以生产正式软件产品”，因为：

1. `ForgeHost` 仍硬接 `FixedFixtureBuildExecutor` 与 `MockSha256Signer`；
2. `DistributionPackager` 和产品侧 `ExportVerifier` 只接受 `mock.pep3`，Signer 自己声明 `trusted/production`，
   这不是可信的信任裁决边界；
3. 构建没有不可变源码输入、工具链身份、隔离策略和可复算来源证明；
4. PEP Authoring/Lifecycle Kit 是 framework-dependent ZIP，不是操作系统可验证的安装包；
5. 当前验收没有密钥轮换、撤销/过期、降级/冻结攻击、构建输入漂移和全新机安装证据。

PEP-7 只关闭这些母产品生产工程缺口。正式 License、C-PLUGIN、真实业务子产品和自动更新继续保持锁定。

## 2. 采用哪些成熟机制，哪些不冒充

| 参照 | 吸收的机制 | 明确不冒充 |
|---|---|---|
| [SLSA v1.2](https://slsa.dev/spec/v1.2/) | 构建输入、builder identity、执行参数、输出 subject 与 provenance 分离；来源必须由构建服务产生 | 第一版不宣称达到某个 SLSA Level，除非逐条满足对应要求并有独立评估 |
| [TUF roles/metadata](https://theupdateframework.io/docs/metadata/) | 信任根/目标签名职责分离、阈值、单调版本、过期与抗回滚/混搭设计 | 不自写“半套 TUF”并宣称兼容；若采用 TUF 名称，必须使用明确 POUF 和 Conformance |
| [Sigstore Bundle](https://docs.sigstore.dev/about/bundle/) | 可移交验证包应携带离线验签所需材料 | 第一版不依赖公共 OIDC、Transparency Log 或联网验证，也不宣称 Sigstore 兼容 |
| [Microsoft SignTool](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool) | Windows PE/安装包 Authenticode、SHA-256、明确退出码和证书链验证 | Authenticode 不替代 PEP Distribution Manifest 的产品身份签名 |
| [Microsoft Authenticode timestamp guidance](https://learn.microsoft.com/en-us/windows/win32/seccrypto/time-stamping-authenticode-signatures) | 对商业发布使用 SHA-256 与 RFC 3161 时间戳 | 没有时间戳服务或可信时间证据时不得宣称长期有效 |
| [Microsoft Windows distribution guidance](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/choose-distribution-path) | MSIX/企业侧载、直接分发与签名要求作为安装技术比较输入 | PEP-7 候选不预先假定 MSIX、MSI/WiX 或 EXE 哪个必胜，先以实测选择 |

### 2.1 本机只读工程预检（不构成技术选择）

在基线工作树上确认 Windows SDK `10.0.26100.0` 的 x64 `signtool.exe`、`makeappx.exe`、`makepri.exe`
存在，WiX CLI 为 `5.0.2`。对 Authoring CLI、Workbench、productctl、launcher 执行
`dotnet publish -r win-x64 --self-contained true --no-restore` 时，四者均以 `NETSDK1047` 失败：现有
`project.assets.json` 没有 `win-x64` target。该结果说明 C0/C1 必须把 RID restore 来源、锁定版本和缓存哈希纳入
Build Profile/Evidence，不得在正式验收中临时联网下载。候选阶段未下载依赖，也未修改项目文件。

## 3. 候选决定

### 3.1 PEP7-A：信任裁决与签名封套

新增版本化机器对象，具体字段由单一 Contract Editor 落地：

- `qivision.signature-envelope/v1`：被签投影 ID、精确字节摘要、算法、key ID、签名和必要验证材料；
- `qivision.trust-root/v1`：信任域、root generation、角色、key、threshold、有效期与上一代摘要；
- `qivision.trust-update/v1`：旧 root threshold 与新 root threshold 双重授权的轮换/撤销；
- `qivision.verification-report/v1`：密码学有效、角色授权、策略信任、时间状态和失败原因分开表达；
- `qivision.build-provenance/v1`：与 §3.2 共用的构建来源证明。

硬规则：

1. `ISigner` 只返回签名与 signer identity，不得返回或决定 `trusted/production`；信任只由目标机持有的
   `ITrustPolicyVerifier` 对精确封套和本地 trust root 裁决；
2. Manifest v1 Mock 格式保持可读，只能进入 `internal-pilot` trust domain；正式 profile 必须使用新封套，
   不得只把 `mock` 字符串改名；
3. 私钥不得进入仓库、Definition、Plan、日志、CLI 参数、Build Record 或 Distribution；生产 Provider 必须通过
   OS 证书存储、HSM/托管签名服务等不可导出密钥边界调用；
4. 第一实现允许用隔离的 acceptance root 验证接口与轮换，但必须标记 `acceptance`，不得标记 commercial；
5. productctl 在公开版本目录前必须完成 Manifest、payload、签名封套、root generation、角色 threshold、过期和
   rollback 检查；失败保留证据且零激活；
6. root generation 只增不减；信任更新必须由旧/新 root 双向授权。目标机未取得新信任元数据时，离线撤销
   不可能即时生效，界面与报告必须如实显示本地 trust generation；
7. Windows PE/安装包 Authenticode 与 PEP Manifest 信任是两道独立门，任一适用门失败都阻断正式 profile。

### 3.2 PEP7-B：受控真实构建与来源证明

真实构建不等于允许 Definition 传任意命令。候选公共面为：

- `qivision.build-input/v1`：不可变、内容寻址的源码/资产快照及其来源；
- `qivision.build-profile/v1`：profile ID/version、目标、固定 adapter、工具链身份、网络/环境策略、输出清单；
- `qivision.build-execution-request/v2`：只引用精确 Plan、input、profile 和 target，不含 shell、绝对宿主路径或秘密；
- `qivision.build-provenance/v1`：builder identity、input/profile/toolchain digest、开始/结束、结果与 output subjects。

执行规则：

1. Host 配置把批准的 profile 映射到固定 `IBuildToolAdapter`；Definition/CLI/Workbench 不能提供 executable、
   command line、脚本或继承宿主环境；
2. 每次构建使用新的受控 workspace；输入展开拒绝路径逃逸/reparse/大小写碰撞；环境变量使用 allowlist；
   网络默认关闭，确需网络的 profile 必须另行批准；
3. 工具链版本与 adapter binary 必须有可验证身份；stdout/stderr 作为受控诊断制品，秘密必须先脱敏；
4. 产物只能经 `IStagingArtifactStore` 进入后续 Package；声明外文件、缺失输出和摘要漂移失败关闭；
5. cancel、进程树、PID+启动身份、owner fence 与 process_lost 继续沿用 PEP-3/4 已批准纪律；
6. 第一适配器只构建仓库内的零业务 Reference Product，用于证明真实编译/发布，不宣称支持 C++、Qt、相机或
   任意第三方 SDK；CMake/MSBuild 等 adapter 后续逐个立项。

### 3.3 PEP7-C：可安装的 Windows x64 交付

PEP Authoring 与 Product Lifecycle Kit 继续是两个产品边界。两者均必须：

- 生成 `win-x64` self-contained 制品，不要求目标机预装 .NET；
- 对全部适用 PE 文件和最终安装包执行 Authenticode 验证；
- 安装、升级、修复、回滚和卸载均有明确产品代码、版本、安装根和日志；
- 不在目标机写入 PEP 私钥，不把 Forge 带入派生产品安装根；
- 通过新建 Windows 用户/干净 VM 或等价隔离环境的 package-only 验收。

PEP7-C0 必须用同一内容比较 MSIX 与 MSI/WiX（或经批准的第三候选）：离线安装、企业侧载、CLI 可发现性、
全用户/单用户、升级/回滚、卸载残留、签名、日志、无管理员场景和未来服务/驱动边界。选择结果另形成 ADR；
在证据前不锁安装技术。自动/联网更新、系统服务和驱动安装不在本轮。

### 3.4 PEP7-D：生产候选纵向验收

从干净 source commit 开始，以不可变 input/profile 驱动真实 adapter，产生 provenance、正式 profile 签名封套、
发布、双包安装和离线产品生命周期。必须覆盖：

1. 同输入/profile/toolchain 的身份与 provenance 稳定，任一输入或工具链变化可观察；
2. 错误 key、错误角色、threshold 不足、root 回退、过期、撤销、payload/封套篡改全部失败关闭；
3. 签名后崩溃、发布后崩溃、安装/升级/回滚崩溃只收敛到旧完整或新完整状态；
4. 将 PEP root、源码输入和签名服务全部置为不可访问后，已安装 Reference Product 仍离线启动；
5. 清洁构建、逐文件/ZIP/安装包哈希、provenance、签名/时间戳报告、安装日志与全回归进入同一 Evidence Pack。

## 4. 实施波次与门

| 波次 | 内容 | 解锁条件 | 完成门 |
|---|---|---|---|
| PEP7-A | 五类机器契约、Golden、Trust/Signer/Build Ports 迁移方案 | DR-PEP-013 Human Approval | 正/负向向量、旧 Mock 兼容、冻结身份影响清单 |
| PEP7-B1 | Trust verifier、acceptance key provider、Product Lifecycle fail-closed 接线 | A PASS | 轮换/撤销/过期/threshold/rollback Conformance |
| PEP7-B2 | Build input/profile store、受控 adapter、provenance、Reference Product | A PASS；与 B1 写集互斥 | 真实子进程、网络/环境/路径负向与恢复 Conformance |
| PEP7-C0 | MSIX 与 MSI/WiX 安装 Spike | A PASS | 同一测试矩阵；只产 ADR 候选，不产商业承诺 |
| PEP7-C1 | self-contained 双包、选定安装器、Authenticode 接线 | B1 + C0 决定 | 干净环境安装/升级/修复/卸载与签名验证 |
| PEP7-D | 全纵向生产候选验收 | B1/B2/C1 齐备 | §3.4 全部通过、全回归、Evidence Pack |

DR-PEP-013 最初只解锁 PEP7-A；随后 DR-PEP-014 以精确角色 Waiver 解锁 A～D 的 Builder/Integrator 自验证。
实施仍遵守原顺序：C1 等待 C0 选择记录，D 等待 B1/B2/C1 齐备且不得引入新生产语义。

## 5. 写集与保护面

```yaml
write_set:
  - decisions/DR-PEP-013.md
  - docs/work-items/WI-PEP7-PRODUCTION-CANDIDATE-START-CLOSURE-001.md
  - docs/work-items/README.md
  - docs/work-items/uml/pep7/**
  - docs/pep/README.md
read_only:
  - decisions/DR-PEP-001.md
  - decisions/DR-PEP-005.md
  - decisions/DR-PEP-010.md
  - decisions/DR-PEP-011.md
  - decisions/DR-PEP-012.md
  - docs/pep/**
  - pep-dotnet/**
  - product-dotnet/**
protected:
  - pep-dotnet/**
  - product-dotnet/**
  - contracts/**
  - decisions/DR-PEP-001.md
  - decisions/DR-PEP-005.md
  - decisions/DR-PEP-010.md
  - decisions/DR-PEP-011.md
  - decisions/DR-PEP-012.md
```

后续每个波次使用独立 Work Item 和精确写集。开工候选不授权生产代码修改。

## 6. 不批准项

- 正式 License、C-PLUGIN、Standalone Service、远程 Forge/云构建；
- Camera Viewer、2D、DNN、3D 或 OEM 正式产品代码；
- 自动/联网更新、系统服务、驱动、文件关联、遥测上传；
- Linux/ARM64 安装承诺、长期数据库/制品库迁移；
- 把 acceptance/self-signed key、开发证书或测试时间戳写成 commercial/production trust；
- 声称 TUF、Sigstore、SLSA Level、MSIX Certification 或商业发布已满足而没有对应 Conformance/外部证据；
- 修改既有 Product Definition、Plan、Record、Candidate 身份 Golden 或发布原子性，除非 DR 明确逐项列出。

## 7. UML 2.0 视图

- [用例图](./uml/pep7/PEP7_Use_Case.puml)
- [组件图](./uml/pep7/PEP7_Component_Diagram.puml)
- [信任静态关系图](./uml/pep7/PEP7_Trust_Class_Diagram.puml)
- [安全发布时序图](./uml/pep7/PEP7_Secure_Release_Sequence.puml)
- [Distribution 状态机](./uml/pep7/PEP7_Distribution_State_Machine.puml)
- [部署图](./uml/pep7/PEP7_Deployment_Diagram.puml)

图用于导航；本文件编号条款和后续机器 Schema/Conformance 才是规范依据。

## 8. 停止条件与 Done

停止条件：未获 Human Approval 就改公共签名/构建/安装语义；私钥落盘到仓库/包/日志；任意命令执行；
Signer 自报 trusted；目标机隐式信任新 root；降级、过期、撤销或验证失败仍安装/激活；用 Mock 结果冒充正式。

- [x] 缺口均有当前代码事实来源
- [x] 成熟机制与“不宣称兼容”边界成文
- [x] 用例、静态、组件、时序、状态、部署六类 UML 2.0 视图齐备
- [x] 波次、保护面、Conformance 和停止条件成文
- [x] DR-PEP-013 绑定精确候选并获 Human Approval
- [x] PEP7-A～D 完成；每个候选提交由 `-ExpectedCommit`、固定 25 项测试清单和封闭 Evidence Archive 独立约束
- [x] 外部 Pro 对 `e0a3a1a…` 的 8 项 P1 已进入机器关闭路径；精确自验证数字和摘要以对应提交生成的 Evidence Archive 为准
- [x] 未修改生产代码、未推送远程
