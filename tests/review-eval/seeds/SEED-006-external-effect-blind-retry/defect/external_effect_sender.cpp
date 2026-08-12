#include <chrono>
#include <string>

#include "qv/runtime/integration/external_effect.hpp"

namespace qv::runtime::integration {

Status ExternalEffectSender::Send(RunId run, const Command& command) {
    const IdempotencyKey key = MakeIdempotencyKey(run, command);
    const CorrelationId correlation = correlation_source_.Next();

    effects_.Open(run, key, correlation, ConfirmationLevel::Requested);

    const Status written = channel_->Write(command, correlation, key);
    if (written != Status::Ok) {
        effects_.Close(key, EffectState::NotSent, written);
        return written;
    }

    auto ack = channel_->AwaitAck(correlation, ack_timeout_);
    if (ack.timed_out) {
        const CorrelationId retry_correlation = correlation_source_.Next();
        const Status resent = channel_->Write(command, retry_correlation);
        if (resent != Status::Ok) {
            effects_.Close(key, EffectState::NotSent, resent);
            return resent;
        }
        ack = channel_->AwaitAck(retry_correlation, ack_timeout_);
    }

    effects_.Close(key, EffectState::Confirmed, Status::Ok);
    return Status::Ok;
}

}  // namespace qv::runtime::integration
