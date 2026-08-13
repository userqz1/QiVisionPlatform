// SPDX-License-Identifier: CC0-1.0
// Claim 3: an unresponsive holder moves a slot to suspect/quarantine and NEVER by
// itself permits reuse.
// Claim 5 (part 1): repeated unconfirmed faults form a bounded quarantine.
//
// No duration appears in this file. "Unresponsive" is an input the caller supplies;
// deciding when to supply it is a policy question the spike does not answer.

#include "test_support.hpp"

using namespace spike;
using namespace spike::test;

namespace {

PoolConfig config_with(std::size_t slots, std::uint32_t suspicion_limit) {
    PoolConfig config;
    config.slot_count = slots;
    config.slot_bytes = 32;
    config.suspicion_limit_before_quarantine = suspicion_limit;
    config.circuit_breaker_capacity_loss = slots;  // out of the way for these tests
    return config;
}

SPIKE_TEST(unresponsive_report_never_reports_ok) {
    BufferPool pool(config_with(2, 4));
    const BufferHandle handle = produce_frame(pool);

    for (int i = 0; i < 3; ++i) {
        const ReclaimStatus status = pool.report_holder_unresponsive(handle.index);
        CHECK(status != ReclaimStatus::Ok);
        CHECK_EQ(status, ReclaimStatus::NotConfirmedDead);
    }
}

SPIKE_TEST(unresponsive_moves_published_slot_to_suspect) {
    BufferPool pool(config_with(2, 4));
    const BufferHandle handle = produce_frame(pool);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Published);

    (void)pool.report_holder_unresponsive(handle.index);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

// The core of claim 3: suspicion must not silently return the slot to the free list.
SPIKE_TEST(suspect_slot_is_never_handed_out_again) {
    BufferPool pool(config_with(1, 4));
    const BufferHandle handle = produce_frame(pool);
    (void)pool.report_holder_unresponsive(handle.index);

    AcquireResult acquired = pool.acquire_for_write();
    CHECK_EQ(acquired.status, AcquireStatus::NoFreeSlot);
    CHECK(!acquired.lease.valid());
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

// Suspicion is about the holder, not the bytes. A reader that already has the handle
// keeps reading its own frame; downgrading it would be the mirror-image defect.
SPIKE_TEST(suspect_slot_remains_readable_at_its_own_generation) {
    BufferPool pool(config_with(1, 4));
    const BufferHandle handle = produce_frame(pool);
    (void)pool.report_holder_unresponsive(handle.index);

    MapResult mapped = pool.map(handle);
    CHECK_EQ(mapped.status, MapStatus::Ok);
    CHECK(matches_canary(mapped.lease.bytes(), handle.index, handle.generation));
}

SPIKE_TEST(repeated_suspicion_escalates_to_quarantine) {
    BufferPool pool(config_with(2, 2));
    const BufferHandle handle = produce_frame(pool);

    (void)pool.report_holder_unresponsive(handle.index);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);

    (void)pool.report_holder_unresponsive(handle.index);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Quarantined);
    CHECK_EQ(pool.metrics().quarantine_events, 1u);
}

SPIKE_TEST(quarantined_slot_is_not_reusable_and_not_mappable) {
    BufferPool pool(config_with(1, 1));
    const BufferHandle handle = produce_frame(pool);
    (void)pool.report_holder_unresponsive(handle.index);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Quarantined);

    AcquireResult acquired = pool.acquire_for_write();
    CHECK(acquired.status != AcquireStatus::Ok);

    MapResult mapped = pool.map(handle);
    CHECK_EQ(mapped.status, MapStatus::SlotQuarantined);
    CHECK(!mapped.lease.valid());

    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

// Quarantine is bounded by the pool: it cannot exceed the slots that exist, and the
// pool never invents new ones to compensate.
SPIKE_TEST(quarantine_is_bounded_by_the_pool) {
    PoolConfig config = config_with(4, 1);
    BufferPool pool(config);

    std::vector<BufferHandle> handles;
    for (std::size_t i = 0; i < config.slot_count; ++i) {
        handles.push_back(produce_frame(pool));
    }
    for (const BufferHandle& handle : handles) {
        (void)pool.report_holder_unresponsive(handle.index);
    }

    const PoolMetrics metrics = pool.metrics();
    CHECK_EQ(metrics.total_slots, config.slot_count);
    CHECK_EQ(metrics.quarantined_slots, config.slot_count);
    CHECK_EQ(metrics.capacity_lost, config.slot_count);
    CHECK(metrics.capacity_loss_ratio == 1.0);
}

SPIKE_TEST(unresolved_suspicion_is_counted) {
    BufferPool pool(config_with(2, 8));
    const BufferHandle handle = produce_frame(pool);

    for (int i = 0; i < 5; ++i) {
        (void)pool.report_holder_unresponsive(handle.index);
    }
    CHECK_EQ(pool.metrics().reclaim_denied_unconfirmed, 5u);
    CHECK_EQ(pool.metrics().generation_advances, 0u);
}

}  // namespace
