# WI-PEP6-INSTALL-LIFECYCLE-SPIKE-001 — 目录型安装与激活指针可行性验证

| 项目 | 内容 |
|---|---|
| 状态 | **DONE；Builder self-verification 8/8 PASS**；隔离 Spike，不是 PEP-6 生产实现或 Reviewer PASS |
| Builder | Codex |
| Reviewer | 未指派；Builder 结果只能记为自验证 |
| 基线 | `deb6d58`（PEP-6 候选，不代表批准） |
| 风险 | 文件系统原子性、崩溃恢复、不可变版本与回滚 |

## 1. 目标

用一个不引用 `pep-dotnet`、不进入根解决方案的 .NET 控制台 Spike，证明同卷目录重命名和原子激活指针
足以表达 PEP-6 候选中的并存安装、显式激活与回滚。结果只回答可行性，不冻结公共 DTO、路径或错误码。

## 2. 非目标

不实现商业安装器、真实签名、系统服务、自动更新、卸载、清理策略、公共 API、Product Lifecycle Kit、
稳定 launcher、`publication-binding.json` 或 PEP 导出接线。Spike 中的 JSON 字段和目录名不是规范来源，
生产实现不得引用本项目。

## 3. 输入

- [PEP-6 候选](./WI-PEP6-START-CLOSURE-001.md) §3.3/§3.4；
- PEP-5 已验证的不可覆写导出纪律；
- Windows 同卷 `File.Move` 与刷盘原语，仅作为本机证据，不外推跨平台承诺。

## 4. 写集

```yaml
write_set:
  - docs/work-items/WI-PEP6-INSTALL-LIFECYCLE-SPIKE-001.md
  - spikes/pep6-install-lifecycle/**
read_only:
  - docs/work-items/WI-PEP6-START-CLOSURE-001.md
  - pep-dotnet/**
protected:
  - QiVisionPlatform.sln
  - decisions/**
  - contracts/**
  - pep-dotnet/**
```

## 5. 实现约束

- 版本目录公开前，全部文件必须写入同级 pending 目录、刷盘、重读并验证；
- 版本目录公开后不可改写；相同字节重放幂等，异字节冲突；
- 激活指针每次变更增加 generation，临时文件刷盘后原子替换；
- 激活和回滚前重新验证目标版本；
- pending 目录和隔离证据不得自动删除；
- 不得使用网络、注册表、管理员权限、符号链接或 reparse point。

## 6. 验收

1. v1/v2 均可安装，相同版本精确重放通过，异字节重放拒绝；
2. v1 激活、v2 激活和回滚 v1 后 generation 严格单调；
3. 版本公开前崩溃只留下 pending，已安装版本不可见；
4. 版本公开后、激活前崩溃不改变旧活动版本；
5. 激活临时文件刷盘后、替换前崩溃不改变旧活动版本；
6. 激活指针可见后响应丢失，重放收敛到同一版本且不重复增加 generation；
7. 篡改非活动版本后激活失败，旧活动指针逐字节不变；
8. 重启新实例后仍可读取、验证和回滚。

## 7. 必须运行

```text
REQUIRED dotnet build spikes/pep6-install-lifecycle/QiVision.Pep6.InstallLifecycle.Spike.csproj -c Release
REQUIRED dotnet run --project spikes/pep6-install-lifecycle/QiVision.Pep6.InstallLifecycle.Spike.csproj -c Release --no-build
REQUIRED git diff --check and scoped governance
```

## 8. 完成证据

- Release 构建：`0 warning / 0 error`；
- 场景：`8/8 PASS`，逐项覆盖 §6；
- 崩溃注入均由确定性枚举点触发，不使用睡眠或进程强杀；恢复后断言版本目录可见性和 activation 快照；
- 项目无 `ProjectReference`、`PackageReference`，未登记进 `QiVisionPlatform.sln`，源文件无 `QiVision.Pep` 引用；
- 结果性质：Builder self-verification。本机 NTFS/.NET 证据不能替代 DR-PEP-011 Human Approval 或生产 Conformance。
- 证据边界：8/8 只证明进程崩溃注入下的目录可见性、指针线性化和重启恢复；未证明
  `publication-binding.json`、稳定 launcher、Product Lifecycle Kit 打包、PEP 离线运行或突然断电后的目录元数据持久性。

## 9. 停止条件

- 需要修改任何生产项目、公共契约、Decision Record 或根解决方案；
- 需要通过删除目录掩盖失败状态；
- 同一恢复输入可能同时产生两个活动版本；
- 测试只能依赖时间等待或不可重复的进程终止才能通过。

## 10. Done Checklist

- [x] 八个场景全部通过
- [x] Release 构建零警告零错误
- [x] 引用图和写集审计通过
- [x] 结果只登记为隔离 Spike 自验证
- [x] 未合并、未推送
