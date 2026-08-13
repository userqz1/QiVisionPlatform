// SPDX-License-Identifier: CC0-1.0
// Claim 5: repeated unconfirmed faults produce a bounded quarantine, a visible capacity
// loss metric and a circuit-breaker result — and the loss is NEVER masked by borrowing
// capacity from the Production Pool.

#include "test_support.hpp"

#include <vector>

using namespace spike;
using namespace spike::test;

namespace {

PoolConfig pool_of(std::size_t slots, std::size_t circuit_threshold) {
    PoolConfig config;
    config.slot_count = slots;
    config.slot_bytes = 32;
    config.suspicion_limit_before_quarantine = 1;  // quarantine on first unresolved fault
    config.circuit_breaker_capacity_loss = circuit_threshold;
    return config;
}

// Drive one slot into quarantine and return the handle that was lost with it.
BufferHandle quarantine_one_slot(BufferPool& pool) {
    const BufferHandle handle = produce_frame(pool);
    (void)pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index));
    CHECK_EQ(pool.state_of(handle.index), SlotState::Quarantined);
    return handle;
}

SPIKE_TEST(capacity_loss_is_visible_in_metrics) {
    BufferPool pool(pool_of(4, 3));
    CHECK_EQ(pool.metrics().capacity_lost, 0u);

    quarantine_one_slot(pool);
    const PoolMetrics after_one = pool.metrics();
    CHECK_EQ(after_one.quarantined_slots, 1u);
    CHECK_EQ(after_one.capacity_lost, 1u);
    CHECK(after_one.capacity_loss_ratio == 0.25);
    CHECK(!after_one.circuit_open);

    quarantine_one_slot(pool);
    const PoolMetrics after_two = pool.metrics();
    CHECK_EQ(after_two.capacity_lost, 2u);
    CHECK(after_two.capacity_loss_ratio == 0.5);
}

SPIKE_TEST(circuit_opens_at_the_configured_threshold) {
    BufferPool pool(pool_of(4, 2));

    quarantine_one_slot(pool);
    CHECK(!pool.metrics().circuit_open);

    quarantine_one_slot(pool);
    CHECK(pool.metrics().circuit_open);
}

// The anti-masking assertion: once the circuit is open the pool REFUSES, it does not
// quietly serve a replacement buffer from somewhere else.
SPIKE_TEST(open_circuit_refuses_instead_of_borrowing) {
    BufferPool pool(pool_of(4, 2));
    quarantine_one_slot(pool);
    quarantine_one_slot(pool);
    CHECK(pool.metrics().circuit_open);

    // Two healthy slots remain, but the pool must not serve them while degraded:
    // continuing to hand out buffers is what would hide the loss from the caller.
    AcquireResult acquired = pool.acquire_for_write();
    CHECK_EQ(acquired.status, AcquireStatus::CircuitOpen);
    CHECK(!acquired.lease.valid());
    CHECK_EQ(pool.metrics().acquire_denied_circuit_open, 1u);
}

// The pool's size is fixed for its whole life. Growth would be the other way to hide
// a loss, so it is asserted directly rather than assumed.
SPIKE_TEST(total_slot_count_never_grows) {
    const std::size_t declared = 4;
    BufferPool pool(pool_of(declared, 2));
    CHECK_EQ(pool.total_slots(), declared);

    // Whichever slot each round happens to get, degrading it must not cause the pool
    // to grow. A slot lost in an earlier round stays lost, so later rounds legitimately
    // find fewer slots available - that is the loss being reported rather than hidden.
    for (int round = 0; round < 3; ++round) {
        AcquireResult acquired = pool.acquire_for_write();
        if (acquired.status == AcquireStatus::Ok) {
            const PublishResult published = acquired.lease.publish();
            CHECK_EQ(published.status, PublishStatus::Ok);
            const WriterToken tenancy = pool.writer_token_of(published.handle.index);
            (void)pool.report_holder_unresponsive(published.handle, tenancy);
            (void)pool.confirm_holder_status(published.handle, tenancy,
                                             HolderStatus{true, false});
        }
        CHECK_EQ(pool.metrics().total_slots, declared);
        CHECK_EQ(pool.total_slots(), declared);
    }

    const PoolMetrics metrics = pool.metrics();
    const std::size_t accounted = metrics.empty_slots + metrics.filling_slots +
                                  metrics.published_slots + metrics.suspect_slots +
                                  metrics.quarantined_slots + metrics.retired_slots;
    CHECK_EQ(accounted, declared);
}

SPIKE_TEST(capacity_returns_and_circuit_closes_after_confirmation) {
    BufferPool pool(pool_of(4, 2));
    const BufferHandle first = quarantine_one_slot(pool);
    const BufferHandle second = quarantine_one_slot(pool);
    CHECK(pool.metrics().circuit_open);
    CHECK_EQ(pool.acquire_for_write().status, AcquireStatus::CircuitOpen);

    CHECK_EQ(pool.confirm_holder_status(first, pool.writer_token_of(first.index), HolderStatus{true, true}),
             ReclaimStatus::Ok);
    CHECK(!pool.metrics().circuit_open);
    CHECK_EQ(pool.metrics().capacity_lost, 1u);

    AcquireResult acquired = pool.acquire_for_write();
    CHECK_EQ(acquired.status, AcquireStatus::Ok);
    acquired.lease.abandon();

    CHECK_EQ(pool.confirm_holder_status(second, pool.writer_token_of(second.index), HolderStatus{true, true}),
             ReclaimStatus::Ok);
    CHECK_EQ(pool.metrics().capacity_lost, 0u);
}

// Exhausting the pool legitimately is a different outcome from degradation, and the
// two must not be confused in the metrics.
SPIKE_TEST(legitimate_exhaustion_is_distinct_from_circuit_open) {
    BufferPool pool(pool_of(2, 2));

    std::vector<WriteLease> held;
    for (int i = 0; i < 2; ++i) {
        AcquireResult acquired = pool.acquire_for_write();
        CHECK_EQ(acquired.status, AcquireStatus::Ok);
        held.push_back(std::move(acquired.lease));
    }

    AcquireResult exhausted = pool.acquire_for_write();
    CHECK_EQ(exhausted.status, AcquireStatus::NoFreeSlot);

    const PoolMetrics metrics = pool.metrics();
    CHECK_EQ(metrics.acquire_denied_no_free_slot, 1u);
    CHECK_EQ(metrics.acquire_denied_circuit_open, 0u);
    CHECK(!metrics.circuit_open);
    CHECK_EQ(metrics.capacity_lost, 0u);
}

SPIKE_TEST(metrics_account_for_every_slot_at_all_times) {
    BufferPool pool(pool_of(6, 6));
    std::vector<ReadLease> readers;

    const BufferHandle published = produce_frame(pool);
    MapResult mapped = pool.map(published);
    CHECK_EQ(mapped.status, MapStatus::Ok);
    readers.push_back(std::move(mapped.lease));

    AcquireResult filling = pool.acquire_for_write();
    CHECK_EQ(filling.status, AcquireStatus::Ok);

    const BufferHandle suspect = produce_frame(pool);
    (void)pool.report_holder_unresponsive(suspect, pool.writer_token_of(suspect.index));

    const PoolMetrics metrics = pool.metrics();
    const std::size_t accounted = metrics.empty_slots + metrics.filling_slots +
                                  metrics.published_slots + metrics.suspect_slots +
                                  metrics.quarantined_slots + metrics.retired_slots;
    CHECK_EQ(accounted, metrics.total_slots);
    CHECK_EQ(metrics.filling_slots, 1u);
}

}  // namespace
