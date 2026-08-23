# WI-PEP6-D-PILOT-INTEGRATION-001 — 双版本离线试用纵向验收

| 项目 | 内容 |
|---|---|
| 状态 | **BLOCKED · DRAFT**；等待 PEP6-A/B/C 全部通过 |
| Builder | Integrator；不得在本卡补生产语义 |
| Reviewer | 独立 Reviewer 或精确 Human Waiver |
| 风险 | F3：全链身份、崩溃恢复、离线运行与阶段收口 |

## 1. 目标

从 CLI 和 Workbench 两条公开入口各运行一次 v1/v2 派生、发布和导出；随后关闭 PEP，用独立
productctl/launcher 完成安装、激活和回滚，证明母产品底座与产品现场生命周期彻底分离。

## 2. 非目标

不增加生产 Coordinator、Mock 旁路、真实产品功能、签名信任、自动更新或性能承诺。

## 3. 输入

DR-PEP-001～011 的已批准部分、PEP6-A/B/C 精确 PASS 对象、两个版本的零 PEP 依赖 Mock Viewer。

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

- [ ] A/B/C 精确对象齐备
- [ ] CLI/Workbench 两条链通过
- [ ] 全回归与所有负向通过
- [ ] 独立 Reviewer PASS 或精确 Human Waiver
- [ ] 本地 main 收口且无远程推送
