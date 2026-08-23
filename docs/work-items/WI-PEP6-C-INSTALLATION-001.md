# WI-PEP6-C-INSTALLATION-001 — 不可变试用安装、激活与回滚

| 项目 | 内容 |
|---|---|
| 状态 | **APPROVED · READY**；由 DR-PEP-011 解锁，可与 PEP6-A/B 保持写集互斥实施 |
| Builder | Product Lifecycle Builder；Mock Fixture Builder 在后续接线波次唯一写入构建输出 |
| Reviewer | 独立 Reviewer 或精确 Human Waiver |
| 风险 | F3：安装根写入、崩溃恢复、原子激活、回滚 |

## 1. 目标

交付零 PEP 依赖的 `qivision-productctl.exe` 与 `qivision-product-launcher.exe`。PEP 离线后，productctl
把 verified export 安装为不可变并存版本并显式切换/回滚；launcher 验证活动指针与目标版本后启动产品。

## 2. 非目标

不实现 MSI/MSIX、系统服务、驱动、开始菜单、自动更新、联网、静默安装、卸载删除、自包含 Runtime 或
真实签名信任。目录布局、sidecar 与生命周期日志仅在 DR 批准后成为内部 v1 投影；本卡不修改既有
Distribution Manifest 或任何冻结身份投影。

## 3. 独立工具命令候选

```text
qivision-productctl install --source <verified-export> --root <new-pilot-root>
qivision-productctl list
qivision-productctl verify <distribution-id>
qivision-productctl activate <distribution-id>
qivision-productctl rollback <distribution-id>
qivision-productctl status
qivision-product-launcher [--self-test]
```

初次 install 是唯一接受 `--root` 的动作，且目标必须不存在、是绝对本地路径、不是卷根或 reparse。
安装后的 productctl/launcher 从自身位置确定根，不再接受 `--root`。PEP Export adapter 在导出根增加
`publication-binding.json`，其字段来自精确公开 binding 并绑定 Distribution Manifest digest；sidecar 不进入
Distribution identity。工具以独立实现交叉验证 sidecar、Manifest、Mock 签名与 payload，不调用
`IForgeApplication`。Mock sidecar 只证明内部一致性，不构成正式来源信任。

## 4. 写集

```yaml
write_set:
  - QiVisionPlatform.sln
  - pep-dotnet/src/QiVision.Pep.Deployment/**
  - pep-dotnet/tests/QiVision.Pep.Pep5.Integration/**
  - product-dotnet/lifecycle/**
  - pep-dotnet/src/QiVision.Pep.MockBuildRunner/**
  - pep-dotnet/tests/QiVision.ProductLifecycle.Conformance/**
  - pep-dotnet/tests/QiVision.Pep.MockBuildExecutor.Conformance/**
  - docs/work-items/WI-PEP6-C-INSTALLATION-001.md
read_only:
  - spikes/pep6-install-lifecycle/**
  - decisions/DR-PEP-011.md
  - pep-dotnet/contracts/payload-manifest/v1/**
  - pep-dotnet/contracts/distribution-manifest/v1/**
  - pep-dotnet/src/QiVision.Pep.Package/**
protected:
  - decisions/**
  - contracts/**
  - docs/pep/examples/**
  - pep-dotnet/src/QiVision.Pep.Domain/Identity/**
```

产品代码不得引用 Spike 或任何 PEP 项目。Product Lifecycle Kit 与 Mock 构建输出分波合入，根 solution
只由 Integrator 修改。若 `product-dotnet/**` 根目录未获批准，本卡停止，不得把工具塞回 PEP Application。

## 5. 不变量

- version key = product ID + distribution ID；版本目录公开后不可变；
- publication sidecar 必须与 Manifest/Candidate/Distribution identities 一致；篡改或缺失即拒绝；
- productctl operation journal 与 activation 独立持久化，均 create-once/finalize-once；
- activation generation 单调不复用；同一活动版本重放不增加 generation；
- 指针替换前重新验证版本目录，替换后响应可由指针确定性重建；
- 旧活动版本只在新指针可见时失去活动身份；不得出现无活动窗口；
- 隔离只阻止使用，不删除目录；损坏的当前活动版本必须报告 degraded，不自动切换。
- launcher 每次启动都验证 activation 与目标版本；验证失败不得猜测旧版本或连接 PEP。
- 进程崩溃与可控 I/O 失败属于本卡验收；突然断电后的目录元数据持久性保持 `NOT_VERIFIED`，在客户现场部署前另设证据门。

## 6. 验收

1. 安装 v1/v2、精确重放和异字节冲突；
2. v1→v2→v1 generation 单调，三次操作持久且重启可读；
3. 四个批准崩溃窗口分别收敛到旧或新活动版本；
4. pointer/publication sidecar/manifest/payload/operation 任一篡改均失败关闭；
5. 路径逃逸、Windows 大小写碰撞、reparse 与越权根全部拒绝；
6. productctl 与 launcher 的程序集引用图无 `QiVision.Pep.*`、网络客户端或 Store；
7. PEP root 离线后 productctl 安装/激活 v2、回滚 v1，launcher 两次均成功启动；
8. PEP 的派生、发布和导出不会自动启动 productctl。

## 7. 必须运行

```text
REQUIRED deployment conformance with crash injection and tamper/path negatives
REQUIRED zero-PEP-dependency productctl/launcher reference graph
REQUIRED root Release build and full regression
REQUIRED official UML parser and exact reference graph audit
```

## 8. 完成证据

安装树哈希、activation 每代字节、四崩溃窗口、离线 productctl/launcher 输出、引用图和无删除审计。

## 9. 停止条件

需要覆盖/合并/删除已有目录；安装会自动发布或激活；productctl/launcher 连接 PEP；需要真实签名或 OS 集成。

## 10. Done Checklist

- [ ] DR/A/B 已完成
- [ ] Product Lifecycle Kit 与 Mock 构建输出分波完成
- [ ] 四崩溃窗口和篡改路径全部通过
- [ ] 独立 Reviewer PASS 或精确 Human Waiver
- [ ] 无远程推送
