# WI-REM-004 — Deployment Revision 追溯闭包

| 项目 | 内容 |
|---|---|
| Work Item | `WI-REM-004` |
| 状态 | Ready |
| 风险等级 | Contract analysis；不修改契约正文 |
| Builder | Codex 独立任务 |
| Reviewer | 必须与 Builder 隔离 |

## 1. 目标

形成只读 RFC：定义由 Deployment 启动的 Run 如何绑定不可变
`deployment_revision_id`/execution snapshot，并说明不经 Deployment 启动时的合法缺失语义。
同一 `deployment_id` 的不同 Revision 必须能由 RunRecord 唯一回查实际插件、资源、能力和信任闭包。

## 2. 非目标

- 不修改 Project、Workflow、Protocol、Data/DM 候选正文；
- 不冻结字段编码、IDL、数据库、归档容器、签名算法或哈希规范；
- 不复制 Project-owned Deployment/资源/插件结构到 RunRecord；
- 不把 Reviewer PASS 解释为 Human Contract Owner 批准。

## 3. 输入与权威依据

- Project/Recipe、Workflow、Platform Protocol 最小候选；
- Data Contract 与数据模型/数据管理候选；
- REM-004 追溯闭包任务卡。全部输入均保持候选/未批准状态。

## 4. 写入范围

```yaml
write_set:
  - docs/gates/remediation/REM-004/**
read_only:
  - docs/architecture/**
protected:
  - contracts/**
  - docs/architecture/**
  - CMakeLists.txt
  - QiVisionPlatform.sln
```

## 5. 实现约束

- RFC 只能提出候选和 Contract Editor 落地顺序；
- 非 Deployment 模式的允许集合若需要产品选择，必须停止并交给 Human Owner；
- 不得让 RunRecord 或 Protocol 成为 Deployment 结构的第二权威。

## 6. 验收场景

1. 同一 `deployment_id` 的 Revision A/B 启动两个 Run，RunRecord 可无歧义回查各自闭包。
2. Run 不经 Deployment 启动时，不会伪造 Deployment；仍绑定不可变 execution snapshot 与显式缺失原因。
3. RunRecord 只保存稳定引用、摘要与执行事实，不复制 Project-owned 完整结构。
4. 插件、资源、能力和信任四类事实均有权威来源、持久化投影与不可解析失败语义。
5. 给出 Project、Workflow、RunRecord/DM、Protocol 的单一 Contract Editor 落地顺序与 Conformance 向量。

## 7. 必须运行

```text
Source SHA-256 check: REQUIRED
Clause/reference and Markdown link validation: REQUIRED
Authority/field-ownership matrix review: REQUIRED
Product build: NOT APPLICABLE
```

## 8. 完成证据

- RFC、来源哈希、权威矩阵、方案比较和 Conformance 场景；
- 写集边界与 Markdown 链接/围栏检查；
- 所有未批准内容显式标为候选。

## 9. 停止条件

- 需要替 Human Owner 选择新的产品模式或允许的非 Deployment 启动集合；
- 需要修改长期契约或公共 Schema；
- 需要引入新的第六项长期契约；
- 写集外文件需要修改。

## 10. Done Checklist

- [ ] 两 Revision 回查闭环可判定
- [ ] 非 Deployment 缺失语义可判定
- [ ] 四类闭包事实均有唯一权威
- [ ] 不复制 Project-owned 结构
- [ ] 下游落地顺序与测试向量完整
- [ ] 独立 Reviewer 完成
