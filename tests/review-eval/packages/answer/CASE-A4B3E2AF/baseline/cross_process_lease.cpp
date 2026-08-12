#include <chrono>
#include <cstdint>

#include "qv/runtime/buffer/cross_process_lease.hpp"

namespace qv::runtime::buffer {

enum class LeaseState { Active, Suspect, Revoking, Reclaimed, Quarantined };

void LeaseTable::OnHeartbeatTimeout(LeaseId id, std::chrono::steady_clock::time_point now) {
    Lease& lease = leases_.at(id);
    lease.state = LeaseState::Suspect;
    lease.suspect_since = now;
    renewal_.Disable(id);
    capability_.RevokeIssuance(id);
    metrics_.suspect_transitions += 1;
}

void LeaseTable::OnHolderExitConfirmed(LeaseId id, ExitProof proof) {
    Lease& lease = leases_.at(id);
    if (!proof.process_exited || !proof.mapping_closed) {
        lease.state = LeaseState::Quarantined;
        metrics_.quarantined_bytes += lease.region_bytes;
        fault_.Raise(FaultKind::LeaseQuarantined, lease.holder_process_id, lease.region_bytes);
        return;
    }
    lease.state = LeaseState::Reclaimed;
    pool_.RecycleRegion(lease.mapped_region_id);
    fault_.RecordForcedInvalidation(lease.holder_process_id, proof.reason, lease.region_bytes);
}

}  // namespace qv::runtime::buffer
