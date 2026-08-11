# WI-PLUGIN-CONTRACT-001 — Plugin Contract Minimal Candidate

| 项目 | 内容 |
|---|---|
| Work Item | `WI-PLUGIN-CONTRACT-001` |
| 标题 | 为C-PLUGIN形成带稳定条款ID的最小候选与Conformance入口 |
| 状态 | Active |
| Builder | Codex（独立worktree） |
| Reviewer | 待指定，必须与Builder隔离 |
| 依赖 | 总体架构、第三方插件体系、模块边界、DC/DM与硬件Profile候选 |
| 风险等级 | Contract |

## 1. 目标

为五项长期契约中尚缺最小候选的C-PLUGIN建立评审靶子，定义插件身份、Manifest语义、能力注册、Host/Plugin生命周期、信任与隔离、版本兼容、错误、资源、权限、进程内与隔离执行的等价语义、Profile扩展面、Conformance和提升条件。

## 2. 非目标

- 不冻结C ABI结构、函数表、IDL、序列化或共享内存物理布局。
- 不实现Plugin Host、SDK、Loader、签名服务或插件代码。
- 不批准Plugin SDK 1.0、认证伙伴开放或公共市场。
- 不修改Data/Workflow/Project/Protocol候选或硬件Profile。
- 不替算法、设备、存储和加速器Profile重复定义领域语义。

## 3. 输入与权威依据

| 输入 | 用途 |
|---|---|
| `docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md` | 五项长期契约、插件/节点边界与产品阶段 |
| `docs/architecture/QiVision第三方插件体系设计_v0.1.md` | 插件类型、信任、隔离、ABI方向和认证 |
| `docs/architecture/QiVision_模块边界与依赖规则_v0.1.md` | C-PLUGIN、R-PLUGIN、R-ADAPTER依赖边界 |
| DC/DM候选 | Buffer、DataRef、ExternalEffect、资源与持久化语义 |
| `docs/architecture/QiVision_硬件集成层架构_v0.1.md`与Device/I/O Profile | Profile引用面与设备长期生命周期候选 |
| Workflow/Project/Protocol最小候选 | 节点注册、部署引用、Capability/诊断边界 |

所有输入中的候选语义仍未批准；发现权威冲突时报告，不自行把某个候选提升为事实。

## 4. 写入范围

```yaml
write_set:
  - docs/work-items/WI-PLUGIN-CONTRACT-001_Minimal_Candidate.md
  - docs/architecture/QiVision_Plugin_Contract_Minimal_Candidate_v0.1.md
  - docs/gates/plugin-contract/**
read_only:
  - docs/architecture/**
protected:
  - docs/architecture/QiVision_Data_Contract_Specification_v0.1.md
  - docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md
  - docs/architecture/QiVision第三方插件体系设计_v0.1.md
  - docs/architecture/QiVision_硬件集成层架构_v0.1.md
  - docs/architecture/QiVision_Device_Industrial_IO_Plugin_Profile_Minimal_Candidate_v0.1.md
  - contracts/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
```

## 5. 实现约束

- 使用稳定、分段的`PL-*`条款ID；开放项和Conformance分别使用`PL-OD-*`、`PL-CF-*`。
- 只规定语言无关语义和所有权；ABI/协议表示留给后续SDK Interface与Plugin Protocol规格。
- 进程内和隔离执行共享语义模型，但不强制相同二进制表示。
- Plugin是安装/信任/隔离单元，Node/Provider/Codec/Backend是注册能力，二者不得混同。
- 插件不能拥有Project/Recipe/RunRecord权威状态，不能访问Runtime私有存储或头文件。
- 未批准的DC/DM依赖必须显式登记并在批准后回看。

## 6. 验收场景

1. 五类插件和零节点插件均可由统一Manifest/Capability模型表达。
2. 同一插件在进程内与隔离Host执行时具有相同可观察成功/失败/取消语义。
3. ABI Major、Plugin版本、Capability版本和Node/Profile版本不会被混为一个版本号。
4. 插件崩溃、超时、取消、资源耗尽和Host重启不会产生虚假成功或陈旧资源访问。
5. 权限、信任、签名、依赖和目标平台在装载/部署前可判定。
6. 硬件与算法Profile能够扩展C-PLUGIN而无需修改其核心生命周期语义。

## 7. 必须运行

```text
Clause ID uniqueness and family coverage: REQUIRED
Open-item and Conformance coverage: REQUIRED
Cross-document authority/dependency check: REQUIRED
Markdown local-link and fence validation: REQUIRED
Source SHA-256 manifest: REQUIRED
Integrator write-set/protected-path check: REQUIRED
Product build: NOT APPLICABLE
Independent Reviewer: REQUIRED before Human approval
```

## 8. 完成证据

- C-PLUGIN最小候选；
- 条款族覆盖、唯一ID和引用检查；
- 开放项与Conformance矩阵；
- 源文档哈希清单；
- Evidence Manifest与Integrator报告；
- 写集外零修改证明。

## 9. 停止条件

- 必须修改其他契约才能使本候选自洽；
- 需要冻结ABI/IDL或实现选择；
- 需要替某一厂商、客户或首个官方插件增加特例；
- 写集外文件需要修改；
- 同一根因两轮仍未关闭。

## 10. Done Checklist

- [ ] 条款族与ID完整
- [ ] 开放项与Conformance完整
- [ ] 上游候选依赖明确
- [ ] 无ABI/IDL实现锁定
- [ ] 机械检查和Evidence Manifest通过
- [ ] 独立Reviewer PASS
- [ ] Human Contract Owner批准（提升时）

