# WI-PEP5-START-CLOSURE-001 — 可安装 Mock Distribution 端到端收口候选

| 项目 | 内容 |
|---|---|
| 状态 | **APPROVED；PEP-5 与第一阶段本地收口完成**；批准见 [DR-PEP-010](../../decisions/DR-PEP-010.md)，实现树合并于 `main@91becb9e74bfdc132ea9e1b0f48acbf622a2bf17` |
| 输入基线 | `main@17ecde6af617114581df6e8ebf6f87da0d89c6ab`；PEP-4 已完成本地实现与回归 |
| 目的 | 冻结 PEP-5 的最小公共导出面、可启动夹具、实施波次和离线验收；不批准正式子产品 |
| 审查级别 | `F3`：公共 API、文件系统安全边界、部署与阶段解锁 |

## 1. 开工判断与真实缺口

PEP-4 已证明 CLI 与 Workbench 经同一 `IForgeApplication` 观察一致的 Definition、Plan、Operation、
Record、Candidate、Manifest 与发布 binding；但尚未证明第一阶段最后一个产品事实：**PEP/Forge 全部
停止且内部资产库不可访问时，导出的 Mock Distribution 仍能独立启动。**

基线存在四个可机械复现的缺口：

1. 公共 API 不能把已发布 Candidate 导出成安装目录；CLI 与 Workbench 若读取 Candidate Store 或解析
   内部包，就会形成两套私有导出器；
2. `QiVision.Pep.MockBuildRunner` 以固定文本冒充 `bin/mock-camera-viewer.exe`，该字节不可执行；
3. 尚无原子导出、目的目录幂等、reparse/path escape、防覆写和崩溃窗口契约；
4. PEP4-D 证明了前端共享同一模型，却未让两个前端各自完成
   Definition→Derivation→Publish→Export→离线启动闭环。

PEP-5 不是正式相机产品开发；它只关闭第一阶段“母产品能产出可脱离母产品运行的交付物”这一部署边界。

## 2. UML 2.0 与架构视图

本卡遵循 [QiVision UML 2.0 图示规范](../architecture/QiVision_UML2_图示规范_v1.0.md)并补充 4+1 的
开发视图、过程视图和物理视图：

- [组件图](./uml/pep5/PEP5_Component_Diagram.puml)：前端、Application API、导出端口与模块依赖；
- [导出时序图](./uml/pep5/PEP5_Export_Sequence.puml)：幂等、验证、刷盘与原子可见顺序；
- [离线部署图](./uml/pep5/PEP5_Offline_Deployment.puml)：导出时 PEP 在线、验收时 PEP 离线。

图只重述本卡条款；发生歧义时，以接口结构、不变量与可执行验收为准。

## 3. 候选范围与非范围

候选范围：

- 第 22 项 `IForgeApplication.ExportDistributionAsync` 公共操作；
- 一个共享且可替换的 Distribution Exporter 基础设施适配器；
- 一个零 PEP 依赖、可真实启动的 Mock Distribution Fixture；
- CLI 与 Workbench 的显式导出入口；
- 两个独立根上的全链离线验收与负向安全验证。

不批准：正式 2D/相机/DNN/3D/OEM 子产品；真实签名、密钥、License、C-PLUGIN；商业安装器、升级器、
卸载器、自动更新、自包含运行时；Linux/ARM64 安装承诺；远程 Forge/制品服务；长期数据库；自动发布或
自动导出；覆盖/合并/递归删除已有非匹配目录；Platform Core、Runtime、Studio、五项长期契约、身份
Golden、Manifest 投影或 PEP-3 发布原子性的修改；以及顺手关闭 Workbench 已登记的四项 P2 缺口。

## 4. 写集（机器可读）

```yaml
write_set:
  - decisions/DR-PEP-010.md
  - docs/work-items/WI-PEP5-START-CLOSURE-001.md
  - docs/work-items/README.md
  - docs/pep/README.md
  - docs/work-items/uml/pep5/**
read_only:
  - docs/pep/QiVision_PEP_UML2_4加1架构视图_v1.0.md
  - docs/architecture/QiVision_UML2_图示规范_v1.0.md
  - docs/pep/QiVision_PEP_Application_Contract_Minimal_Candidate_v0.1.md
  - pep-dotnet/**
  - contracts/**
  - tools/governance/**
protected:
  - decisions/DR-PEP-001.md
  - decisions/DR-PEP-005.md
  - decisions/DR-PEP-006.md
  - decisions/DR-PEP-007.md
  - decisions/DR-PEP-008.md
  - decisions/DR-PEP-009.md
  - contracts/**
  - pep-dotnet/**
```

后续实现必须拆分为独立 Work Item，并由各卡声明自己的精确写集；本卡不授权生产代码写入。

## 5. 规范性设计与实施波次

### 5.1 PEP5-A：公共导出契约

additive 增加第 22 项公共操作：

```text
ExportDistributionAsync(
  CommandEnvelope<ExportDistributionCommand>,
  CancellationToken)
  -> ResponseEnvelope<DistributionExportResult>

ExportDistributionCommand = {
  release_key,
  expected_candidate_id,
  destination_directory
}

DistributionExportResult = {
  release_key,
  candidate_id,
  distribution_id,
  publication_id,
  destination_directory,
  distribution_manifest_digest,
  payload_count
}
```

必须只导出精确 `release_key` 的公开 binding，且 binding 的 `candidate_id` 等于调用方期望值；不得隐式
升级或改绑。目的目录是 Host 环境参数，不进入产品身份或 Build Record，但必须进入请求摘要；同幂等键
异请求必须冲突。结果不得暴露内部 Candidate 信封或任意大字节。

共享导出适配器必须调用 `PackagedDistributionCodec.ReadVerified` 复验内部信封、Manifest、Mock 签名、
payload 摘要和冻结身份链，只写 verified payload 与 `distribution-manifest.json`。它不得发布、重新打包、
重新签名或重算产品身份。

目的目录必须最初不存在；已有目录仅在逐文件验证为相同 Candidate/Distribution 时作为幂等恢复，否则
失败且不得覆盖、合并或删除。所有文件先写入同级临时目录、刷盘、重读复验，再以目录原子重命名公开。
必须拒绝绝对 payload 路径、`..`、反斜杠、Windows 大小写碰撞、reparse point 与根逃逸。

### 5.2 PEP5-B：可启动 Mock Fixture

新增零 PEP 依赖的固定程序：

```text
mock-camera-viewer.exe --self-test --manifest distribution-manifest.json
```

它只能从安装根读取 Manifest、`config/product.json` 与 Manifest 列出的 payload，校验 schema、产品身份、
规范相对路径、大小和 SHA-256；缺失、篡改、逃逸或身份不一致必须非零退出。程序集引用图不得包含
`QiVision.Pep.*`、Workbench、Forge、Store 或网络客户端，也不得读取 Definition、Catalog、Plan、
Build Record 或 PEP root。

Mock Build Runner 必须输出真实 apphost、最小受管依赖、runtimeconfig/deps 与产品配置，并以封闭路径
清单验证；不得继续把伪 `MZ` 文本登记为 executable。第一阶段只承诺 `windows-x64` 与已安装兼容
.NET Runtime 的验收环境。

### 5.3 PEP5-C：双前端显式导出

- CLI：`distribution export <release-key> <candidate-id> <destination> --actor <actor> --idempotency <key>`；
- Workbench：Release Center 对明确选中 binding 提供“导出安装目录”，显示 Candidate 与目标路径并确认；
- 两端只能调用相同 `ExportDistributionAsync`，不得读取 Store、解析内部包、复制文件或自判签名/路径安全；
- 不得增加自动发布、自动导出、默认目录静默覆盖或后台安装。

### 5.4 PEP5-D：最终离线验收

CLI 与 Workbench 必须在两个独立测试根分别完成：

```text
Create/Open Definition → Catalog Snapshot → Validate/Resolve
→ Derive succeeded → explicit Publish → explicit Export
→ dispose Frontend/ForgeHost → make PEP root inaccessible
→ launch mock-camera-viewer --self-test from installation directory
```

实施顺序：

| 波次 | 内容 | 解锁条件 | 写者纪律 |
|---|---|---|---|
| PEP5-A | Export DTO/API/Schema、应用用例与 Port | DR-PEP-010 批准 | 单一 Contract Editor |
| PEP5-B1 | 原子 Distribution Exporter | A 合入 | Infrastructure Builder |
| PEP5-B2 | 零 PEP 依赖 Fixture + Runner 输出 | A 合入；与 B1 写集互斥 | Fixture Builder |
| PEP5-C1 | CLI 显式 export | A/B1 合入 | CLI 唯一写者 |
| PEP5-C2 | Workbench 显式 export | A/B1 合入；与 C1 互斥 | Workbench 唯一写者 |
| PEP5-D | 双根离线 E2E、根 solution 与状态收口 | B1/B2/C1/C2 完成 | Integrator；不改生产语义 |

## 6. 验收

1. 两条链均只经公开前端与 `IForgeApplication`；测试装置不得替前端读取 Store 或解包；
2. Host 全部 Dispose 后，使 PEP root 不可发现/不可访问，安装程序仍以 0 退出；
3. 安装目录不得含 Definition、Plan、Build Record、Catalog、Forge/Workbench/CLI 二进制、模板源资产或
   未选择能力；`build_record_locator` 只作离线不可解析的内部反查字符串；
4. 篡改任一 payload、Manifest 或 `config/product.json` 后必须非零退出；PEP root 离线不能被误判为篡改；
5. 同 export 幂等键重放返回首次结果；同键异目的/异 Candidate 冲突；完整公开目录崩溃后收敛，半目录
   不得公开；
6. 路径逃逸、大小写碰撞、reparse、目的冲突、包/签名/身份错误全部失败关闭且零越界写入；
7. Fixture 的程序集引用图无 PEP 依赖，运行时无网络与 PEP root 访问；
8. 根解决方案 Release 零警告零错误，全部既有测试通过；身份由真实字节重算，不引用文档示例哈希冒充；
9. UML 2.0 三图通过真实 PlantUML 解析，且与本卡接口、消息顺序和部署边界一致；
10. 快速审查分类必须为 `F3`，不得以纯文档或既有目标为由降级。

## 7. 必须运行

```text
REQUIRED UML 2.0 validation: tools/governance/Test-Uml2Documentation.ps1 with official PlantUML parser
REQUIRED Fast-review classification: Test-ReviewFastPath.ps1 -ReviewedBase 17ecde6... -CandidateHead <candidate>
REQUIRED Scoped governance: Invoke-QiVisionGovernanceCheck.ps1 -BaseRef 17ecde6... -WorkItemPath docs/work-items/WI-PEP5-START-CLOSURE-001.md
REQUIRED Candidate diff: git diff --check 17ecde6...HEAD; git status --short
REQUIRED F3 semantic review or exact Human-approved role waiver before implementation
```

实现卡追加：根解决方案 Release 构建、相关模块 Conformance、全回归、CLI/Workbench 双根离线 E2E、
篡改/路径/崩溃/幂等负向验证和引用图检查。

## 8. 完成证据（Evidence Pack）

- 精确基线与候选完整 commit SHA；
- 五个候选文件及两个索引文件的精确差异；
- 真实 PlantUML `-checkonly` 结果与三图图种清单；
- 快速分类器的 `F3` 结果、理由与退出码；
- scoped governance 的 LAYOUT/DOC/SCOPE/GIT 结果；
- Human Approval/角色 Waiver 原文与 DR 转录（发生前保持 `NOT_VERIFIED`）；
- 后续各实现波次的构建、Conformance、全回归、E2E、负向与引用图证据。

## 9. 停止条件

- 未获得绑定精确候选 commit 的 Human Approval 就修改生产代码；
- CLI/Workbench/Fixture 读取 Store、内部包、PEP root 或复制身份/导出规则；
- Export 自动 Publish、重打包、重签、改绑 release 或覆盖/合并/删除非匹配目录；
- 临时目录/目的目录可经路径逃逸、大小写碰撞或 reparse 写出根外；
- Fixture 依赖任何 PEP 程序集、网络或内部资产；
- 以 Builder 自检冒充独立 Reviewer PASS，或快速审查降低 F3；
- 为通过测试修改身份 Golden、既有 Manifest 投影或 PEP-3 发布原子性；
- 同一 P0/P1 根因连续两轮仍未关闭。

## 10. Done Checklist

- [x] PEP-5 产品目标、边界、UML 2.0 三图与实施 DAG 成文
- [x] 公共 Export API、原子导出与离线 Fixture 候选语义成文
- [x] 双前端、双测试根和失败关闭验收成文
- [x] 候选通过 Human-approved role waiver（仅 PEP-5，Builder 自验证不冒充 Reviewer PASS）
- [x] DR-PEP-010 绑定精确候选 commit 并获 Human Approval
- [x] PEP5-A/B1/B2/C1/C2/D 全部实现和验证
- [x] 第一阶段权威文档、状态索引和本地 main 收口
- [x] 无远程推送
