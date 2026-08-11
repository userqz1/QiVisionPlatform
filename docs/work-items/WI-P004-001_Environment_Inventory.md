# WI-P004-001 — Environment Inventory

| 项目 | 内容 |
|---|---|
| Work Item | `WI-P004-001` |
| 标题 | 形成Windows、Linux和代表性工控机的可审计环境登记 |
| 状态 | Ready |
| Builder | Claude（单一独立任务会话） |
| Reviewer | 另行指定，必须与Builder隔离 |
| 依赖 | 无；缺少真实机器时允许部分NOT VERIFIED |
| 风险等级 | Normal |

## 1. 目标

建立版本化环境Manifest和只读采集脚本，登记Windows开发机、Linux x64构建环境与代表性目标工控机的OS、CPU、GPU、内存、驱动、编译器、CMake、.NET、构建模式和观测工具。未知项必须保持`NOT_RECORDED`，不得猜测。

## 2. 非目标

- 不采购或远程配置机器。
- 不决定D10、D11或D8-B。
- 不安装SDK、驱动、包管理器或监控代理。
- 不收集用户名、序列号、MAC、密钥或无关隐私信息。

## 3. 输入与权威依据

| 输入 | 版本/条款 | 用途 |
|---|---|---|
| Gate A准备文档 | P-004、A-302、A-303 | 必需环境字段 |
| 3D Viewer方案 | 测试矩阵 | GPU/驱动/观测字段 |
| `global.json`、CMake Presets | P-002当前基线 | 对照实际工具链 |

## 4. 写入范围

```yaml
write_set:
  - docs/gates/environment/**
  - tools/environment-inventory/**
read_only:
  - docs/architecture/**
  - global.json
  - CMakePresets.json
protected:
  - contracts/**
  - docs/architecture/**
  - CMakeLists.txt
  - Directory.Build.props
  - QiVisionPlatform.sln
```

## 5. 实现约束

- 采集脚本默认只读，不得修改注册表、驱动、系统设置或软件安装。
- Manifest区分`observed`、`declared`和`not_recorded`，每项带采集UTC时间和来源命令。
- 当前Windows机器可以实测；没有Linux/目标工控机时只生成空模板并列出获取方式。
- TargetFramework只记录开发期事实，不输出D10推荐结论。
- GPU型号与驱动只能从系统事实读取，不根据型号推断性能。

## 6. 验收场景

1. Windows脚本在普通用户权限运行并生成可重复Manifest。
2. 对敏感字段扫描，输出不含用户名、序列号、MAC和密钥。
3. 缺Linux或工控机时状态为NOT_RECORDED，报告仍可解析。
4. 相同环境重复采集只产生预期时间差异，核心字段可比较。

## 7. 必须运行

```text
Windows inventory collection: REQUIRED
Manifest schema validation: REQUIRED
Sensitive-field scan: REQUIRED
Linux collection: REQUIRED only when runner exists; otherwise NOT VERIFIED
Target IPC collection: REQUIRED only when machine exists; otherwise NOT VERIFIED
```

## 8. 完成证据

- Manifest Schema、Windows实例和空Linux/IPC模板；
- 采集脚本与原始命令日志；
- 敏感字段扫描结果；
- NOT_RECORDED清单和关闭责任输入。

## 9. 停止条件

- 需要管理员权限或安装软件；
- 采集目标包含敏感身份数据；
- 被要求编造Linux/工控机配置；
- 写集外修改。

## 10. Done Checklist

- [ ] Windows环境已观测
- [ ] Linux/IPC已观测或明确NOT_RECORDED
- [ ] Manifest可自动校验
- [ ] 无敏感字段
- [ ] 独立Reviewer PASS
