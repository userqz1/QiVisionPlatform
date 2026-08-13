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
    (void)pool.report_holder_unresponsive(handle);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);
    return handle;
}

// A dead process whose mapping is still open can still have the region faulted in.
SPIKE_TEST(process_dead_alone_is_refused) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);

    CHECK_EQ(pool.confirm_holder_status(handle, HolderStatus{true, false}),
             ReclaimStatus::NotConfirmedDead);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

// A closed mapping with a live process can be reopened.
SPIKE_TEST(mapping_closed_alone_is_refused) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);

    CHECK_EQ(pool.confirm_holder_status(handle, HolderStatus{false, true}),
             ReclaimStatus::NotConfirmedDead);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

SPIKE_TEST(neither_fact_is_refused) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);

    CHECK_EQ(pool.confirm_holder_status(handle, HolderStatus{false, false}),
             ReclaimStatus::NotConfirmedDead);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

SPIKE_TEST(both_facts_confirmed_reclaims_and_advances_generation) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);

    CHECK_EQ(pool.confirm_holder_status(handle, HolderStatus{true, true}),
             ReclaimStatus::Ok);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Empty);
    CHECK(pool.generation_of(handle.index) > handle.generation);
    CHECK_EQ(pool.metrics().generation_advances, 1u);
}

SPIKE_TEST(handle_is_stale_after_confirmed_reclaim) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);
    CHECK_EQ(pool.confirm_holder_status(handle, HolderStatus{true, true}),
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
    (void)pool.report_holder_unresponsive(handle);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Quarantined);
    CHECK_EQ(pool.metrics().capacity_lost, 1u);

    CHECK_EQ(pool.confirm_holder_status(handle, HolderStatus{true, true}),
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
    CHECK_EQ(pool.confirm_holder_status(handle, HolderStatus{true, true}),
             ReclaimStatus::NotReclaimable);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Published);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

SPIKE_TEST(confirmation_clears_the_suspicion_counter) {
    PoolConfig config = single_slot();
    config.suspicion_limit_before_quarantine = 3;
    BufferPool pool(config);

    const BufferHandle first = produce_frame(pool);
    (void)pool.report_holder_unresponsive(first);
    (void)pool.report_holder_unresponsive(first);
    CHECK_EQ(pool.state_of(first.index), SlotState::Suspect);
    CHECK_EQ(pool.confirm_holder_status(first, HolderStatus{true, true}),
             ReclaimStatus::Ok);

    // A fresh tenant starts from zero suspicions, not from the previous holder's.
    const BufferHandle second = produce_frame(pool);
    (void)pool.report_holder_unresponsive(second);
    CHECK_EQ(pool.state_of(second.index), SlotState::Suspect);
}

SPIKE_TEST(out_of_range_confirmation_is_rejected) {
    BufferPool pool(single_slot());
    const BufferHandle nowhere{42, 1};
    CHECK_EQ(pool.confirm_holder_status(nowhere, HolderStatus{true, true}),
             ReclaimStatus::IndexOutOfRange);
    CHECK_EQ(pool.report_holder_unresponsive(nowhere), FaultReportStatus::IndexOutOfRange);
    CHECK_EQ(pool.recycle_published(nowhere), ReclaimStatus::IndexOutOfRange);
}

// RV finding 2. A liveness event that arrives after its tenant is gone must not touch
// the new tenant. Before the fix these signals keyed on SlotIndex alone, so a late
// event could suspect, quarantine or recycle whoever holds the slot now.
SPIKE_TEST(late_fault_report_does_not_touch_the_new_tenant) {
    BufferPool pool(single_slot());
    const BufferHandle departed = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(departed), ReclaimStatus::Ok);

    const BufferHandle current = produce_frame(pool);
    CHECK_EQ(current.index, departed.index);
    CHECK(current.generation != departed.generation);

    CHECK_EQ(pool.report_holder_unresponsive(departed), FaultReportStatus::StaleGeneration);
    CHECK_EQ(pool.state_of(current.index), SlotState::Published);
    CHECK_EQ(pool.map(current).status, MapStatus::Ok);
    CHECK_EQ(pool.metrics().stale_fault_reports_ignored, 1u);
}

SPIKE_TEST(late_confirmation_does_not_reclaim_the_new_tenant) {
    BufferPool pool(single_slot());
    const BufferHandle departed = produce_frame(pool);
    (void)pool.report_holder_unresponsive(departed);
    CHECK_EQ(pool.confirm_holder_status(departed, HolderStatus{true, true}),
             ReclaimStatus::Ok);

    const BufferHandle current = produce_frame(pool);
    const GenerationValue before = pool.generation_of(current.index);

    // The same confirmation replayed must not recycle the new tenant.
    CHECK_EQ(pool.confirm_holder_status(departed, HolderStatus{true, true}),
             ReclaimStatus::StaleGeneration);
    CHECK_EQ(pool.generation_of(current.index), before);
    CHECK_EQ(pool.state_of(current.index), SlotState::Published);
}

SPIKE_TEST(late_recycle_request_does_not_retire_the_new_tenant) {
    BufferPool pool(single_slot());
    const BufferHandle departed = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(departed), ReclaimStatus::Ok);
    const BufferHandle current = produce_frame(pool);

    CHECK_EQ(pool.recycle_published(departed), ReclaimStatus::StaleGeneration);
    CHECK_EQ(pool.state_of(current.index), SlotState::Published);
    CHECK_EQ(pool.map(current).status, MapStatus::Ok);
}

// An empty slot has no tenant, so there is nobody to be unresponsive about. Before the
// fix this incremented the suspicion counter and could quarantine an idle slot.
SPIKE_TEST(fault_report_on_an_empty_slot_is_refused) {
    BufferPool pool(single_slot());
    const GenerationValue generation = pool.generation_of(0);
    CHECK_EQ(pool.state_of(0), SlotState::Empty);

    const BufferHandle idle{0, generation};
    for (int i = 0; i < 5; ++i) {
        CHECK_EQ(pool.report_holder_unresponsive(idle),
                 FaultReportStatus::NotApplicableState);
    }
    CHECK_EQ(pool.state_of(0), SlotState::Empty);
    CHECK_EQ(pool.metrics().quarantine_events, 0u);
    CHECK_EQ(pool.metrics().capacity_lost, 0u);

    // The slot is still healthy and usable.
    CHECK_EQ(pool.acquire_for_write().status, AcquireStatus::Ok);
}

// A producer that dies mid-write is a holder too. Isolating the slot must stop that
// writer from ever publishing - otherwise a half-written frame from a dead process
// becomes visible to consumers. (RV finding 3, reachable path)
SPIKE_TEST(producer_isolated_mid_write_cannot_publish) {
    BufferPool pool(single_slot());
    AcquireResult acquired = pool.acquire_for_write();
    CHECK_EQ(acquired.status, AcquireStatus::Ok);
    CHECK_EQ(pool.state_of(0), SlotState::Filling);

    const BufferHandle handle = acquired.lease.handle();
    stamp(acquired.lease.bytes(), handle.index, handle.generation);

    CHECK_EQ(pool.report_holder_unresponsive(handle), FaultReportStatus::Accepted);
    CHECK_EQ(pool.state_of(0), SlotState::Suspect);

    const PublishResult published = acquired.lease.publish();
    CHECK_EQ(published.status, PublishStatus::SlotNotFilling);
    CHECK_EQ(published.handle, BufferHandle{});
    CHECK_EQ(pool.metrics().publish_rejections, 1u);

    // The frame never became visible, and the slot stays isolated rather than free.
    CHECK_EQ(pool.state_of(0), SlotState::Suspect);
    CHECK_EQ(pool.map(handle).status, MapStatus::SlotSuspect);
    CHECK_EQ(pool.generation_of(0), handle.generation);
}

SPIKE_TEST(producer_isolated_into_quarantine_cannot_publish) {
    PoolConfig config = single_slot();
    config.suspicion_limit_before_quarantine = 1;
    BufferPool pool(config);

    AcquireResult acquired = pool.acquire_for_write();
    CHECK_EQ(acquired.status, AcquireStatus::Ok);
    const BufferHandle handle = acquired.lease.handle();

    CHECK_EQ(pool.report_holder_unresponsive(handle), FaultReportStatus::Accepted);
    CHECK_EQ(pool.state_of(0), SlotState::Quarantined);

    CHECK_EQ(acquired.lease.publish().status, PublishStatus::SlotNotFilling);
    CHECK_EQ(pool.map(handle).status, MapStatus::SlotQuarantined);
}

// PublishStatus::GenerationChanged is unreachable through this API, and this test pins
// the reason: a slot is never reclaimed while a write lease is alive, so the generation
// cannot move under a live writer. Asserting the cause is worth more than a test that
// pretends to reach the effect.
SPIKE_TEST(a_slot_with_a_live_write_lease_is_never_reclaimed) {
    PoolConfig config = single_slot();
    config.suspicion_limit_before_quarantine = 1;
    BufferPool pool(config);

    AcquireResult acquired = pool.acquire_for_write();
    CHECK_EQ(acquired.status, AcquireStatus::Ok);
    const BufferHandle handle = acquired.lease.handle();

    // Isolate the producer, then confirm its death with both facts. Even so, the local
    // write lease still hands out the region, so reclamation must be refused.
    CHECK_EQ(pool.report_holder_unresponsive(handle), FaultReportStatus::Accepted);
    CHECK_EQ(pool.confirm_holder_status(handle, HolderStatus{true, true}),
             ReclaimStatus::ActiveLeases);
    CHECK_EQ(pool.generation_of(0), handle.generation);

    // Only after the writer gives the slot up can confirmation reclaim it.
    CHECK_EQ(acquired.lease.publish().status, PublishStatus::SlotNotFilling);
    CHECK_EQ(pool.confirm_holder_status(handle, HolderStatus{true, true}),
             ReclaimStatus::Ok);
    CHECK(pool.generation_of(0) > handle.generation);
}

// Two successive writers within ONE generation are distinguishable only by the writer
// token: abandoning a lease returns the slot without advancing the generation, so the
// generation alone cannot tell them apart.
//
// This asserts the mechanism, not a rejection. WriterSuperseded is not reachable through
// the public API - a live WriteLease exists only while the slot is Filling, and
// acquire_for_write only takes Empty slots, so two live leases for one tenancy cannot
// coexist. The guard is kept because a cross-process implementation would reconstruct a
// lease from a serialized form, where the token stops being redundant. See the note on
// PublishStatus in the header.
SPIKE_TEST(successive_writers_in_one_generation_get_distinct_tokens) {
    BufferPool pool(single_slot());

    AcquireResult first = pool.acquire_for_write();
    CHECK_EQ(first.status, AcquireStatus::Ok);
    const BufferHandle handle = first.lease.handle();
    const WriterToken first_token = first.lease.token();
    CHECK(first_token != 0);

    first.lease.abandon();
    CHECK_EQ(pool.state_of(0), SlotState::Empty);
    CHECK_EQ(pool.generation_of(0), handle.generation);  // abandoning burns no generation

    AcquireResult second = pool.acquire_for_write();
    CHECK_EQ(second.status, AcquireStatus::Ok);
    CHECK_EQ(second.lease.handle().generation, handle.generation);
    CHECK(second.lease.token() != first_token);

    CHECK_EQ(second.lease.publish().status, PublishStatus::Ok);
}

// An already-consumed lease must not republish. This is the reachable half of the
// "publish twice" hazard.
SPIKE_TEST(publishing_a_spent_lease_reports_no_lease) {
    BufferPool pool(single_slot());
    AcquireResult acquired = pool.acquire_for_write();
    CHECK_EQ(acquired.status, AcquireStatus::Ok);

    CHECK_EQ(acquired.lease.publish().status, PublishStatus::Ok);
    CHECK_EQ(acquired.lease.publish().status, PublishStatus::NoLease);
    CHECK_EQ(acquired.lease.publish().status, PublishStatus::NoLease);
}

}  // namespace
