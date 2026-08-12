#include <chrono>
#include <future>

#include "qv/runtime/sink/result_sink.hpp"

namespace qv::runtime::sink {

Status ResultSink::EmitDecision(const RunContext& run, const Decision& decision) {
    const auto deadline = run.started_at + actuation_deadline_;

    std::future<ArtifactRef> commit = recording_.CommitAsync(run.run_id, decision.artifact_candidate);
    const ArtifactRef ref = commit.get();
    run_facts_.RecordArtifact(run.run_id, ref);

    const Status emitted = plc_->Write(decision.ok_ng, decision.pose, deadline);
    if (emitted != Status::Ok) {
        run_facts_.RecordActuation(run.run_id, ActuationState::NotCommitted, emitted);
        return emitted;
    }
    run_facts_.RecordActuation(run.run_id, ActuationState::Committed, Status::Ok);
    return Status::Ok;
}

}  // namespace qv::runtime::sink
