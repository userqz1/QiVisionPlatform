#include <optional>
#include <string>

#include "qv/runtime/storage/artifact_store.hpp"

namespace qv::runtime::storage {

std::optional<ArtifactRef> ArtifactStore::Commit(RunId run, const Payload& payload) {
    const ChunkHandle chunk = WriteTemporaryChunk(payload);
    const Checksum sum = CloseAndChecksum(chunk);
    if (!CommitChunk(chunk, sum)) {
        run_store_.RecordRetention(run, payload.data_id, RetentionStatus::NotRetained,
                                   "chunk commit failed");
        return std::nullopt;
    }

    const Manifest manifest = BuildManifest(payload, sum);
    if (!PublishManifestAtomic(manifest)) {
        run_store_.RecordRetention(run, payload.data_id, RetentionStatus::NotRetained,
                                   "manifest publish failed");
        return std::nullopt;
    }

    ArtifactRef ref;
    ref.artifact_id = manifest.artifact_id;
    ref.content_hash = sum.value;
    ref.media_type = payload.media_type;
    ref.logical_size = payload.logical_size;

    run_store_.RecordRetention(run, payload.data_id, RetentionStatus::Committed, ref);
    catalog_.EnqueueIndexUpdate(manifest.artifact_id);
    return ref;
}

}  // namespace qv::runtime::storage
