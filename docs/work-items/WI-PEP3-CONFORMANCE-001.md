# WI-PEP3-CONFORMANCE-001 — PEP3-C2 F-CONFORMANCE

| 项目 | 内容 |
|---|---|
| 状态 | **Builder 完成；待独立语义审查** |
| Builder | Codex（本卡唯一写者） |
| 基线 | `main@a1f04f9db0c6b15bb1f44d4c4f7c7bc047d9021f`；PEP3-A 已经独立 Reviewer PASS 并合入本地 main |
| 批准依据 | [DR-PEP-005](../../decisions/DR-PEP-005.md) 的 PEP3-C2；可在 PEP3-B 审查期间独立实施 |

## 1. 目标与模块边界

实现纯内存 F-CONFORMANCE 判断内核：

1. 校验冻结 `pep.plan-core/v1` 的规范字节与摘要；
2. 按 Plan 已选 Capability、Extension 存在性与目标平台确定检查是否适用；
3. 校验 Provider 返回的逐项结果，缺失的适用检查按 `skipped/required_result_missing` 处理；
4. 生成确定性的 `pep.conformance-report/v1` 规范 JSON；
5. 第一阶段仅当全部适用检查为 `pass` 时允许继续。

本模块**不持有或调用** `IConformanceProvider`，不执行外部检查，不定义 Runtime Plugin、Studio UI、Template 或 Service Payload 的专用判据。F-PIPELINE 后续负责调用 Provider，并把结果交给本模块；各 Payload Owner 继续拥有检查实现。

## 2. 冻结语义

### 2.1 四层检查矩阵

每个第一阶段矩阵必须同时包含：Contract Vectors、Extension Envelope、Payload Owner、Product Smoke 四层；缺任一层即拒绝创建。Contract Vector 检查无条件适用，不得按目标、能力或 Extension 裁剪；Extension Envelope 检查必须以存在 Extension 为适用条件。

矩阵在 Evaluator 构造时复制并变成只读数据；Schedule 和单项 Schedule 没有公共构造器，调用方不能删检查、改版本或把适用检查改成 `not_applicable`。这不是 UI 配置面，也不提供 Waiver。

### 2.2 适用性和阻断规则

- 目标不匹配：`not_applicable/target_not_selected`；
- 必需 Capability 未选：`not_applicable/required_capability_not_selected:<sorted IDs>`；
- 要求 Extension 而 Plan 未选择：`not_applicable/no_extension_selected`；
- 适用检查没有返回结果：`skipped/required_result_missing`；
- 适用检查不得自行返回 `not_applicable`；Provider 不得返回未调度、重复或版本不匹配的结果；
- 任一适用 `fail` 或 `skipped` 阻断；只有 `pass` 和由调度器产生的 `not_applicable` 不阻断。

所有检查绑定同一个由后续 Coordinator 准备的冻结 Conformance 输入快照摘要。该快照用于把 Plan、目标与受管构建输入绑定为同一审计对象；本卡不另造它的机器编码，也不允许每个 Provider 私自声明互不一致的输入事实。

### 2.3 报告

报告使用 PEP3-A 已冻结的 `pep.conformance-report/v1`：检查按 ID Ordinal 排序，Evidence 按 identity/media/digest 排序，outcome 使用 `pass|fail|skipped|not_applicable`；后两者必须有机器原因。检查 ID、media type 和摘要在序列化前按机器 Schema 域验证，避免生成 Schema 自己会拒绝的报告。

## 3. 非目标和诚实缺口

- 本卡不提供真实检查器、Mock Build Executor、F-PACKAGE、F-PUBLISH、F-PIPELINE 或第二套 Forge API。
- 精确的第一阶段检查 ID/版本与 Capability 映射由 PEP3-D/E 的组合根以本模块只读矩阵输入组装，并必须接受独立集成审查；本卡冻结的是矩阵不变量、裁剪算法与报告，不伪造尚未实现的 Owner 检查。
- `ConformanceErrorCodes` 是模块内部失败分类，本卡不修改公共 Error Registry；若 PEP3-D 将其映射为 Application 公共错误，须走 Registry additive 流程。
- 本卡不引入 Waiver、`pass_with_waiver`、可选适用检查或隐藏降级通路。

## 4. 写集

```yaml
write_set:
  - pep-dotnet/src/QiVision.Pep.Conformance/**
  - pep-dotnet/tests/QiVision.Pep.ConformanceEngine.Conformance/**
  - docs/work-items/WI-PEP3-CONFORMANCE-001.md
  - docs/work-items/WI-PEP3-START-CLOSURE-001.md
  - docs/work-items/README.md
  - docs/pep/README.md
read_only:
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/contracts/conformance-report/v1/**
  - pep-dotnet/contracts/plan-core/v1/**
  - docs/pep/QiVision_Forge_引擎模块与接口_v0.1.md
  - decisions/DR-PEP-005.md
protected:
  - pep-dotnet/src/QiVision.Pep.Contracts/**
  - pep-dotnet/src/QiVision.Pep.Domain/**
  - pep-dotnet/contracts/**
  - pep-dotnet/fixtures/**
  - docs/pep/examples/**
  - decisions/**
  - QiVisionPlatform.sln
  - Directory.Build.props
```

## 5. 直接依赖

- `main@a1f04f9db0c6b15bb1f44d4c4f7c7bc047d9021f`；
- [DR-PEP-005](../../decisions/DR-PEP-005.md)；
- PEP3-A 的 `pep.conformance-report/v1` 与 PEP-0 `pep.plan-core/v1`、CanonicalJson、`ConformanceResult`。

## 6. 验收标准

1. Capability、Extension 与目标裁剪确定，原因字符串稳定；输入矩阵顺序不影响 Schedule/Report。
2. 四层缺失、重复 ID、条件化 Contract Vector 与无条件 Extension Envelope 均被拒绝。
3. Schedule 及检查项不能由外部构造或修改，调用方不能删除必需检查或改写适用性。
4. 缺失结果成为 `skipped` 并阻断；`fail/skipped` 阻断；调度器产生的 `not_applicable` 不阻断。
5. 适用检查自降级、未调度/重复/错版本结果和非法 evidence 均拒绝。
6. Plan 投影、规范字节与摘要三者一致；缺失/重复 Capability 或 Extension 身份拒绝。
7. 报告为规范 JSON，排序稳定，字段符合 v1 机器面，并绑定精确 Plan/Input 摘要。
8. 根解决方案和模块 Release 构建均为 0 warning / 0 error，PEP-0～2 与本模块回归全部通过。

## 7. REQUIRED 验证命令

```powershell
dotnet restore .\QiVisionPlatform.sln
dotnet build .\QiVisionPlatform.sln -c Release --no-restore
dotnet build .\pep-dotnet\tests\QiVision.Pep.ConformanceEngine.Conformance\QiVision.Pep.ConformanceEngine.Conformance.csproj -c Release --no-restore
dotnet run --project .\pep-dotnet\tests\QiVision.Pep.ConformanceEngine.Conformance\QiVision.Pep.ConformanceEngine.Conformance.csproj -c Release --no-build
dotnet format .\pep-dotnet\src\QiVision.Pep.Conformance\QiVision.Pep.Conformance.csproj --verify-no-changes --no-restore
dotnet format .\pep-dotnet\tests\QiVision.Pep.ConformanceEngine.Conformance\QiVision.Pep.ConformanceEngine.Conformance.csproj --verify-no-changes --no-restore
```

并复跑 PEP-0～2 的九套既有 Conformance/Integration 程序。

## 8. Evidence

- 根解决方案 Release：`0 warnings / 0 errors`；新模块 Release：`0 warnings / 0 errors`。
- 既有 PEP-0～2：`106/106 PASS`；F-CONFORMANCE：`9/9 PASS`；合计 `115/115 PASS`。
- 自审发现并关闭一条实质绕过：公开 record Schedule 可由调用方删除检查或改写适用性；最终实现改为只有模块可构造的只读 Schedule/Check，并以测试锁定。
- 独立 Reviewer 尚未完成；本卡不自宣语义 PASS。未创建 Evidence Manifest，因此封装层可保持 `NOT_VERIFIED`。

## 9. 停止条件

- 实现需要修改 PEP3-A/PEP-0 公共契约、Plan Core、报告 Schema、Golden 或 Error Registry；
- 模块试图直接运行 Provider、执行任意代码或定义 Payload Owner 的业务检查；
- 存在删除适用检查、Waiver 或把适用检查降级为 `not_applicable` 的通路；
- 独立 Reviewer 发现具有可复现路径的 P0/P1。

## 10. Done Checklist

- [x] 检查矩阵、Plan 裁剪和阻断语义完成；
- [x] v1 规范报告生成完成；
- [x] 9 项模块 Conformance 通过；
- [x] PEP-0～2 的 106 项回归通过；
- [x] 写集与冻结面自查完成；
- [ ] 独立 Reviewer PASS；
- [ ] 合入本地 main；
- [ ] 在 PEP3-D/E 组装精确第一阶段检查注册表。
