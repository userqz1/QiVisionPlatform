# Mock Camera Viewer — 期望产出目录树

> 声明：非正式 Schema、非商业子产品、Mock 测试夹具。
> 本文件描述 `distribution-sha256-cdfdad8045a8401c421d1ff98cbdd7c3f3faecf67d23480008f9c574dcf7431c` 发布后，客户现场安装包的期望结构。
> 每一项哈希必须与 [build-record.example.json](./build-record.example.json) 的 `outputs` 逐条一致。

## 1. 目录树

```text
distribution-sha256-cdfdad8045a8401c421d1ff98cbdd7c3f3faecf67d23480008f9c574dcf7431c/
├── bin/
│   ├── mock-camera-viewer.exe            # mock-sha256-launcher-0001       ← Mock Build Executor
│   ├── studio-shell.dll                 # mock-sha256-cap-shell-1000      ← cap.studio.shell@1.0.0
│   ├── viewer2d-basic.dll               # mock-sha256-cap-viewer2d-1000   ← cap.viewer.2d.basic@1.0.0
│   └── device-acquisition-core.dll      # mock-sha256-cap-devacq-1000     ← cap.device.acquisition.core@1.0.0
├── extensions/
│   └── devices-panel/
│       └── devices-panel.contribution.zip   # mock-sha256-ext-devpanel-0100 ← ext.mock.devices-panel@0.1.0（签名载荷）
├── composition/                          # F-MATERIALIZER 生成的 5 件组合物（封闭清单）
│   ├── composition-manifest.json        # mock-sha256-comp-manifest-0001
│   ├── module-registrations.json        # mock-sha256-comp-registry-0001
│   ├── brand-index.json                 # mock-sha256-comp-brand-0001
│   ├── install-descriptor.json          # mock-sha256-comp-install-0001
│   └── default-workspace.json           # mock-sha256-comp-workspace-0001
└── distribution-manifest.json           # Manifest 文件摘要由打包测试计算；签名投影摘要见 Manifest
```

## 2. 逐项对账表

| 路径 | 哈希 | 来源 | Record.outputs 对应 |
|---|---|---|---|
| `bin/mock-camera-viewer.exe` | `mock-sha256-launcher-0001` | Mock Build Executor | ✔ |
| `bin/studio-shell.dll` | `mock-sha256-cap-shell-1000` | `cap.studio.shell@1.0.0` | ✔ |
| `bin/viewer2d-basic.dll` | `mock-sha256-cap-viewer2d-1000` | `cap.viewer.2d.basic@1.0.0` | ✔ |
| `bin/device-acquisition-core.dll` | `mock-sha256-cap-devacq-1000` | `cap.device.acquisition.core@1.0.0` | ✔ |
| `extensions/devices-panel/devices-panel.contribution.zip` | `mock-sha256-ext-devpanel-0100` | `ext.mock.devices-panel@0.1.0` | ✔ |
| `composition/composition-manifest.json` | `mock-sha256-comp-manifest-0001` | F-MATERIALIZER | ✔ |
| `composition/module-registrations.json` | `mock-sha256-comp-registry-0001` | F-MATERIALIZER | ✔ |
| `composition/brand-index.json` | `mock-sha256-comp-brand-0001` | F-MATERIALIZER | ✔ |
| `composition/install-descriptor.json` | `mock-sha256-comp-install-0001` | F-MATERIALIZER | ✔ |
| `composition/default-workspace.json` | `mock-sha256-comp-workspace-0001` | F-MATERIALIZER | ✔ |
| `distribution-manifest.json` | `sha256:77de3faa185b7276f3f363d90323ff620f65527621a7ef010dc41a5fc1426a55` | F-PACKAGE | ✔ |

## 3. 永不出现在客户现场的内容（负向清单）

以下内容在本目录树中**必须不存在**（部署边界见 PEP 总体架构 §6）：

| 绝不进入 | 原因 |
|---|---|
| Product Definition 原文（`product-definition.*`） | 定义原文永不出厂；Manifest 只携带非敏感身份字段 |
| Resolved Product Plan（`resolved-product-plan.*`） | 构建期制品，存于 Build Record |
| Build Record 本体（`build-record.*`） | 不出厂；Manifest 仅携带内部定位符 `pep://build-records/br-20260813-0001` |
| Capability Catalog / Constraint Model | 资产库内容，构建期输入 |
| Forge Engine / Workbench / F-CLI 任何二进制 | PEP 整体不部署到客户现场 |
| 模板/品牌源资产（`tpl.mock.viewer-workspace` / `brand.mock.default` 原件） | 已物化为 `composition/` 与内置内容，源资产留在资产库 |
| 未选择的能力制品（`workflow-engine.dll`、`runtime-core.dll`） | 未进入 Plan 的能力绝不进入 Distribution |

## 4. 现场反查路径（Support 旅程）

1. 读取现场 `distribution-manifest.json` → 得目标中立 `variant_id = variant-sha256-070c…749e`、目标与 `build_record_locator = pep://build-records/br-20260813-0001`；
2. 在 PEP（内部）按定位符打开 Build Record → 得 Plan（六项绑定）与全部输入哈希；
3. 由 Record 中的 Definition semantic digest/source revision、精确 `pep-mock-release-1.0.0+mock.1` 与 Plan Blob 完整重建“这台现场装的是什么、由什么构成、如何构建”。

## 5. 脱离 PEP 的启动验收

1. 停止 Workbench、Forge Engine 与任何本地资产库服务；
2. 把本目录复制到不含源码、Definition、Catalog 与 Build Record 的临时位置；
3. 运行 `bin/mock-camera-viewer.exe --self-test --manifest distribution-manifest.json`；
4. 进程必须只读取 Distribution 内文件，校验 Manifest 与所选能力列表并以 0 退出；任何访问 Forge API、Definition Repository 或内部资产库的尝试都使测试失败。

该程序是第一阶段部署边界夹具，不是正式相机产品，也不要求实现真实图像采集或 Viewer。
