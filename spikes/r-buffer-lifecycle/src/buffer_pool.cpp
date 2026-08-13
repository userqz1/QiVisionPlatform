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
        case MapStatus::SlotSuspect:     return "SlotSuspect";
        case MapStatus::SlotQuarantined: return "SlotQuarantined";
        case MapStatus::SlotRetired:     return "SlotRetired";
        case MapStatus::IndexOutOfRange: return "IndexOutOfRange";
    }
    return "<unknown MapStatus>";
}

std::string_view to_string(PublishStatus status) noexcept {
    switch (status) {
        case PublishStatus::Ok:                return "Ok";
        case PublishStatus::NoLease:           return "NoLease";
        case PublishStatus::GenerationChanged: return "GenerationChanged";
        case PublishStatus::WriterSuperseded:  return "WriterSuperseded";
        case PublishStatus::SlotNotFilling:    return "SlotNotFilling";
    }
    return "<unknown PublishStatus>";
}

std::string_view to_string(FaultReportStatus status) noexcept {
    switch (status) {
        case FaultReportStatus::Accepted:           return "Accepted";
        case FaultReportStatus::StaleGeneration:    return "StaleGeneration";
        case FaultReportStatus::StaleWriterToken:   return "StaleWriterToken";
        case FaultReportStatus::NotApplicableState: return "NotApplicableState";
        case FaultReportStatus::IndexOutOfRange:    return "IndexOutOfRange";
    }
    return "<unknown FaultReportStatus>";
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
        case ReclaimStatus::StaleGeneration:     return "StaleGeneration";
        case ReclaimStatus::StaleWriterToken:    return "StaleWriterToken";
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

WriteLease::WriteLease(BufferPool* pool, BufferHandle handle, WriterToken token,
                       std::span<std::byte> bytes) noexcept
    : pool_(pool), handle_(handle), token_(token), bytes_(bytes) {}

WriteLease::WriteLease(WriteLease&& other) noexcept
    : pool_(std::exchange(other.pool_, nullptr)),
      handle_(other.handle_),
      token_(other.token_),
      bytes_(std::exchange(other.bytes_, {})) {}

WriteLease& WriteLease::operator=(WriteLease&& other) noexcept {
    if (this != &other) {
        abandon();
        pool_ = std::exchange(other.pool_, nullptr);
        handle_ = other.handle_;
        token_ = other.token_;
        bytes_ = std::exchange(other.bytes_, {});
    }
    return *this;
}

// A write lease that goes out of scope without publishing releases the slot without
// advancing the generation: no reader ever saw this frame, so no handle can be stale.
WriteLease::~WriteLease() { abandon(); }

PublishResult WriteLease::publish() noexcept {
    if (pool_ == nullptr) {
        return {PublishStatus::NoLease, {}};
    }
    const PublishResult result = pool_->publish_write_lease(handle_, token_);
    pool_ = nullptr;
    bytes_ = {};
    return result;
}

void WriteLease::abandon() noexcept {
    if (pool_ != nullptr) {
        pool_->abandon_write_lease(handle_, token_);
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
        slot.writer_token = next_writer_token_++;
        const BufferHandle handle{index, slot.generation};
        return {AcquireStatus::Ok,
                WriteLease{this, handle, slot.writer_token,
                           std::span<std::byte>{slot.storage}}};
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
        case SlotState::Suspect:
            // Isolation has begun. DM-4 requires isolating first and reclaiming only
            // after confirmation, so the slot must stop issuing NEW capability here.
            // Leases taken before this point keep working — see the storage lifetime
            // note in release_read_lease — because isolation is not revocation.
            // (RV finding 1: this used to fall through and grant new leases.)
            ++counters_.suspect_map_rejections;
            return {MapStatus::SlotSuspect, ReadLease{}};
        case SlotState::Quarantined:
            return {MapStatus::SlotQuarantined, ReadLease{}};
        case SlotState::Retired:
            return {MapStatus::SlotRetired, ReadLease{}};
        case SlotState::Empty:
        case SlotState::Filling:
            return {MapStatus::NotPublished, ReadLease{}};
        case SlotState::Published:
            break;
    }

    ++slot.active_read_leases;
    return {MapStatus::Ok,
            ReadLease{this, handle, std::span<const std::byte>{slot.storage}}};
}

// Slot storage is sized once at construction and never reallocated, so a span handed
// to a reader stays valid for the whole lease even after the slot is isolated.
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

// Publishing is not unconditional. The slot can be isolated or reclaimed while the
// producer is still writing, and returning a handle in that case would describe a frame
// no reader can ever map. (RV finding 3)
PublishResult BufferPool::publish_write_lease(BufferHandle handle,
                                              WriterToken token) noexcept {
    std::lock_guard guard(lock_);
    if (handle.index >= slots_.size()) {
        ++counters_.publish_rejections;
        return {PublishStatus::NoLease, {}};
    }
    Slot& slot = slots_[handle.index];

    if (slot.generation != handle.generation) {
        // The slot was reclaimed under this writer; the bytes belong to nobody.
        ++counters_.publish_rejections;
        return {PublishStatus::GenerationChanged, {}};
    }
    if (slot.writer_token != token) {
        ++counters_.publish_rejections;
        return {PublishStatus::WriterSuperseded, {}};
    }
    if (slot.state != SlotState::Filling) {
        // Isolation or reclamation happened mid-write. The write lease is given up,
        // but the frame is discarded rather than published.
        slot.write_lease_active = false;
        ++counters_.publish_rejections;
        return {PublishStatus::SlotNotFilling, {}};
    }

    slot.write_lease_active = false;
    slot.state = SlotState::Published;
    return {PublishStatus::Ok, BufferHandle{handle.index, slot.generation}};
}

void BufferPool::abandon_write_lease(BufferHandle handle, WriterToken token) noexcept {
    std::lock_guard guard(lock_);
    if (handle.index >= slots_.size()) {
        return;
    }
    Slot& slot = slots_[handle.index];

    // Only the current writer of the current tenancy may release the slot.
    if (slot.generation != handle.generation || slot.writer_token != token) {
        return;
    }
    slot.write_lease_active = false;
    if (slot.state == SlotState::Filling) {
        // Round-3 semantics, per R-BUFFER MODULE ("generation 只在确认可回收后推进",
        // Filling -> Reclaimable -> Free advances the generation): abandoning ENDS the
        // write tenancy, and the slot must advance its generation before it can be
        // allocated again. The generation therefore counts issued capability epochs,
        // not published frames - a repeat acquire/abandon producer burns generations,
        // which is accepted and surfaces as observable exhaustion/retirement instead
        // of hiding the fault. Every handle, token, publish, fault report or reclaim
        // request from the abandoned tenancy is stale from this point on.
        (void)advance_generation_locked(slot);
    }
    // Suspect/Quarantined: the write lease is released, but the slot stays isolated.
    // Reclamation of an isolated slot belongs exclusively to confirm_holder_status.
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

ReclaimStatus BufferPool::recycle_published(BufferHandle handle) {
    std::lock_guard guard(lock_);
    if (handle.index >= slots_.size()) {
        return ReclaimStatus::IndexOutOfRange;
    }
    Slot& slot = slots_[handle.index];

    // A recycle request names the tenant it means to retire. A late request must not
    // recycle whoever holds the slot now. (RV finding 2, same hazard class)
    if (slot.generation != handle.generation) {
        return ReclaimStatus::StaleGeneration;
    }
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

FaultReportStatus BufferPool::report_holder_unresponsive(BufferHandle handle,
                                                         WriterToken writer_token) {
    std::lock_guard guard(lock_);
    if (handle.index >= slots_.size()) {
        return FaultReportStatus::IndexOutOfRange;
    }
    Slot& slot = slots_[handle.index];

    // A liveness event is about one tenancy. Arriving late, it must not accuse whoever
    // holds the slot now, and it must not accumulate against an empty slot.
    // (RV finding 2: this used to key on SlotIndex alone.)
    if (slot.generation != handle.generation) {
        ++counters_.stale_fault_reports_ignored;
        return FaultReportStatus::StaleGeneration;
    }
    // A slot must have a tenancy for the report to be about someone. Empty has none and
    // Retired is gone. Filling DOES have one - the producer - and a producer that dies
    // mid-write is precisely the cross-process case DM-4 is concerned with, so it is
    // isolated like any other unresponsive holder. Its write lease can then no longer
    // publish; see publish_write_lease.
    if (slot.state == SlotState::Empty || slot.state == SlotState::Retired) {
        ++counters_.stale_fault_reports_ignored;
        return FaultReportStatus::NotApplicableState;
    }
    // Defence in depth (round-3 point 2): even with a matching generation, the event
    // must name the tenancy's writer token. Since abandon now advances the generation,
    // each generation has at most one token - a mismatch is a stale or forged event.
    if (slot.writer_token != writer_token) {
        ++counters_.stale_writer_token_rejections;
        return FaultReportStatus::StaleWriterToken;
    }

    ++slot.unresolved_suspicions;

    // Repeated unresolved suspicion escalates to a bounded quarantine. The slot is
    // still not reusable — quarantine is where capacity loss becomes visible, not a
    // back door to reuse. quarantine_events counts the TRANSITION, not the reports:
    // a slot already quarantined stays quarantined and the counter does not inflate.
    // (round-3 point 5, closing the round-2 P2 metric finding)
    if (slot.state != SlotState::Quarantined) {
        slot.state = SlotState::Suspect;
        if (slot.unresolved_suspicions >= config_.suspicion_limit_before_quarantine) {
            slot.state = SlotState::Quarantined;
            ++counters_.quarantine_events;
        }
    }

    // Never a reclamation: unresponsiveness alone is not evidence that reuse is safe.
    ++counters_.reclaim_denied_unconfirmed;
    return FaultReportStatus::Accepted;
}

ReclaimStatus BufferPool::confirm_holder_status(BufferHandle handle,
                                                WriterToken writer_token,
                                                HolderStatus status) {
    std::lock_guard guard(lock_);
    if (handle.index >= slots_.size()) {
        return ReclaimStatus::IndexOutOfRange;
    }
    Slot& slot = slots_[handle.index];

    // Confirming the death of a departed tenancy must not reclaim the current one.
    if (slot.generation != handle.generation) {
        ++counters_.stale_fault_reports_ignored;
        return ReclaimStatus::StaleGeneration;
    }
    if (slot.state != SlotState::Suspect && slot.state != SlotState::Quarantined) {
        return ReclaimStatus::NotReclaimable;
    }
    // Same double binding as the fault report (round-3 point 2).
    if (slot.writer_token != writer_token) {
        ++counters_.stale_writer_token_rejections;
        return ReclaimStatus::StaleWriterToken;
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

WriterToken BufferPool::writer_token_of(SlotIndex index) const {
    std::lock_guard guard(lock_);
    return index < slots_.size() ? slots_[index].writer_token : 0;
}

std::size_t BufferPool::active_read_leases(SlotIndex index) const {
    std::lock_guard guard(lock_);
    return index < slots_.size() ? slots_[index].active_read_leases : 0;
}

}  // namespace spike
