// SPDX-License-Identifier: CC0-1.0
// Claim 1: after a slot is reused the generation advances, an old handle must map to
// StaleReference, and it must never observe the next frame's bytes.

#include "test_support.hpp"

using namespace spike;
using namespace spike::test;

namespace {

PoolConfig single_slot() {
    PoolConfig config;
    config.slot_count = 1;
    config.slot_bytes = 128;
    return config;
}

SPIKE_TEST(recycle_advances_generation) {
    BufferPool pool(single_slot());
    const BufferHandle first = produce_frame(pool);
    CHECK_EQ(pool.generation_of(first.index), first.generation);

    CHECK_EQ(pool.recycle_published(first.index), ReclaimStatus::Ok);
    CHECK(pool.generation_of(first.index) > first.generation);
    CHECK_EQ(pool.state_of(first.index), SlotState::Empty);
}

SPIKE_TEST(old_handle_maps_to_stale_reference) {
    BufferPool pool(single_slot());
    const BufferHandle first = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(first.index), ReclaimStatus::Ok);

    MapResult mapped = pool.map(first);
    CHECK_EQ(mapped.status, MapStatus::StaleReference);
    CHECK(!mapped.lease.valid());
}

// The load-bearing test: not "the status code is right" but "no bytes leaked".
SPIKE_TEST(stale_handle_never_observes_the_next_frame) {
    BufferPool pool(single_slot());

    const BufferHandle first = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(first.index), ReclaimStatus::Ok);

    const BufferHandle second = produce_frame(pool);
    CHECK_EQ(second.index, first.index);          // same slot reused
    CHECK(second.generation != first.generation);  // different frame

    MapResult stale = pool.map(first);
    CHECK_EQ(stale.status, MapStatus::StaleReference);
    CHECK(!stale.lease.valid());
    CHECK(stale.lease.bytes().empty());

    // The current handle still works and sees its own frame, so the rejection above
    // was specific to the stale generation rather than a blanket failure.
    MapResult fresh = pool.map(second);
    CHECK_EQ(fresh.status, MapStatus::Ok);
    CHECK(matches_canary(fresh.lease.bytes(), second.index, second.generation));
    CHECK(!matches_canary(fresh.lease.bytes(), first.index, first.generation));
}

SPIKE_TEST(stale_rejection_is_counted) {
    BufferPool pool(single_slot());
    const BufferHandle first = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(first.index), ReclaimStatus::Ok);

    CHECK_EQ(pool.metrics().stale_map_rejections, 0u);
    (void)pool.map(first);
    (void)pool.map(first);
    CHECK_EQ(pool.metrics().stale_map_rejections, 2u);
}

// A frame nobody published cannot produce a stale handle later, so abandoning a write
// lease must not burn a generation.
SPIKE_TEST(abandoned_write_does_not_advance_generation) {
    BufferPool pool(single_slot());
    const GenerationValue before = pool.generation_of(0);
    {
        AcquireResult acquired = pool.acquire_for_write();
        CHECK_EQ(acquired.status, AcquireStatus::Ok);
        CHECK_EQ(pool.state_of(0), SlotState::Filling);
    }  // abandoned
    CHECK_EQ(pool.state_of(0), SlotState::Empty);
    CHECK_EQ(pool.generation_of(0), before);
}

SPIKE_TEST(handle_for_unpublished_slot_is_not_readable) {
    BufferPool pool(single_slot());
    AcquireResult acquired = pool.acquire_for_write();
    CHECK_EQ(acquired.status, AcquireStatus::Ok);

    MapResult mapped = pool.map(acquired.lease.handle());
    CHECK_EQ(mapped.status, MapStatus::NotPublished);
    CHECK(!mapped.lease.valid());
}

SPIKE_TEST(out_of_range_index_is_rejected) {
    BufferPool pool(single_slot());
    MapResult mapped = pool.map(BufferHandle{99, 1});
    CHECK_EQ(mapped.status, MapStatus::IndexOutOfRange);
}

// Many recycles in a row: every superseded handle must stay stale, not just the last.
SPIKE_TEST(every_superseded_handle_stays_stale) {
    BufferPool pool(single_slot());
    std::vector<BufferHandle> history;

    for (int i = 0; i < 8; ++i) {
        const BufferHandle handle = produce_frame(pool);
        history.push_back(handle);
        CHECK_EQ(pool.recycle_published(handle.index), ReclaimStatus::Ok);
    }
    const BufferHandle current = produce_frame(pool);

    for (const BufferHandle& old : history) {
        MapResult mapped = pool.map(old);
        CHECK_EQ(mapped.status, MapStatus::StaleReference);
    }
    CHECK_EQ(pool.map(current).status, MapStatus::Ok);
}

}  // namespace
