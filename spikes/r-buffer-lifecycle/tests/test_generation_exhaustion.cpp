// SPDX-License-Identifier: CC0-1.0
// Claim 6 (part 1): the generation wraparound POLICY ENTRY POINT.
//
// This file does not decide the production policy. It pins the one behaviour that is
// safe without further decisions: when a slot runs out of generations it leaves the
// pool instead of wrapping, because wrapping would let a handle from the first epoch
// match a fresh frame — the exact ABA failure the generation exists to prevent.
//
// Choosing to wrap requires proving no handle from the previous epoch survives. That
// proof is a contract decision, not a spike decision.

#include "test_support.hpp"

using namespace spike;
using namespace spike::test;

namespace {

// max_generation is lowered so the boundary is reachable in a test. The width of the
// counter in a real implementation is NOT decided here.
PoolConfig exhausting_pool(GenerationValue max_generation, std::size_t slots = 1) {
    PoolConfig config;
    config.slot_count = slots;
    config.slot_bytes = 16;
    config.max_generation = max_generation;
    config.circuit_breaker_capacity_loss = slots + 1;  // keep the circuit out of the way
    config.exhaustion_policy = GenerationExhaustionPolicy::RetireSlot;
    return config;
}

SPIKE_TEST(slot_retires_instead_of_wrapping) {
    BufferPool pool(exhausting_pool(3));
    CHECK_EQ(pool.generation_of(0), 1u);

    const BufferHandle g1 = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(g1), ReclaimStatus::Ok);   // -> generation 2
    const BufferHandle g2 = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(g2), ReclaimStatus::Ok);   // -> generation 3
    CHECK_EQ(pool.generation_of(0), 3u);

    const BufferHandle g3 = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(g3), ReclaimStatus::GenerationExhausted);

    CHECK_EQ(pool.state_of(0), SlotState::Retired);
    CHECK_EQ(pool.generation_of(0), 3u);  // did NOT wrap back to 1
}

SPIKE_TEST(retired_slot_is_never_handed_out_again) {
    BufferPool pool(exhausting_pool(1));
    const BufferHandle first = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(first), ReclaimStatus::GenerationExhausted);
    CHECK_EQ(pool.state_of(0), SlotState::Retired);

    for (int attempt = 0; attempt < 4; ++attempt) {
        AcquireResult acquired = pool.acquire_for_write();
        CHECK(acquired.status != AcquireStatus::Ok);
        CHECK(!acquired.lease.valid());
    }
}

// The decisive anti-ABA assertion: the very first handle must not become valid again.
SPIKE_TEST(first_epoch_handle_never_matches_a_retired_slot) {
    BufferPool pool(exhausting_pool(2));
    const BufferHandle epoch_one = produce_frame(pool);
    CHECK_EQ(epoch_one.generation, 1u);

    CHECK_EQ(pool.recycle_published(epoch_one), ReclaimStatus::Ok);
    const BufferHandle epoch_two = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(epoch_two), ReclaimStatus::GenerationExhausted);

    MapResult mapped = pool.map(epoch_one);
    CHECK(mapped.status != MapStatus::Ok);
    CHECK_EQ(mapped.status, MapStatus::StaleReference);
    CHECK(!mapped.lease.valid());
}

SPIKE_TEST(retired_slot_rejects_its_own_last_handle) {
    BufferPool pool(exhausting_pool(1));
    const BufferHandle last = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(last), ReclaimStatus::GenerationExhausted);

    // Same generation, but the slot is gone: the reason must say retired, not stale.
    MapResult mapped = pool.map(last);
    CHECK_EQ(mapped.status, MapStatus::SlotRetired);
}

SPIKE_TEST(retirement_is_charged_to_capacity) {
    BufferPool pool(exhausting_pool(1, 2));
    const BufferHandle handle = produce_frame_in_slot(pool, 0);
    CHECK_EQ(pool.recycle_published(handle), ReclaimStatus::GenerationExhausted);

    const PoolMetrics metrics = pool.metrics();
    CHECK_EQ(metrics.retired_slots, 1u);
    CHECK_EQ(metrics.capacity_lost, 1u);
    CHECK_EQ(metrics.total_slots, 2u);
    CHECK(metrics.capacity_loss_ratio == 0.5);
}

// Exhaustion during a confirmed-death reclaim must retire too, not wrap.
SPIKE_TEST(confirmed_reclaim_at_the_boundary_also_retires) {
    PoolConfig config = exhausting_pool(1);
    config.suspicion_limit_before_quarantine = 8;
    BufferPool pool(config);

    const BufferHandle handle = produce_frame(pool);
    (void)pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index));
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);

    CHECK_EQ(pool.confirm_holder_status(handle, pool.writer_token_of(handle.index), HolderStatus{true, true}),
             ReclaimStatus::GenerationExhausted);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Retired);
    CHECK_EQ(pool.generation_of(handle.index), 1u);
}

SPIKE_TEST(retirement_does_not_count_as_a_generation_advance) {
    BufferPool pool(exhausting_pool(1));
    const BufferHandle handle = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(handle), ReclaimStatus::GenerationExhausted);
    CHECK_EQ(pool.metrics().generation_advances, 0u);
}

}  // namespace
