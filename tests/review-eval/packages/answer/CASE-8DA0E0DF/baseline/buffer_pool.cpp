#include <cstddef>
#include <cstdint>
#include <mutex>
#include <span>
#include <vector>

namespace qv::runtime::buffer {

struct BufferRef {
    std::uint32_t index;
    std::uint32_t generation;
};

enum class Status { Ok, OutOfRange, StaleReference, NotMapped };

class BufferPool {
public:
    Status MapView(const BufferRef& ref, std::span<const std::byte>& out) const {
        std::lock_guard<std::mutex> guard(mutex_);
        if (ref.index >= slots_.size()) {
            return Status::OutOfRange;
        }
        const Slot& slot = slots_[ref.index];
        if (ref.generation != slot.generation) {
            return Status::StaleReference;
        }
        if (!slot.mapped) {
            return Status::NotMapped;
        }
        out = std::span<const std::byte>(slot.data.data(), slot.used_bytes);
        return Status::Ok;
    }

    void Recycle(std::uint32_t index) {
        std::lock_guard<std::mutex> guard(mutex_);
        Slot& slot = slots_[index];
        slot.generation += 1;
        slot.used_bytes = 0;
        slot.mapped = false;
    }

private:
    struct Slot {
        std::vector<std::byte> data;
        std::size_t used_bytes = 0;
        std::uint32_t generation = 0;
        bool mapped = false;
    };

    mutable std::mutex mutex_;
    std::vector<Slot> slots_;
};

}  // namespace qv::runtime::buffer
