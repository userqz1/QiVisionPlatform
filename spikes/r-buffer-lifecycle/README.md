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

同时：本 Spike **不更新 Gate 状态**。全局门 G-03 仍为 `NOT_VERIFIED`，A-201/A-202/A-211 仍为 `BLOCKED`。

## 这是什么

一个能独立构建和执行的最小 Buffer 槽位生命周期模型，用来验证架构已经断言、但此前从未被代码检验过的五件事。

值得带走的想法只有一个：**槽位因怀疑而离开池子，只因确认而回到池子，这两个事件之间的缺口被计入容量损失，而不是被隐藏。**

## 状态机

```
Empty ──acquire_for_write──► Filling ──publish──► Published
  ▲                             │                    │
  │                             │ abandon            │ recycle_published
  │                             │ (generation 不变)   │ (generation++)
  └─────────────────────────────┴────────────────────┘

Published/Filling ──report_holder_unresponsive──► Suspect ──(重复)──► Quarantined
                                                     │                    │
                          confirm(process_dead && mapping_closed)         │
                                                     └────────┬───────────┘
                                                              ▼
                                                    Empty (generation++)

任意状态 ──generation 耗尽──► Retired（永久离池，计入容量损失）
```

`Suspect` 与 `Quarantined` **都不可复用**。二者的区别只是容量是否已被计损。

## 验证的五条断言

| # | 断言 | 主要测试 |
|---|---|---|
| 1 | 槽位复用后 generation 增加；旧 Handle 映射返回 `StaleReference`，**绝不读到下一帧** | `stale_handle_never_observes_the_next_frame` |
| 2 | 存在活跃 ReadLease/写租约时不得回收或复用 | `recycle_denied_while_a_reader_holds_the_slot`、`confirmed_death_still_denied_while_local_reader_active` |
| 3 | 心跳超时只进入 suspect/quarantine，**不能单凭超时复用** | `unresponsive_report_never_reports_ok`、`suspect_slot_is_never_handed_out_again` |
| 4 | 只有 `process_dead && mapping_closed` 同时成立才允许回收并推进 generation | `process_dead_alone_is_refused`、`mapping_closed_alone_is_refused` |
| 5 | 重复未确认故障形成有界 quarantine、容量损失指标和熔断，**不得借用掩盖损失** | `open_circuit_refuses_instead_of_borrowing`、`total_slot_count_never_grows` |
| 6 | 并发与负向覆盖，含 generation 回绕策略入口 | `concurrent_readers_never_observe_a_foreign_generation`、`slot_retires_instead_of_wrapping` |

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

存活的变异 = 套件有洞。当前 6/6 全部被捕获，原始输出见 `evidence/mutation-check.log`。

## 目录

```
include/spike/buffer_pool.hpp   模型接口（非 ABI）
src/buffer_pool.cpp             实现
tests/                          50 个测试，按断言分文件
tools/mutation_check.py         变异测试
evidence/                       原始运行输出
CMakeLists.txt                  独立构建，未被根 CMake 引用
```

`CMakeLists.txt` **刻意不被仓库根 `CMakeLists.txt` 引用**：本 Spike 不得进入产品构建，且根构建文件在本 Work Item 写集之外。

## 交付边界

完成后仅提交代码、测试、运行命令与原始结果。不更新 Gate 状态，不合并，不推送，交由 Codex 独立审核。
