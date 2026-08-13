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

// Recording a fault is expected to succeed as a RECORD. What must never happen is that
// recording it reclaims anything, so the assertion is on the generation, not the status.
SPIKE_TEST(unresponsive_report_records_but_never_reclaims) {
    BufferPool pool(config_with(2, 4));
    const BufferHandle handle = produce_frame(pool);

    for (int i = 0; i < 3; ++i) {
        CHECK_EQ(pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index)), FaultReportStatus::Accepted);
        CHECK_EQ(pool.generation_of(handle.index), handle.generation);
    }
    CHECK_EQ(pool.metrics().generation_advances, 0u);
}

SPIKE_TEST(unresponsive_moves_published_slot_to_suspect) {
    BufferPool pool(config_with(2, 4));
    const BufferHandle handle = produce_frame(pool);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Published);

    (void)pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index));
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

// The core of claim 3: suspicion must not silently return the slot to the free list.
SPIKE_TEST(suspect_slot_is_never_handed_out_again) {
    BufferPool pool(config_with(1, 4));
    const BufferHandle handle = produce_frame(pool);
    (void)pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index));

    AcquireResult acquired = pool.acquire_for_write();
    CHECK_EQ(acquired.status, AcquireStatus::NoFreeSlot);
    CHECK(!acquired.lease.valid());
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

// RV finding 1. DM-4 isolates first and reclaims only after confirmation, so isolation
// must stop NEW capability. The spike previously granted new leases in Suspect and
// justified it as "suspicion is about the holder, not the bytes" — that reasoning does
// not survive the isolation requirement.
SPIKE_TEST(suspect_slot_refuses_new_map) {
    BufferPool pool(config_with(1, 4));
    const BufferHandle handle = produce_frame(pool);
    CHECK_EQ(pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index)), FaultReportStatus::Accepted);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);

    MapResult mapped = pool.map(handle);
    CHECK_EQ(mapped.status, MapStatus::SlotSuspect);
    CHECK(!mapped.lease.valid());
    CHECK(mapped.lease.bytes().empty());
    CHECK_EQ(pool.metrics().suspect_map_rejections, 1u);
}

// The other half of finding 1: isolation is not revocation. A lease taken BEFORE the
// slot became suspect keeps full read access for its whole life.
SPIKE_TEST(lease_taken_before_suspicion_survives_isolation) {
    BufferPool pool(config_with(1, 4));
    const BufferHandle handle = produce_frame(pool);

    MapResult early = pool.map(handle);
    CHECK_EQ(early.status, MapStatus::Ok);
    CHECK(matches_canary(early.lease.bytes(), handle.index, handle.generation));

    CHECK_EQ(pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index)), FaultReportStatus::Accepted);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);

    // Still readable, still the right frame, still counted as an active reader.
    CHECK(early.lease.valid());
    CHECK(matches_canary(early.lease.bytes(), handle.index, handle.generation));
    CHECK_EQ(pool.active_read_leases(handle.index), 1u);

    // And it still blocks reclamation, so isolation did not quietly free the slot.
    CHECK_EQ(pool.confirm_holder_status(handle, pool.writer_token_of(handle.index), HolderStatus{true, true}),
             ReclaimStatus::ActiveLeases);

    // A NEW map is refused for the whole time the old lease is alive.
    CHECK_EQ(pool.map(handle).status, MapStatus::SlotSuspect);
}

// Escalating suspect -> quarantined must not resurrect the ability to map either.
SPIKE_TEST(escalation_to_quarantine_keeps_refusing_new_map) {
    BufferPool pool(config_with(1, 2));
    const BufferHandle handle = produce_frame(pool);

    CHECK_EQ(pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index)), FaultReportStatus::Accepted);
    CHECK_EQ(pool.map(handle).status, MapStatus::SlotSuspect);

    CHECK_EQ(pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index)), FaultReportStatus::Accepted);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Quarantined);
    CHECK_EQ(pool.map(handle).status, MapStatus::SlotQuarantined);
}

SPIKE_TEST(repeated_suspicion_escalates_to_quarantine) {
    BufferPool pool(config_with(2, 2));
    const BufferHandle handle = produce_frame(pool);

    (void)pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index));
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);

    (void)pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index));
    CHECK_EQ(pool.state_of(handle.index), SlotState::Quarantined);
    CHECK_EQ(pool.metrics().quarantine_events, 1u);
}

SPIKE_TEST(quarantined_slot_is_not_reusable_and_not_mappable) {
    BufferPool pool(config_with(1, 1));
    const BufferHandle handle = produce_frame(pool);
    (void)pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index));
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
        (void)pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index));
    }

    const PoolMetrics metrics = pool.metrics();
    CHECK_EQ(metrics.total_slots, config.slot_count);
    CHECK_EQ(metrics.quarantined_slots, config.slot_count);
    CHECK_EQ(metrics.capacity_lost, config.slot_count);
    CHECK(metrics.capacity_loss_ratio == 1.0);
}

// Round-3 point 5 (round-2 P2): quarantine_events counts the transition into
// quarantine, not every report that arrives while already quarantined.
SPIKE_TEST(repeated_reports_on_quarantined_slot_do_not_inflate_metrics) {
    BufferPool pool(config_with(1, 1));
    const BufferHandle handle = produce_frame(pool);
    const WriterToken token = pool.writer_token_of(handle.index);

    (void)pool.report_holder_unresponsive(handle, token);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Quarantined);
    CHECK_EQ(pool.metrics().quarantine_events, 1u);

    for (int i = 0; i < 4; ++i) {
        CHECK_EQ(pool.report_holder_unresponsive(handle, token),
                 FaultReportStatus::Accepted);
        CHECK_EQ(pool.state_of(handle.index), SlotState::Quarantined);
    }
    CHECK_EQ(pool.metrics().quarantine_events, 1u);  // still one transition
    CHECK_EQ(pool.metrics().capacity_lost, 1u);
}

SPIKE_TEST(unresolved_suspicion_is_counted) {
    BufferPool pool(config_with(2, 8));
    const BufferHandle handle = produce_frame(pool);

    for (int i = 0; i < 5; ++i) {
        (void)pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index));
    }
    CHECK_EQ(pool.metrics().reclaim_denied_unconfirmed, 5u);
    CHECK_EQ(pool.metrics().generation_advances, 0u);
}

}  // namespace
