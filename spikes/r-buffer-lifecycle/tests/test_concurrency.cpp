// SPDX-License-Identifier: CC0-1.0
// Claim 6 (part 2): the invariants hold under concurrent readers and recyclers.
//
// Status codes alone would not catch the failure that matters. Every published frame
// carries a canary derived from (index, generation); a reader that maps generation G
// and observes the canary of a different generation has read through a stale reference.
// The assertion is on the BYTES.

#include "spike/buffer_pool.hpp"
#include "test_support.hpp"

#include <atomic>
#include <cstdint>
#include <thread>
#include <vector>

using namespace spike;
using namespace spike::test;

namespace {

struct StressCounters {
    std::atomic<std::uint64_t> map_ok{0};
    std::atomic<std::uint64_t> map_stale{0};
    std::atomic<std::uint64_t> map_other{0};
    std::atomic<std::uint64_t> canary_mismatch{0};   // must stay 0
    std::atomic<std::uint64_t> recycled{0};
    std::atomic<std::uint64_t> recycle_blocked{0};
    std::atomic<std::uint64_t> reclaim_while_leased{0};  // must stay 0
};

// Readers race a recycler over a small pool. Handles are deliberately allowed to go
// stale mid-flight — that is the point.
SPIKE_TEST(concurrent_readers_never_observe_a_foreign_generation) {
    PoolConfig config;
    config.slot_count = 4;
    config.slot_bytes = 256;
    config.circuit_breaker_capacity_loss = config.slot_count + 1;
    BufferPool pool(config);

    StressCounters counters;
    std::atomic<bool> stop{false};

    // Published handles, one slot each, republished as the recycler frees them.
    std::vector<std::atomic<std::uint64_t>> live_generation(config.slot_count);
    for (SlotIndex i = 0; i < config.slot_count; ++i) {
        const BufferHandle handle = produce_frame_in_slot(pool, i);
        live_generation[i].store(handle.generation, std::memory_order_release);
    }

    const unsigned reader_count = 6;
    std::vector<std::thread> readers;
    readers.reserve(reader_count);

    for (unsigned r = 0; r < reader_count; ++r) {
        readers.emplace_back([&, r]() {
            std::uint64_t local = r * 7919u + 13u;
            while (!stop.load(std::memory_order_relaxed)) {
                local = local * 6364136223846793005ULL + 1442695040888963407ULL;
                const SlotIndex index =
                    static_cast<SlotIndex>((local >> 33) % config.slot_count);

                // Snapshot a generation, then map. Between these two the recycler may
                // have advanced the slot, which is exactly the race under test.
                const GenerationValue seen =
                    live_generation[index].load(std::memory_order_acquire);
                const BufferHandle handle{index, seen};

                MapResult mapped = pool.map(handle);
                switch (mapped.status) {
                    case MapStatus::Ok: {
                        counters.map_ok.fetch_add(1, std::memory_order_relaxed);
                        // The whole point: the bytes must belong to OUR generation.
                        if (!matches_canary(mapped.lease.bytes(), handle.index,
                                            handle.generation)) {
                            counters.canary_mismatch.fetch_add(1, std::memory_order_relaxed);
                        }
                        // Hold the lease across a yield so the recycler genuinely
                        // contends with an active reader.
                        std::this_thread::yield();
                        if (!matches_canary(mapped.lease.bytes(), handle.index,
                                            handle.generation)) {
                            counters.canary_mismatch.fetch_add(1, std::memory_order_relaxed);
                        }
                        break;
                    }
                    case MapStatus::StaleReference:
                        counters.map_stale.fetch_add(1, std::memory_order_relaxed);
                        break;
                    default:
                        counters.map_other.fetch_add(1, std::memory_order_relaxed);
                        break;
                }
            }
        });
    }

    std::thread recycler([&]() {
        std::uint64_t local = 991u;
        while (!stop.load(std::memory_order_relaxed)) {
            local = local * 6364136223846793005ULL + 1442695040888963407ULL;
            const SlotIndex index = static_cast<SlotIndex>((local >> 33) % config.slot_count);

            // The recycler now names the tenant it intends to retire, so a request that
            // races a republish is rejected as StaleGeneration instead of retiring the
            // wrong frame. (RV finding 2)
            const BufferHandle target{index,
                                      live_generation[index].load(std::memory_order_acquire)};
            const ReclaimStatus status = pool.recycle_published(target);
            if (status == ReclaimStatus::Ok) {
                // A slot that was recycled must have had no active lease at that moment.
                if (pool.active_read_leases(index) != 0) {
                    counters.reclaim_while_leased.fetch_add(1, std::memory_order_relaxed);
                }
                counters.recycled.fetch_add(1, std::memory_order_relaxed);
                const BufferHandle republished = produce_frame_in_slot(pool, index);
                live_generation[index].store(republished.generation,
                                             std::memory_order_release);
            } else if (status == ReclaimStatus::ActiveLeases) {
                counters.recycle_blocked.fetch_add(1, std::memory_order_relaxed);
            }
        }
    });

    // Bounded by iterations rather than wall clock so the test cannot hang.
    while (counters.recycled.load(std::memory_order_relaxed) < 2000 &&
           counters.map_ok.load(std::memory_order_relaxed) < 200000) {
        std::this_thread::yield();
    }
    stop.store(true, std::memory_order_relaxed);

    for (std::thread& reader : readers) {
        reader.join();
    }
    recycler.join();

    // The assertions that matter.
    CHECK_EQ(counters.canary_mismatch.load(), 0u);
    CHECK_EQ(counters.reclaim_while_leased.load(), 0u);

    // The race must actually have happened, otherwise the test proved nothing.
    CHECK(counters.map_ok.load() > 0);
    CHECK(counters.map_stale.load() > 0);
    CHECK(counters.recycled.load() > 0);

    const PoolMetrics metrics = pool.metrics();
    CHECK_EQ(metrics.total_slots, config.slot_count);
    CHECK_EQ(metrics.retired_slots, 0u);
}

// Leases taken and dropped from many threads must leave the counter at exactly zero:
// a leak would block recycling forever, a double release would let a live reader be
// recycled out from under itself.
SPIKE_TEST(lease_counting_is_exact_under_contention) {
    PoolConfig config;
    config.slot_count = 1;
    config.slot_bytes = 64;
    BufferPool pool(config);

    const BufferHandle handle = produce_frame(pool);
    std::atomic<std::uint64_t> ok{0};
    std::atomic<std::uint64_t> peak_seen{0};

    const unsigned threads = 8;
    const unsigned iterations = 4000;
    std::vector<std::thread> workers;
    workers.reserve(threads);

    for (unsigned t = 0; t < threads; ++t) {
        workers.emplace_back([&]() {
            for (unsigned i = 0; i < iterations; ++i) {
                MapResult mapped = pool.map(handle);
                if (mapped.status != MapStatus::Ok) {
                    continue;
                }
                ok.fetch_add(1, std::memory_order_relaxed);
                const std::size_t active = pool.active_read_leases(handle.index);
                std::uint64_t previous = peak_seen.load(std::memory_order_relaxed);
                while (active > previous &&
                       !peak_seen.compare_exchange_weak(previous, active,
                                                        std::memory_order_relaxed)) {
                }
                // mapped.lease releases here
            }
        });
    }
    for (std::thread& worker : workers) {
        worker.join();
    }

    CHECK_EQ(ok.load(), static_cast<std::uint64_t>(threads) * iterations);
    CHECK_EQ(pool.active_read_leases(handle.index), 0u);
    CHECK(peak_seen.load() >= 1);

    // With the counter back at zero the slot must be recyclable again.
    CHECK_EQ(pool.recycle_published(handle), ReclaimStatus::Ok);
}

// Concurrent unresponsive reports must never produce a reclaim, however they interleave.
SPIKE_TEST(concurrent_suspicion_never_reclaims) {
    PoolConfig config;
    config.slot_count = 2;
    config.slot_bytes = 32;
    config.suspicion_limit_before_quarantine = 2;
    config.circuit_breaker_capacity_loss = 8;
    BufferPool pool(config);

    const BufferHandle a = produce_frame_in_slot(pool, 0);
    const BufferHandle b = produce_frame_in_slot(pool, 1);
    const GenerationValue gen_a = a.generation;
    const GenerationValue gen_b = b.generation;

    std::atomic<std::uint64_t> generation_moved{0};
    std::vector<std::thread> workers;
    for (unsigned t = 0; t < 8; ++t) {
        workers.emplace_back([&, t]() {
            for (unsigned i = 0; i < 2000; ++i) {
                const SlotIndex index = (t + i) % 2;
                const BufferHandle target{index, index == 0 ? gen_a : gen_b};
                (void)pool.report_holder_unresponsive(target, pool.writer_token_of(target.index));
                // Whatever the interleaving, no fault report may advance a generation.
                if (pool.generation_of(index) != target.generation) {
                    generation_moved.fetch_add(1, std::memory_order_relaxed);
                }
            }
        });
    }
    for (std::thread& worker : workers) {
        worker.join();
    }

    CHECK_EQ(generation_moved.load(), 0u);
    CHECK_EQ(pool.generation_of(0), gen_a);
    CHECK_EQ(pool.generation_of(1), gen_b);
    CHECK_EQ(pool.metrics().generation_advances, 0u);
    CHECK_EQ(pool.state_of(0), SlotState::Quarantined);
    CHECK_EQ(pool.state_of(1), SlotState::Quarantined);

    // Once isolated, no new capability is granted however the reports interleaved.
    CHECK_EQ(pool.map(BufferHandle{0, gen_a}).status, MapStatus::SlotQuarantined);
    CHECK_EQ(pool.map(BufferHandle{1, gen_b}).status, MapStatus::SlotQuarantined);
}

// RV finding 2 under contention: a flood of late reports naming a departed tenant must
// not disturb the current one while it is actively being republished.
SPIKE_TEST(concurrent_late_reports_never_disturb_the_current_tenant) {
    PoolConfig config;
    config.slot_count = 1;
    config.slot_bytes = 32;
    config.suspicion_limit_before_quarantine = 1;
    config.circuit_breaker_capacity_loss = 8;
    BufferPool pool(config);

    const BufferHandle departed = produce_frame(pool);
    // The identity a late reporter would actually carry: the DEPARTED tenancy's own
    // handle and token, captured before the tenancy ended.
    const WriterToken departed_token = pool.writer_token_of(departed.index);
    CHECK_EQ(pool.recycle_published(departed), ReclaimStatus::Ok);

    std::atomic<bool> stop{false};
    std::atomic<std::uint64_t> disturbed{0};
    std::atomic<std::uint64_t> accepted{0};
    std::atomic<std::uint64_t> attempts{0};

    std::vector<std::thread> reporters;
    for (unsigned t = 0; t < 4; ++t) {
        reporters.emplace_back([&]() {
            while (!stop.load(std::memory_order_relaxed)) {
                // Always names the tenancy that is already gone.
                if (pool.report_holder_unresponsive(departed, departed_token) ==
                    FaultReportStatus::Accepted) {
                    accepted.fetch_add(1, std::memory_order_relaxed);
                }
                attempts.fetch_add(1, std::memory_order_relaxed);
            }
        });
    }

    // Meanwhile the slot cycles through fresh tenants. The loop is bounded by BOTH a
    // round count and an observed reporter count: without the second condition the main
    // loop can finish before the reporter threads have started, and the test would then
    // pass without any late report ever being made.
    std::uint64_t rounds = 0;
    while (rounds < 300 || attempts.load(std::memory_order_relaxed) < 1000) {
        ++rounds;
        const BufferHandle current = produce_frame(pool);
        if (pool.state_of(current.index) != SlotState::Published) {
            disturbed.fetch_add(1, std::memory_order_relaxed);
        }
        if (pool.recycle_published(current) != ReclaimStatus::Ok) {
            disturbed.fetch_add(1, std::memory_order_relaxed);
        }
    }
    stop.store(true, std::memory_order_relaxed);
    for (std::thread& reporter : reporters) {
        reporter.join();
    }

    CHECK(attempts.load() >= 1000);          // the race actually happened
    CHECK_EQ(disturbed.load(), 0u);
    CHECK_EQ(accepted.load(), 0u);           // every report was stale
    CHECK_EQ(pool.metrics().quarantine_events, 0u);
    CHECK(pool.metrics().stale_fault_reports_ignored > 0);
}

}  // namespace
