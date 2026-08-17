# PEP Workbench 视觉语言候选 v0.1

> 性质：**候选**，未冻结。属于 UI Spike 的视觉与交互层提升（WI-PEP-WORKBENCH-VISUAL-001），
> 不是正式 Workbench 实现；ViewModel、状态机、错误映射与 Mock Gateway 架构边界未动。

## 1. 设计立场

工业工程软件，不是营销页：信息密度优先于留白表演；等宽字体承载一切身份与摘要；
状态**永不只靠颜色**（色调 + 形状双通道）；所有设计值收敛在两份令牌字典并被机器门看守。

## 2. 状态色词汇（本轮扩展）

| 状态族 | 语义 | Light（fg / subtle bg） | Dark（fg / subtle bg） | 默认形状 |
|---|---|---|---|---|
| Success | 完成且可信 | `#17742F` / `#E4F5E8` | 原值 | ✓ |
| Warning | 需要注意，不阻塞 | `#8F5F00` / `#FBF2DC` | 原值 | ▲ |
| Error | 失败/不可信 | `#CF222E` / `#FBE7E9` | 原值 | ✕ |
| Info | 提示 | `#0861C9` / `#E4EDFD` | 原值 | ℹ |
| Accent | 主动作/选中 | `#1A5FD0` / `#E4EDFD` | `#4C8DFF` / 原值 | ◆ |
| Neutral | 无倾向 | `#5F6772` / `#EDEFF2` | 原值 | ● |
| **Canceled（新）** | 操作者明确取消——不是警告不是错误 | `#6D5BAA` / `#EEEAF9` | `#A99BE0` / `#221E33` | ⊘ |
| **Offline（新）** | 网关不可达——数据可能过时，不是错误数据 | `#0E6E6E` / `#E0F1F1` | `#5AC8C8` / `#122626` | ⏻ |

映射变化：`PipelineStageOutcome.Canceled` 从 Warning 族改入 Canceled 族——时间线上
"我停了它"与"它需要注意"从此可分。Offline 目前是**视觉词汇**：八态面状态模型未动
（Offline 语义仍经 Failed + PepError 类别表达），词汇先行、接线待正式 Workbench。

## 3. 对比度：机器门，不是承诺

测试 `used_foreground_background_pairs_clear_wcag_contrast_in_both_themes` 解析两份令牌字典，
对 **23 组**组件实际使用的前景/背景组合实测 WCAG 2.x 比值（矩阵覆盖 Tertiary/Secondary 在
Surface、Canvas、SurfaceSunken 三种真实落点）：文本对 ≥ 4.5:1（全部界面文字为小字号）、
焦点环等非文字对象 ≥ 3:1。该门自带**受控变异**：每次运行都用已知不合格的旧 Tertiary 值
（#79828F）重算一遍，若门不报错即整体失败——门必须证明自己能失败。本轮累计修正 **8 处**
存量违规（首轮 7 处 + 复审补 1 处）：

| 令牌 | 原值 | 新值 | 原比值 → 新比值 |
|---|---|---|---|
| Light Text.Tertiary | `#79828F` | `#5D646F` | 3.90（on Surface）/ 4.13（on Sunken）→ 全组合 ≥4.5（复审 RV-PEPUIVIS-P1-02 后再降一档：#6A7280 只清了白底，实际还坐在 Canvas 与 SurfaceSunken 上） |
| Light Status.Success | `#1A7F37` | `#17742F` | 4.48 → ≥4.5 |
| Light Status.Warning | `#9A6700` | `#8F5F00` | 4.37 → ≥4.5 |
| Light Status.Info | `#0969DA` | `#0861C9` | 4.41 → ≥4.5 |
| Light Status.Neutral | `#6B7280` | `#5F6772` | 4.20 → ≥4.5 |
| Light Accent.Default | `#1F6FEB` | `#1A5FD0` | 3.93（on Subtle）→ ≥4.5 |
| Dark Text.Tertiary | `#757C88` | `#8A93A1` | 3.97 → ≥4.5 |
| Dark Text.OnAccent | `#FFFFFF` | `#10141B` | 3.20（白字浅蓝钮）→ 5.7+ |

暗色主题主按钮从"浅蓝底白字"（3.2:1，永远修不到 4.5）改为**浅蓝底深字**——
工业暗色主题的标准解法。禁用文字按 WCAG 本身的豁免不入门。

## 4. 组件状态矩阵

八个互斥面状态 × 两个正交修饰（read-only / disabled），由 `SurfaceStateHost` 唯一实现：

| 面状态 | 内容 | 横幅 | 色调 | 形状 |
|---|---|---|---|---|
| Loading | 隐藏 | — | Neutral | 旋转指示 + 原因文字 |
| Empty | 隐藏 | — | Neutral | ○ + 说明 |
| Ready | 显示 | — | Success | ✓ |
| Warning | 显示 | 显示 | Warning | ▲ |
| Invalid | 显示 | 显示 | Error | ✕ |
| Conflict | 显示 | 显示 | Warning | ▲（subset-minimal 冲突卡） |
| Stale | 显示 | 显示 | Warning | ▲（旧修订标记，禁止据此开工） |
| Failed | **隐藏** | 显示 | Error | ✕ + retryability 投影 |

read-only / disabled 保持修饰语义（与任意面状态叠加），未改成互斥业务状态。
`StatusBadge` 新增 `EffectiveGlyph`：调用方未给 Glyph 时按 Tone 取默认形状，**徽章不可能
只以颜色示态**（灰度与常见色觉缺陷下仍可分）。

## 5. 键盘与可达性（实测）

- 快捷键 `Ctrl+1..9` 的提示**印在导航栏上**（等宽微字号，展开态可见），不再只藏在 ToolTip；
- 焦点环：既有 2px 高对比环（仅键盘焦点触发）保持，并入对比度门（≥3:1 双底色）；
- 遍历实测（复审 RV-PEPUIVIS-P1-01 两轮后定稿为**声明式页面主体门**）：必要键盘操作由页面
  XAML 以 `KeyboardAudit.IsRequired` **独立声明**（9 页 27 处标记；Packaging/ReleaseCenter
  以 `KeyboardAudit.DeclaresNoActions` 显式声明零操作）——期望集不再从 IsEnabled/Focusable/
  IsTabStop 推导（那是自证循环：控件退化时期望集静默缩小仍 PASS），运行时空集合不构成豁免，
  标记与零声明并存判 FAIL。探针以 `PageHost` 命名锚点为界启动真实 `TraversalRequest` 环路，
  逃逸即 FAIL（导航栏/页头焦点不计入）；对每个可见标记控件断言 IsEnabled 且键盘入口真实
  成立：自身即 Tab 站（Focusable+IsTabStop）且落在访问集，或对 WPF 框架元数据默认
  IsTabStop=False 的容器类控件（ListBox/DataGrid——整组一站、获焦条目即入口）要求访问集内
  有站点落在其**内部**（旧推导集恰恰因此从未覆盖过这些列表，本轮起实测覆盖）。每次运行两个
  受控负向验证：(a) 禁用 PageHost、(b) 将一个已标记控件临时 Focusable=False——探针都必须
  失败，否则整体 FAIL。实测 Designer 6/6、组件画廊 8/8、状态画廊 6/6、其余各页全过。
  命中测试与真实屏幕行为仍 NOT_VERIFIED。

## 6. 虚拟化（实测，非属性声明）

渲染自测对每个 ≥500 项的 ItemsControl 数**已实现容器数**，滚动到中段后复数：

| 页面 / 控件 | 数据量 | 顶部实现 | 中段实现 | 上限 |
|---|---|---|---|---|
| ProductDesigner / ListBox | 1000 | 22 | 16 | 200 |
| CapabilityBrowser / ListBox | 1000 | 24 | 23 | 200 |
| ComponentGallery / DataGrid | 1000 | 11 | 10 | 200 |

任何一处静默去虚拟化（StackPanel 外包 ScrollViewer、CanContentScroll=false 之类）都会
让该门 FAIL。

## 7. 修改前后对比与未验证项

- 截图：`evidence/before/`（基线 `main@02695c8`）与 `evidence/after/` 各 22 张（11 页 × 2 主题）；
- 语义变化清单见 WI；契约缺口（GAP-UI-02、GAP-UI-05 等）原样保留标记，未用 Mock 冒充正式接口；
- 仍 NOT_VERIFIED：真机 DPI/ClearType/GPU 合成下的观感、指针交互、滚动手感、
  高对比度系统主题、读屏器旁白顺序。
