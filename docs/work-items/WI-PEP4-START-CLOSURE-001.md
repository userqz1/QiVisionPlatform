# WI-PEP4-START-CLOSURE-001 — F-CLI 与正式 Workbench 开工收口候选

| 项目 | 内容 |
|---|---|
| 状态 | **PEP4-A～D 已实现并通过全量本地回归；PEP-5 未解锁** |
| 输入基线 | `main@ee813cb3f91129721588b360b051c7ec56d0bd1b`；PEP-3 已完成本地合并 |
| 目的 | 只冻结 PEP-4 的公共面修订、Builder 写集与可执行验收；不实现生产代码 |

## 1. 开工判断

PEP-3 已通过唯一 `IForgeApplication` 完成 Definition→Plan→Derivation→Candidate→Manifest→显式
Publish 的文件型纵向闭环，因此 PEP-4 可以只建设两个前端：F-CLI 与 PEP Workbench。二者必须消费
同一 Application DTO/API，不得访问 F-*、Store、目录布局或 Spike Mock。

Workbench Spike 已证明 WPF 组件、双主题、状态模型、键盘遍历、虚拟化和对比度门可行，但它仍是
隔离证据，不能被产品构建直接引用。正式实现前必须先关闭下列公共面缺口；CLI 不得通过私有参数
或反射绕过这些缺口。

## 2. PEP4-A：单一 Contract Editor

仅允许 additive 或有明确迁移测试的最小修订：

1. 在 `QiVision.Pep.Application` 增加唯一正式组合根/Host：从显式配置建立文件型 Repository、
   Store、Mock Executor/Signer、Coordinator、BackgroundProcessor 与 `ForgeApplication`，并拥有
   start/stop/dispose 生命周期。CLI 与 Workbench 必须复用它，不得复制 PEP3 Integration Harness；
   路径、并发度、租约与关闭等待由宿主配置传入，本记录不冻结默认数值；
2. `ValidationResult` 与 `ResolutionResult` 携带被分析 Definition 的
   `input_semantic_digest`；保存后旧分析可机械判为 stale；
3. `ValidationFinding` 增加 `severity=error|warning`。第一阶段 Validator 现有 Finding 全为
   `error`，不得由 Workbench 按文案猜测；
4. Build Record 查询返回类型化只读投影，解析责任属于 F-PROVENANCE/Application adapter，
   Workbench 不解析 Record Store 信封或私有 JSON；
5. additive 增加按现场定位符反查 Provenance 的只读查询。第一阶段只接受机器可判定的
   `build_record_id`、`candidate_id`、`distribution_id`、`publication_id` 或 Manifest 中的
   `build_record_ref`；未知、歧义或损坏必须可判定失败，不做模糊搜索；
6. `MinimalConflictSet` 的机器冲突 ID 保持 Resolver 权威。第一版 UI 可以逐项展示机器 ID 与
   Resolver 原因，不批准 UI 自行重算冲突、伪造源码位置或扩张 Resolver；
7. Application Schema、Error Registry 与 Conformance 随公共 DTO 同步；既有身份投影、Manifest、
   Golden、Catalog Snapshot 与 PEP-3 恢复语义保持不变。

显示裁定：正式 Workbench 按 Application Contract 的九个 stage 原样显示九行；Spike 的七行分组
不升级为规范，避免形成第二套阶段语义。

PEP4-A 由一个 Contract Editor 先行完成并独立复审。PEP4-B/C 不得在本地镜像或 Mock 中预演另一套
公共类型来绕过等待。

## 3. PEP4-B：F-CLI（Codex Builder）

- 独立可执行项目 `QiVision.Pep.Cli`，只依赖 Contracts 与组合根公开入口；
- 覆盖 Definition list/open/create/save、Catalog snapshot、validate/resolve、derive/status/events/cancel、
  Record/artifacts/Manifest、显式 publish 与 distributions；
- 人类可读输出与 `--json` 机器输出共享同一响应对象；退出码只由 `ResponseDisposition`、稳定错误类别
  和 Operation 终态决定，不按 message 文本分支；
- 不实现 Resolver、轮询存储目录、隐式 current、自动发布或 CLI 私有配置语义。

## 4. PEP4-C：正式 Workbench（Claude Builder）

- .NET 10 / WPF，同进程组合 `IForgeApplication`；这是第一阶段实施取值，不改变 Platform Core；
- 从 Spike 选择性迁移组件、令牌、页面和测试到正式产品项目，产品项目不得引用 `spikes/**`；
- 唯一 Gateway 是 `IForgeApplication` adapter；View/ViewModel 不接触 Store、F-*、路径或 Mock；
- 第一版必须可完成：打开/保存 Definition、选择能力、validate/resolve 与 stale 显示、冲突展示、
  启动/取消派生、九阶段进度、Record/产物/Manifest 查看、显式发布和 Release 查询；
- Packaging 与 Release 写操作必须遵循 API 结果，不因按钮状态生成新业务语义；Extension 管理和
  Settings/Security 保持只读或明确占位；
- 八类互斥呈现状态以及 read-only/disabled 正交修饰保留；错误只按 code/category/retryability 映射，
  未知码保守降级；不得按 message 文本分支；
- 保留双主题、WCAG 对比度门、声明式键盘可达门、1000 项虚拟化探针；真机观感和读屏未验证时必须
  标为 `NOT_VERIFIED`，但不得以截图数量代替行为测试。

## 5. PEP4-D：同一模型集成验收

使用同一文件型组合根与批准 Mock Camera Viewer fixture：

1. CLI 与 Workbench 打开同一 Definition，得到相同 source revision、semantic digest 与 Catalog snapshot；
2. validate/resolve 的输入摘要、Finding、Plan/冲突逐项一致；
3. 一端启动派生，另一端观察同一 Operation、事件、Record、Candidate 与 Manifest；
4. 显式发布后两端看到同一 binding/Receipt；同 idempotency key 重放身份不变；
5. Workbench 关闭只请求取消并按既有恢复规则收口，不把关闭冒充成功；
6. CLI/Workbench 项目引用图中不存在 F-*、Storage 或 Spike Mock。

## 6. 不批准

本候选不批准 PEP-5、真实签名/密钥、正式 License、C-PLUGIN、真实构建工具链、长期数据库/制品库、
远程 Forge 服务、正式2D/相机/DNN/3D子产品、Platform Core/Runtime/Studio 修改，以及视觉风格冻结。

## 7. 实施顺序与独立审查

`PEP4-A Contract Editor → A 独立 PASS → PEP4-B/C 并行 → 各自独立 PASS → PEP4-D`。

- Codex 构建 F-CLI，Claude 独立审查；
- Claude 构建 Workbench，Codex 独立审查；
- PEP4-D 由 Integrator 构建，Reviewer 不得审自己写入的范围；
- Reviewer PASS 不等于合并、PEP-4 完成或 PEP-5 开工授权。

实施结果：PEP4-A 正式 Host、PEP4-B CLI、PEP4-C Workbench 以及
[PEP4-D 同一模型验收](WI-PEP4-INTEGRATION-001.md)均已完成。F-CLI 有独立 Reviewer PASS；
Workbench 的 Codex 修复与 PEP4-D 因 Claude 额度不足由用户明确要求 Codex 接管，角色合并事实已在
PEP4-D 卡登记，不冒充独立 Reviewer PASS。全量本地回归为 `225/225 PASS`；PEP-5 仍未授权。

批准附加条件：Operation 历史枚举保持已知延后项，Workbench 不得私建历史台账；PEP4-D 的
Receipt 一致性按公共可见的 binding 逐字段一致与幂等身份重放验收，不新增 Receipt DTO。
