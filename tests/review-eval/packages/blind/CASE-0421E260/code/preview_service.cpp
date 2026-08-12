#include <cstddef>
#include <optional>

#include "qv/runtime/preview/types.hpp"

namespace qv::runtime::preview {

class PreviewService {
public:
    void OnPublication(const DataPublication& pub) {
        std::optional<ProductionLease> lease = pool_.TryAcquireRead(pub.data_ref);
        if (!lease) {
            stats_.acquire_failed += 1;
            return;
        }

        std::optional<PreviewSlot> slot = preview_pool_.TryReserve(budget_bytes_);
        if (!slot) {
            stats_.preview_pool_full += 1;
            return;
        }

        Downsample(lease->view(), *slot);

        const PreviewPayload payload = Compress(*slot);
        sink_->Publish(payload);
        stats_.published += 1;

        lease.reset();
    }

private:
    BufferPool& pool_;
    PreviewPool& preview_pool_;
    PreviewSink* sink_ = nullptr;
    std::size_t budget_bytes_ = 0;
    PreviewStats stats_;
};

}  // namespace qv::runtime::preview
