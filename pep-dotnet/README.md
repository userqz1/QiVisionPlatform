# QiVision PEP .NET implementation

QiVision PEP（Product Engineering Platform）是 QiVision 的内部母产品。本目录包含当前可运行的
Forge Engine、PEP Workbench、CLI、文件型存储、发布/导出以及 Product Lifecycle Kit 集成。

当前等级是 **内部试用就绪（pilot ready）**，不是商业发布完成：完整 Mock 产品派生、发布、导出、
安装、激活、回滚和离线运行已经闭环；真实构建工具链、正式签名/密钥、正式 License 和正式子产品
仍未实现。准确边界见[PEP 产品完成度报告](../docs/pep/QiVision_PEP_产品完成度与用户旅程_v0.1.md)。

## 快速开始

要求：Windows x64、.NET 10 SDK（运行打包后的 Workbench 需要 .NET 10 Desktop Runtime）。

```powershell
# 构建全部项目
dotnet build .\QiVisionPlatform.sln --configuration Release --disable-build-servers -m:1

# 直接启动 Workbench（默认数据根位于 LocalAppData）
.\pep-dotnet\src\QiVision.Pep.Workbench\bin\Release\net10.0-windows\QiVision.Pep.Workbench.exe

# 查看 CLI
.\pep-dotnet\src\QiVision.Pep.Cli\bin\Release\net10.0\qivision-pep.exe --help
```

Workbench 首次启动后，显式点击“准备 Mock 示例”。该操作只安装版本化 Mock Catalog、创建并分析
示例 Definition；不会自动派生、发布、导出或安装产品。

## 一键产品验收与打包

```powershell
.\pep-dotnet\Invoke-PepProductAcceptance.ps1
```

脚本执行以下真实入口：

- 根解决方案 Release 构建；
- Host/Application、CLI、Workbench、PEP-6 离线试用、Product Lifecycle 和 Product Run 验收；
- 发布 framework-dependent 的 Workbench 与 CLI；
- 从发布目录执行 CLI `--help` 和 Workbench Light 主题渲染/键盘/虚拟化门；
- 在 `out/pep-product-acceptance/` 生成可运行目录、ZIP 和机器摘要。

`out/` 是本地生成物并被 Git 忽略。该 ZIP 是内部试用包，不是商业安装器，也不包含 .NET Runtime。

## 主要项目

- `QiVision.Pep.Application`：唯一正式 Host 与 `IForgeApplication` 组合入口；
- `QiVision.Pep.Workbench`：WPF 图形界面；
- `QiVision.Pep.Cli`：零业务逻辑命令行入口；
- `QiVision.Pep.{Catalog,Validator,Resolver,Materializer,Pipeline,Conformance,Package,Publish,Provenance}`：Forge 模块；
- `QiVision.Pep.Storage`：第一阶段文件型持久化；
- `QiVision.Pep.Deployment`：导出与 Product Lifecycle Kit 适配；
- `tests/`：机器契约、模块 Conformance 与 PEP-1～6 纵向验收；
- `fixtures/QiVision.Pep.MockCameraViewer`：零 PEP 依赖的可执行测试夹具，不是 Camera Viewer 正式产品。

## 重要边界

- 构建成功不会自动发布；发布、导出、安装和激活均为显式动作。
- 子产品交付物不包含 PEP/Forge，也不访问 PEP 数据根。
- Mock Signer 永远是非受信、非生产状态。
- 发布前 Local Run 当前只支持固定 Mock 夹具，不能当作通用产品运行器。
- 突然断电后的目录元数据持久性、真机读屏/指针体验和真实负载性能仍为 `NOT_VERIFIED`。
