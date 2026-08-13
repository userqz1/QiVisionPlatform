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

    CHECK_EQ(pool.recycle_published(first), ReclaimStatus::Ok);
    CHECK(pool.generation_of(first.index) > first.generation);
    CHECK_EQ(pool.state_of(first.index), SlotState::Empty);
}

SPIKE_TEST(old_handle_maps_to_stale_reference) {
    BufferPool pool(single_slot());
    const BufferHandle first = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(first), ReclaimStatus::Ok);

    MapResult mapped = pool.map(first);
    CHECK_EQ(mapped.status, MapStatus::StaleReference);
    CHECK(!mapped.lease.valid());
}

// The load-bearing test: not "the status code is right" but "no bytes leaked".
SPIKE_TEST(stale_handle_never_observes_the_next_frame) {
    BufferPool pool(single_slot());

    const BufferHandle first = produce_frame(pool);
    CHECK_EQ(pool.recycle_published(first), ReclaimStatus::Ok);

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
    CHECK_EQ(pool.recycle_published(first), ReclaimStatus::Ok);

    CHECK_EQ(pool.metrics().stale_map_rejections, 0u);
    (void)pool.map(first);
    (void)pool.map(first);
    CHECK_EQ(pool.metrics().stale_map_rejections, 2u);
}

// Round-3 semantics (R-BUFFER MODULE): abandoning ENDS the write tenancy, and the slot
// must advance its generation before it can be allocated again. The generation counts
// issued capability epochs, not published frames — so an abandon burns one on purpose.
SPIKE_TEST(abandon_advances_generation_before_reuse) {
    BufferPool pool(single_slot());
    const GenerationValue before = pool.generation_of(0);
    {
        AcquireResult acquired = pool.acquire_for_write();
        CHECK_EQ(acquired.status, AcquireStatus::Ok);
        CHECK_EQ(pool.state_of(0), SlotState::Filling);
    }  // abandoned by destructor
    CHECK_EQ(pool.state_of(0), SlotState::Empty);
    CHECK(pool.generation_of(0) > before);
    CHECK_EQ(pool.metrics().generation_advances, 1u);
}

// Round-3 required test: acquire -> abandon -> reacquire, the old handle is stale.
SPIKE_TEST(old_handle_stale_after_abandon_and_reacquire) {
    BufferPool pool(single_slot());
    AcquireResult first = pool.acquire_for_write();
    CHECK_EQ(first.status, AcquireStatus::Ok);
    const BufferHandle old_handle = first.lease.handle();
    first.lease.abandon();

    AcquireResult second = pool.acquire_for_write();
    CHECK_EQ(second.status, AcquireStatus::Ok);
    CHECK(second.lease.handle().generation > old_handle.generation);

    MapResult mapped = pool.map(old_handle);
    CHECK_EQ(mapped.status, MapStatus::StaleReference);
    CHECK(!mapped.lease.valid());

    // The successor's frame is intact and its own.
    const PublishResult published = second.lease.publish();
    CHECK_EQ(published.status, PublishStatus::Ok);
    CHECK_EQ(pool.map(old_handle).status, MapStatus::StaleReference);
    CHECK_EQ(pool.map(published.handle).status, MapStatus::Ok);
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
        CHECK_EQ(pool.recycle_published(handle), ReclaimStatus::Ok);
    }
    const BufferHandle current = produce_frame(pool);

    for (const BufferHandle& old : history) {
        MapResult mapped = pool.map(old);
        CHECK_EQ(mapped.status, MapStatus::StaleReference);
    }
    CHECK_EQ(pool.map(current).status, MapStatus::Ok);
}

}  // namespace
