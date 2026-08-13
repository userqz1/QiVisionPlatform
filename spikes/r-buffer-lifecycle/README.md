# Spike: R-BUFFER lifecycle model

| 项目 | 内容 |
|---|---|
| 分支 | `claude/spike-rbuffer-lifecycle-001` |
| 基线 | `main@07881cc6dbdecfc35aa72fc786221c284f1cd2f8` |
| 写集 | 仅 `spikes/r-buffer-lifecycle/**` |
| 性质 | **隔离 Spike，不是 A-202 生产实现** |

## 这不是什么

这一条必须先读。本 Spike **不定义、不冻结、不建议**以下任何一项：

- **Buffer ABI** —— `BufferHandle` 的字段顺序、宽度和打包方式都是 Spike 本地的，不得被引用；
- **跨进程句柄格式** —— 本模型完全在单进程内，没有序列化，没有跨进程表示；
- **共享内存 Transport** —— 没有共享内存、没有映射、没有描述符；
- **具体超时值** —— 全文没有任何时长。"持有者无响应"是调用方传入的输入，**何时**传入是本 Spike 不回答的策略问题；
- **generation 计数器宽度** —— `max_generation` 是可配置的测试参数，不是选型结论；
- **回绕策略** —— 只实现了安全的一种（见下文）。

这些都需要各自的 Work Item 和契约评审。**本 Spike 的任何类型、函数或常量都不得被生产代码直接引用。**

同时：本 Spike **不更新 Gate 状态**。G-03由现行Gate规则作为Gate A退出门独立跟踪；A-201/A-202/A-211是否可开工仍由各自Work Item、直接依赖、环境与测试门判定，本Spike不能替代其中任何一项。

## 这是什么

一个能独立构建和执行的最小 Buffer 槽位生命周期模型，用来验证架构已经断言、但此前从未被代码检验过的行为（断言清单见下表）。

值得带走的想法只有一个：**槽位因怀疑而离开池子，只因确认而回到池子，这两个事件之间的缺口被计入容量损失，而不是被隐藏。**

## 状态机

```
Empty ──acquire_for_write──► Filling ──publish──► Published
  ▲                             │                    │
  │                             │ abandon            │ recycle_published
  │                             │ (generation++)     │ (generation++)
  └─────────────────────────────┴────────────────────┘

Filling/Published ──report_holder_unresponsive──► Suspect ──(重复)──► Quarantined
                                                     │                    │
                          confirm(process_dead && mapping_closed)         │
                                                     └────────┬───────────┘
                                                              ▼
                                                    Empty (generation++)

任意 generation 推进点 ──耗尽──► Retired（永久离池，计入容量损失，不回绕）
```

### generation 语义（第三轮授权修订）

**generation 表示每次已发放的 Buffer 能力世代，不是成功发布帧计数。** 写入租期以三种方式
结束——publish+recycle、abandon、确认死亡回收——每种都推进 generation。因此：

- 一个 generation 至多存在一个写入租期（`WriterToken` 与 generation 一一对应）；
- abandon 后，旧 `BufferHandle`、旧 `WriterToken` 的 publish、故障报告、回收请求全部过期；
- 反复 acquire→abandon 的故障生产者会**可观测地**烧尽 generation 并使槽位退役——
  这是把隐藏故障暴露为可见容量损失，不允许静默回绕，也不允许借其他资源池掩盖；
- 计数器宽度仍不是本 Spike 的决策（`max_generation` 只是测试参数）。

### 故障事件的双重绑定

生命周期信号指名**完整租期**：`(index, generation, writer_token)`。generation 不符 →
`StaleGeneration`；generation 相符但 token 不符 → `StaleWriterToken`（纵深防御，防
序列化跨进程形态下的同代碰撞）。`recycle_published` 只绑 generation——由于 abandon 也
推进 generation，每代至多一个租期，token 在回收路径上不增加信息。

`Suspect` 与 `Quarantined` **都不可复用，也都不再发放新能力**。二者的区别只是容量是否已被计损。

### 隔离 ≠ 撤销

进入 `Suspect` 后：

- **新的 `map()` 被拒绝**（`MapStatus::SlotSuspect`）—— DM-4 要求先隔离，隔离的含义就是停止发放新能力；
- **隔离前已取得的 `ReadLease` 完整有效** —— 槽位存储在构造时一次性分配、永不重分配，因此已发出的 span 在整个租约期内保持有效；
- 该租约仍然阻止回收，所以隔离没有偷偷释放槽位。

生产者也是持有者：写入途中被隔离的槽位，其 `WriteLease` 无法再发布（`PublishStatus::SlotNotFilling`），半写的帧被丢弃而不是变成可见帧。

### 每个生命周期信号都指名租期

`report_holder_unresponsive` 与 `confirm_holder_status` 接受 `BufferHandle` + `WriterToken` 双绑定；`recycle_published` 接受 `BufferHandle`（generation 与租期一一对应，见上）。迟到的事件指名的是已经结束的租期，会被 `StaleGeneration` / `StaleWriterToken` 拒绝，不会波及当前租期。`Empty`/`Retired` 无租期可指控，返回 `NotApplicableState`。

## 验证的断言

| # | 断言 | 主要测试 |
|---|---|---|
| 1 | 槽位复用后 generation 增加；旧 Handle 映射返回 `StaleReference`，**绝不读到下一帧** | `stale_handle_never_observes_the_next_frame` |
| 2 | 存在活跃 ReadLease/写租约时不得回收或复用 | `recycle_denied_while_a_reader_holds_the_slot`、`a_slot_with_a_live_write_lease_is_never_reclaimed` |
| 3 | 心跳超时只进入 suspect/quarantine，**不能单凭超时复用**；隔离后停止发放新能力 | `unresponsive_report_records_but_never_reclaims`、`suspect_slot_refuses_new_map`、`lease_taken_before_suspicion_survives_isolation` |
| 4 | 只有 `process_dead && mapping_closed` 同时成立才允许回收并推进 generation | `process_dead_alone_is_refused`、`mapping_closed_alone_is_refused` |
| 5 | 重复未确认故障形成有界 quarantine、容量损失指标和熔断，**不得借用掩盖损失** | `open_circuit_refuses_instead_of_borrowing`、`total_slot_count_never_grows` |
| 6 | 并发与负向覆盖，含 generation 回绕策略入口 | `concurrent_readers_never_observe_a_foreign_generation`、`slot_retires_instead_of_wrapping` |
| 7 | 迟到的生命周期事件不得污染新租户 | `late_fault_report_does_not_touch_the_new_tenant`、`concurrent_late_reports_never_disturb_the_current_tenant` |
| 8 | 状态改变后 publish 必须显式失败，不得返回"看似成功"的句柄 | `producer_isolated_mid_write_cannot_publish` |
| 9 | abandon 结束租期并推进 generation；旧租期一切身份过期 | `abandon_advances_generation_before_reuse`、`old_handle_stale_after_abandon_and_reacquire`、`abandoned_writer_cannot_publish` |
| 10 | 故障事件双绑定 generation+WriterToken；同代错 token 被拒 | `same_generation_wrong_token_report_is_rejected`、`abandon_gives_the_next_writer_a_new_generation_and_token` |
| 11 | 反复 abandon 可观测耗尽，不回绕、不借用 | `repeated_abandon_exhausts_observably_without_wraparound` |

### 两个刻意不覆盖的分支

`PublishStatus` 里 `GenerationChanged` 和 `WriterSuperseded` 通过当前 API **不可达**，原因分别是"回收拒绝带活跃写租约的槽位"和"两个活跃写租约不可能共存于同一租期"。它们被保留为防御性检查（跨进程实现从序列化形式重建租约时就会可达），但**不写假装覆盖它们的测试**。不可达的原因本身由 `a_slot_with_a_live_write_lease_is_never_reclaimed` 断言。

### 为什么断言在字节上，不在状态码上

每个发布的帧都被打上由 `(index, generation)` 推导的 canary 图案。映射到 generation G 的读者若观测到其他 generation 的图案，就是通过陈旧引用读到了别的帧 —— 这正是 generation 存在的理由。**比较状态码证明不了这件事，比较字节可以。**

### generation 回绕：策略入口，不是策略结论

`GenerationExhaustionPolicy` 只实现了 `RetireSlot`。`Wrap` 被**故意留空**：回绕会让第一个纪元的旧 Handle 与新帧碰撞（经典 ABA），恰好是 generation 要防的失败。选择回绕需要先证明上一纪元的 Handle 全部不存活，那是契约决定，不是 Spike 决定。

因此本模型在耗尽时让槽位 `Retired` 并计入容量损失，而不是假装无事发生。

## 构建与运行

需要 C++20 编译器和 CMake ≥ 3.28。无第三方依赖，无包管理器。

```bash
cd spikes/r-buffer-lifecycle
cmake -S . -B build -G "Visual Studio 17 2022" -A x64
cmake --build build --config Release
./build/Release/spike_buffer_pool_tests.exe
```

或用 ctest：

```bash
ctest --test-dir build -C Release --output-on-failure
```

Linux/GCC/Clang 应当同样可构建（仅用标准库与 `Threads::Threads`），但**本 Spike 从未在 Linux 上执行过** —— 与入口 #7 的 Linux 缺口一致，不声称已验证。

## 变异测试

绿色的测试套件本身不构成证据 —— 它可能因为测试太弱而绿。`tools/mutation_check.py` 逐个破坏不变量并重建，记录哪些测试会失败：

```bash
python tools/mutation_check.py
```

存活的变异 = 套件有洞。**锚点失效也算失败** —— 代码移动导致变异没被应用时，静默计入"已捕获"正是这个工具该防的假保证。

当前 16/16 全部被捕获，原始输出见 `evidence/05-mutation-check.log`。M7～M12 对应第二轮复审 Finding；M13～M16 对应第三轮授权（abandon 不推进 generation、故障报告忽略 WriterToken、确认忽略 WriterToken、quarantine 计数器膨胀）。

## 目录

```
include/spike/buffer_pool.hpp   模型接口（非 ABI）
src/buffer_pool.cpp             实现
tests/                          67 个测试，按断言分文件
tools/mutation_check.py         变异测试
evidence/                       原始运行输出
CMakeLists.txt                  独立构建，未被根 CMake 引用
```

`CMakeLists.txt` **刻意不被仓库根 `CMakeLists.txt` 引用**：本 Spike 不得进入产品构建，且根构建文件在本 Work Item 写集之外。

## 交付边界

完成后仅提交代码、测试、运行命令与原始结果。不更新 Gate 状态，不合并，不推送，交由 Codex 独立审核。
