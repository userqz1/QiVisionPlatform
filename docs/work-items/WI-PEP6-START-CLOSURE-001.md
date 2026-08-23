# WI-PEP6-START-CLOSURE-001 — 首个派生产品试用就绪候选

| 项目 | 内容 |
|---|---|
| 状态 | **APPROVED · PEP-6 IMPLEMENTED / PILOT READY**；由 [DR-PEP-011](../../decisions/DR-PEP-011.md) 批准并按 [DR-PEP-012](../../decisions/DR-PEP-012.md) 角色 Waiver 完成本地实现与自验证 |
| 输入基线 | `main@9a1995098ecf6eb79840996d363363c846380cf8`；PEP-0～PEP-5 已完成本地闭环 |
| 目的 | 让一个仍使用 Mock 载荷的派生产品具备可观察、可安装、可切换和可回滚的试用生命周期，为首个真实子产品立项提供可靠底座 |
| 审查级别 | `F3`：公共 API、持久化错误、安全部署边界、版本切换与阶段解锁 |

## 1. 为什么需要 PEP-6

PEP-5 已证明 PEP 能生成并导出一个脱离 PEP 运行的目录。这个结果还不能直接支撑内部试用。应用重启后，
Workbench 找不到历史 Operation 和未完成的 PublishOperation；能力浏览器无法按精确 Platform Release 查看能力；
Plan 仍缺少类型化只读视图。存储层遇到非锁竞争的 `IOException` 时可能长期重试，应用层又把 I/O 故障映射为
“非法状态且永不重试”。这些行为会把磁盘、权限或共享故障伪装成业务错误。

部署侧只有“导出到一个原本不存在的目录”。尚无安装清单、已安装版本验证、并存版本激活或回滚语义。
PEP-6 只补齐内部试用需要的生命周期，不承诺商业安装器，也不开始正式相机、2D、DNN 或 3D 产品开发。

## 2. UML 2.0 视图

本卡使用五张图说明同一组候选语义：

- [用例图](./uml/pep6/PEP6_Use_Case.puml)：产品工程师、支持工程师与试用用户的职责；
- [组件图](./uml/pep6/PEP6_Component_Diagram.puml)：PEP 运维/导出与离线 Product Lifecycle Kit 的交接边界；
- [安装状态机](./uml/pep6/PEP6_Installation_State_Machine.puml)：已验证版本、活动版本、回滚与隔离；
- [升级/回滚时序图](./uml/pep6/PEP6_Upgrade_Rollback_Sequence.puml)：刷盘、原子激活指针和失败恢复顺序；
- [部署图](./uml/pep6/PEP6_Pilot_Deployment.puml)：内部 PEP、离线试用机和零在线依赖边界。

图用于导航。接口结构、编号规则与可执行验收是规范依据。

## 3. 候选决定

### 3.1 PEP6-A：运维只读公共面

候选增加四组只读操作，不允许客户端扫描 Store 或复制投影算法：

1. `ListDerivationOperations`：稳定分页列举 Operation 摘要，可按终态、产品身份与时间范围过滤；
2. `ListPublishOperations`：按 `publication_id`、Candidate、release key 和状态做稳定分页；精确 publication
   过滤至多返回一项，Candidate/release 可如实返回多个幂等 Operation，不得任意挑选；
3. `GetResolvedPlanView`：返回由 F-RESOLVER 拥有的目标中立类型化只读 Plan 视图，不让 Workbench 解析 JSON；
4. `GetReleaseCapabilityIndex`：对精确 Catalog Snapshot + Platform Release 返回能力成员投影，摘要可复算。

查询不得取得 owner/writer lease，不得触发恢复、发布、安装或隐式 current。分页游标不承诺数据库实现。

### 3.2 PEP6-B：存储故障与 Host 健康

- 文件锁只对可识别的共享/锁竞争持续等待；其他 I/O 故障立即失败，不得无限自旋；
- additive 增加稳定错误 `PEP.STORAGE.IO_FAILURE`，类别为 `execution`，Owner 为 `PEP6-HOST`，
  `retryability=after_external_change`；内部异常类型和路径只能进入受控诊断，不进入面向用户的默认消息；
- `GetForgeHealth` 返回版本化快照：Host 生命周期状态、只读存储可达性、非终态派生/发布数量、
  待重放 outbox 数量和稳定 warning IDs；不得返回密钥、绝对内部路径或 Definition 内容；
- 健康查询失败不能改变任何 Operation、Record、Candidate、binding 或安装状态。

### 3.3 PEP6-C：零 PEP 依赖的 Product Lifecycle Kit

导出的试用包新增两个零 PEP 依赖的产品侧程序：

- `qivision-productctl.exe`：验证导出物，管理不可变版本目录，显式安装、激活、回滚和查询状态；
- `qivision-product-launcher.exe`：作为稳定入口，验证 activation 与目标版本后启动精确产品程序。

它们属于派生产品的部署支持载荷，不是 Workbench、Forge、CLI 或 `IForgeApplication` 的一部分。安装根由
`productctl install --root <absolute-local-path>` 首次显式选择；安装完成后，根内的 productctl/launcher 只管理
自身所在根，不接受跨根操作。

```text
<pilot-root>/
  products/<product-id>/versions/<distribution-id>/...
  products/<product-id>/activation.json
  operations/<install-operation-id>.json
```

规则如下：

- PEP Workbench/F-CLI 仍只执行派生、发布和 PEP-5 导出，不增加 install/activate/rollback Application API；
- PEP 导出适配器 additive 写入 `publication-binding.json`，只包含 release key、Candidate/Distribution/
  Publication identity、binding version/time 与 Distribution Manifest digest。该 sidecar 不进入 Distribution
  身份、不修改 Manifest 投影，也不得包含 Build Record；
- productctl 只消费带上述公开 binding 回声的导出物，使用独立实现复验 sidecar、Manifest、Mock 签名和 payload；
  它不得连接 PEP、读取 PEP root、重新 Resolve、重新打包或重新签名；版本目录公开后不可变；
- 同一 `distribution_id` 同字节重放幂等，异字节冲突；不得合并或覆盖；
- 激活指针包含 `product_id`、`distribution_id`、单调 generation 与更新时间，经临时文件、刷盘和原子替换公开；
- 新版本必须先安装并通过离线自检，才能切换激活指针；切换失败时旧版本保持活动；
- 回滚只能指向仍存在且重新验证通过的已安装版本；不得从 PEP root 重新导出或重新求解；
- 所有现场动作都由 productctl 显式发起。派生、发布和导出不自动安装，安装也不自动删除旧版本；
- 本阶段不提供卸载和递归删除。隔离损坏版本只写状态，不清除证据。

四个崩溃窗口验证进程崩溃与可控 I/O 失败。Windows 断电后的目录重命名元数据持久性保持
`NOT_VERIFIED`；内部试用可以继续，客户现场部署前必须另有电源故障证据或平台级防护决定。

### 3.4 PEP6-D：双版本试用验收

用两个真实可启动、零 PEP 依赖的 Mock Camera Viewer Distribution 验证：

```text
PEP Workbench/CLI derive/publish/export v1 and v2
→ dispose PEP + make PEP root inaccessible
→ productctl install/activate v1 → product launcher self-test
→ productctl install/activate v2 → product launcher self-test
→ productctl rollback v1 → product launcher self-test
```

必须注入四个崩溃窗口：版本目录完成前、版本完成后激活前、激活临时文件刷盘后替换前、激活指针可见后
响应持久化前。恢复结果只能是旧活动版本或新活动版本，不能出现半目录、悬空指针或把失败报告成成功。

### 3.5 PEP6-E：首个真实子产品入口

PEP6-D 通过只说明母产品具备试用底座。首个真实子产品仍需单独批准产品目标、Capability/Extension 边界、
真实构建工具链、产品运行架构和验收。PEP-6 不选择 2D、相机、DNN 或 3D 中的任何一条产品线。

## 4. 写集与不批准项

```yaml
write_set:
  - decisions/DR-PEP-011.md
  - docs/work-items/WI-PEP6-START-CLOSURE-001.md
  - docs/work-items/README.md
  - docs/work-items/uml/pep6/**
  - docs/pep/README.md
read_only:
  - decisions/DR-PEP-001.md
  - decisions/DR-PEP-005.md
  - decisions/DR-PEP-006.md
  - decisions/DR-PEP-007.md
  - decisions/DR-PEP-008.md
  - decisions/DR-PEP-009.md
  - decisions/DR-PEP-010.md
  - docs/pep/**
  - pep-dotnet/**
  - tools/governance/**
protected:
  - decisions/DR-PEP-001.md
  - decisions/DR-PEP-005.md
  - decisions/DR-PEP-006.md
  - decisions/DR-PEP-007.md
  - decisions/DR-PEP-008.md
  - decisions/DR-PEP-009.md
  - decisions/DR-PEP-010.md
  - pep-dotnet/**
  - contracts/**
```

后续生产实现必须使用新的 Work Item 和精确写集。本候选不授权 `pep-dotnet/**` 写入。

### 4.1 不批准项

本候选不批准真实签名、证书或密钥；正式 License；C-PLUGIN 或 Standalone Service Payload；商业安装器、
系统服务注册、驱动安装、开始菜单或文件关联；自动更新、联网更新、静默安装、卸载删除；自包含 Runtime；
Linux/ARM64；远程 Forge；长期数据库或制品库；正式子产品；以及 Platform Core、Runtime、Studio、五项长期
契约、身份 Golden、Manifest 投影和 PEP-3 发布原子性的修改。

## 5. 实施波次

| 波次 | 内容 | 前置条件 | 写者边界 |
|---|---|---|---|
| PEP6-A | 四组只读公共 API、Schema/向量与 Owner 投影 | DR-PEP-011 批准 | 单一 Contract Editor |
| PEP6-B | 文件锁失败关闭、稳定 I/O 错误与 Host 健康 | A 合入 | Storage/Application Builder |
| PEP6-C1 | 零 PEP 依赖 productctl/launcher、独立 Manifest 验证与不可变版本目录 | DR 批准；可与 A/B 写集互斥 | Product Lifecycle Builder |
| PEP6-C2 | 激活/回滚、崩溃恢复与产品构建输出接线 | C1 合入 | Product Lifecycle + Mock Fixture Builders |
| PEP6-D | 双版本、四崩溃窗口、离线回滚和全回归 | C1/C2 齐备 | Integrator，不改生产语义 |

公共 DTO、Error Registry、Application Schema 与根 solution 由对应波次唯一写者修改。未经批准不得创建生产代码。

实施卡已经按上述顺序准备，但全部保持 Blocked：
[PEP6-A 运维查询](./WI-PEP6-A-OPERATIONAL-QUERIES-001.md)、
[PEP6-B 存储与健康](./WI-PEP6-B-STORAGE-HEALTH-001.md)、
[PEP6-C 安装生命周期](./WI-PEP6-C-INSTALLATION-001.md)和
[PEP6-D 试用集成](./WI-PEP6-D-PILOT-INTEGRATION-001.md)。

## 6. 验收

1. Workbench/CLI 重启后只经 `IForgeApplication` 找回历史派生、发布和 Plan/Release 视图；
2. 四组查询对同一持久状态返回逐字段一致结果，未知、歧义、损坏与 stale 输入可判定失败；
3. 永久性 I/O 错误在有界时间内返回 `PEP.STORAGE.IO_FAILURE`，真实锁竞争仍等待取消或锁释放；
4. 健康查询只读、无秘密、无 lease、无状态推进；同一静态状态结果确定；
5. `publication-binding.json` 与公开 binding 逐字段一致，且不改变 Distribution 身份；productctl/launcher
   引用图无 `QiVision.Pep.*`，运行时不访问网络或 PEP root；v1/v2 版本目录不可变，
   激活与回滚均以单个原子指针线性化；
6. 四个崩溃窗口重启后不产生半可见安装或悬空活动版本；
7. PEP root 离线后，productctl 完成 v1/v2 安装、激活与回滚，稳定 launcher 分别启动活动 v2 和回滚 v1；
8. 任意 payload、Manifest、publication sidecar、activation 或安装 Operation 篡改必须失败关闭且保留证据；
9. 客户侧目录不得含 PEP/Forge/Workbench/CLI、Definition、Plan、Build Record 正文或内部资产；
10. 根解决方案、全部回归、UML 解析、引用图和路径/reparse 负向验证全部通过。

## 7. 必须运行

```text
REQUIRED UML 2.0 validation with the official PlantUML parser
REQUIRED fast-review classification F3
REQUIRED scoped governance and exact diff audit
REQUIRED Human Architecture Owner approval bound to the exact candidate commit before production code
Implementation waves: Release build, affected Conformance, full regression, two-version offline E2E,
crash injection, tamper/path/reparse tests, reference graph and no-remote-push audit
```

## 8. 完成证据

- 基线、候选与最终实现的完整 commit SHA；
- 五张 UML 2.0 图的真实解析结果；
- 每个公共操作的 Schema 正/负向量、Owner 与错误映射；
- 锁竞争和永久 I/O 故障的可控探针；
- 双版本安装树、激活指针和四个崩溃窗口的逐字节证据；
- PEP root 离线后的 v2 启动与 v1 回滚启动记录；
- Human Approval、独立 Reviewer 结论或精确角色 Waiver，三者不得混写。

## 9. 停止条件

- 未获精确候选批准就修改公共 API、Error Registry、安装状态或生产代码；
- 为简化安装而覆盖、合并或递归删除现有目录；
- 客户侧进程需要连接 PEP、读取 PEP root 或重新 Resolve；
- 使用超时推断构建/安装进程死亡，或用重试掩盖永久 I/O 故障；
- 自动发布、自动安装、自动激活、自动回滚或自动清理旧版本；
- 让 Workbench、Forge、F-CLI 或 `IForgeApplication` 承担客户现场安装、激活或回滚；
- 修改真实签名、License、Plugin、身份 Golden、Manifest 投影或既有发布原子性；
- 将 Builder 自验证写成独立 Reviewer PASS。

## 10. Done Checklist

- [x] 生产化缺口有可复现来源和 Owner
- [x] UML 2.0 五图与候选条款一一对应
- [x] 范围、非范围、波次和验收成文
- [x] DR-PEP-011 绑定精确候选并获人类批准
- [x] PEP6-A/B/C/D 在 DR-PEP-012 精确角色 Waiver 下完成 Builder 自验证（不称为独立 Reviewer PASS）
- [x] 第一真实子产品仍须另立产品决定，本卡未暗中解锁
- [x] 无远程推送

## 11. PEP-6 实现收口

PEP6-A/B/C1/C2 已依序本地合并，PEP6-D 在不修改生产语义的前提下完成两前端、双 Definition revision、
双版本离线安装/激活/回滚、四崩溃窗口与全回归验收。最终证据登记在
[WI-PEP6-D-PILOT-INTEGRATION-001](./WI-PEP6-D-PILOT-INTEGRATION-001.md) §11。

结论严格限定为：**QiVision PEP 母产品具备首个 Mock 派生产品的内部试用底座**。真实签名、License、
C-PLUGIN、真实构建工具链、商业安装器和首个正式子产品仍未批准；PEP6-E 必须另立产品决定。
