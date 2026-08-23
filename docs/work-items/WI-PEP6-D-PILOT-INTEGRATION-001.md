# WI-PEP6-D-PILOT-INTEGRATION-001 — 双版本离线试用纵向验收

| 项目 | 内容 |
|---|---|
| 状态 | **IMPLEMENTED · BUILDER SELF-VERIFIED · READY FOR LOCAL INTEGRATION** |
| Builder | Codex Integrator；本卡未补生产语义 |
| Reviewer | DR-PEP-012 Human-approved role waiver；本卡证据不得称为独立 Reviewer PASS |
| 风险 | F3：全链身份、崩溃恢复、离线运行与阶段收口 |

## 1. 目标

从 CLI 和 Workbench 两条公开入口各运行一次 v1/v2 派生、发布和导出；随后关闭 PEP，用独立
productctl/launcher 完成安装、激活和回滚，证明母产品底座与产品现场生命周期彻底分离。

## 2. 非目标

不增加生产 Coordinator、Mock 旁路、真实产品功能、签名信任、自动更新或性能承诺。

## 3. 输入

DR-PEP-001～012 的已批准部分、PEP6-A/B/C 精确本地合并对象与 DR-PEP-012 Builder 自验证证据、两个
Distribution revision 的零 PEP 依赖 Mock Viewer。本卡不把这些自验证对象改称为独立 PASS。

## 4. 写集

```yaml
write_set:
  - QiVisionPlatform.sln
  - pep-dotnet/tests/QiVision.Pep.Pep6.Integration/**
  - docs/pep/README.md
  - docs/work-items/README.md
  - docs/work-items/WI-PEP6-D-PILOT-INTEGRATION-001.md
  - docs/work-items/WI-PEP6-START-CLOSURE-001.md
read_only:
  - pep-dotnet/src/**
  - pep-dotnet/contracts/**
  - decisions/**
protected:
  - pep-dotnet/src/**
  - pep-dotnet/contracts/**
  - decisions/**
  - contracts/**
```

## 5. 执行链

每个前端使用独立 PEP root 和 pilot root：Definition→Snapshot→Validate/Resolve→Derive→Publish→Export
v1/v2→Dispose PEP 并移走 PEP root→productctl Install/Activate v1→launcher→Install/Activate v2→launcher→
Rollback v1→launcher。

## 6. 验收

1. 两条链只经真实前端和 `IForgeApplication`；
2. v1/v2 全部身份从真实字节复算，前端结果逐字段一致；
3. Host 重启后历史 Operation、Publish、Plan、Release 能力和健康快照可重新观察；
4. 四崩溃窗口、永久 I/O、锁竞争、篡改和 reparse 负向全部执行；
5. PEP root 不可访问时 active v2 和 rollback v1 均以 0 退出；
6. pilot root 无 PEP 二进制和内部资产；只包含零 PEP 依赖的 productctl/launcher 与产品版本，旧版本未被删除；
7. 根解决方案零警告零错误，全部测试程序通过；
8. 最终状态只能写“PEP-6 试用就绪”，不得写“正式产品已发布”。

## 7. 必须运行

```text
REQUIRED clean Release build
REQUIRED all conformance and integration programs
REQUIRED two-root frontend E2E and four crash windows
REQUIRED UML, governance, fast-review and no-remote-push audit
```

## 8. 完成证据

精确输入 commits、根目录隔离、全链响应、安装树、activation 历史、离线进程输出、全回归与最终 diff。

## 9. 停止条件

需要修改生产语义；任一上游没有所需 PASS/Waiver；测试装置绕过前端；离线运行仍依赖 PEP；出现删除或假成功。

## 10. Done Checklist

- [x] A/B/C 精确对象齐备
- [x] CLI/Workbench 两条链通过
- [x] 全回归与所有负向通过
- [x] DR-PEP-012 精确 Human Waiver 与 Builder 自验证完成（不称为独立 Reviewer PASS）
- [x] 本地 main 收口
- [x] 无远程推送

## 11. Integrator 自验证交付记录

### 11.1 精确输入与实现边界

PEP6-D 基线为本地 `main@14f68ea10a240f67e6e3b727e00442f04e2d5f2f`，其中：

- PEP6-A 运维查询合并对象为 `36ca9b5`；
- PEP6-B 存储与健康合并对象为 `54d3a51`；
- PEP6-C1/C2 Product Lifecycle 合并对象分别为 `0d04551` / `14f68ea`。

本卡只新增 `QiVision.Pep.Pep6.Integration` 测试装置并登记根 solution，不修改任何生产源码、公共契约、
Decision Record、身份投影、Manifest 或 Golden。测试使用两个彼此隔离的 PEP root 与 pilot root，分别以真实
`ForgeCli` 和 `WorkbenchForgeGateway` 作为唯一前端入口。

候选 `ceae592e39507a40f128a1c1d625c712cb62bd0f` 已通过 `--no-ff` 本地合并为
`main@396b3ac97330824f04483f4d5484e9707f0a521f`；合并树与候选树逐字节一致。

### 11.2 两前端双版本离线链

两条链均在同一 `mock.camera-viewer@0.1.0` 产品身份下，通过公开 Create → Save 产生 v1/v2 两个 Definition
revision；二者语义摘要与 Distribution identity 不同。每条链都完成：

```text
Create/Save → Snapshot → Validate/Resolve → Derive → explicit Publish → Export
→ Dispose/Move PEP root → productctl install/activate v1 → launcher self-test
→ install/activate v2 → launcher self-test → rollback v1 → launcher self-test
```

PEP 重启后，前端重新观察到两次 Derivation、两次 Publish、两个精确 Plan 绑定、Release Capability Index；
Host 的 stopped/running 健康快照保持只读且全部 Store 为 healthy。PEP root 移走后，三个产品启动均以 0 退出，
activation generation 为 1、2、3；v1/v2 不可变版本目录同时保留，pilot root 无 PEP 程序集、Definition、Plan
或 Build Record 正文。

### 11.3 崩溃、安全与回归

- D 层再次执行 `BeforeVersionVisible`、`AfterVersionVisible`、`BeforePointerVisible`、
  `AfterPointerVisible` 四窗口；恢复只观察到完整旧版本或完整新版本；
- Product Lifecycle 上游套件继续覆盖 sidecar/Manifest/payload/operation/pointer 篡改、路径逃逸、Windows
  大小写碰撞、reparse、非法根和不可变冲突；Storage 上游套件继续覆盖永久 I/O 与真实锁竞争；
- Core、productctl、launcher 的程序集与 TypeRef 精确审计无 `QiVision.Pep.*`、`System.Net*` 或 HTTP 引用；
- 根 solution clean Release `0 warning / 0 error`；顶层 `22` 套程序合计 `253/253 PASS`，其中本卡 `2/2`；
- 官方 PlantUML `1.2026.6` 对 `75` 张图、`31` 个文件执行 `-checkonly` 通过；本项目 scoped format 与
  `git diff --check` 通过；
- 突然断电后的目录元数据持久性仍为 `NOT_VERIFIED`；PEP-6 只达到**试用就绪**，不代表正式产品发布；
- 本记录是 **Human-approved role waiver + Builder self-verification**，不是独立 Reviewer PASS；未推送远程。
