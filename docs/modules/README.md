# QiVision Runtime 模块索引

本目录把总体架构和已批准契约映射到可实现模块。`MODULE.md` 负责模块职责、依赖、端口、线程/所有权、错误与测试边界；具体 C++ 签名由相应 A-2xx Work Item 与代码、测试一起冻结。

| 模块 | 文档 | 当前状态 | 下一实施入口 |
|---|---|---|---|
| `R-BASE` | [MODULE](./R-BASE/MODULE.md) | 模块候选已进入统一基线；不得演变成 `common/utils` | A-201 Work Item |
| `R-BUFFER` | [MODULE](./R-BUFFER/MODULE.md) | 模块候选已进入统一基线；[生命周期 Spike](../../spikes/r-buffer-lifecycle/README.md)仅作证据 | A-202，依赖 A-101 与 A-201 |
| `R-DEVICE` | [MODULE](./R-DEVICE/MODULE.md) | §1～§4责任边界已由 `DR-RDEV-001` 批准；ABI/实现未批准 | 设备服务 Work Item |
| `R-WORKFLOW` | [MODULE](./R-WORKFLOW/MODULE.md) | Proposed；需要同步已批准契约状态并完成模块评审 | A-203，依赖 A-201/A-202 |

尚待按需补齐的模块包括 `R-PROTOCOL`、`R-PREVIEW`、`R-HOST`、`R-PLUGIN`、`D-ARTIFACT`、`D-RUNSTORE`、`D-RECORDING`、`D-CATALOG` 与 `D-RETENTION`。它们不需要现在一次性写成长文；进入对应 Work Item 前补齐最小模块设计即可。

## 实现纪律

- Spike 不进入产品目标，也不直接复制成公共接口。
- 模块只能消费已批准范围内的契约语义；候选条款必须在代码中保持可替换。
- Runtime Core 不依赖 WPF、厂商 SDK、QiVision 私有 C++ 类型或具体数据库。
- 新增跨模块依赖、公共 ABI/Schema 或进程边界变化时，先走架构变更流程。
