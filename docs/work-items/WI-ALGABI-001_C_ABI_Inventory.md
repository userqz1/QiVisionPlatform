# WI-ALGABI-001 — Existing Algorithm C ABI Inventory

| 项目 | 内容 |
|---|---|
| Work Item | `WI-ALGABI-001` |
| 标题 | 建立现有QiVision公共C ABI的可重复清单与Algorithm Adapter接入风险证据 |
| 状态 | Review |
| Builder | Codex（单一独立任务会话） |
| Reviewer | 另行指定，必须与Builder隔离 |
| 依赖 | P-002 Bootstrap；现有QiVision仓库公开`qivision_c`头文件 |
| 风险等级 | ABI / Integration Preparation |

## 1. 目标

提供无第三方依赖、Windows PowerShell 5.1可执行的只读扫描工具，盘点现有QiVision算法库公开C ABI的头文件、导出函数、调用约定、Opaque Handle、Umbrella Header覆盖和ELF导出策略。生成绑定源提交与逐文件SHA-256的机器清单及人工风险报告，作为后续Runtime Algorithm Adapter工作项的输入。

## 2. 非目标

- 不复制或修改现有QiVision算法实现。
- 不定义Platform Protocol、Plugin ABI、Platform SDK或Algorithm SDK。
- 不把扫描结果提升为QiVision平台长期Data Contract或ABI批准。
- 不实现Runtime Algorithm Adapter，不创建A-2xx生产模块。
- 不根据名称猜测线程安全、内存所有权、数值单位或错误恢复语义。

## 3. 输入与权威依据

| 输入 | 用途 |
|---|---|
| 根`AGENTS.md` | P-002允许范围与Algorithm C ABI边界 |
| 总体架构、模块边界 | Studio不得P/Invoke算法ABI；仅Runtime Algorithm Adapter消费 |
| `C:\\Users\\zqfly\\Desktop\\QiVision\\include\\QiVision\\CAPI` | 被观察的公开C ABI头文件 |
| `C:\\Users\\zqfly\\Desktop\\QiVision\\cmake\\qivision_c_exports.map` | Linux/ELF导出策略 |

本任务以逐文件SHA-256和源Git提交标识精确输入；本机绝对路径不进入机器清单。

## 4. 写入范围

```yaml
write_set:
  - tools/algorithm-abi-inventory/**
  - tests/algorithm-abi-inventory/**
  - docs/gates/algorithm-adapter/**
  - docs/work-items/WI-ALGABI-001_C_ABI_Inventory.md
  - docs/work-items/README.md
read_only:
  - docs/architecture/**
  - C:/Users/zqfly/Desktop/QiVision/include/QiVision/CAPI/**
  - C:/Users/zqfly/Desktop/QiVision/cmake/qivision_c_exports.map
protected:
  - contracts/**
  - docs/architecture/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - Directory.Build.props
  - ci/**
```

## 5. 实现约束

- 扫描器必须只读，不调用预处理器、编译器或算法二进制。
- 解析结果必须区分直接观察事实、头文件声明和分析推论。
- 每个输入头记录相对路径、字节数和SHA-256；记录源Git提交及dirty事实，但不泄露dirty文件路径。
- 多行函数声明必须规范化；重复符号、缺失调用约定和非`QV_*`导出声明必须形成诊断。
- Umbrella Header缺失不能自动解释为缺陷，只能登记为需要确认的可观察差异。
- 任何线程安全、生命周期、所有权、Allocator和Buffer语义缺口都保持`NOT_VERIFIED`，不得从函数名推断。

## 6. 验收场景

1. Fixture中的单行和多行`QV_CAPI`声明均被稳定提取。
2. 重复符号、缺少`QIVISION_CALL`及非`QV_*`符号分别产生确定诊断。
3. 同一输入重复扫描得到相同的`inventory_fingerprint`；采集时间不进入指纹。
4. 真实QiVision CAPI全部头文件都有SHA-256，清单记录源提交和dirty状态。
5. 报告明确区分“当前算法ABI观察结果”与“平台长期契约/Adapter设计”。

## 7. 必须运行

```text
Inventory parser unit/negative tests: REQUIRED
Real QiVision public CAPI scan: REQUIRED
Deterministic fingerprint repeat check: REQUIRED
Manifest JSON parse check: REQUIRED
Sensitive absolute-path scan: REQUIRED
Platform product build: NOT APPLICABLE
Independent Reviewer: REQUIRED before Done
```

## 8. 完成证据

- 扫描工具和Fixture测试；
- 真实CAPI的`abi-inventory.json`与人工风险报告；
- 源提交、dirty标志和逐文件SHA-256；
- 重复性、JSON解析、敏感路径和写集检查日志；
- 所有未验证语义的显式清单。

## 9. 停止条件

- 需要修改或构建现有QiVision算法仓库；
- 需要读取私有C++实现才能生成“事实”；
- 需要自创平台公共ABI、IDL或Data Contract；
- 写集外文件需要修改；
- 同一根因两轮Review仍未关闭。

## 10. Done Checklist

- [x] 工具与正反测试完成
- [x] 真实CAPI清单和报告完成
- [x] 指纹可重复且不含本机绝对路径
- [x] NOT_VERIFIED边界完整
- [x] 必须检查有原始证据
- [ ] 独立Reviewer PASS
