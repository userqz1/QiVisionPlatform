// SPDX-License-Identifier: CC0-1.0
// Claim 4: reclamation requires process_dead AND mapping_closed. Either fact alone is
// refused. Both together allow a safe recycle and advance the generation.

#include "test_support.hpp"

using namespace spike;
using namespace spike::test;

namespace {

PoolConfig single_slot() {
    PoolConfig config;
    config.slot_count = 1;
    config.slot_bytes = 48;
    config.suspicion_limit_before_quarantine = 8;  // stay in Suspect for these tests
    config.circuit_breaker_capacity_loss = 8;
    return config;
}

BufferHandle make_suspect(BufferPool& pool) {
    const BufferHandle handle = produce_frame(pool);
    (void)pool.report_holder_unresponsive(handle.index);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);
    return handle;
}

// A dead process whose mapping is still open can still have the region faulted in.
SPIKE_TEST(process_dead_alone_is_refused) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);

    CHECK_EQ(pool.confirm_holder_status(handle.index, HolderStatus{true, false}),
             ReclaimStatus::NotConfirmedDead);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

// A closed mapping with a live process can be reopened.
SPIKE_TEST(mapping_closed_alone_is_refused) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);

    CHECK_EQ(pool.confirm_holder_status(handle.index, HolderStatus{false, true}),
             ReclaimStatus::NotConfirmedDead);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

SPIKE_TEST(neither_fact_is_refused) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);

    CHECK_EQ(pool.confirm_holder_status(handle.index, HolderStatus{false, false}),
             ReclaimStatus::NotConfirmedDead);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

SPIKE_TEST(both_facts_confirmed_reclaims_and_advances_generation) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);

    CHECK_EQ(pool.confirm_holder_status(handle.index, HolderStatus{true, true}),
             ReclaimStatus::Ok);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Empty);
    CHECK(pool.generation_of(handle.index) > handle.generation);
    CHECK_EQ(pool.metrics().generation_advances, 1u);
}

SPIKE_TEST(handle_is_stale_after_confirmed_reclaim) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);
    CHECK_EQ(pool.confirm_holder_status(handle.index, HolderStatus{true, true}),
             ReclaimStatus::Ok);

    const BufferHandle next = produce_frame(pool);
    CHECK_EQ(next.index, handle.index);

    MapResult stale = pool.map(handle);
    CHECK_EQ(stale.status, MapStatus::StaleReference);

    MapResult fresh = pool.map(next);
    CHECK_EQ(fresh.status, MapStatus::Ok);
    CHECK(matches_canary(fresh.lease.bytes(), next.index, next.generation));
}

// Quarantine is recoverable: it is a holding state pending evidence, not a grave.
SPIKE_TEST(quarantined_slot_returns_to_service_on_confirmation) {
    PoolConfig config = single_slot();
    config.suspicion_limit_before_quarantine = 1;
    BufferPool pool(config);

    const BufferHandle handle = produce_frame(pool);
    (void)pool.report_holder_unresponsive(handle.index);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Quarantined);
    CHECK_EQ(pool.metrics().capacity_lost, 1u);

    CHECK_EQ(pool.confirm_holder_status(handle.index, HolderStatus{true, true}),
             ReclaimStatus::Ok);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Empty);
    CHECK_EQ(pool.metrics().capacity_lost, 0u);

    AcquireResult acquired = pool.acquire_for_write();
    CHECK_EQ(acquired.status, AcquireStatus::Ok);
}

SPIKE_TEST(confirmation_on_a_healthy_slot_is_rejected) {
    BufferPool pool(single_slot());
    const BufferHandle handle = produce_frame(pool);

    // The slot was never suspect; confirming death of nobody must not recycle it.
    CHECK_EQ(pool.confirm_holder_status(handle.index, HolderStatus{true, true}),
             ReclaimStatus::NotReclaimable);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Published);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

SPIKE_TEST(confirmation_clears_the_suspicion_counter) {
    PoolConfig config = single_slot();
    config.suspicion_limit_before_quarantine = 3;
    BufferPool pool(config);

    const BufferHandle first = produce_frame(pool);
    (void)pool.report_holder_unresponsive(first.index);
    (void)pool.report_holder_unresponsive(first.index);
    CHECK_EQ(pool.state_of(first.index), SlotState::Suspect);
    CHECK_EQ(pool.confirm_holder_status(first.index, HolderStatus{true, true}),
             ReclaimStatus::Ok);

    // A fresh tenant starts from zero suspicions, not from the previous holder's.
    const BufferHandle second = produce_frame(pool);
    (void)pool.report_holder_unresponsive(second.index);
    CHECK_EQ(pool.state_of(second.index), SlotState::Suspect);
}

SPIKE_TEST(out_of_range_confirmation_is_rejected) {
    BufferPool pool(single_slot());
    CHECK_EQ(pool.confirm_holder_status(42, HolderStatus{true, true}),
             ReclaimStatus::IndexOutOfRange);
    CHECK_EQ(pool.report_holder_unresponsive(42), ReclaimStatus::IndexOutOfRange);
}

}  // namespace
