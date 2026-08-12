# C-DATA Gate A 机器投影候选

| 项目 | 值 |
|---|---|
| 版本 | `qivision.data.gatea/0.1` |
| 状态 | **CANDIDATE · A-101；不是Human Approval，不是Data ABI v1.0** |
| 语义权威 | `docs/architecture/QiVision_Data_Contract_Specification_v1.0.md` |
| 生命周期权威 | 已批准DM-1～DM-16 |
| DataTypeId权威 | [`data-type-registry.json`](./data-type-registry.json) |
| 数据机器模型 | [`data-gatea.schema.json`](./data-gatea.schema.json) |
| Buffer访问模型 | [`buffer-view-gatea.schema.json`](./buffer-view-gatea.schema.json) |
| 开放编码 | [`open-encodings.json`](./open-encodings.json) |
| Conformance | [`../../tests/contract/data/conformance-vectors.json`](../../tests/contract/data/conformance-vectors.json) |

## 范围

本候选只把Data Contract v1.0及已批准DM中A-202必须消费的逻辑事实投影为机器可读模型：唯一`DataTypeId` Registry、`DataHeader`、`DataRef`、形状与逻辑布局、`PayloadRef`、Frame/Transform、ReplayOrigin、ComparisonProfile，以及BufferHandle/Lease/BufferView的职责、作用域和边界校验字段。

JSON字段是A-101一致性测试使用的语言无关规范模型，不表示Runtime内部必须保存JSON，也不冻结C/C++签名、结构体字段顺序、字节大小、对齐、指针布局、共享内存句柄、引用计数算法、Transport或Recording编码。

本仓库验证器使用标准库实现本候选实际使用的受控JSON Schema子集：本地`$ref`、`oneOf`、类型/常量/枚举、对象/数组结构以及数值/字符串边界。它不宣称通用JSON Schema实现能力。Conformance将23个sample-backed向量（7 accept、16 reject）与4个独立meta检查分开报告；16个reject均执行Schema与语义规则的完整原始/mutation双路径。

## 唯一权威规则

- `data-type-registry.json`是Gate A逻辑`DataTypeId`的唯一候选写入点。Workflow、Buffer、Plugin、Protocol和Recording只能引用，不能复制或另建同名编号表。
- Registry中的字符串ID是逻辑标识；二进制tag、枚举宽度、字段编号和Wire编码仍开放。
- `DataRef`是逻辑引用，`BufferHandle`是物理定位，`Lease`是有限访问能力，`ArtifactRef`是持久化引用；四者不得互相替代。
- `BufferView`必须绑定有效Lease并自描述元素、形状、步长、逻辑布局、存储域与有效字节范围。Handle本身明确不是访问授权。
- 数值等价必须预绑定ComparisonProfile的ID、版本和内容哈希；不存在平台全局容差。

## 下游消费边界

A-202可以消费本候选的逻辑角色和Conformance规则，但不得从JSON对象形状推导C++ ABI。若A-202需要新增DataTypeId、改变单位/坐标/无效值、定义Handle二进制布局或共享内存协议，必须停止并交回相应Contract/SDK/Plugin/Protocol Owner。
