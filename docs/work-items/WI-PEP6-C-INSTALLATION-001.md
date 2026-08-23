# WI-PEP6-C-INSTALLATION-001 — 不可变试用安装、激活与回滚

| 项目 | 内容 |
|---|---|
| 状态 | **C1 BUILDER COMPLETE · REVIEW REQUIRED**；C2 未启动，C1 未经独立审查不得合并或作为 C2 基线 |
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
- [x] C1 Product Lifecycle Kit 独立验证与不可变版本目录 Builder 候选完成
- [ ] C1 独立 Reviewer PASS 或精确 Human Waiver
- [ ] C2 激活/回滚、Mock 构建输出接线与四崩溃窗口完成
- [ ] 四崩溃窗口和篡改路径全部通过
- [ ] 独立 Reviewer PASS 或精确 Human Waiver
- [ ] 无远程推送

## 11. C1 Builder 交付记录

### 11.1 实现边界

C1 新增三个零 PEP 依赖产品程序集：`QiVision.ProductLifecycle.Core`、`qivision-productctl` 和
`qivision-product-launcher`。本波只实现以下语义：

- 以独立 JSON/JCS、SHA-256 和路径实现复算 Distribution/Payload/Candidate 身份、Mock 签名与
  `publication-binding.json` 的 Manifest 绑定；不调用 PEP Package、Domain 或 Application；
- 首次创建绝对、非卷根、非 reparse、原本不存在的试用根；后续从工具自身位置向上定位根；
- 以 `product_id + distribution_id` 建立不可变版本目录，同一精确字节重放幂等，漂移失败关闭；
- 安装 Operation 使用确定性 ID、create-once/finalize-once 日志与确定性 pending 目录；版本公开前崩溃只保留
  pending 证据，版本公开后响应丢失由同一 Operation 重放补完；
- `productctl` 本波开放 `install/list/verify`；`launcher --self-test` 只验证显式版本。`activate/rollback/status`、
  活动指针与真实产品进程启动明确留给 C2。

产品程序集引用图不含 `QiVision.Pep.*`、网络客户端或 Store。Conformance 可以使用 PEP 打包器构造权威测试
输入，但产品程序集和运行路径不引用这些测试依赖。

### 11.2 Mock sidecar 的诚实边界

产品侧可以独立验证 Candidate、Distribution、Manifest digest 与 payload 的交叉绑定，并拒绝这些绑定字段的
篡改。`release_key`、`publication_id`、`published_utc` 与 `binding_version` 是公开 binding 的回声，但在真实
签名/来源信任未获批准时，没有第三个离线信任锚可证明攻击者没有同时重写一个仍然自洽的 Mock sidecar。
因此 C1 不虚构来源真实性；C2 必须让 PEP Export adapter 从精确公开 binding 生成 sidecar，并以集成测试证明
逐字段一致。正式来源信任仍属于真实签名/密钥的后续批准范围。

### 11.3 验证结果

- Product Lifecycle Release 构建：`0 warning / 0 error`；C1 Conformance `11/11 PASS`；
- 根解决方案 Release：`0 warning / 0 error`；仓库顶层 `21` 套测试程序合计 `239/239 PASS`；
- 真实 Windows 目录联接作为 reparse 负向输入，路径逃逸、大小写碰撞、extra file、payload/Manifest/sidecar、
  已安装目录与 Operation 篡改均失败关闭；
- 真实 PEP Packager 产物由产品侧独立实现复算通过；PEP 导出源移走后，受管根内的 productctl 与 launcher
  仍能列举并验证已安装版本；
- 四个新增项目的 `dotnet format --verify-no-changes` 与 `git diff --check` 通过；根 solution 未在 C1 修改，
  登记留给后续 Integrator；
- Builder 自验证不等于独立 Reviewer PASS；未合并、未推送。
