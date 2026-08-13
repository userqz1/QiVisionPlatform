// SPDX-License-Identifier: CC0-1.0
//
// ISOLATED SPIKE — NOT a product interface.
//
// This header models Buffer slot lifetime well enough to test five claims that the
// architecture makes. It is deliberately NOT:
//   * a Buffer ABI or any stable layout,
//   * a cross-process handle format,
//   * a shared-memory transport,
//   * a timeout policy (no duration appears anywhere in this file),
//   * R-BUFFER (A-202).
//
// Nothing here may be promoted without its own Work Item and contract review.
//
// The one idea worth carrying forward is the shape of the state machine:
// a slot leaves the pool on suspicion and only re-enters it on *confirmation*,
// and the gap between those two events is charged to capacity, never hidden.

#ifndef SPIKE_BUFFER_POOL_HPP
#define SPIKE_BUFFER_POOL_HPP

#include <cstddef>
#include <cstdint>
#include <mutex>
#include <span>
#include <string_view>
#include <vector>

namespace spike {

using SlotIndex = std::uint32_t;
using GenerationValue = std::uint64_t;

// ---------------------------------------------------------------------------
// Handle
// ---------------------------------------------------------------------------

// A reference a consumer holds across time. The generation is what makes a stale
// reference *detectable*: the index alone cannot distinguish frame N from frame N+1
// in the same slot.
//
// NOT an ABI. Field order, widths and packing are spike-local.
struct BufferHandle {
    SlotIndex index{0};
    GenerationValue generation{0};

    friend bool operator==(const BufferHandle&, const BufferHandle&) = default;
};

// ---------------------------------------------------------------------------
// Slot state
// ---------------------------------------------------------------------------

enum class SlotState {
    Empty,        // owned by the pool, reusable
    Filling,      // a producer holds a write lease
    Published,    // readable; consumers may hold read leases
    Suspect,      // a holder stopped answering. NOT reclaimable.
    Quarantined,  // suspicion repeated or unresolved. NOT reclaimable. Capacity is charged.
    Retired,      // permanently out of the pool (generation exhausted). Capacity is charged.
};

std::string_view to_string(SlotState state) noexcept;

// ---------------------------------------------------------------------------
// Results
// ---------------------------------------------------------------------------

enum class MapStatus {
    Ok,
    StaleReference,   // generation mismatch: the slot was recycled under this handle
    NotPublished,     // slot exists at this generation but holds no readable frame
    SlotQuarantined,
    SlotRetired,
    IndexOutOfRange,
};

std::string_view to_string(MapStatus status) noexcept;

enum class AcquireStatus {
    Ok,
    NoFreeSlot,      // every slot is legitimately in use
    CircuitOpen,     // capacity loss crossed the configured threshold
};

std::string_view to_string(AcquireStatus status) noexcept;

enum class ReclaimStatus {
    Ok,
    ActiveLeases,        // a reader or writer still holds this slot
    NotConfirmedDead,    // holder death and mapping closure were not BOTH confirmed
    NotReclaimable,      // wrong state for reclamation
    GenerationExhausted, // slot retired instead of being recycled
    IndexOutOfRange,
};

std::string_view to_string(ReclaimStatus status) noexcept;

// ---------------------------------------------------------------------------
// Holder confirmation
// ---------------------------------------------------------------------------

// The two facts that must BOTH hold before a suspect slot may be reclaimed.
//
// Deliberately a plain input: deciding *how* these are observed (PID liveness,
// job objects, kernel handle counts, ...) is a design question this spike does not
// answer. The spike only enforces that reclamation cannot happen without both.
struct HolderStatus {
    bool process_dead{false};
    bool mapping_closed{false};

    [[nodiscard]] bool confirmed_safe() const noexcept {
        return process_dead && mapping_closed;
    }
};

// ---------------------------------------------------------------------------
// Generation exhaustion
// ---------------------------------------------------------------------------

// Entry point for the wraparound decision — intentionally NOT decided here.
//
// Only the safe option is implemented. Wrapping would let a very old handle collide
// with a fresh generation (classic ABA), which is exactly the failure the generation
// exists to prevent, so the spike refuses to model it rather than model it wrongly.
enum class GenerationExhaustionPolicy {
    RetireSlot,
    // Wrap — NOT IMPLEMENTED ON PURPOSE. Choosing it requires deciding how to prove
    // no handle from the previous epoch survives. That is a contract decision.
};

// ---------------------------------------------------------------------------
// Metrics
// ---------------------------------------------------------------------------

// Capacity loss must be observable. A pool that silently replaces a quarantined slot
// would report healthy while delivering less than it promises.
struct PoolMetrics {
    std::size_t total_slots{0};
    std::size_t empty_slots{0};
    std::size_t filling_slots{0};
    std::size_t published_slots{0};
    std::size_t suspect_slots{0};
    std::size_t quarantined_slots{0};
    std::size_t retired_slots{0};

    // quarantined + retired: slots the pool paid for and cannot currently serve.
    std::size_t capacity_lost{0};
    double capacity_loss_ratio{0.0};
    bool circuit_open{false};

    std::uint64_t stale_map_rejections{0};
    std::uint64_t reclaim_denied_active_leases{0};
    std::uint64_t reclaim_denied_unconfirmed{0};
    std::uint64_t acquire_denied_circuit_open{0};
    std::uint64_t acquire_denied_no_free_slot{0};
    std::uint64_t quarantine_events{0};
    std::uint64_t generation_advances{0};
};

// ---------------------------------------------------------------------------
// Configuration
// ---------------------------------------------------------------------------

struct PoolConfig {
    std::size_t slot_count{4};
    std::size_t slot_bytes{64};

    // Quarantine is bounded. Once this many slots are lost, the pool stops handing
    // out buffers instead of pretending it still has capacity.
    std::size_t circuit_breaker_capacity_loss{2};

    // How many unresolved suspicions a slot tolerates before it is quarantined.
    std::uint32_t suspicion_limit_before_quarantine{2};

    // Lowered by tests to reach the boundary without 2^64 recycles.
    GenerationValue max_generation{UINT64_MAX};

    GenerationExhaustionPolicy exhaustion_policy{GenerationExhaustionPolicy::RetireSlot};
};

// ---------------------------------------------------------------------------
// Leases
// ---------------------------------------------------------------------------

class BufferPool;

// RAII proof that someone is reading. While one exists the slot cannot be recycled,
// quarantined into reuse, or written.
//
// Move-only: copying a lease would make the active-reader count meaningless.
class ReadLease {
public:
    ReadLease() noexcept = default;
    ReadLease(const ReadLease&) = delete;
    ReadLease& operator=(const ReadLease&) = delete;
    ReadLease(ReadLease&& other) noexcept;
    ReadLease& operator=(ReadLease&& other) noexcept;
    ~ReadLease();

    void release() noexcept;

    [[nodiscard]] bool valid() const noexcept { return pool_ != nullptr; }
    [[nodiscard]] BufferHandle handle() const noexcept { return handle_; }
    [[nodiscard]] std::span<const std::byte> bytes() const noexcept { return bytes_; }

private:
    friend class BufferPool;
    ReadLease(BufferPool* pool, BufferHandle handle, std::span<const std::byte> bytes) noexcept;

    BufferPool* pool_{nullptr};
    BufferHandle handle_{};
    std::span<const std::byte> bytes_{};
};

// RAII write lease. Publishing hands the frame to readers; dropping without publishing
// returns the slot to Empty without advancing the generation.
class WriteLease {
public:
    WriteLease() noexcept = default;
    WriteLease(const WriteLease&) = delete;
    WriteLease& operator=(const WriteLease&) = delete;
    WriteLease(WriteLease&& other) noexcept;
    WriteLease& operator=(WriteLease&& other) noexcept;
    ~WriteLease();

    // Makes the frame visible and returns the handle readers will present.
    BufferHandle publish() noexcept;
    void abandon() noexcept;

    [[nodiscard]] bool valid() const noexcept { return pool_ != nullptr; }
    [[nodiscard]] BufferHandle handle() const noexcept { return handle_; }
    [[nodiscard]] std::span<std::byte> bytes() const noexcept { return bytes_; }

private:
    friend class BufferPool;
    WriteLease(BufferPool* pool, BufferHandle handle, std::span<std::byte> bytes) noexcept;

    BufferPool* pool_{nullptr};
    BufferHandle handle_{};
    std::span<std::byte> bytes_{};
};

// ---------------------------------------------------------------------------
// Pool
// ---------------------------------------------------------------------------

struct AcquireResult {
    AcquireStatus status{AcquireStatus::NoFreeSlot};
    WriteLease lease{};
};

struct MapResult {
    MapStatus status{MapStatus::IndexOutOfRange};
    ReadLease lease{};
};

class BufferPool {
public:
    explicit BufferPool(PoolConfig config);

    BufferPool(const BufferPool&) = delete;
    BufferPool& operator=(const BufferPool&) = delete;

    // --- producer side ---
    [[nodiscard]] AcquireResult acquire_for_write();

    // --- consumer side ---
    // The invariant under test: a handle whose generation no longer matches the slot
    // must be rejected BEFORE any bytes are handed out.
    [[nodiscard]] MapResult map(BufferHandle handle);

    // --- lifetime signals (the caller owns the policy; the pool owns the rules) ---

    // A holder stopped answering. This alone NEVER permits reuse.
    ReclaimStatus report_holder_unresponsive(SlotIndex index);

    // Both facts confirmed => the slot may be recycled and the generation advanced.
    // Either fact missing => refused.
    ReclaimStatus confirm_holder_status(SlotIndex index, HolderStatus status);

    // Normal path: producer-side recycle of a published frame nobody is reading.
    ReclaimStatus recycle_published(SlotIndex index);

    // --- observation ---
    [[nodiscard]] PoolMetrics metrics() const;
    [[nodiscard]] SlotState state_of(SlotIndex index) const;
    [[nodiscard]] GenerationValue generation_of(SlotIndex index) const;
    [[nodiscard]] std::size_t active_read_leases(SlotIndex index) const;
    [[nodiscard]] std::size_t total_slots() const noexcept { return config_.slot_count; }

private:
    friend class ReadLease;
    friend class WriteLease;

    struct Slot {
        SlotState state{SlotState::Empty};
        GenerationValue generation{1};
        std::size_t active_read_leases{0};
        bool write_lease_active{false};
        std::uint32_t unresolved_suspicions{0};
        std::vector<std::byte> storage;
    };

    void release_read_lease(SlotIndex index) noexcept;
    BufferHandle publish_write_lease(SlotIndex index) noexcept;
    void abandon_write_lease(SlotIndex index) noexcept;

    // Requires lock_ held.
    [[nodiscard]] std::size_t capacity_lost_locked() const noexcept;
    [[nodiscard]] bool circuit_open_locked() const noexcept;
    ReclaimStatus advance_generation_locked(Slot& slot) noexcept;

    PoolConfig config_;
    mutable std::mutex lock_;
    std::vector<Slot> slots_;
    PoolMetrics counters_{};
};

}  // namespace spike

#endif  // SPIKE_BUFFER_POOL_HPP
