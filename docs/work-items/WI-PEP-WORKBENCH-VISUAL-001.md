# WI-PEP-WORKBENCH-VISUAL-001 — Workbench UI 视觉与交互候选提升

| 项目 | 内容 |
|---|---|
| 状态 | Builder 完成，待 Codex 做 UI 架构、工程语义与视觉一致性审核 |
| Builder | Claude（本卡唯一写者，独立于 PEP3-D 生产编排） |
| 基线 | `main@02695c8ff418545207d398d642f04f5826070764` |
| 分支 | `claude/pep-workbench-visual-001` |
| 性质 | 仅 Spike 视觉/交互层；**不修改** pep-dotnet、contracts、decisions、Registry/Golden/Schema/Projection、生产模块、根解决方案；不宣称正式 Workbench 已实现，不宣称视觉规范已冻结 |

## 1. 写集

```yaml
write_set:
  - spikes/pep-workbench-ui/**
  - docs/work-items/WI-PEP-WORKBENCH-VISUAL-001.md
protected:
  - pep-dotnet/**
  - contracts/**
  - decisions/**
  - docs/pep/**
  - QiVisionPlatform.sln
  - runtime-cpp/**
  - studio-dotnet/**
```

## 2. 语义变化清单（全部改动）

1. **状态词汇扩展**（Gallery 视觉层）：令牌新增 `Status.Canceled(+Subtle)`、`Status.Offline(+Subtle)`
   两族（双主题同 key，TokenParity 门看守）；`BadgeTone` 增 `Canceled/Offline`；
   `PipelineStageOutcome.Canceled` 的色调映射从 Warning 改入 Canceled。Offline 目前仅为视觉
   词汇——八态面状态模型（Core）**一行未动**，Offline 语义仍经 Failed + 错误类别表达。
2. **形状双编码**：`StatusBadge` 新增只读 `EffectiveGlyph`（显式 Glyph 优先，否则按 Tone 取
   默认形状 ✓▲✕ℹ◆⊘⏻●），模板改用它且不再折叠——状态不可能只靠颜色编码。
3. **对比度机器门**：测试新增 `every_text_and_status_pair_clears_wcag_contrast_in_both_themes`
   （21 对 × 2 主题，文本 4.5:1 / 非文字 3:1），据此修正 7 处存量违规（Light Tertiary/
   Success/Warning/Info/Neutral/Accent 加深；Dark Tertiary 提亮；Dark 主按钮改浅底深字，
   `Text.OnAccent=#10141B`）。取值与比值表见
   [VisualLanguage.md](../../spikes/pep-workbench-ui/docs/VisualLanguage.md)。
4. **虚拟化实测**：渲染自测新增 `MeasureVirtualization`——对 ≥500 项列表数已实现容器
   （顶部 + 程序化滚动至中段），上限 200，任一越界即 FAIL。实测：1000 项列表仅实现
   10–24 个容器。
5. **键盘遍历实测**：渲染自测新增 `MeasureKeyboardTraversal`——真实 `TraversalRequest`
   逐页走焦点，11 页各 23–71 个不重复焦点站，<10 即 FAIL。
6. **快捷键可发现**：导航栏展开态直接渲染 `Ctrl+1..9` 提示（`NavShortcutConverter` +
   AlternationIndex；≥10 的条目不发明死和弦）；导航条目布局 StackPanel→DockPanel。
7. **组件画廊**：StatusBadge 卡扩为完整状态词汇展示（含 Canceled/Offline 及语义说明）。
8. 渲染自测文档头对"已证明/未证明"边界的表述随 4/5 两项更新（虚拟化与键盘遍历从
   NOT_VERIFIED 升为 measured；真机观感与指针交互保持 NOT_VERIFIED）。

未改动：页面信息架构、ViewModel/状态机/错误映射/Mock Gateway、read-only 与 disabled 的
修饰语义、GAP-UI-\* 缺口标记（未用 Mock 冒充正式接口）、契约数据形状。

## 3. 交付与证据

- 可运行 Component Gallery（`build.ps1 -Run`；`-RunRenderSelfTest` 离屏出证）；
- Light/Dark 双主题；`evidence/before/`（基线）与 `evidence/after/` 各 22 张实际渲染截图；
- 视觉令牌表 + 组件状态矩阵：`spikes/pep-workbench-ui/docs/VisualLanguage.md`；
- 键盘导航与虚拟化测量结果：渲染自测输出（本卡验收记录）+ VisualLanguage §5/§6；
- 构建 0 warning / 0 error；测试 26/26 PASS（含新对比度门）；渲染 22/22 PASS 且全部
  virtualization/keyboard 探针 PASS。

## 4. 仍未验证

真机 DPI/ClearType/GPU 观感、指针交互与滚动手感、系统高对比度主题、读屏器旁白顺序、
Offline 状态与真实网关断连的接线（待正式 Workbench 与 Application 层）。

## 5. 停止条件

- 任何改动需要触碰 Core 状态机/契约镜像才能表达；
- 视觉调整会改变既有测试所锁定的行为语义。
