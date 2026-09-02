# WI-PEP-ALPHA-USABILITY-001 — 首次使用入口与显式 Mock 示例准备

| 字段 | 值 |
|---|---|
| 状态 | IMPLEMENTED · BUILDER SELF-VERIFIED |
| 日期 | 2026-08-24 |
| Builder | Codex |
| 分支 | `codex/pep-alpha-usability-001` |
| 基线 | `main@5037310fee00c4f35d867a3b11e5a8643990ddcb` |

## 1. 用户问题与可复现路径

正式 Workbench 在全新数据根上的首启路径形成循环：

1. 产品目录处于 `Empty`，提示去 Product Designer 新建；
2. Product Designer 处于 `Empty`，提示从产品目录打开或用模板新建；
3. 两页的操作条都位于 `SurfaceStateHost` 内，被 `Empty` 覆盖层隐藏；
4. 用户无法创建第一个 Product Definition；原内置模板还违反 v0.1 Schema 的
   `capabilities.minItems=1` 与 `template` / `brand` 非空约束。

这是一条可观察的首启操作死路，不是视觉偏好。

## 2. 范围

### write_set

- `pep-dotnet/src/QiVision.Pep.Application/ForgeBundledSampleCatalog.cs`
- `pep-dotnet/src/QiVision.Pep.Application/ForgeHost.cs`
- `pep-dotnet/src/QiVision.Pep.Workbench/**`
- `pep-dotnet/tests/QiVision.Pep.Workbench.Conformance/**`
- `docs/work-items/WI-PEP-ALPHA-USABILITY-001.md`

### protected / zero-change

- `contracts/**`、`decisions/**`、身份投影、Schema、Golden、Error Registry；
- `IForgeApplication` 及其 21 项业务操作；
- F-PIPELINE、F-PACKAGE、F-PUBLISH、签名、License 与发布原子性；
- Platform Core、Runtime、Studio；
- 根解决方案与远程仓库。

## 3. 实现边界

1. Catalog 的筛选、新建入口与 Designer 的模板入口必须位于 `SurfaceStateHost` 外；
   `Empty` 只能覆盖内容区，不能覆盖离开 `Empty` 的动作。
2. 内置模板必须是 `pep.product-definition/v0.1` 的合法实例；创建仍只走
   `IForgeApplication.CreateDefinitionAsync`，UI 不私写 Definition Store。
3. “准备 Mock 示例”必须由用户显式触发；启动 Workbench 不得自动写任何资产或定义，
   按钮和辅助说明不得暗示此步骤已经启动、派生、发布或安装子产品。
4. 示例 Catalog 固定为 13 项 Mock 资产，使用不可变 `Put`：原有 8 项 Definition/派生
   资产之外，显式加入 Parameter Schema、Product Component、Editor Hints、Product
   Composition 与 Product UI Composition；相同字节重复安装幂等，同身份异字节失败，
   不覆盖用户数据。
5. Catalog 安装是 Forge Host 管理动作，不加入 `IForgeApplication`；Definition 创建、校验、
   求解仍经正式 Workbench Gateway。
6. 示例准备到 `ValidationResult + Resolved Plan` 为止；不得自动派生、发布或导出。
7. 示例继续标记为 Mock、非受信、非生产，不得被描述成正式相机产品。

## 4. 验收

- 新数据根：Catalog `Empty` 时“新建定义”仍可见、可执行；
- Designer `Empty` 时“从模板新建”仍可见、可执行；
- 模板创建成功后由公共 API 重新打开，Catalog 可查询到该 Definition；
- 显式示例操作安装 13 项资产、校验 0 Finding、求解得到 Plan，并允许正式 Product
  Composer 通过公共 API 完成首个 Assembly 创建；
- 第二次执行新增 0、复用 13，Definition 与 Assembly 不被覆盖；
- 示例准备后 Derivation Operation 与 Release binding 均为 0；
- Workbench 引用图仍只有 Application 项目，不引用 Store/F-* 或 Spike；
- Release 构建 0 警告 / 0 错误，Workbench Conformance 与既有回归通过；
- 不推送远程，不自称独立 Reviewer PASS。

## 5. 非目标与后续

- 本卡不冻结视觉规范，也不实现正式安装器、真实工具链、真实签名或正式产品资产；
- “一键跑完整派生/发布/安装”不在本卡自动执行，避免把不可逆动作藏在首启引导里；
- 真机读屏顺序、指针命中与长时间性能仍按既有记录保持 `NOT_VERIFIED`。

## 6. Builder 自验证

- 根解决方案 Release 构建：0 warning / 0 error；
- Application Conformance：10/10 PASS；
- Workbench Conformance：28/28 PASS；
- 全部 22 套件：255/255 PASS；
- Workbench 离屏渲染：20/20，虚拟化 1 项、键盘 10 页、负向控制 2 项均通过；
- 本记录仅为 Builder 自验证，不宣称独立 Reviewer PASS；未合并、未推送。
