# C-PROJECT Gate A 最小范围快照

| 项目 | 值 |
|---|---|
| 版本 | `qivision.project.gatea/0.1` |
| 状态 | **APPROVED · DR-PROJECT-GATEA-001；不是完整v1.0** |
| 机器定义 | [`project-gatea.schema.json`](./project-gatea.schema.json) |
| 迁移报告 | [`migration-report.schema.json`](./migration-report.schema.json) |
| Conformance | [`../../tests/contract/project-schema/conformance-vectors.json`](../../tests/contract/project-schema/conformance-vectors.json) |

## Gate A批准范围

本候选只冻结Project/Workflow/Recipe/Deployment的稳定ID、不可变Revision、显式引用闭包、Run启动Snapshot、资源ArtifactRef绑定、Capability要求、同Major迁移副本、未知必需语义拒绝，以及Recording/Actuation/Retention/Replay Policy引用位置。

它不冻结归档容器、签名/证书算法、数据库、秘密管理、UI Workspace、跨Major迁移、ArtifactRef物理编码或部署包目录。Schema是规范交换模型，不要求Studio工作副本直接以该JSON形状存储。

## 待定项处置

- Gate A使用当前Schema中明确的独立Revision结构，不声明所有对象共用物理Envelope；未来可以在不改变逻辑语义时生成公共Envelope。
- Parameter目标使用不透明、稳定`parameter_target_id`；目标ID的生成规则由节点/Parameter Schema后续契约拥有。
- 物理归档、压缩、加密、签名、数据库、权限、秘密和跨Major迁移均登记为后续ADR/RFC，不阻塞Walking Skeleton。
- OD-1继续开放；Gate A只批准Retention引用和dry-run边界，不批准生产自动物理删除。

## 迁移边界

同Major旧样本只能迁移为新Revision副本，必须产生Migration Report并保持源字节哈希不变。未知必需字段、新Major、绝对路径和未声明外部引用必须拒绝。
