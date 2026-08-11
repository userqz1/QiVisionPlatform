# WI-P004-002 — Test Data Registry

| 项目 | 内容 |
|---|---|
| Work Item | `WI-P004-002` |
| 标题 | 建立标准Replay与2D/3D测试数据Manifest、许可和合成来源登记 |
| 状态 | Ready |
| Builder | Claude（单一独立任务会话） |
| Reviewer | 另行指定，必须与Builder隔离 |
| 依赖 | DC候选；正式Gate证据前必须按批准快照重验 |
| 风险等级 | Contract |

## 1. 目标

建立不绑定正式Recording Format的数据登记Schema、哈希工具和首批候选数据Manifest。覆盖2D Replay以及300万/500万点organized/unorganized点云、NaN无效点和XYZ/XYZ+RGB/XYZ+Normal+Confidence字段组合。没有可用真实数据时可以生成候选合成数据，但必须永久标记`synthetic`及生成参数。

## 2. 非目标

- 不定义Data Contract、Recording Format或生产文件格式。
- 不把合成数据描述成真实设备性能或精度证据。
- 不下载许可证不清的数据。
- 不提交客户图像、个人信息、商业秘密或超大制品到Git。

## 3. 输入与权威依据

| 输入 | 版本/条款 | 用途 |
|---|---|---|
| Data Contract候选 | DC-1～DC-14 | 候选字段与无效值语义 |
| Gate A准备文档 | P-004、A-301～A-303 | 数据规模和组合 |
| 3D Viewer方案 | 测试数据矩阵 | 静态/动态与字段覆盖 |

## 4. 写入范围

```yaml
write_set:
  - tests/data-manifests/**
  - tools/testdata-generation/**
  - docs/gates/test-data/**
read_only:
  - docs/architecture/**
protected:
  - contracts/**
  - docs/architecture/**
  - tests/golden/**
  - CMakeLists.txt
  - QiVisionPlatform.sln
```

## 5. 实现约束

- Manifest至少记录：dataset_id/version、source_kind、license/provenance、content hash、byte size、logical type、shape/point count、field set、invalid-value policy、generator version/seed和候选契约版本。
- `source_kind`必须区分`real`、`synthetic`、`derived`；synthetic不得省略seed和生成算法版本。
- 大载荷默认存Git外，只提交Manifest、生成器和小型smoke样本；真实制品位置使用受控Artifact URI占位，不写本机绝对路径。
- 生成器不得依赖未登记第三方库；优先使用标准库，不能满足时停止申请。
- DC候选变化后Manifest必须标记需要重验；批准v1.0前不得作为正式Conformance证据。

## 6. 验收场景

1. 相同生成器版本、参数和seed产生相同content hash。
2. 300万/500万点Manifest覆盖organized/unorganized及所有要求字段组合。
3. NaN无效点保持有序点云索引；unorganized样本不保留无效占位。
4. 真实数据缺失时报告明确，不用synthetic替代真实设备结论。
5. 许可字段缺失的数据不能进入可用数据集清单。

## 7. 必须运行

```text
Manifest schema validation: REQUIRED
Hash reproducibility on smoke samples: REQUIRED
Large-data generation: OPTIONAL during first pass; NOT VERIFIED if storage/time budget absent
License/provenance completeness check: REQUIRED
```

## 8. 完成证据

- Manifest Schema和验证器；
- 小型2D/3D smoke样本、哈希和生成命令；
- 300万/500万点Manifest及生成预算；
- 许可/来源完整性报告；
- synthetic与real覆盖缺口清单。

## 9. 停止条件

- 来源或许可不清；
- 需要将大载荷直接提交Git；
- 需要自创正式数据编码或改变DC；
- 写集外修改。

## 10. Done Checklist

- [ ] Manifest和验证器完成
- [ ] 合成来源不可被误认成真实数据
- [ ] 哈希可重复
- [ ] 许可/来源完整
- [ ] 独立Reviewer PASS
