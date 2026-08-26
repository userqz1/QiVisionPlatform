# WI-PEP8-BC-START-CLOSURE-001 — Product Assembly 模型与 Workbench Composer 开工收口

| 项目 | 内容 |
|---|---|
| 状态 | **APPROVED · BC-0 AUTHORIZED · IMPLEMENTATION NOT STARTED** |
| Builder | 待 Human Architecture Owner 指派；`BC-0`、`B`、`C` 各自保持单写者 |
| Reviewer | 待指派；首轮只读；Builder 不得审查自己的模块 |
| 输入基线 | `main@2496ee4c22555e4e188300d874f2a435171ace59`；PEP8-A 已独立有限复审 PASS 并 `--no-ff` 合并 |
| 上游契约 | [DR-PEP-015](../../decisions/DR-PEP-015.md)、`pep.product-*/v1`、`pep.product-definition/v0.2`、`pep.product-composition-resolution/v1` |
| 目标 | 先建立机器 DTO/Port，再以一个可构建提交同时接通唯一公共 Application 面与 Product Component 目录/校验/求解，最后实现只消费该公共面的正式 Workbench Product Composer |
| 风险等级 | F3-Contract/UI：Catalog Snapshot 身份、跨对象完整性、依赖求解、秘密隔离、公共 API 与 UI 业务边界 |

本文件已由 [DR-PEP-016](../../decisions/DR-PEP-016.md) 批准，但批准效果仅解锁 `PEP8-BC0` 单一 Contract Editor。PEP8-B/C、D～G、第三方包、合并与远程推送继续锁定。

## 1. 已满足的进入条件

1. PEP8-A 精确尖端 `afecf4dce20c942b9c71ffc160802fc6cd6437ec` 已通过独立有限复审：三个 P1 和一个 P2 全部 CLOSED；目标 `64/64`，Release 构建 `0 warning / 0 error`，六个 Golden 与 v0.1 不变。
2. PEP8-A 已合并到本地 `main@2496ee4c22555e4e188300d874f2a435171ace59`；合并树与批准尖端逐字节相同；未推送。
3. PEP8-S 隔离证据 `dad419cbd2623f8e3f735f4ee0ff7900ef3381b9` 只形成采用建议，不是生产依赖批准：
   - `JsonSchema.Net 9.4.0` REJECT，`7.4.0` DEFER；
   - `Nodify 7.3.0` DEFER（1000 节点无虚拟化）；
   - `AvalonDock 5.0.0` REJECT，`4.74.1` DEFER；
   - `CommunityToolkit.Mvvm 8.4.2` 仅为 ADOPT 建议，尚未获正式生产采用批准。

本候选据此选择**零新增第三方包**。B 直接复用 PEP8-A Domain Parser/向量；C 复用现有 Workbench MVVM/控件基础。未来若采用 Toolkit，必须另列版本、锁文件、SBOM、许可证、升级策略和独立审查，不得夹带进本卡。

## 2. 为什么必须先有 BC-0

PEP8-A 有机器对象，但当前公共 Application 面只认识 Product Definition v0.1 与 Catalog Snapshot v1。若 B 和 C 直接并行：

- B 会在内部建立 Component Catalog/Resolver DTO；
- C 会为页面再建一套 Composition、参数错误和保存模型；
- Catalog Snapshot v1 的五类资产集合若被原地扩张，会破坏 [DR-PEP-008](../../decisions/DR-PEP-008.md) 的身份域；
- Product Definition v0.2、Composition 与 UI Composition 将没有唯一的打开、保存、校验和求解入口。

因此先由单一 Contract Editor 完成 `BC-0` 的 DTO、Schema、Port 与 Snapshot v2 身份，但不向 `IForgeApplication` 加入尚无实现的方法。B 随后在同一可构建波次里增加六项接口方法及真实实现；C 只能在 B 合并后消费这些方法。每个合并点都必须保持可构建、可执行，不允许临时 stub 或 `NotImplementedException`。

## 3. 模块边界

```plantuml
@startuml
' UML 2.0 component diagram
title PEP8-BC 模块和依赖边界
skinparam componentStyle uml2
skinparam shadowing false
left to right direction

component "PEP Workbench\nProduct Composer" as WB
component "Forge Application\nProduct Assembly API" as APP
component "Component Catalog" as CAT
component "Composition Validator" as VAL
component "Composition Resolver" as RES
component "PEP8-A Domain\nParser · Identity · Golden" as DOMAIN
database "IAssetRepository" as STORE
database "IProductAssemblyRepository\natomic revision bundle" as ASSEMBLY

WB --> APP : 公共 DTO/API only
APP --> CAT
APP --> VAL
APP --> RES
CAT --> STORE : 通用不可变资产端口
APP --> ASSEMBLY : Definition + Composition + UI + Hint\n单信封条件提交
CAT --> DOMAIN
VAL --> DOMAIN
RES --> DOMAIN
RES --> CAT : 精确 snapshot

note bottom of WB
不访问 Store/F-* 模块
不复制约束、冲突和身份算法
end note
note bottom of RES
不解析 Runtime Workflow/Node
不修改 pep.plan-core/v1
end note
@enduml
```

| 模块 | 负责 | 明确不负责 |
|---|---|---|
| `BC-0 Product Assembly Contract` | Catalog Snapshot v2、Product Assembly 打开/保存/列举/校验/求解 DTO、Port、Schema、稳定错误映射与公共向量；不改变 `IForgeApplication` 方法集 | 存储、求解实现、WPF、临时 API stub、Build/Run/Publish |
| `B1 Component Catalog / Assembly Repository` | Manifest、Parameter Schema、Editor Hint 的精确读取与 Snapshot v2 投影；Definition + Composition + UI + 可选 Hint 的原子 Revision Bundle 文件实现 | 依赖求解、UI、跨仓储事务 |
| `B2 Composition Validator` | Definition v0.2、Composition、UI、Manifest、Parameter Schema 的跨摘要/Owner/暴露权限完整性 | 选择版本、生成默认值、Runtime Node 兼容 |
| `B3 Composition Resolver` | 精确版本选择、依赖闭包、冲突集、全部参数默认值展开，产出已验证 Resolution | 通用 SAT、自动升级、Plan Core/Build/Materialize |
| `B4 Application Adapter` | 一次性向唯一 `IForgeApplication` 增加 §4 六项操作并接通 B1～B3；Host 注入真实依赖 | 临时 stub、第二套 API、Workbench 专用业务规则 |
| `C Product Composer` | 组件浏览、Composition 编辑、Schema 参数编辑、UI Composition 受控编辑、错误呈现与保存 | Catalog/Resolver 规则、任意 XAML/脚本、Runtime Workflow、自动发布 |

PEP8-B 所称“Plan”在本波只指 `pep.product-composition-resolution/v1` 的确定性求解结果。`pep.plan-core/v1` 保持冻结；把 Composition Resolution 绑定进构建/运行身份属于 PEP8-D/E 的后续开工收口，不得由 B 私改。

## 4. BC-0 公共面候选

### 4.1 Catalog Snapshot v2

新增 `pep.catalog-snapshot/v2`，不得改变 v1。v2 只表示“当前可供组装与求解选择的组件语义目录”，投影包含原五类资产和下列两类 Product Component 语义资产：

- `product-component-manifest`；
- `product-parameter-schema`。

投影元素仍为 `(kind, id, version, digest)`，Ordinal 全序、重复精确身份失败关闭。Product Composition、Product UI Composition 与 Editor Hint 不进入 v2：前两者属于某个 Product Assembly Revision 的内容，后者只影响呈现而不影响 Resolver 语义。它们的规范字节与摘要由 Assembly Revision Bundle 精确绑定。任何未来新增 Catalog kind 必须再换投影版本。v1 查询和 v0.1 Resolve 行为逐字节不变。

### 4.2 Application 操作

BC-0 先定义下列操作的消息 DTO/Schema 与所需 Port；B4 在真实实现齐备时一次性把这些方法加入唯一 `IForgeApplication`。候选操作名可在 Contract Editor 实施时作不改变语义的命名收敛，但操作集合不得缩水或出现第二套门面：

| 操作 | 类型 | 必需结果 |
|---|---|---|
| `GetProductCatalogSnapshot` | Query | Snapshot v2 ID + 可复算规范投影 |
| `ListProductComponents` | Query | 按稳定游标分页、精确绑定请求 Snapshot v2 的只读 Component Bundle；每项必须携完整 Manifest 与 Parameter Schema 的规范内容/摘要，以及可选 Editor Hint 的规范内容/摘要；不返回第三方对象 |
| `OpenProductAssembly` | Query | Definition v0.2 + 精确 Composition/UI/Hint 只读快照与各自摘要 |
| `ValidateProductAssembly` | Query | 带稳定 `code/category/rule_id/path` 的跨对象 Finding；携输入摘要 |
| `ResolveProductAssembly` | Query | `VerifiedProductCompositionResolution` 规范字节/摘要或稳定最小冲突集；精确绑定 Snapshot v2 |
| `SaveProductAssembly` | Command | expected revision、actor、idempotency key；一次条件提交完整 Assembly Revision Bundle，并返回新 Revision 与各对象摘要 |

`ListProductComponents` 的每一项都必须让 C 在不访问 Catalog/Store 的前提下取得生成参数控件所需的 `value_type + constraints + defaults + exposure`。Manifest 与 Parameter Schema 必须各自携精确资产身份及规范字节，并由服务端验证二者都属于请求的 Snapshot v2；可选 Hint 携自己的规范字节/摘要并必须精确指向该 Parameter Schema，但 Hint 摘要不进入 Snapshot v2。跨摘要/Owner 不一致时失败关闭。不得以“摘要页”迫使客户端另建 Catalog 查询或复制 Parser。

`SaveProductAssembly` 不允许部分成功冒充完成。BC-0 新增的 `IProductAssemblyRepository` 必须以一个 `ProductAssemblyRevisionBundle` 同时承载 Definition v0.2、被该 Definition 精确引用的 Composition/UI 规范字节、可选 Editor Hint、各摘要、source revision 与审计元数据，并提供打开、create-if-absent 和三态 conditional-save。Port 的条件保存是唯一可见性边界：实现必须在同一仓储临界区完成 expected revision 判定、Bundle 内交叉摘要校验和单信封原子替换；revision conflict、非法 Bundle 或替换前崩溃均零可见写入，替换后只能观察到完整新 Bundle。不得先经 `IAssetRepository.PutImmutableAsync` 发布 Composition/UI 再尝试 Definition CAS，也不得要求跨 Port 事务。Application 幂等条目必须使同一 key + request digest 的命令重放返回首次结果；同一 revision 的仓储内容保持不可变。

现有只服务 v0.1 的 `IDefinitionRepository` 行为不得改变。`IProductAssemblyRepository` 的文件实现归 B1；其底层可以使用内容寻址内部文件，但只有被已提交 Revision Bundle 引用的内容可由公共 Open/Save 路径观察或影响身份。Secret 值、宿主绝对路径和 Editor Hint 不得进入产品语义摘要。

### 4.3 错误与结果

- 必须复用既有 Registry：schema/integrity/not_found/concurrency/unsatisfiable；本候选不授权新增错误码；
- 若真实实现无法用既有码和稳定 `rule_id` 无歧义表达，必须停止并单独提交 additive Registry 候选，不得私建模块码进入持久事件；
- UI/CLI 不得按 message 文本分支；
- Snapshot 失配必须返回既有 `PEP.RESOLVER.INPUT_INTEGRITY`，`rule_id=product_catalog_snapshot_mismatch`，不得隐式升级 current。

## 5. PEP8-B 必需语义

1. Catalog 只接受 PEP8-A Parser 可解析且摘要可复算的规范字节；同身份同字节幂等，同身份异字节冲突。
2. Manifest 依赖按 `pep.version-range/v1` 求解；派生必须选精确版本与摘要。
3. 依赖闭包必须有界、确定、Ordinal 稳定；只面向数十个 Product Component，不建立通用 SAT 语言。
4. 缺失依赖、版本无解、显式 conflict、同实例身份冲突分别产生稳定、子集最小且排序确定的冲突项。
5. 每个 Composition instance 的 Manifest/Parameter Schema 摘要和 Owner 必须互证。
6. 参数覆盖与默认值合并后必须恰好等于完整 Schema 参数集；每个值再次执行 PEP8-A 约束。
7. Product UI Binding 只能指向 Composition 中存在、且 `exposure` 明确允许的字段；secret-reference 永不进入 Operator UI。
8. Editor Hint 只影响返回给 C 的呈现建议；改变 Hint 不改变 Resolution 摘要。
9. Resolver 输出必须通过 PEP8-A `VerifyResolution` 后才可产生身份。
10. B 不修改 `pep.plan-core/v1`、Pipeline、Materializer、Package、Publish、Product Run 或 Runtime Workflow。
11. Snapshot v2 只绑定组件求解语义输入；Assembly Save 不改变 Snapshot v2。组件 Catalog 真实变化后，旧 Snapshot 必须按 `product_catalog_snapshot_mismatch` 失败关闭。

## 6. PEP8-C 必需语义

1. 正式 Workbench 只经唯一 Gateway 调用 §4 的公共 Application API；引用图不得出现 Catalog、Validator、Resolver、Storage、Pipeline、Spike 或第三方包。
2. 首版不采用 Nodify：Composition 使用虚拟化组件列表、依赖/冲突视图和受控关系编辑，不以“节点画布外观”阻塞产品组装主线。
3. 参数控件由 `value_type + constraints` 的封闭映射生成：boolean、integer/number、string、enum、resource-reference、secret-reference。
4. 新增一个普通参数向量后，不修改 View/XAML/ViewModel 分支代码即可显示、编辑、校验、保存并重开。
5. Editor Hint 只能控制分组、顺序、帮助和白名单编辑器建议；缺失 Hint 使用确定性默认呈现。
6. Workbench 可做输入法/格式层的即时反馈，但权威校验和冲突只显示 Application 返回结果，不复制 B 规则。
7. Product UI Composition 只编辑封闭 Shell/Page/Region/Widget/Binding；不得导入 XAML、程序集、脚本、命令或反射类型。
8. 未保存修改、Snapshot stale、只读/禁用与八种页面状态保持可观察；旧请求不得覆盖新加载世代。
9. 错误映射只按 code/category/retryability；未知码保守降级。
10. 正式 UI 行为门继续使用双主题 WCAG、声明式键盘期望集、受控负向变异和 1000 项虚拟化测量；截图不代替行为测试。

## 7. 写集与单写者

### 7.1 BC-0 Contract Editor

```yaml
write_set:
  - docs/work-items/WI-PEP8-BC0-CONTRACT-001.md
  - pep-dotnet/contracts/application/**
  - pep-dotnet/contracts/catalog-snapshot/v2/**
  - pep-dotnet/contracts/registries/projection-registry.json
  - pep-dotnet/src/QiVision.Pep.Contracts/Application/**
  - pep-dotnet/src/QiVision.Pep.Contracts/Ports/ProductAssemblyPorts.cs
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/ProjectionVersions.cs
  - pep-dotnet/tests/QiVision.Pep.Conformance/Program.cs
protected:
  - pep-dotnet/contracts/product-definition/v0.1/**
  - pep-dotnet/contracts/product-definition/v0.2/**
  - pep-dotnet/contracts/product-*/v1/**
  - pep-dotnet/src/QiVision.Pep.Domain/ProductComposition/**
  - pep-dotnet/src/QiVision.Pep.Application/**
  - pep-dotnet/src/QiVision.Pep.Workbench/**
  - product-dotnet/**
```

### 7.2 PEP8-B Model Builder

```yaml
write_set:
  - docs/work-items/WI-PEP8-B-MODEL-001.md
  - pep-dotnet/src/QiVision.Pep.ComponentCatalog/**
  - pep-dotnet/src/QiVision.Pep.CompositionValidator/**
  - pep-dotnet/src/QiVision.Pep.CompositionResolver/**
  - pep-dotnet/src/QiVision.Pep.Application/ProductAssembly*.cs
  - pep-dotnet/src/QiVision.Pep.Application/ForgeApplication.cs
  - pep-dotnet/src/QiVision.Pep.Application/ForgeHost.cs
  - pep-dotnet/src/QiVision.Pep.Application/ForgeHostOptions.cs
  - pep-dotnet/src/QiVision.Pep.Application/QiVision.Pep.Application.csproj
  - pep-dotnet/src/QiVision.Pep.Contracts/Application/ForgeApi.cs
  - pep-dotnet/tests/QiVision.Pep.ComponentCatalog.Conformance/**
  - pep-dotnet/tests/QiVision.Pep.Composition.Conformance/**
  - pep-dotnet/tests/QiVision.Pep.Pep8.ModelIntegration/**
  - QiVisionPlatform.sln
protected:
  - pep-dotnet/src/QiVision.Pep.Workbench/**
  - pep-dotnet/contracts/**
  - pep-dotnet/src/QiVision.Pep.Domain/ProductComposition/**
  - product-dotnet/**
```

`ForgeApi.cs` 只允许 B4 单一写者增加 BC-0 已冻结的六项方法，且必须与真实实现同提交通过编译；不得修改既有操作。根解决方案只由 B 的 Integrator 在 B 模块独立审查通过后登记一次。

### 7.3 PEP8-C Workbench Builder

```yaml
write_set:
  - docs/work-items/WI-PEP8-C-WORKBENCH-001.md
  - pep-dotnet/src/QiVision.Pep.Workbench/ProductComposer/**
  - pep-dotnet/src/QiVision.Pep.Workbench/Views/**
  - pep-dotnet/src/QiVision.Pep.Workbench/Themes/**
  - pep-dotnet/tests/QiVision.Pep.Workbench.Conformance/**
protected:
  - pep-dotnet/contracts/**
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/src/QiVision.Pep.Application/**
  - pep-dotnet/src/QiVision.Pep.Catalog/**
  - pep-dotnet/src/QiVision.Pep.ComponentCatalog/**
  - pep-dotnet/src/QiVision.Pep.CompositionValidator/**
  - pep-dotnet/src/QiVision.Pep.CompositionResolver/**
  - QiVisionPlatform.sln
  - product-dotnet/**
```

C 不修改根解决方案；最终由后续 Integrator 在 B/C 都通过后一次登记。

## 8. 实施顺序与解锁

| 顺序 | 工作 | 进入条件 | 退出条件 |
|---|---|---|---|
| 1 | `PEP8-BC0` DTO/Port 契约桥 | Human 批准 DR-PEP-016 | 独立实质审查 PASS、可构建并合并；`IForgeApplication` 方法集不变 |
| 2 | `PEP8-B1/B2/B3/B4` | BC-0 合并 | 六项 API 与真实实现同提交可用；模块 Conformance + 真实文件 Catalog 集成；独立审查 PASS |
| 3 | `PEP8-C` | B 合并；本卡“零新增第三方包”裁定生效 | API-only 引用图、自动参数控件、保存重开与 UI 行为门 PASS；独立审查 PASS |
| 4 | `PEP8-BC Integration` | B、C 均通过 | 同一 Definition v0.2 从 Workbench 保存，经 B 校验/求解并重开；身份逐项一致 |

B 与 C 不并行接线：B 先形成完整公共 API 与实现，C 再消费。BC-0 与 B 对 `Contracts/Application/**` 是先后两任单写者的串行交接，不是字面写集互斥；任何时刻不得并行修改 Application、Contracts、Domain 或根解决方案。PEP8-D～G 继续锁定；B/C 完成不自动解锁 D。

## 9. Conformance

### 9.1 BC-0

- v1/v2 Catalog Snapshot 并存，v1 Golden/行为不变；
- 公开消息 DTO 与 application Schema 双向机械对账；六项接口直到 B4 与真实实现一同落地；
- 非规范 DTO、未知字段、非法 Outcome/Payload 组合构造即拒；
- 既有 Application 操作零删除、零改名、零语义漂移；BC-0 后公共实现数量和方法集保持不变。
- `ProductAssemblyRevisionBundle` 的 Definition 引用必须与内含 Composition/UI 的身份和摘要逐项一致；非法组合构造即拒。

### 9.2 B

- 直接链接 PEP8-A 全部正负向量，不复制 Parser；
- 顺序打乱仍产生同一闭包/Resolution；任一 Manifest/Schema/参数字节改变沿摘要传播；
- missing/unsatisfied/conflict/duplicate/stale snapshot 均有稳定负向向量；
- 默认值完整展开；部分展开、错误 Owner、错误摘要和 UI secret 暴露失败关闭；
- Catalog 重启后 Snapshot v2、Resolution 字节和冲突集稳定；
- `ListProductComponents` 返回的 Manifest/Schema/Hint 可由公共 DTO 逐字节复算并与请求 Snapshot 交叉绑定；新增普通参数无需新增 API 即可被 C 取得；
- Assembly conditional-save 冲突、Bundle 校验失败及替换前崩溃均不改变 Open 结果和 Snapshot v2；替换后重启只能读到完整新 Bundle；
- 不访问网络、不执行载荷、不装载程序集。

### 9.3 C

- 参数类型到控件映射为数据驱动总函数；未知必需类型失败关闭；
- 新参数 fixture 零页面代码变化即可完整往返；
- Hint-only 变化不改变传给 Application 的语义对象；
- stale snapshot、冲突和 validation finding 只展示 API 结果；
- 1000 组件列表实体化有界；键盘、对比度与受控负向门有效；
- 产品程序集引用图不含 B 模块、Storage、Spike、Mock 或第三方包。

### 9.4 BC 集成

```plantuml
@startuml
' UML 2.0 sequence diagram
title Product Composer 到确定性 Resolution
skinparam shadowing false
actor "Product Engineer" as User
participant "Workbench Composer" as WB
participant "IForgeApplication" as API
participant "Component Catalog" as CAT
participant "Validator" as VAL
participant "Resolver" as RES

User -> WB : 打开 Definition v0.2
WB -> API : GetProductCatalogSnapshot
API -> CAT : snapshot v2
CAT --> API : exact snapshot
WB -> API : ListProductComponents(snapshot v2)
API --> WB : Manifest + Parameter Schema\n+ optional Hint exact bundles
User -> WB : 选择组件并编辑参数/UI
WB -> API : ValidateProductAssembly
API -> VAL : exact bundle + snapshot
VAL --> API : findings
WB -> API : SaveProductAssembly(expected revision)
API --> WB : new revision + exact digests
WB -> API : ResolveProductAssembly(same snapshot id)
API -> RES : verified assets
RES --> API : canonical Resolution / conflict set
API --> WB : input digests + resolution digest
@enduml
```

验收必须从 Workbench Gateway 进入同一 Application API，真实写入文件 Component Catalog/Product Assembly Repository，重启 Host 后重开并得到相同 Assembly Revision、Snapshot v2 和 Resolution 摘要。成功保存 Assembly 不改变 Snapshot v2；只有组件 Manifest/Parameter Schema 目录真实变化才改变它。测试不得以 Mock Resolver 或页面私有 DTO替代。

## 10. 停止条件

- 需要修改 PEP8-A 已审 Golden、Product Definition v0.1、Catalog Snapshot v1 或 Plan Core v1；
- 需要引入 JsonSchema.Net、Nodify、AvalonDock、CommunityToolkit 或其他第三方包；
- Workbench 需要直接调用 B 模块、Store、文件目录或复制依赖求解；
- Product Component 被扩张为 Runtime Workflow Node/端口/线程模型；
- 需要任意 XAML、脚本、命令、反射类型、未签程序集或 secret literal；
- 需要启动 Development Product Host、Materialize Product UI、构建/运行正式子产品；
- 需要修改 Platform Core、Runtime、Studio、Camera Viewer 或长期契约；
- 任一模块出现无法在本卡范围内关闭的 P0/P1。

## 11. 不批准

- PEP8-D～G、Camera Viewer 或任何正式子产品代码；
- Product Runtime/Workflow 执行、调试或热更新；
- Product UI Materialization、安装包、正式签名、License、自动更新；
- 通用脚本、通用 SAT、低代码云、远程 Forge 或多人实时协作；
- 任何第三方生产依赖；
- Builder/Reviewer 角色 Waiver、远程推送或把自验证称为独立 PASS。

## 12. 完成定义

- [x] A 的独立 PASS 与本地合并事实已核实；
- [x] S 的逐包结论被转化为“本候选零新增第三方包”；
- [x] Catalog Snapshot v2 与公共 Application 契约缺口被显式前置；
- [x] B/C 模块、依赖、串行单写者交接与互斥写入窗口；
- [x] 自动参数控件、跨对象完整性、确定性求解和 UI 行为门可执行；
- [x] PEP8-D～G、Runtime Workflow 与 Camera Viewer 保持锁定；
- [x] 独立架构语义审查 PASS（`748aaf7..0f3fb53` 有限复审，`0 P0 / 0 P1`）；
- [x] Human Architecture Owner 批准 DR-PEP-016（批准输入 `0f3fb53da8f198f3d63c63100a669082fe56d526`）。

## 13. 独立审查修复记录

| Finding | 处置 |
|---|---|
| `PEP8BC-R1-P1-001` | CLOSED CANDIDATE：Composition/UI 不进入可枚举 Catalog；`IProductAssemblyRepository` 以单一 Revision Bundle 在同一临界区完成校验、CAS 与原子替换，失败/崩溃前窗口零可见写入；新增负向与重启 Conformance。 |
| `PEP8BC-R1-P1-002` | CLOSED CANDIDATE：`ListProductComponents` 必须返回与 Snapshot v2 绑定的完整 Manifest/Parameter Schema/可选 Hint 只读 Bundle，使 C 可经唯一 API 自动生成控件。 |
| `PEP8BC-R1-P2-001` | CLOSED CANDIDATE：Editor Hint 排除在 Resolver Snapshot v2 身份域之外。 |
| `PEP8BC-R1-P2-002` | CLOSED CANDIDATE：Assembly Save 不改变 Snapshot v2，序列图显式继续使用同一 Snapshot；组件目录变化才要求重取。 |
| `PEP8BC-R1-P2-003` | CLOSED CANDIDATE：将“写集互斥”修正为 BC-0→B 的串行所有权交接和任一时刻互斥写入。 |
