// SPDX-License-Identifier: CC0-1.0
// Claim 2: while any ReadLease or write lease is active the slot must not be reclaimed
// or reused — not by the normal path, and not by a confirmed-death reclaim either.

#include "test_support.hpp"

#include <vector>

using namespace spike;
using namespace spike::test;

namespace {

PoolConfig single_slot() {
    PoolConfig config;
    config.slot_count = 1;
    config.slot_bytes = 64;
    return config;
}

SPIKE_TEST(recycle_denied_while_a_reader_holds_the_slot) {
    BufferPool pool(single_slot());
    const BufferHandle handle = produce_frame(pool);

    MapResult reader = pool.map(handle);
    CHECK_EQ(reader.status, MapStatus::Ok);
    CHECK_EQ(pool.active_read_leases(handle.index), 1u);

    CHECK_EQ(pool.recycle_published(handle), ReclaimStatus::ActiveLeases);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);
    CHECK_EQ(pool.state_of(handle.index), SlotState::Published);
}

SPIKE_TEST(recycle_allowed_once_the_last_reader_releases) {
    BufferPool pool(single_slot());
    const BufferHandle handle = produce_frame(pool);

    {
        MapResult reader = pool.map(handle);
        CHECK_EQ(reader.status, MapStatus::Ok);
        CHECK_EQ(pool.recycle_published(handle), ReclaimStatus::ActiveLeases);
    }  // lease released here

    CHECK_EQ(pool.active_read_leases(handle.index), 0u);
    CHECK_EQ(pool.recycle_published(handle), ReclaimStatus::Ok);
}

SPIKE_TEST(every_reader_must_release_before_reuse) {
    BufferPool pool(single_slot());
    const BufferHandle handle = produce_frame(pool);

    std::vector<ReadLease> readers;
    for (int i = 0; i < 5; ++i) {
        MapResult mapped = pool.map(handle);
        CHECK_EQ(mapped.status, MapStatus::Ok);
        readers.push_back(std::move(mapped.lease));
    }
    CHECK_EQ(pool.active_read_leases(handle.index), 5u);

    while (readers.size() > 1) {
        readers.pop_back();
        CHECK_EQ(pool.recycle_published(handle), ReclaimStatus::ActiveLeases);
    }
    readers.clear();
    CHECK_EQ(pool.recycle_published(handle), ReclaimStatus::Ok);
}

// The bytes a reader already holds must stay its own frame for the whole lease, even
// while the producer is asking to recycle.
SPIKE_TEST(readers_bytes_stay_stable_under_recycle_pressure) {
    BufferPool pool(single_slot());
    const BufferHandle handle = produce_frame(pool);

    MapResult reader = pool.map(handle);
    CHECK_EQ(reader.status, MapStatus::Ok);

    for (int attempt = 0; attempt < 16; ++attempt) {
        CHECK_EQ(pool.recycle_published(handle), ReclaimStatus::ActiveLeases);
        CHECK(matches_canary(reader.lease.bytes(), handle.index, handle.generation));
    }
}

// Confirmed remote death does not override a local reader. The region is still handed
// out by this process, so it is not free regardless of what the holder did.
SPIKE_TEST(confirmed_death_still_denied_while_local_reader_active) {
    BufferPool pool(single_slot());
    const BufferHandle handle = produce_frame(pool);

    MapResult reader = pool.map(handle);
    CHECK_EQ(reader.status, MapStatus::Ok);

    CHECK_EQ(pool.report_holder_unresponsive(handle, pool.writer_token_of(handle.index)), FaultReportStatus::Accepted);
    CHECK_EQ(pool.confirm_holder_status(handle, pool.writer_token_of(handle.index), HolderStatus{true, true}),
             ReclaimStatus::ActiveLeases);
    CHECK_EQ(pool.generation_of(handle.index), handle.generation);

    CHECK_EQ(pool.metrics().reclaim_denied_active_leases, 1u);
}

SPIKE_TEST(write_lease_blocks_reclaim) {
    BufferPool pool(single_slot());
    AcquireResult acquired = pool.acquire_for_write();
    CHECK_EQ(acquired.status, AcquireStatus::Ok);

    // Filling is not a reclaimable state to begin with.
    CHECK_EQ(pool.recycle_published(acquired.lease.handle()),
             ReclaimStatus::NotReclaimable);
    CHECK_EQ(pool.state_of(0), SlotState::Filling);
}

SPIKE_TEST(moved_lease_does_not_double_release) {
    BufferPool pool(single_slot());
    const BufferHandle handle = produce_frame(pool);

    MapResult mapped = pool.map(handle);
    CHECK_EQ(mapped.status, MapStatus::Ok);
    CHECK_EQ(pool.active_read_leases(handle.index), 1u);

    {
        ReadLease moved = std::move(mapped.lease);
        CHECK(moved.valid());
        CHECK(!mapped.lease.valid());
        CHECK_EQ(pool.active_read_leases(handle.index), 1u);
    }  // only the moved-to lease releases

    CHECK_EQ(pool.active_read_leases(handle.index), 0u);
}

SPIKE_TEST(explicit_release_is_idempotent) {
    BufferPool pool(single_slot());
    const BufferHandle handle = produce_frame(pool);

    MapResult mapped = pool.map(handle);
    CHECK_EQ(mapped.status, MapStatus::Ok);
    mapped.lease.release();
    mapped.lease.release();
    mapped.lease.release();

    CHECK_EQ(pool.active_read_leases(handle.index), 0u);
    CHECK_EQ(pool.recycle_published(handle), ReclaimStatus::Ok);
}

}  // namespace
