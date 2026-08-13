# PEP v0.1 规范化 Golden

`definition-semantic.canonical.json` 与 `plan-core.canonical.json` 是对应对象按 PEP 身份与规范化契约编码后的**精确 UTF-8、无 BOM、无尾随换行语义字节**。仓库文本文件可以因 Git 约定带一个尾随换行；验证器计算时必须移除该文件唯一的最终换行，再比较字节。

期望值：

```text
SHA-256 = 9ac24ffa5c66a60e007a8ab2fa415cfb83977ea6f3f0f9fedd333f59f3c365d0
variant_id = variant-sha256-9ac24ffa5c66a60e007a8ab2fa415cfb83977ea6f3f0f9fedd333f59f3c365d0
definition_semantic_digest = sha256:90384dcbb8f8e5188bf27a4321da53bfbbe4ce8d643548d7fa040e652a5eb5fe
definition_source_revision = sha256:4d4b9fda52bf5087fcec12f7debffca7b82d5367909ff02f09fc549f91ac7bed
```

最低 Conformance：

1. 解析 Plan 示例的 `plan_core`，按 RFC 8785 JCS 编码，必须逐字节等于 Golden；
2. 哈希必须等于上述值；
3. 改变 `resolution_metadata.resolved_utc` 或 Operation target，值必须不变；
4. 改变任一 capability artifact hash，值必须改变。

Definition source revision、Distribution 与四类 Record Golden 由同目录上一级的示例共同覆盖；正式 PEP-0 测试必须把这些场景变成可执行向量。
