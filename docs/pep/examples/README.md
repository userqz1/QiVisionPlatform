# PEP 示例集 — Mock Camera Viewer 闭环

> 声明：本目录全部文件为**非正式 Schema、非商业子产品、Mock 测试夹具**。
> 字段编码不构成正式 Schema（OD-PEP-06）；`mock.camera-viewer` 不是 2D/相机/DNN/3D 任何一条正式子产品线，仅用于验证 PEP 第一阶段纵向闭环。
> 所有 `mock-sha256-*` / `mock-signature-*` / `mock-variant-*` 均为示意值，不是真实摘要。

## 1. 七文件闭环

```mermaid
flowchart LR
    DEF["product-definition<br/>.example.yaml"] -->|校验+求解| PLAN["resolved-product-plan<br/>.example.json"]
    CAT["capability-catalog<br/>.example.yaml"] -->|精确 Release 输入| PLAN
    EXT["product-extension<br/>.example.yaml"] -->|封套+制品哈希| PLAN
    PLAN -->|组合+Mock构建+打包| MAN["distribution-manifest<br/>.example.json"]
    PLAN -->|全程事实| REC["build-record<br/>.example.json"]
    MAN --> TREE["expected-distribution-tree.md"]
    REC --> TREE
```

对应 Forge 流水线：F-VALIDATOR → F-RESOLVER → F-MATERIALIZER → 构建（Mock）→ F-CONFORMANCE → F-PACKAGE → F-PROVENANCE → F-PUBLISH（时序见 [Forge 引擎文档](../QiVision_Forge_引擎模块与接口_v0.1.md) §3）。

## 2. 共享常量对照表（交叉一致性核对基准）

| 常量 | 值 | 出现于 |
|---|---|---|
| 产品 | `mock.camera-viewer` @ `0.1.0` | definition、extension（compat）、plan、manifest、record、tree（目录名） |
| Release 兼容范围 | `>=1.0.0 <2.0.0` | definition、extension（compat）、plan（resolved_from_range） |
| 精确 Release | `pep-mock-release-1.0.0+mock.1` | catalog、plan、manifest、record、tree（§4） |
| 能力集 | `cap.studio.shell@1.0.0`、`cap.viewer.2d.basic@1.0.0`、`cap.device.acquisition.core@1.0.0` | plan、manifest、record（smoke 裁剪）、tree；definition/catalog 中 ID 与版本分列 |
| 扩展 | `ext.mock.devices-panel@0.1.0`（Studio UI Contribution） | plan、manifest、record、tree；extension/definition 中 ID 与版本分列 |
| 定义摘要 | `mock-sha256-def-cameraviewer-0001` | definition（声明）、plan、record、tree §4 |
| 能力制品哈希 | `mock-sha256-cap-shell-1000` / `mock-sha256-cap-viewer2d-1000` / `mock-sha256-cap-devacq-1000` | catalog、plan、record、tree |
| 扩展载荷哈希 | `mock-sha256-ext-devpanel-0100` | extension、plan、record、tree |
| 模板/品牌哈希 | `mock-sha256-tpl-viewerws-1000` / `mock-sha256-brand-default-0001` | catalog（excerpt）、plan |
| variant | `mock-variant-8f3a0001` = digest(规范化 Plan)（示意） | plan、manifest、record、tree §4 |
| Plan 摘要 | `mock-sha256-plan-8f3a0001` | plan、record |
| Distribution | `dist.mock.camera-viewer-0.1.0-windows-x64-a91c0001`；绑定 variant、target、`mock-sha256-dist-content-a91c0001` 与 `mock-directory-v1` | manifest、record、tree |
| 可启动夹具 | `bin/mock-camera-viewer.exe` / `mock-sha256-launcher-0001` | record、tree；用于脱离 PEP 的启动验收 |
| Build Record | `br-20260813-0001` | record、manifest（locator）、tree |
| Record 定稿哈希 | `mock-sha256-record-final-0001` | record |
| Record 定位符 | `pep://build-records/br-20260813-0001` | manifest、tree |
| Manifest 文件哈希 | `mock-sha256-manifest-0001` | record、tree |
| 授权映射 | `cap.device.acquisition.core → feature.mock.camera-basic` | definition、plan |
| 签名 | 扩展 `mock-signature-productteam-0001`；Manifest `mock-signature-releng-0001`；Record `mock-signature-forge-0001` | extension / manifest+record / record |
| 组合物（5 件） | `mock-sha256-comp-manifest-0001` 等 5 项 | record、tree |

## 3. 语义要点（示例刻意演示的规则）

1. **范围声明与精确解析分离**：definition 只有 `compat_range`；精确 Release 只出现在 plan/manifest/record。
2. **ID 与哈希不互替**（DM-2 纪律）：每个对象同时携带稳定 ID 与内容哈希，各司其职。
3. **封套五要素**：extension 文件的 `envelope` 段完整展示身份/兼容/完整性/签名/制品清单；载荷语义归 Studio Contribution API（候选）。
4. **最小非敏感 Manifest**：manifest 不含定义原文、Plan、操作者、机器信息；Record 细节只能经内部定位符反查。
5. **Record 生命周期**：草稿起建（02:00:00Z）→ 阶段事实累积 → 定稿（02:05:45Z）；无对应载荷的检查记 `NOT_APPLICABLE`，与适用但未执行的 `SKIPPED` 分开。
6. **未选择能力不出厂**：catalog 中的 `cap.workflow.engine` / `cap.runtime.core` 仅演示求解，不出现在 plan/tree。
7. **发布原子性**：manifest `created_utc`（02:05:30Z）与 record `finalized_utc`（02:05:45Z）都先于对外可见时刻；发布是显式动作。
8. **子产品独立性**：生成目录含可启动 Mock 夹具；停止 PEP/Forge 并移走内部资产后仍能只凭包内 Manifest 完成自检。

## 4. 一致性核对方法

对第 2 节的每个常量值在本目录执行文本检索，命中文件集合应与"出现于"列一致；`build-record.example.json` 的 `outputs` 与 `expected-distribution-tree.md` §2 对账表必须逐行相同。此核对已作为 WI-PEP-MOTHER-PRODUCT-V1-001 §7 的必跑项。
