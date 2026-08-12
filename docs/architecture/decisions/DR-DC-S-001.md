# DR-DC-S-001 — Data Contract 空间与数值基础

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-DC-S-001` |
| Status | **APPROVED** |
| Human Approver | `zqfly` |
| Approver role | QiVision Architecture Owner |
| Decided at | `2026-08-12T14:27:05Z` |
| Decision scope | `DC-1`～`DC-8`、`DC-11`～`DC-12` |
| Explicitly excluded | `DC-9`、`DC-10`、`DC-13`、`DC-14` |
| Effective contract state | Data Contract 的 DC-S 批次已冻结；完整 v1.0 尚未发布 |
| Supersedes | None |

> 本记录保存人类最终授权。技术分析、Builder 建议和 Reviewer 结论均不替代 Human Architecture Owner 的批准。

## 1. 不可变批准输入

| 字段 | 值 |
|---|---|
| Source document | `docs/architecture/QiVision_Data_Contract_Specification_v0.1.md` |
| Source commit | `2f1fe5586c04e53b1a88386dc99fff949fc745d0` |
| Source SHA-256 | `a4289d014258b6f0540c2b0ff447f07cc5e483434605a154deb7165a2399168b` |
| Source lines | 494 |
| Immutable source snapshot | 上述 Git commit，可由仓库历史恢复 |
| Preparation Work Item | `WI-DCS-PREAPPROVAL-001` |
| Analysis input | `terra/wi-dcs-001-clean@25df1d3` 的 DC-S 独立分析作为论证输入；最终批准对象仍是本表绑定的新候选 commit |
| Approval method | Human Owner 在收到十项范围、三处正文澄清、两条实施约束及明确排除项后，以绑定 commit 和 SHA-256 的交互式声明批准 |

批准后对源文件所做的状态、清单勾选和 Decision Record 链接更新属于索引变化，不改变上述不可变候选的规范性正文。以后若改变任一批准值或约束，必须创建新的 Decision Record。

## 2. 逐项决定

| Decision ID | 批准值 | Outcome | 关键条件 |
|---|---|---|---|
| `DC-1` | 所有具有物理长度量纲的契约字段固定使用 mm，不可配置 | **APPROVED** | 像素坐标归 DC-3；角度归 DC-2 |
| `DC-2` | 契约层角度使用 rad，Studio/UI 可显示 degree | **APPROVED** | 转换只发生在 UI 或明确适配边界 |
| `DC-3` | 像素中心为整数，X 向右、Y 向下 | **APPROVED** | `(0,0)` 是左上角第一个像素中心 |
| `DC-4` | 右手相机系，X右、Y下、Z沿光轴向前；中心投影原点为光心；非中心模型显式声明参考原点/平面 | **APPROVED** | 原点依据进入版本化投影/标定模型，不得只放 metadata |
| `DC-5` | 坐标 frame 使用有根森林，`world` 可选；变换为 `T_target_source`，数学使用列向量 | **APPROVED** | 不连通 frame 明确失败；动态变换另立规格 |
| `DC-6` | 深度无效值以 NaN 为唯一权威，Confidence 独立表示质量 | **APPROVED** | 不得用 mask 或 `confidence=0` 形成第二套有效性真相 |
| `DC-7` | unorganized 点云不含无效点；organized 写 XYZ 全 NaN，读取时任一位置分量非有限即无效并忽略辅助属性 | **APPROVED** | 保持 `row × width + col` 对应关系 |
| `DC-8` | DepthMap 表示沿光轴的 Z 距离，不是到光心的欧氏距离 | **APPROVED** | 设备原生语义由 Device Plugin 转换或诚实声明不支持 |
| `DC-11` | 大规模载荷允许 float32；标定、几何、测量、位姿和变换使用 float64 | **APPROVED** | 具体 ABI 不得无标记静默降精度 |
| `DC-12` | 旋转交换为有限单位四元数 `(x,y,z,w)`；欧拉角显式顺序与内/外旋；变换方向显式 | **APPROVED** | 非有限或零范数拒绝；归一化策略与容差依赖尚未批准的 DC-14 |

## 3. 条件与未批准项

1. `DC-9`、`DC-10`、`DC-13`、`DC-14` 保持候选，不得从本记录推导为批准。
2. 在 DC-14 批准前，生产实现不得为 DC-12 自行固化 `1e-6` 等隐式容差；隔离 Spike 的局部参数必须标记为非契约参数。
3. DC-S 的批准不等于 Data Contract v1.0 发布，不解除 Gate A 对 DC-1～DC-14 全部批准的入口要求。
4. 本记录冻结逻辑语义，不冻结 C ABI、内存布局、SoA/AoS、序列化、共享内存描述符或插件函数签名。

## 4. 依据与代价

- 单位、坐标、深度、无效值、精度和旋转表示互相耦合，必须作为同一批次稳定；
- 推荐值与工业视觉、机器人/PLC 集成和现有 QiVision/OpenCV 习惯兼容；
- 有根森林、显式变换方向、NaN 单一有效性真相和类型化 Pixel/Metric 几何可显著减少静默错误；
- 代价是设备插件必须承担单位、手性、原点和深度语义转换，不能把设备差异泄漏到长期契约。

## 5. 验证与证据

候选冻结前取得：

- 14 个 DC 条目完整，且冻结候选中 14/14 均保持未批准；
- 旧冲突措辞“所有长度、坐标、深度一律毫米”零残留；
- 中心/非中心模型原点、organized 无效占位及 DC-12→DC-14 依赖均可定位；
- UTF-8、Markdown 本地链接、围栏、写集和受保护路径检查通过；
- 产品构建不适用，本记录不授权产品实现。

## 6. 下游落地要求

- SDK Interface、Platform Protocol、Plugin ABI 和 Recording Format 必须按批准值表达单位、坐标、无效性、精度和变换；
- Device/Algorithm Adapter 必须完成外部单位、手性、原点、深度语义与精度转换；
- Conformance 必须覆盖像素中心、手性、原点、变换方向、NaN/organized 占位、精度往返与四元数合法性；
- 所有消费者生产实现仍等待 DC-T 批准及完整 Data Contract Gate 快照。

## 7. 人类批准声明

```text
I approve DC-S: DC-1 through DC-8 and DC-11 through DC-12 against
source commit 2f1fe5586c04e53b1a88386dc99fff949fc745d0 and SHA-256
a4289d014258b6f0540c2b0ff447f07cc5e483434605a154deb7165a2399168b.

DC-9, DC-10, DC-13 and DC-14 remain unapproved. DC-12 numerical
tolerance depends on the later approval of DC-14.

Approver: zqfly
Role: QiVision Architecture Owner
UTC timestamp: 2026-08-12T14:27:05Z
Approval method: authenticated interactive task instruction
```

## 8. 后续替代

本记录发布后保持不变。纠正、撤销或改变范围时创建新的 Decision Record，并通过 `supersedes` 关系连接。
