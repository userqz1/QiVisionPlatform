# PEP v0.1 规范化 Golden

`definition-semantic.canonical.json` 与 `plan-core.canonical.json` 是对应对象按 PEP 身份与规范化契约编码后的**精确 UTF-8、无 BOM、无尾随换行语义字节**。仓库文本文件可以因 Git 约定带一个尾随换行；验证器计算时必须移除该文件唯一的最终换行，再比较字节。

期望值：

```text
SHA-256 = 070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e
variant_id = variant-sha256-070ca9b4f1698cee72424076891ef652cf60858704f36b75b7c416e7490a749e
definition_semantic_digest = sha256:db7efd712325f379f31788938feb3ab161eb80dab27a1b0029660cc0a53fd595
definition_source_revision = sha256:40576c68543c67effdc928832969c7439eb5d74ca0e6d0167bc3524be46968aa
```

最低 Conformance：

1. 解析 Plan 示例的 `plan_core`，按 RFC 8785 JCS 编码，必须逐字节等于 Golden；
2. 哈希必须等于上述值；
3. 改变 `resolution_metadata.resolved_utc` 或 Operation target，值必须不变；
4. 改变任一 capability artifact hash，值必须改变。

Definition source revision、Distribution 与四类 Record Golden 由同目录上一级的示例共同覆盖；正式 PEP-0 测试必须把这些场景变成可执行向量。
