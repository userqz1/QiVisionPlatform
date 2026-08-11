# QiVision Algorithm C ABI 接入准备证据

| 元信息 | 内容 |
|---|---|
| 状态 | 观察证据；不是平台契约或Adapter设计批准 |
| Work Item | [`WI-ALGABI-001`](../../work-items/WI-ALGABI-001_C_ABI_Inventory.md) |
| 观察源提交 | `3210516726cce2523b79016279f9e2247377e650` |
| 清单指纹 | `8fac080a6fa7224e5514d99b89e0d35d1bf21b4e93c7bd83362dc9d6c9d1199a` |
| 机器清单 | [`abi-inventory.json`](./abi-inventory.json) |
| 自动分析 | [`analysis.md`](./analysis.md) |

## 1. 结论

现有`qivision_c`已经形成可扫描的纯C声明面：29个CAPI头、596个唯一`QV_CAPI`函数声明、17种Opaque Handle、59个具名枚举和42个具名值结构。本次机械扫描未发现重复函数名、缺少`QIVISION_CALL`或非`QV_*`导出声明。

这些事实足以支持后续创建**隔离的Runtime Algorithm Adapter接入Spike**，但不足以冻结平台Algorithm SDK或直接把原始指针、结构布局和错误状态暴露给Platform Protocol、Plugin ABI或Studio。

## 2. 三种可观察接口面尚未证明等价

| 接口面 | 直接观察 | 当前边界 |
|---|---|---|
| 声明稳定子集 | `QiVisionC.h`标注`stable-sdk-preview (v0.1.0)`，列出Base、Image、ShapeModel、Caliper | 这是源头自述元数据；本任务未做版本兼容回归 |
| Umbrella编译面 | `QiVisionC.h`包含25个模块头；`Display.h`与`Window.h`未被包含 | 未包含可能是有意的Headless/GUI边界，不能自动判为缺陷 |
| ELF二进制导出策略 | version script使用通配`QV_*`，注释仍称“26个” | 头文件现有596个声明；必须用真实DLL/SO符号表确认二进制面，不能依赖注释或通配规则 |

因此，未来Adapter工作项必须显式选择其消费的**已验证函数子集**，不得把“头文件可见”“Umbrella包含”“二进制已导出”和“兼容性已承诺”视为同一事实。

## 3. Adapter前置风险

### ALGABI-R1 — 原始图像指针的生命周期边界未闭合

`QV_ImageGetData`、`QV_ImageGetConstData`及Row Data函数返回库内原始指针，但公开声明没有给出指针在句柄变更、销毁、跨线程或后续库调用后的有效期。`QV_ImageCreateFromData`也不能仅凭名称判断复制还是借用输入数据。

后续Spike必须把这些调用限制在Runtime Algorithm Adapter内部，实测复制/借用和失效行为。在Data/DM批准前，不得将其映射成平台`BufferView`、跨进程Lease或Plugin ABI承诺。

### ALGABI-R2 — Last Error并发作用域未验证

`QV_GetLastError`、`QV_GetLastErrorMessage`和`QV_ClearLastError`存在，但头文件未说明错误状态是进程全局、线程局部还是句柄局部，也未声明返回字符串生命周期。

Adapter不得用共享全局读取路径推断某次并发调用的错误归属。后续Conformance必须覆盖双线程同时失败、清除隔离和消息指针有效期。

### ALGABI-R3 — 值结构跨编译器布局未验证

公开结构包含`size_t`、C枚举、指针及多种标量。当前仅观察到声明，尚无Windows/Linux、MSVC/GCC/Clang之间的`sizeof`、`alignof`、字段偏移和枚举宽度证据。

这些结构可以作为算法库自身C ABI的候选输入，但不能直接升级为平台Data Contract物理编码、Recording Format或跨进程Protocol Payload。

### ALGABI-R4 — 源仓整体dirty，但扫描路径与提交一致

扫描时源仓报告2个dirty条目；工具刻意不记录其路径。单独的Git范围检查确认`include/QiVision/CAPI/**`和`cmake/qivision_c_exports.map`相对观察提交无tracked差异、无untracked输入。机器清单仍逐文件记录SHA-256，复现时必须同时核对提交和文件哈希。

### ALGABI-R5 — 头声明不能证明真实二进制导出面

本任务未构建或加载算法库，也未对Windows DLL或Linux SO执行符号枚举。因此“596个声明”不是“596个函数已在所有目标平台成功导出”的证据。

## 4. 建议的后续隔离Spike

后续工作应拆成独立任务，不在本工作项内扩大范围：

1. 在已登记的Windows与Linux工具链分别构建现有`qivision_c`，保存精确构建配置与二进制哈希。
2. 使用平台原生符号工具枚举DLL/SO导出，并与本清单做集合差异，不以version script注释作真相。
3. 为选定的Base/Image最小子集建立C调用Conformance，覆盖创建/销毁、错误映射、双线程失败和数据指针失效。
4. 在DC/DM获批后，单独定义Algorithm Adapter的转换与Buffer租约边界；Adapter不得把算法ABI类型泄漏到Runtime Core以外。

## 5. NOT_VERIFIED

- Windows DLL与Linux SO真实导出集合；
- 17类Opaque Handle的完整所有权与线程安全矩阵；
- 返回指针、错误字符串和两阶段Buffer的有效期；
- MSVC/GCC/Clang结构布局等价；
- 算法ABI到Data Contract的单位、坐标、无效值和精度转换；
- 性能、异常隔离、取消和崩溃行为。
