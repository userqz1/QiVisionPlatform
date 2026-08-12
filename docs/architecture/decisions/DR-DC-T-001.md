# DR-DC-T-001 — Data Contract 时间、来源与等价语义

| 项目 | 内容 |
|---|---|
| Decision Record ID | `DR-DC-T-001` |
| Status | **APPROVED** |
| Human Approver | `zqfly` |
| Approver role | QiVision Architecture Owner |
| Decided at | `2026-08-12T14:46:24Z` |
| Decision scope | `DC-9`、`DC-10`、`DC-13`、`DC-14` |
| Effective contract state | 与`DR-DC-S-001`共同完成Data Contract v1.0语义快照 |
| Supersedes | None |

> 本记录保存人类最终授权。技术分析、Builder建议和Reviewer结论均不替代Human Architecture Owner的批准。

## 1. 不可变批准输入

| 字段 | 值 |
|---|---|
| Source document at approval | `docs/architecture/QiVision_Data_Contract_Specification_v0.1.md` |
| Source commit | `6567e0d823cc2de501408f9bdee40f1f7a0107a8` |
| Source SHA-256 | `9a3ac428c20ff2a9112197840536cf5d9d064bf5a3f29e71edc0811e525a7a8f` |
| Source lines | 549 |
| Immutable source snapshot | 上述Git commit，可由仓库历史恢复；发布后的当前权威文件重命名为`QiVision_Data_Contract_Specification_v1.0.md` |
| Preparation Work Item | `WI-DCT-PREAPPROVAL-001` |
| Approval method | Human Owner在收到四项规则、修订边界、commit和SHA-256后，以明确绑定的交互式声明批准 |

批准后对当前权威文件所做的重命名、版本元信息、清单勾选和Decision Record链接属于发布动作，不改变上述候选的规范性语义。任何规范性正文变化都必须走新版本和新Decision Record。

## 2. 逐项决定

| Decision ID | 批准值 | Outcome | 关键条件 |
|---|---|---|---|
| `DC-9` | Runtime主机单调钟是运行期权威；携带clock domain，UTC与设备原始时间可选并存；跨域推导引用不可变ClockMapping | **APPROVED** | 映射更新产生新revision；跨机器可比性仍检查共同基准、有效区间与不确定度 |
| `DC-10` | `time_quality`与`event_time_semantics`分离；全局快门目标为曝光开始；滚动快门/线扫诚实表达采集区间，精确行/线同步引用版本化TemporalModel | **APPROVED** | 不得把host-receive伪装成曝光或采集开始；缺少模型不得声称对应粒度同步 |
| `DC-13` | 每个输出生成新data_id、producer和真实直接lineage；stream_id标识流实例，重启/重连新建；sequence_id流内严格递增但不要求连续 | **APPROVED** | 不同流不得按sequence_id配对；Replay生成新流并以ReplayOrigin追溯原流 |
| `DC-14` | 结构等价严格；数值等价只使用预绑定、版本化且内容哈希锁定的ComparisonProfile；Profile区分验证/等价用途；`not_comparable`不算PASS | **APPROVED** | 无平台全局隐式容差；结果产生后不得调宽Profile改写原结论；DC-12四元数策略由validation/both Profile承载 |

## 3. Data Contract v1.0组合快照

Data Contract v1.0由两份不可变批准输入共同组成：

| 批次 | 范围 | Decision Record | 候选commit |
|---|---|---|---|
| DC-S | DC-1～DC-8、DC-11～DC-12 | [DR-DC-S-001](./DR-DC-S-001.md) | `2f1fe5586c04e53b1a88386dc99fff949fc745d0` |
| DC-T | DC-9、DC-10、DC-13、DC-14 | 本记录 | `6567e0d823cc2de501408f9bdee40f1f7a0107a8` |

后一个候选包含前一批已经发布的批准索引，因此`6567e0d`是完整14项规范性正文的最终候选快照；本记录使其中剩余四项生效。发布文件的状态与链接变化不取代这两份不可变输入。

## 4. 边界与非授权

- 本记录冻结逻辑语义，不冻结C ABI、内存布局、序列化、共享内存描述符、PTP算法、Profile文件格式或插件函数签名；
- Data Contract入口条件至此满足，但DM-1～DM-16、Workflow/Project/Protocol Gate范围、环境、数据和其他Gate A条件仍未满足；
- 本记录不单独授权任何A-2xx消费者生产实现；
- DNN/GPU可使用`statistical`，但必须预先给出样本规模、指标与通过规则，不能用单次差异冒充统计结论。

## 5. 验证与下游要求

- SDK Interface、Platform Protocol、Plugin ABI和Recording Format必须引用Data Contract v1.0，不得复制一套自定义单位、时间、来源或比较语义；
- Workflow/RunRecord必须记录实际ExecutionInputSet、直接lineage、流实例与Profile绑定；
- Device Plugin必须诚实声明时间来源、事件语义、时钟映射和可用的采集模型；
- Conformance必须覆盖映射revision、滚动/线扫时间、重启新流、Profile防事后调参及`not_comparable`非通过语义；
- 下游机器编码与ABI仍需各自契约批准和测试。

## 6. 人类批准声明

```text
I approve DC-T: DC-9, DC-10, DC-13 and DC-14 against source commit
6567e0d823cc2de501408f9bdee40f1f7a0107a8 and SHA-256
9a3ac428c20ff2a9112197840536cf5d9d064bf5a3f29e71edc0811e525a7a8f.

This completes approval of DC-1 through DC-14 and authorizes formation
of the Data Contract v1.0 semantic snapshot, but does not independently
satisfy DM, the other contracts, or the remaining Gate A entry conditions.

Approver: zqfly
Role: QiVision Architecture Owner
UTC timestamp: 2026-08-12T14:46:24Z
Approval method: authenticated interactive task instruction
```

## 7. 后续替代

本记录发布后保持不变。纠正、撤销或改变范围时创建新的Decision Record，并通过`supersedes`关系连接。
