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
    (void)pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index));
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);
    return handle;
}

// A dead process whose mapping is still open can still have the region faulted in.
SPIKE_TEST(process_dead_alone_is_refused) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);

    CHECK_EQ(pool.confirm_holder_status(handle, pool.writer_token_of(handle.index), HolderStatus{true, false}),
             ReclaimStatus::NotConfirmedDead);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

// A closed mapping with a live process can be reopened.
SPIKE_TEST(mapping_closed_alone_is_refused) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);

    CHECK_EQ(pool.confirm_holder_status(handle, pool.writer_token_of(handle.index), HolderStatus{false, true}),
             ReclaimStatus::NotConfirmedDead);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Suspect);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

SPIKE_TEST(neither_fact_is_refused) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);

    CHECK_EQ(pool.confirm_holder_status(handle, pool.writer_token_of(handle.index), HolderStatus{false, false}),
             ReclaimStatus::NotConfirmedDead);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

SPIKE_TEST(both_facts_confirmed_reclaims_and_advances_generation) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);

    CHECK_EQ(pool.confirm_holder_status(handle, pool.writer_token_of(handle.index), HolderStatus{true, true}),
             ReclaimStatus::Ok);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Empty);
    CHECK(pool.generation_of(handle.index) > handle.generation);
    CHECK_EQ(pool.metrics().generation_advances, 1u);
}

SPIKE_TEST(handle_is_stale_after_confirmed_reclaim) {
    BufferPool pool(single_slot());
    const BufferHandle handle = make_suspect(pool);
    CHECK_EQ(pool.confirm_holder_status(handle, pool.writer_token_of(handle.index), HolderStatus{true, true}),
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
    (void)pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index));
    CHECK_EQ(pool.state_of(handle.index), SlotState::Quarantined);
    CHECK_EQ(pool.metrics().capacity_lost, 1u);

    CHECK_EQ(pool.confirm_holder_status(handle, pool.writer_token_of(handle.index), HolderStatus{true, true}),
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
    CHECK_EQ(pool.confirm_holder_status(handle, pool.writer_token_of(handle.index), HolderStatus{true, true}),
             ReclaimStatus::NotReclaimable);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Published);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
}

SPIKE_TEST(confirmation_clears_the_suspicion_counter) {
    PoolConfig config = single_slot();
    config.suspicion_limit_before_quarantine = 3;
    BufferPool pool(config);

    const BufferHandle first = produce_frame(pool);
    (void)pool.report_holder_unresponsive(first, pool.writer_token_of(first.index));
    (void)pool.report_holder_unresponsive(first, pool.writer_token_of(first.index));
    CHECK_EQ(pool.state_of(first.index), SlotState::Suspect);
    CHECK_EQ(pool.confirm_holder_status(first, pool.writer_token_of(first.index), HolderStatus{true, true}),
             ReclaimStatus::Ok);

    // A fresh tenant starts from zero suspicions, not from the previous holder's.
    const BufferHandle second = produce_frame(pool);
    (void)pool.report_holder_unresponsive(second, pool.writer_token_of(second.index));
    CHECK_EQ(pool.state_of(second.index), SlotState::Suspect);
}

SPIKE_TEST(out_of_range_confirmation_is_rejected) {
    BufferPool pool(single_slot());
    const BufferHandle nowhere{42, 1};
    CHECK_EQ(pool.confirm_holder_status(nowhere, pool.writer_token_of(nowhere.index), HolderStatus{true, true}),
             ReclaimStatus::IndexOutOfRange);
    CHECK_EQ(pool.report_holder_unresponsive(nowhere, pool.writer_token_of(nowhere.index)), FaultReportStatus::IndexOutOfRange);
    CHECK_EQ(pool.recycle_published(nowhere), ReclaimStatus::IndexOutOfRange);
}

// RV finding 2. A liveness event that arrives after its tenant is gone must not touch
// the new tenant. Before the fix these signals keyed on SlotIndex alone, so a late
// event could suspect, quarantine or recycle whoever holds the slot now.
SPIKE_TEST(late_fault_report_does_not_touch_the_new_tenant) {
    BufferPool pool(single_slot());
    const BufferHandle departed = produce_frame(pool);
    // Capture the DEPARTED tenancy's own token before the tenancy ends: a late event
    // carries the identity its sender knew, not whatever the slot holds now.
    const WriterToken departed_token = pool.writer_token_of(departed.index);
    CHECK_EQ(pool.recycle_published(departed), ReclaimStatus::Ok);

    const BufferHandle current = produce_frame(pool);
    CHECK_EQ(current.index, departed.index);
    CHECK(current.generation != departed.generation);

    CHECK_EQ(pool.report_holder_unresponsive(departed, departed_token),
             FaultReportStatus::StaleGeneration);
    CHECK_EQ(pool.state_of(current.index), SlotState::Published);
    CHECK_EQ(pool.map(current).status, MapStatus::Ok);
    CHECK_EQ(pool.metrics().stale_fault_reports_ignored, 1u);
}

// Round-3 defence-in-depth: even with the CURRENT generation, a wrong writer token is
// rejected and pollutes nothing. This is the lock that would have caught the reviewer's
// probe even if the generations had collided.
SPIKE_TEST(same_generation_wrong_token_report_is_rejected) {
    BufferPool pool(single_slot());
    const BufferHandle current = produce_frame(pool);
    const WriterToken real_token = pool.writer_token_of(current.index);
    const WriterToken forged_token = real_token + 999;

    CHECK_EQ(pool.report_holder_unresponsive(current, forged_token),
             FaultReportStatus::StaleWriterToken);
    CHECK_EQ(pool.state_of(current.index), SlotState::Published);
    CHECK_EQ(pool.map(current).status, MapStatus::Ok);
    CHECK_EQ(pool.metrics().stale_writer_token_rejections, 1u);
    CHECK_EQ(pool.metrics().quarantine_events, 0u);

    // Confirmation is bound the same way.
    (void)pool.report_holder_unresponsive(current, real_token);  // now genuinely suspect
    CHECK_EQ(pool.confirm_holder_status(current, forged_token, HolderStatus{true, true}),
             ReclaimStatus::StaleWriterToken);
    CHECK_EQ(pool.generation_of(current.index), current.generation);
}

SPIKE_TEST(late_confirmation_does_not_reclaim_the_new_tenant) {
    BufferPool pool(single_slot());
    const BufferHandle departed = produce_frame(pool);
    const WriterToken departed_token = pool.writer_token_of(departed.index);
    (void)pool.report_holder_unresponsive(departed, departed_token);
    CHECK_EQ(pool.confirm_holder_status(departed, departed_token, HolderStatus{true, true}),
             ReclaimStatus::Ok);

    const BufferHandle current = produce_frame(pool);
    const GenerationValue before = pool.generation_of(current.index);

    // The same confirmation replayed must not recycle the new tenant.
    CHECK_EQ(pool.confirm_holder_status(departed, departed_token, HolderStatus{true, true}),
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
        CHECK_EQ(pool.report_holder_unresponsive(idle, pool.writer_token_of(idle.index)),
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

    CHECK_EQ(pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index)), FaultReportStatus::Accepted);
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

    CHECK_EQ(pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index)), FaultReportStatus::Accepted);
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
    CHECK_EQ(pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index)), FaultReportStatus::Accepted);
    CHECK_EQ(pool.confirm_holder_status(handle, pool.writer_token_of(handle.index), HolderStatus{true, true}),
             ReclaimStatus::ActiveLeases);
    CHECK_EQ(pool.generation_of(0), handle.generation);

    // Only after the writer gives the slot up can confirmation reclaim it.
    CHECK_EQ(acquired.lease.publish().status, PublishStatus::SlotNotFilling);
    CHECK_EQ(pool.confirm_holder_status(handle, pool.writer_token_of(handle.index), HolderStatus{true, true}),
             ReclaimStatus::Ok);
    CHECK(pool.generation_of(0) > handle.generation);
}

// Round-3: abandon ends the tenancy, so the next writer gets a NEW generation as well
// as a new token. Every identity dimension of the abandoned tenancy is stale — its
// handle, its token, its fault reports and its reclaim requests all miss.
SPIKE_TEST(abandon_gives_the_next_writer_a_new_generation_and_token) {
    BufferPool pool(single_slot());

    AcquireResult first = pool.acquire_for_write();
    CHECK_EQ(first.status, AcquireStatus::Ok);
    const BufferHandle old_handle = first.lease.handle();
    const WriterToken old_token = first.lease.token();
    CHECK(old_token != 0);

    first.lease.abandon();
    CHECK_EQ(pool.state_of(0), SlotState::Empty);
    CHECK(pool.generation_of(0) > old_handle.generation);  // tenancy ended, epoch burned

    AcquireResult second = pool.acquire_for_write();
    CHECK_EQ(second.status, AcquireStatus::Ok);
    CHECK(second.lease.handle().generation > old_handle.generation);
    CHECK(second.lease.token() != old_token);

    // The abandoned tenancy's fault report and reclaim request both miss the successor.
    CHECK_EQ(pool.report_holder_unresponsive(old_handle, old_token),
             FaultReportStatus::StaleGeneration);
    CHECK_EQ(pool.recycle_published(old_handle), ReclaimStatus::StaleGeneration);
    CHECK_EQ(pool.state_of(0), SlotState::Filling);  // successor untouched

    CHECK_EQ(second.lease.publish().status, PublishStatus::Ok);
}

// Round-3 required test: after abandon the old writer cannot publish. In-process the
// consumed lease reports NoLease before the pool is even consulted; the pool-side
// GenerationChanged guard covers a serialized cross-process replay.
SPIKE_TEST(abandoned_writer_cannot_publish) {
    BufferPool pool(single_slot());
    AcquireResult acquired = pool.acquire_for_write();
    CHECK_EQ(acquired.status, AcquireStatus::Ok);

    acquired.lease.abandon();
    const PublishResult replay = acquired.lease.publish();
    CHECK_EQ(replay.status, PublishStatus::NoLease);
    CHECK_EQ(replay.handle, BufferHandle{});
    CHECK_EQ(pool.state_of(0), SlotState::Empty);  // nothing became visible
}

// Round-3 required test: repeated acquire->abandon burns generations OBSERVABLY, never
// wraps silently, and ends in a retired slot charged to capacity — the fault surfaces
// instead of being hidden.
SPIKE_TEST(repeated_abandon_exhausts_observably_without_wraparound) {
    PoolConfig config = single_slot();
    config.max_generation = 4;
    config.circuit_breaker_capacity_loss = 2;
    BufferPool pool(config);

    GenerationValue last_seen = 0;
    std::vector<BufferHandle> burned;
    for (;;) {
        AcquireResult acquired = pool.acquire_for_write();
        if (acquired.status != AcquireStatus::Ok) {
            break;  // slot retired (or circuit open): the pool refuses, it does not wrap
        }
        const BufferHandle handle = acquired.lease.handle();
        CHECK(handle.generation > last_seen);  // strictly increasing, never back to 1
        last_seen = handle.generation;
        burned.push_back(handle);
        acquired.lease.abandon();
    }

    // Exhaustion is observable, not silent: the slot retired at the boundary and the
    // loss is charged to capacity.
    CHECK_EQ(pool.state_of(0), SlotState::Retired);
    CHECK_EQ(pool.generation_of(0), config.max_generation);  // did NOT wrap
    const PoolMetrics metrics = pool.metrics();
    CHECK_EQ(metrics.retired_slots, 1u);
    CHECK_EQ(metrics.capacity_lost, 1u);

    // No burned handle ever becomes valid again.
    for (const BufferHandle& old : burned) {
        MapResult mapped = pool.map(old);
        CHECK(mapped.status == MapStatus::StaleReference ||
              mapped.status == MapStatus::SlotRetired);
        CHECK(!mapped.lease.valid());
    }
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
