// SPDX-License-Identifier: CC0-1.0
// ISOLATED SPIKE — see include/spike/buffer_pool.hpp for scope limits.

#include "spike/buffer_pool.hpp"

#include <algorithm>
#include <utility>

namespace spike {

// ---------------------------------------------------------------------------
// Enum names
// ---------------------------------------------------------------------------

std::string_view to_string(SlotState state) noexcept {
    switch (state) {
        case SlotState::Empty:       return "Empty";
        case SlotState::Filling:     return "Filling";
        case SlotState::Published:   return "Published";
        case SlotState::Suspect:     return "Suspect";
        case SlotState::Quarantined: return "Quarantined";
        case SlotState::Retired:     return "Retired";
    }
    return "<unknown SlotState>";
}

std::string_view to_string(MapStatus status) noexcept {
    switch (status) {
        case MapStatus::Ok:              return "Ok";
        case MapStatus::StaleReference:  return "StaleReference";
        case MapStatus::NotPublished:    return "NotPublished";
        case MapStatus::SlotQuarantined: return "SlotQuarantined";
        case MapStatus::SlotRetired:     return "SlotRetired";
        case MapStatus::IndexOutOfRange: return "IndexOutOfRange";
    }
    return "<unknown MapStatus>";
}

std::string_view to_string(AcquireStatus status) noexcept {
    switch (status) {
        case AcquireStatus::Ok:          return "Ok";
        case AcquireStatus::NoFreeSlot:  return "NoFreeSlot";
        case AcquireStatus::CircuitOpen: return "CircuitOpen";
    }
    return "<unknown AcquireStatus>";
}

std::string_view to_string(ReclaimStatus status) noexcept {
    switch (status) {
        case ReclaimStatus::Ok:                  return "Ok";
        case ReclaimStatus::ActiveLeases:        return "ActiveLeases";
        case ReclaimStatus::NotConfirmedDead:    return "NotConfirmedDead";
        case ReclaimStatus::NotReclaimable:      return "NotReclaimable";
        case ReclaimStatus::GenerationExhausted: return "GenerationExhausted";
        case ReclaimStatus::IndexOutOfRange:     return "IndexOutOfRange";
    }
    return "<unknown ReclaimStatus>";
}

// ---------------------------------------------------------------------------
// ReadLease
// ---------------------------------------------------------------------------

ReadLease::ReadLease(BufferPool* pool, BufferHandle handle,
                     std::span<const std::byte> bytes) noexcept
    : pool_(pool), handle_(handle), bytes_(bytes) {}

ReadLease::ReadLease(ReadLease&& other) noexcept
    : pool_(std::exchange(other.pool_, nullptr)),
      handle_(other.handle_),
      bytes_(std::exchange(other.bytes_, {})) {}

ReadLease& ReadLease::operator=(ReadLease&& other) noexcept {
    if (this != &other) {
        release();
        pool_ = std::exchange(other.pool_, nullptr);
        handle_ = other.handle_;
        bytes_ = std::exchange(other.bytes_, {});
    }
    return *this;
}

ReadLease::~ReadLease() { release(); }

void ReadLease::release() noexcept {
    if (pool_ != nullptr) {
        pool_->release_read_lease(handle_.index);
        pool_ = nullptr;
        bytes_ = {};
    }
}

// ---------------------------------------------------------------------------
// WriteLease
// ---------------------------------------------------------------------------

WriteLease::WriteLease(BufferPool* pool, BufferHandle handle,
                       std::span<std::byte> bytes) noexcept
    : pool_(pool), handle_(handle), bytes_(bytes) {}

WriteLease::WriteLease(WriteLease&& other) noexcept
    : pool_(std::exchange(other.pool_, nullptr)),
      handle_(other.handle_),
      bytes_(std::exchange(other.bytes_, {})) {}

WriteLease& WriteLease::operator=(WriteLease&& other) noexcept {
    if (this != &other) {
        abandon();
        pool_ = std::exchange(other.pool_, nullptr);
        handle_ = other.handle_;
        bytes_ = std::exchange(other.bytes_, {});
    }
    return *this;
}

// A write lease that goes out of scope without publishing releases the slot without
// advancing the generation: no reader ever saw this frame, so no handle can be stale.
WriteLease::~WriteLease() { abandon(); }

BufferHandle WriteLease::publish() noexcept {
    if (pool_ == nullptr) {
        return {};
    }
    const BufferHandle published = pool_->publish_write_lease(handle_.index);
    pool_ = nullptr;
    bytes_ = {};
    return published;
}

void WriteLease::abandon() noexcept {
    if (pool_ != nullptr) {
        pool_->abandon_write_lease(handle_.index);
        pool_ = nullptr;
        bytes_ = {};
    }
}

// ---------------------------------------------------------------------------
// BufferPool
// ---------------------------------------------------------------------------

BufferPool::BufferPool(PoolConfig config) : config_(config) {
    slots_.resize(config_.slot_count);
    for (Slot& slot : slots_) {
        slot.storage.assign(config_.slot_bytes, std::byte{0});
    }
}

std::size_t BufferPool::capacity_lost_locked() const noexcept {
    return static_cast<std::size_t>(
        std::count_if(slots_.begin(), slots_.end(), [](const Slot& slot) {
            return slot.state == SlotState::Quarantined || slot.state == SlotState::Retired;
        }));
}

bool BufferPool::circuit_open_locked() const noexcept {
    return capacity_lost_locked() >= config_.circuit_breaker_capacity_loss;
}

AcquireResult BufferPool::acquire_for_write() {
    std::lock_guard guard(lock_);

    // Capacity loss is reported, never compensated. Borrowing a slot from anywhere
    // else here would make the pool look healthy while delivering less than promised,
    // which is the exact failure this spike is meant to rule out.
    if (circuit_open_locked()) {
        ++counters_.acquire_denied_circuit_open;
        return {AcquireStatus::CircuitOpen, WriteLease{}};
    }

    for (SlotIndex index = 0; index < slots_.size(); ++index) {
        Slot& slot = slots_[index];
        if (slot.state != SlotState::Empty) {
            continue;
        }
        slot.state = SlotState::Filling;
        slot.write_lease_active = true;
        const BufferHandle handle{index, slot.generation};
        return {AcquireStatus::Ok,
                WriteLease{this, handle, std::span<std::byte>{slot.storage}}};
    }

    ++counters_.acquire_denied_no_free_slot;
    return {AcquireStatus::NoFreeSlot, WriteLease{}};
}

MapResult BufferPool::map(BufferHandle handle) {
    std::lock_guard guard(lock_);

    if (handle.index >= slots_.size()) {
        return {MapStatus::IndexOutOfRange, ReadLease{}};
    }
    Slot& slot = slots_[handle.index];

    // Generation is checked FIRST and before any span escapes. A stale handle must
    // never reach the point where it could observe the next frame's bytes.
    if (slot.generation != handle.generation) {
        ++counters_.stale_map_rejections;
        return {MapStatus::StaleReference, ReadLease{}};
    }

    switch (slot.state) {
        case SlotState::Quarantined:
            return {MapStatus::SlotQuarantined, ReadLease{}};
        case SlotState::Retired:
            return {MapStatus::SlotRetired, ReadLease{}};
        case SlotState::Empty:
        case SlotState::Filling:
            return {MapStatus::NotPublished, ReadLease{}};
        case SlotState::Published:
        case SlotState::Suspect:
            // Suspect stays readable on purpose: suspicion is about the *holder*, not
            // about the bytes. Downgrading a live reader would be the mirror image of
            // the bug this models.
            break;
    }

    ++slot.active_read_leases;
    return {MapStatus::Ok,
            ReadLease{this, handle, std::span<const std::byte>{slot.storage}}};
}

void BufferPool::release_read_lease(SlotIndex index) noexcept {
    std::lock_guard guard(lock_);
    if (index >= slots_.size()) {
        return;
    }
    Slot& slot = slots_[index];
    if (slot.active_read_leases > 0) {
        --slot.active_read_leases;
    }
}

BufferHandle BufferPool::publish_write_lease(SlotIndex index) noexcept {
    std::lock_guard guard(lock_);
    if (index >= slots_.size()) {
        return {};
    }
    Slot& slot = slots_[index];
    slot.write_lease_active = false;
    if (slot.state == SlotState::Filling) {
        slot.state = SlotState::Published;
    }
    return BufferHandle{index, slot.generation};
}

void BufferPool::abandon_write_lease(SlotIndex index) noexcept {
    std::lock_guard guard(lock_);
    if (index >= slots_.size()) {
        return;
    }
    Slot& slot = slots_[index];
    slot.write_lease_active = false;
    if (slot.state == SlotState::Filling) {
        // No reader could have seen this frame, so the generation does not move.
        slot.state = SlotState::Empty;
    }
}

ReclaimStatus BufferPool::advance_generation_locked(Slot& slot) noexcept {
    if (slot.generation >= config_.max_generation) {
        // Wrapping would let a handle from the first epoch match a fresh slot. The
        // spike refuses the slot instead, and charges the loss to capacity.
        slot.state = SlotState::Retired;
        slot.active_read_leases = 0;
        slot.write_lease_active = false;
        return ReclaimStatus::GenerationExhausted;
    }
    ++slot.generation;
    ++counters_.generation_advances;
    slot.state = SlotState::Empty;
    slot.unresolved_suspicions = 0;
    slot.write_lease_active = false;
    return ReclaimStatus::Ok;
}

ReclaimStatus BufferPool::recycle_published(SlotIndex index) {
    std::lock_guard guard(lock_);
    if (index >= slots_.size()) {
        return ReclaimStatus::IndexOutOfRange;
    }
    Slot& slot = slots_[index];

    if (slot.state != SlotState::Published) {
        return ReclaimStatus::NotReclaimable;
    }
    // An active reader holds legitimate memory. Revoking it by force is explicitly
    // forbidden by the architecture; the pool waits instead.
    if (slot.active_read_leases > 0 || slot.write_lease_active) {
        ++counters_.reclaim_denied_active_leases;
        return ReclaimStatus::ActiveLeases;
    }
    return advance_generation_locked(slot);
}

ReclaimStatus BufferPool::report_holder_unresponsive(SlotIndex index) {
    std::lock_guard guard(lock_);
    if (index >= slots_.size()) {
        return ReclaimStatus::IndexOutOfRange;
    }
    Slot& slot = slots_[index];

    if (slot.state == SlotState::Retired) {
        return ReclaimStatus::NotReclaimable;
    }

    ++slot.unresolved_suspicions;

    if (slot.state == SlotState::Published || slot.state == SlotState::Filling) {
        slot.state = SlotState::Suspect;
    }

    // Repeated unresolved suspicion escalates to a bounded quarantine. The slot is
    // still not reusable — quarantine is where capacity loss becomes visible, not a
    // back door to reuse.
    if (slot.state == SlotState::Suspect &&
        slot.unresolved_suspicions >= config_.suspicion_limit_before_quarantine) {
        slot.state = SlotState::Quarantined;
        ++counters_.quarantine_events;
    }

    // Never Ok: unresponsiveness alone is not evidence that reuse is safe.
    ++counters_.reclaim_denied_unconfirmed;
    return ReclaimStatus::NotConfirmedDead;
}

ReclaimStatus BufferPool::confirm_holder_status(SlotIndex index, HolderStatus status) {
    std::lock_guard guard(lock_);
    if (index >= slots_.size()) {
        return ReclaimStatus::IndexOutOfRange;
    }
    Slot& slot = slots_[index];

    if (slot.state != SlotState::Suspect && slot.state != SlotState::Quarantined) {
        return ReclaimStatus::NotReclaimable;
    }

    // Both facts, or nothing. A dead process whose mapping is still open can still
    // have the region faulted in; a closed mapping with a live process can reopen it.
    if (!status.confirmed_safe()) {
        ++counters_.reclaim_denied_unconfirmed;
        return ReclaimStatus::NotConfirmedDead;
    }

    // Local leases are a separate question from the remote holder's liveness. If this
    // process still hands out the region, it is not reclaimable regardless.
    if (slot.active_read_leases > 0 || slot.write_lease_active) {
        ++counters_.reclaim_denied_active_leases;
        return ReclaimStatus::ActiveLeases;
    }

    return advance_generation_locked(slot);
}

PoolMetrics BufferPool::metrics() const {
    std::lock_guard guard(lock_);
    PoolMetrics out = counters_;
    out.total_slots = slots_.size();
    out.empty_slots = 0;
    out.filling_slots = 0;
    out.published_slots = 0;
    out.suspect_slots = 0;
    out.quarantined_slots = 0;
    out.retired_slots = 0;

    for (const Slot& slot : slots_) {
        switch (slot.state) {
            case SlotState::Empty:       ++out.empty_slots; break;
            case SlotState::Filling:     ++out.filling_slots; break;
            case SlotState::Published:   ++out.published_slots; break;
            case SlotState::Suspect:     ++out.suspect_slots; break;
            case SlotState::Quarantined: ++out.quarantined_slots; break;
            case SlotState::Retired:     ++out.retired_slots; break;
        }
    }

    out.capacity_lost = out.quarantined_slots + out.retired_slots;
    out.capacity_loss_ratio =
        out.total_slots == 0
            ? 0.0
            : static_cast<double>(out.capacity_lost) / static_cast<double>(out.total_slots);
    out.circuit_open = out.capacity_lost >= config_.circuit_breaker_capacity_loss;
    return out;
}

SlotState BufferPool::state_of(SlotIndex index) const {
    std::lock_guard guard(lock_);
    return index < slots_.size() ? slots_[index].state : SlotState::Retired;
}

GenerationValue BufferPool::generation_of(SlotIndex index) const {
    std::lock_guard guard(lock_);
    return index < slots_.size() ? slots_[index].generation : 0;
}

std::size_t BufferPool::active_read_leases(SlotIndex index) const {
    std::lock_guard guard(lock_);
    return index < slots_.size() ? slots_[index].active_read_leases : 0;
}

}  // namespace spike
