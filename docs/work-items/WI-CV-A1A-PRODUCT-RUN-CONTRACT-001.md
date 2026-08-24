# WI-CV-A1A-PRODUCT-RUN-CONTRACT-001 — Product Launch / Development Run 机器契约

| 项目 | 内容 |
|---|---|
| 状态 | **BUILDER SELF-REVIEW PASS · NOT AN INDEPENDENT REVIEWER PASS · AWAITING MERGE DECISION** |
| Builder / Contract Editor | Codex（本卡单一写者） |
| 基线 | `5d47f493754f7d9eabd19d9dbe85137df2454311` |
| 分支 | `codex/cv-a1a-product-run-contract-001` |
| 批准依据 | [DR-CV-001](../../decisions/DR-CV-001.md)、[Camera Viewer MVP 开工收口](WI-CAMERA-VIEWER-MVP-START-CLOSURE-001.md) |

## 1. 目标

把 DR-CV-001 仅解锁的 CV-A1a 语义落为可解析 Schema、向量、公共 DTO/Port、身份投影和 Conformance；
不得提前实现进程运行或 Camera Viewer 产品代码。

## 2. 规范输入

- [DR-CV-001](../../decisions/DR-CV-001.md)
- [Product Launch / Development Run 协议](../pep/QiVision_Product_Run_Profile与本地监督协议_v0.1.md)
- [Camera Viewer MVP 开工收口](WI-CAMERA-VIEWER-MVP-START-CLOSURE-001.md)

## 3. 角色边界

Codex 是本卡唯一 Contract Editor。Builder 自验证只证明机械和行为检查通过，不能替代独立 Reviewer。

## 4. 写集与保护面

```yaml
write_set:
  - pep-dotnet/contracts/product-run/**
  - pep-dotnet/contracts/registries/projection-registry.json
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/ProjectionVersions.cs
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/ProductRunIdentityProjection.cs
  - pep-dotnet/src/QiVision.Pep.Contracts/Application/ProductRunContracts.cs
  - pep-dotnet/src/QiVision.Pep.Contracts/Ports/ProductRunPorts.cs
  - pep-dotnet/tests/QiVision.Pep.ProductRun.Conformance/**
  - docs/work-items/WI-CV-A1A-PRODUCT-RUN-CONTRACT-001.md
protected:
  - QiVisionPlatform.sln
  - pep-dotnet/src/QiVision.Pep.Application/**
  - pep-dotnet/src/QiVision.Pep.Storage/**
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/PepIdentityProjection.cs
  - pep-dotnet/contracts/application/**
  - pep-dotnet/contracts/{product-definition,plan-core,payload-manifest,distribution-manifest}/**
  - pep-dotnet/fixtures/**
  - products/camera-viewer/**
  - Platform Core、Runtime、Studio
```

根 solution 属 Integrator 保护面，本卡不登记新测试项目；审查与集成通过后再由对应 Integrator 统一登记。

## 5. 交付语义

1. `qivision.product-launch/v1` 是 Distribution 内唯一签名运行入口事实；入口、固定参数、目标和监督能力变化会改变其摘要。
2. `pep.engineering-kit/v1`、`pep.development-run-config/v1` 和 `pep.resolved-run-plan/v1` 是 PEP 内部不可变对象，分别具有独立投影；配置只允许 team→user 两级、typed slot 和 secret reference。
3. `pep.run-session-record/v1` 是可变恢复权威，不进入 projection registry；保存 desired/observed state、generation、进程身份、观察、停止、退出、清理和有界诊断引用。
4. `pep.local-supervision/v1` 是消息协议而非身份对象；`windows-inherited-duplex/v1` 使用只向目标子进程继承的独立 duplex handles、`u32_le` 长度前缀、UTF-8 canonical JSON 和 262144-byte 上限。
5. Session Store Port 固定 Start 幂等、owner fence、显式 expired-owner takeover + 精确进程缺席证据、desired stop 与 observed CAS 分权、原子 outbox 和非终态扫描。
6. v1 仅 `launch_owned`，自动重启和 breakaway 均禁用；Job close 必须收口进程树。当前只定义契约，不提供 Job/Runner/Store 实现。

## 6. 可执行 Conformance

`QiVision.Pep.ProductRun.Conformance` 必须证明：

- 六组 Schema 均 `additionalProperties:false`，每组至少一条正向和负向向量，并由同一个 Schema 子集执行器验证；
- 四个不可变投影在 Registry/`ProjectionVersions.All` 中精确存在，Session/监督消息明确不存在；
- 四项身份 Golden 稳定，Launch 入口变化会改变摘要；
- Session DTO 和结果 DTO 不允许非法状态/载荷组合；
- 帧长度、截断、非规范 JSON 和超限输入失败关闭；Profile 与 Codec 上限、stdout/stderr 角色、breakaway/Job close 纪律一致；
- owner takeover Port 必须携 `ProductRunAbsenceAttestation`，契约程序集不得出现 Runner/Job Object 实现。

## 7. REQUIRED 验证命令与不批准边界

```powershell
# REQUIRED：新机器契约
dotnet run --project pep-dotnet/tests/QiVision.Pep.ProductRun.Conformance/QiVision.Pep.ProductRun.Conformance.csproj -c Release
# REQUIRED：根解决方案回归构建；限制并发以避开本机 MSBuild worker 资源故障
dotnet build QiVisionPlatform.sln -c Release --nologo -m:1
# REQUIRED：UML 2.0 文档语法
& tools/governance/Test-Uml2Documentation.ps1 -PlantUmlJar C:\Users\zqfly\AppData\Local\Temp\plantuml-1.2026.6.jar
```

### 7.1 不批准与后续边界

本卡不实现 CV-A1b 的 Run Planner、文件型 Session Store、通用 Forge Runner、Job Object、进程启动/停止和恢复；
不实现 CV-A2 Platform Transport；不创建 Camera Viewer App/Runtime；不修改现有 PEP/Application/Platform Core/Runtime/Studio。
Builder 的本地验证不得称为独立 Reviewer PASS，也不产生 CV-A1b 开工授权。

## 8. Builder 验证记录

- Product Run Conformance：`9/9 PASS`；
- 根解决方案 Release 单进程构建：`0 warning / 0 error`（首次并行构建发生 MSBuild worker 异常退出，单进程复跑证明非代码错误）；
- 23 个真实测试项目：`266/266 PASS`（含 Workbench 20 页离屏渲染及受控负向门）；
- `dotnet format --verify-no-changes`：Domain、Contracts、新 Conformance 均 PASS；
- UML 2.0：`85 diagrams / 34 files / parser=True`；
- Governance：DOC/LAYOUT/SCOPE PASS；提交前的 GIT 检查按预期待提交后复跑。

### 8.1 Human 授权的 Builder 自审

Human Architecture Owner 在同一会话明确回复“你自己审查即可”。本轮因此由原 Builder 做实质语义复审；这是
角色例外的事实记录，不得写成独立 Reviewer PASS。自审发现并关闭：

| Finding | 严重度 | 问题 | 关闭方式 |
|---|---|---|---|
| `SR-CV-A1A-P1-01` | P1 | Resolved Run Plan 未绑定 Payload Manifest，且 workspace/session namespace/supervision endpoint/log budget 被压成一个模糊策略 | 增加精确摘要及四项独立策略字段，更新 Golden |
| `SR-CV-A1A-P1-02` | P1 | 路径允许 `./` 等非规范别名；slot 数组允许同一 slot 多次出现；Kit toolchain 缺来源 | 收紧路径；slot 改为键唯一对象；增加 toolchain source 与负向向量 |
| `SR-CV-A1A-P1-03` | P1 | post-start Session 可缺进程身份，outbox Event 不带 generation，Stop Port 丢 reason/deadline，absence evidence 类型不封闭 | DTO/Schema/Port 同步补齐并新增非法组合测试 |

修复后根解决方案 `0 warning / 0 error`，Product Run `9/9`、全仓 `266/266`。新增 P0/P1：无。

## 9. 停止条件

- 任一机器 Schema 无法解析，或正向向量被拒、负向向量被接受；
- Session/监督消息误入 projection registry，或 Kit/Config/Session 污染 Distribution 身份；
- takeover 不再要求精确 absence attestation，普通 acquire 可以抢过期 owner，或旧 fence 可以写入；
- 监督通道回退到 stdout/stderr、允许 shell/任意命令、自动重启、breakaway 或 attach；
- 需要修改本卡 protected 路径、实现 Runner/Store/Camera 产品代码才能通过；
- 构建或既有回归出现可复现的语义失败。

## 10. Done Checklist

- [x] 六组 Schema、正/负向量及 Windows 物理 Profile 已落地
- [x] 四个不可变身份投影与 Registry 已同步，两个可变对象明确排除
- [x] 配置作用域、Run Plan、Session、所有权、停止与 absence attestation DTO/Port 已落地
- [x] 帧长度、canonical JSON、截断和越界输入失败关闭
- [x] 新 Conformance `9/9 PASS`
- [x] 根构建与 23 个真实测试项目回归通过
- [x] 文档链接、UML 2.0、格式与写集检查通过
- [x] Human 明确授权 Builder 自审；三项 P1 已关闭（不称为独立 Reviewer PASS）
- [ ] Human Architecture Owner 批准合并（本卡尚未请求）
