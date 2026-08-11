# WI-DCS-001 — DC-S Independent Decision Analysis

| 项目 | 内容 |
|---|---|
| Work Item | `WI-DCS-001` |
| 标题 | 对DC-S十项耦合决策形成可逐项签署的独立论证包 |
| 状态 | Ready |
| Builder | Terra XHigh（单一独立任务会话） |
| Reviewer | 另行指定，必须与Builder隔离 |
| 依赖 | Data Contract与Data Management候选；两者均未批准 |
| 风险等级 | Contract |

## 1. 目标

只读审查`DC-S = {DC-1～DC-8、DC-11、DC-12}`，逐项形成推荐值、替代方案、证据、失败代价、可逆性和相互耦合矩阵，供Human Contract Owner召开专场评审。产出是**待审论证包**，不是批准结果。

## 2. 非目标

- 不批准、冻结或修改任何DC/DM条款。
- 不把某一客户、设备、传感器或机器人品牌写进平台数据契约。
- 不讨论DC-T中的DC-9、DC-10、DC-13、DC-14，除非仅为标明边界或前向依赖。
- 不起草SDK、IDL、ABI、Recording Format或实现代码。
- 不用统一浮点容差替代版本化`ComparisonProfile`。

## 3. 输入与权威依据

| 输入 | 版本/条款 | 用途 |
|---|---|---|
| `docs/architecture/QiVision_Data_Contract_Specification_v0.1.md` | DC-1～DC-8、DC-11、DC-12 | 被审决策及候选推荐值 |
| `docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md` | DC/DM依赖与运行语义 | 检查跨切面影响 |
| `docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md` | 产品边界与长期契约 | 防止项目特例渗入 |
| `docs/architecture/QiVision_模块边界与依赖规则_v0.1.md` | 模块消费方 | 检查决策影响面 |
| Decision/Review模板 | 当前版本 | 统一输出结构 |

候选文档不是已批准事实。发现冲突时报告Finding，不自行改写权威来源。

## 4. 写入范围

```yaml
write_set:
  - docs/architecture/reviews/DC-S/terra-analysis/**
  - docs/architecture/decisions/drafts/DR-DC-S-TERRA-001.md
read_only:
  - docs/architecture/**
protected:
  - docs/architecture/QiVision_Data_Contract_Specification_v0.1.md
  - docs/architecture/QiVision_数据模型与数据管理架构_v0.1.md
  - contracts/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
```

## 5. 实现约束

- 十项必须逐项分析，不得用“整体合理”代替。
- 每项至少包含：推荐值、一个真实替代方案、采用理由、选错后果、消费模块、Conformance证据、可逆性。
- 建立耦合矩阵，至少检查单位/坐标/旋转、DepthMap/PointCloud、NaN/organized索引、精度往返/Buffer访问不变量。
- 必须区分“契约语义决定”和“后续实现选型”。
- 不得引用未经读取的厂商事实；本任务原则上不需要网络检索。
- Decision Record只能为`DRAFT / NOT APPROVED`，批准人和批准UTC保持空白。

## 6. 验收场景

1. DC-S十项覆盖为`10/10`，无重复、无遗漏。
2. 每项都能由Human Contract Owner独立勾选或BLOCK。
3. 耦合矩阵能指出单项改选需要回看的其他DC项和下游契约。
4. 所有主张均可定位到条款或明确标记为分析者推论。
5. 未把DC-T、设备能力或具体渲染/传输实现混入批准范围。

## 7. 必须运行

```text
DC-S set coverage check: REQUIRED
Clause/reference link validation: REQUIRED
Markdown link/fence validation: REQUIRED
Source document SHA-256: REQUIRED
Product build: NOT APPLICABLE
```

## 8. 完成证据

- 十项决策矩阵和`10/10`覆盖证明；
- 耦合矩阵；
- Finding清单；
- 源文件哈希；
- 未签Decision Record草稿；
- 写集外文件零修改证明。

## 9. 停止条件

- 需要修改DC/DM源文档；
- 无法在候选文本内消解同一决策的自相矛盾；
- 需要以具体客户或设备能力定义平台契约；
- 写集外文件需要修改；
- 同一根因两轮BLOCK仍未关闭。

## 10. Done Checklist

- [ ] DC-S覆盖10/10
- [ ] 十项逐项可判定
- [ ] 耦合与回看关系完整
- [ ] Finding有定位与影响
- [ ] Decision Record保持未批准
- [ ] 必须检查有原始证据
- [ ] 无写集越界

