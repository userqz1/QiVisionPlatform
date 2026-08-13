// SPDX-License-Identifier: CC0-1.0
// Shared helpers: the canary payload is how "read the next frame's bytes" is detected.

#ifndef SPIKE_TEST_SUPPORT_HPP
#define SPIKE_TEST_SUPPORT_HPP

#include "spike/buffer_pool.hpp"
#include "test_harness.hpp"

#include <cstddef>
#include <cstdint>
#include <ostream>
#include <span>

namespace spike::test {

// Every published frame is stamped with a pattern derived from (index, generation).
// A reader that maps generation G and observes the pattern of generation G+1 has read
// the next frame through a stale reference — the failure the generation check exists
// to prevent. Comparing bytes therefore proves more than comparing status codes.
inline std::uint8_t canary_byte(SlotIndex index, GenerationValue generation,
                                std::size_t offset) noexcept {
    const std::uint64_t mixed = (static_cast<std::uint64_t>(index) << 56) ^
                                (generation * 0x9E3779B97F4A7C15ULL) ^
                                (static_cast<std::uint64_t>(offset) * 0x2545F4914F6CDD1DULL);
    return static_cast<std::uint8_t>((mixed >> 24) & 0xFF);
}

inline void stamp(std::span<std::byte> bytes, SlotIndex index, GenerationValue generation) {
    for (std::size_t i = 0; i < bytes.size(); ++i) {
        bytes[i] = static_cast<std::byte>(canary_byte(index, generation, i));
    }
}

[[nodiscard]] inline bool matches_canary(std::span<const std::byte> bytes, SlotIndex index,
                                         GenerationValue generation) {
    for (std::size_t i = 0; i < bytes.size(); ++i) {
        if (bytes[i] != static_cast<std::byte>(canary_byte(index, generation, i))) {
            return false;
        }
    }
    return true;
}

// Acquire, stamp and publish one frame. Returns the handle a consumer would hold.
// Publishing is checked: a helper that ignored the status would hide finding 3.
inline BufferHandle produce_frame(BufferPool& pool) {
    AcquireResult acquired = pool.acquire_for_write();
    CHECK_EQ(acquired.status, AcquireStatus::Ok);
    const BufferHandle handle = acquired.lease.handle();
    stamp(acquired.lease.bytes(), handle.index, handle.generation);
    const PublishResult published = acquired.lease.publish();
    CHECK_EQ(published.status, PublishStatus::Ok);
    return published.handle;
}

// Acquire, stamp and publish into one specific slot, skipping others.
inline BufferHandle produce_frame_in_slot(BufferPool& pool, SlotIndex wanted) {
    std::vector<WriteLease> parked;
    BufferHandle result{};
    for (;;) {
        AcquireResult acquired = pool.acquire_for_write();
        CHECK_EQ(acquired.status, AcquireStatus::Ok);
        if (acquired.lease.handle().index == wanted) {
            const BufferHandle handle = acquired.lease.handle();
            stamp(acquired.lease.bytes(), handle.index, handle.generation);
            const PublishResult published = acquired.lease.publish();
            CHECK_EQ(published.status, PublishStatus::Ok);
            result = published.handle;
            break;
        }
        parked.push_back(std::move(acquired.lease));
    }
    // Parked leases are abandoned on destruction, which returns their slots to Empty
    // without advancing any generation.
    return result;
}

}  // namespace spike::test

// Streaming for CHECK_EQ diagnostics.
namespace spike {

inline std::ostream& operator<<(std::ostream& os, SlotState value) {
    return os << to_string(value);
}
inline std::ostream& operator<<(std::ostream& os, MapStatus value) {
    return os << to_string(value);
}
inline std::ostream& operator<<(std::ostream& os, AcquireStatus value) {
    return os << to_string(value);
}
inline std::ostream& operator<<(std::ostream& os, ReclaimStatus value) {
    return os << to_string(value);
}
inline std::ostream& operator<<(std::ostream& os, PublishStatus value) {
    return os << to_string(value);
}
inline std::ostream& operator<<(std::ostream& os, FaultReportStatus value) {
    return os << to_string(value);
}
inline std::ostream& operator<<(std::ostream& os, const BufferHandle& value) {
    return os << "BufferHandle{index=" << value.index << ", generation=" << value.generation
              << '}';
}

}  // namespace spike

#endif  // SPIKE_TEST_SUPPORT_HPP
