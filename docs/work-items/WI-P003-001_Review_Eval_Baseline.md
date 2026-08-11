# WI-P003-001 — Review Eval Baseline

| 项目 | 内容 |
|---|---|
| Work Item | `WI-P003-001` |
| 标题 | 建立首批可重复的AI Review Eval种子语料与结果Schema |
| 状态 | Ready |
| Builder | Claude（单一独立任务会话） |
| Reviewer | 另行指定，必须与Builder隔离 |
| 依赖 | AI协作规范§12；不依赖DC/DM批准 |
| 风险等级 | Normal |

## 1. 目标

建立至少6个、建议12个最小种子缺陷样本，提供未注入基线、带缺陷版本、期望Finding、严重度、可接受证据和结果汇总Schema，使Sol High/XHigh或其他Reviewer可以盲审比较发现率、误报、时间和成本。

## 2. 非目标

- 不评价厂商或模型“总体谁最好”。
- 不修改正式契约来让种子更容易检测。
- 不加入真实密钥、客户数据、商业代码或不可分发样本。
- 不自动降低现有L2/L3审查门。

## 3. 输入与权威依据

| 输入 | 版本/条款 | 用途 |
|---|---|---|
| `docs/architecture/QiVision_AI协作开发与审查规范_v0.1.md` | §11～§14 | Finding格式、种子类别和两轮BLOCK规则 |
| Review Report模板 | 当前版本 | 统一审查输出 |
| DC/DM候选 | 当前未批准版本 | 构造语义缺陷；不得称为冻结事实 |

## 4. 写入范围

```yaml
write_set:
  - tests/review-eval/**
  - docs/gates/review-eval/**
read_only:
  - docs/architecture/**
protected:
  - contracts/**
  - docs/architecture/**
  - CMakeLists.txt
  - QiVisionPlatform.sln
```

## 5. 实现约束

- 每个种子只有一个主要根因，必须能定位到期望条款或失败行为。
- 至少覆盖：旧Buffer引用、Preview反压、跨进程超时误回收、Actuation等待磁盘、悬空DataRef/虚假Artifact成功、ExternalEffect unknown盲目重发。
- 基线与缺陷版本均可恢复，Reviewer盲审输入不得泄露答案。
- 结果Schema必须记录模型标识、推理强度、提示版本、发现/误报、时间、token/成本（可得时）和Evidence质量。
- 只允许标准库或仓库已有工具；新增依赖必须停止并申请。

## 6. 验收场景

1. 任取一个种子可以从清洁状态生成盲审包和答案包。
2. 自动校验发现重复Seed ID、缺失期望Finding或答案泄露。
3. 同一Reviewer配置可重复运行并生成结构一致的结果。
4. 汇总不把未运行项计为未发现。

## 7. 必须运行

```text
Seed manifest validation: REQUIRED
Blind/answer package separation test: REQUIRED
At least one dry-run with a Reviewer: REQUIRED for Done; otherwise NOT VERIFIED
Product build: NOT APPLICABLE
```

## 8. 完成证据

- Seed清单与哈希；
- 验证脚本及原始输出；
- Reviewer dry-run报告或NOT VERIFIED原因；
- 结果Schema和一份示例结果；
- 第三方/客户内容为零的声明。

## 9. 停止条件

- 需要外部商业数据或许可证不明代码；
- 种子依赖未批准语义却被要求宣称正式正确答案；
- 写集外修改；
- 同一根因两轮BLOCK仍未关闭。

## 10. Done Checklist

- [ ] 至少6个种子，建议12个
- [ ] 盲审包不泄露答案
- [ ] Manifest自动校验
- [ ] 至少一次Reviewer dry-run或明确NOT VERIFIED
- [ ] 独立Reviewer PASS
