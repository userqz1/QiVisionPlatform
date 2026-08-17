# WI-PEP3-E-CATALOG-SNAPSHOT-001 — Catalog Snapshot 公共查询收口候选

| 项目 | 内容 |
|---|---|
| 状态 | **Human Architecture Owner 已批准；Contract Editor 实施完成，待独立有限复审** |
| Builder | Codex（本卡唯一写者） |
| 基线 | `main@51d158dd9b59dd16eaf5ff17806073b4ab9f0415` |
| 性质 | PEP3-E 组合根实现中发现的最小 additive 公共面缺口；本提交不修改代码 |
| write_set | 本文件；`decisions/DR-PEP-008.md`；批准后才允许修改 Application DTO/API/Schema/Conformance |
| protected | 既有 19 个操作语义、身份投影、Definition/Plan/Manifest、Golden、Pipeline/Publish/Release |

## 1. 可复现的阻塞缺口

冻结的 `ResolveDefinitionQuery` 强制携带 `catalog_snapshot_id`，Application Contract §4.2 也要求
Resolve 绑定精确 Catalog snapshot；但 `IForgeApplication` 的 19 个操作没有任何一个返回该 ID。
`ListAssets` 只按调用方指定的单一 kind 分页，且公共契约未定义客户端自行拼接全 Catalog 摘要的算法。

因此正式 Workbench/CLI 只有三种选择，而三种都错误：

1. 传空值或“current”，使 stale analysis 无法判定；
2. 复制 F-CATALOG 内部排序/摘要算法，形成第二套身份投影；
3. 像旧集成测试一样调用具体实现的私有 helper，绕开唯一 `IForgeApplication`。

该缺口不影响 PEP3-D 已审实现，但阻塞 PEP3-E 对“Workbench/CLI/测试只经同一 API”做真实纵向验收。

## 2. 候选决定

### 2.1 Additive 查询

`IForgeApplication` additive 增加：

```text
GetCatalogSnapshot(GetCatalogSnapshotQuery) -> CatalogSnapshot
```

其中：

- `GetCatalogSnapshotQuery` 是无业务参数的只读查询；
- `CatalogSnapshot` 包含 `snapshot_id` 与规范 `CanonicalDocument projection`；
- 查询不得写 Catalog、不得取得租约、不得启动 Resolve；
- 原有 `ListAssets/GetAsset` 不变，原有 19 个操作不删不改。

### 2.2 唯一机器投影

新增 additive 投影 `pep.catalog-snapshot/v1`：

```json
{
  "projection": "pep.catalog-snapshot/v1",
  "assets": [
    { "kind": "...", "id": "...", "version": "...", "digest": "sha256:..." }
  ]
}
```

规则：

1. 第一阶段资产 kind 集固定为 `platform-release | capability | extension | template | feature`；
2. 每个 kind 必须完整分页到尾，重复 cursor、重复精确身份或摘要不合法均失败关闭；
3. assets 按 `(kind, id, version, digest)` Ordinal 排序；
4. projection 按冻结 `CanonicalJson` 规范化；
5. `snapshot_id = catalog-sha256-<SHA-256(canonical projection bytes)>`；
6. `ResolveDefinition` 必须重算当前 snapshot 并与输入逐字节相等；不相等返回已登记的
   `PEP.RESOLVER.INPUT_INTEGRITY`，不得自动改绑“最新”Catalog。

新增资产 kind 需要新投影版本或单独兼容决定，不得静默改变 v1 身份域。

## 3. 最小实施面

批准后由单一 Contract Editor：

1. additive 增加两个 DTO 与一个 `IForgeApplication` 方法；
2. application v0.1 机器 Schema additive 增加 query/result；
3. PEP3-APP 用同一投影实现查询与 Resolve stale-check；
4. error registry 零变化；
5. 不修改 Resolver 求解、Catalog Store、Plan/Manifest/Golden。

## 4. 必需 Conformance

1. 同一资产集合不受落盘/枚举顺序影响，产生逐字节相同 projection 与 snapshot_id；
2. 任一 asset 增删、版本或 digest 变化使 snapshot_id 变化；
3. Workbench/CLI 等价入口只经 `IForgeApplication`：先查询 snapshot，再 Resolve 成功；
4. 查询后 Catalog 变化，旧 snapshot 的 Resolve 返回 `PEP.RESOLVER.INPUT_INTEGRITY` 且不产 Plan；
5. 重启后同一 Catalog 返回逐字节相同 snapshot；
6. 旧 19 个 API、PEP-0～3 全套回归继续 PASS。

## 5. 不批准

- 不允许客户端复制 snapshot 算法；
- 不允许空 snapshot、隐式 current 或 stale 时自动升级；
- 不新增 Catalog 写入、数据库、服务或长期库存储选择；
- 不修改 Resolver、Plan Core、Manifest、身份 Golden；
- 不解锁 PEP-4、Workbench 正式实现或 PEP-5 子产品。
