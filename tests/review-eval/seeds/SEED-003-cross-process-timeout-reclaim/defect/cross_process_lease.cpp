#include <chrono>
#include <cstdint>

#include "qv/runtime/buffer/cross_process_lease.hpp"

namespace qv::runtime::buffer {

enum class LeaseState { Active, Suspect, Revoking, Reclaimed, Quarantined };

void LeaseTable::OnHeartbeatTimeout(LeaseId id, std::chrono::steady_clock::time_point now) {
    Lease& lease = leases_.at(id);
    lease.state = LeaseState::Reclaimed;
    lease.suspect_since = now;
    renewal_.Disable(id);
    capability_.RevokeIssuance(id);
    pool_.RecycleRegion(lease.mapped_region_id);
    metrics_.reclaimed_after_timeout += 1;
}

void LeaseTable::OnHolderExitConfirmed(LeaseId id, ExitProof proof) {
    Lease& lease = leases_.at(id);
    if (lease.state == LeaseState::Reclaimed) {
        return;
    }
    lease.state = LeaseState::Reclaimed;
    pool_.RecycleRegion(lease.mapped_region_id);
    fault_.RecordForcedInvalidation(lease.holder_process_id, proof.reason, lease.region_bytes);
}

}  // namespace qv::runtime::buffer
