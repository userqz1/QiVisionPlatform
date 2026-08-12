# QiVision Evidence Manifest v0.2

Schema identifier: `qivision.evidence-manifest/2`

## Purpose

Evidence Manifest v2 binds a Work Item's audited subject commit to evidence files that are added in one or more later evidence-envelope commits. It removes the impossible v1 requirement for a tracked Manifest to contain the hash of the same commit that contains that Manifest, without weakening commit, path, artifact, or clean-worktree checks.

Version 2 does not change `qivision.evidence-manifest/1`. A v1 Manifest continues to use `builder_commit` and the v1 validation rules in [`EVIDENCE_MANIFEST_SPEC_v0.1.md`](./EVIDENCE_MANIFEST_SPEC_v0.1.md).

## Commit model

- `audited_commit` is the complete Git object ID of the Builder/subject state whose source, tests, contracts, Work Item, and other non-evidence changes are being audited. Its length is determined by the repository object format (`sha1` or `sha256`), never hard-coded.
- The evidence-envelope HEAD is the worktree `HEAD` observed by the governance checker. It contains the Manifest and every declared artifact but is deliberately not stored inside the Manifest.
- `audited_commit` must exist and must be a strict ancestor of the evidence-envelope HEAD. Equality is invalid.
- Every path touched by every commit in `audited_commit..HEAD`, including a path later restored and both sides of a rename, must be under the mechanically derived envelope root `artifacts/evidence/<work_item>/`. Evidence-envelope commits must be a linear, single-parent chain; merge commits are not accepted.
- The allowed envelope root is not configurable by a Manifest field. Version 2 rejects undeclared top-level properties, so fields such as `allowed_paths`, `evidence_root`, or `envelope_paths` cannot widen the boundary.

The canonical Manifest location is:

```text
artifacts/evidence/<work_item>/evidence-manifest.json
```

The repository may ignore `/artifacts/` for ordinary local output. A v2 Manifest and its declared artifacts are evidence records and therefore must be explicitly added to Git.

## Shape

```json
{
  "schema_version": "qivision.evidence-manifest/2",
  "work_item": "WI-EXAMPLE-001",
  "audited_commit": "full-git-object-id-for-this-repository",
  "artifacts": [
    {
      "id": "unit-log",
      "path": "artifacts/evidence/WI-EXAMPLE-001/unit.log",
      "sha256": "UPPERCASE_SHA256"
    }
  ],
  "required_checks": [
    {
      "id": "REQ-UNIT",
      "kind": "command",
      "command": "exact command line",
      "exit_code": 0,
      "status": "PASS",
      "evidence_ids": ["unit-log"]
    }
  ],
  "acceptance": [
    {
      "id": "AC-01",
      "status": "PASS",
      "evidence_ids": ["unit-log"]
    },
    {
      "id": "AC-02",
      "status": "NOT_VERIFIED",
      "reason": "Independent semantic review has not run"
    }
  ]
}
```

## Validation rules

All v1 artifact/check/acceptance rules remain required, with `audited_commit` replacing `builder_commit` for v2. In addition, the checker must enforce all of the following:

1. The Manifest has exactly the six top-level properties shown above and uses `qivision.evidence-manifest/2`.
2. `work_item` matches the Work Item table ID and is a canonical uppercase identifier made only from letters, digits, and hyphen-separated segments.
3. The checker obtains the storage object format with `git rev-parse --show-object-format=storage`. `audited_commit` is a complete lowercase hexadecimal commit ID of the corresponding length (40 for SHA-1, 64 for SHA-256) and exists as a commit in the repository. Unsupported or unreadable object formats fail closed.
4. `audited_commit` differs from and is an ancestor of the current evidence-envelope HEAD.
5. Every commit in `audited_commit..HEAD` has exactly one parent, and every path that each commit touches is inside `artifacts/evidence/<work_item>/`. The checker examines each commit rather than only the final tree diff, and disables rename detection so both an old and a new path are evaluated.
6. The canonical Manifest path must be added or changed after `audited_commit`. At the current HEAD it has mode `100644` or `100755` and type `blob`. When a Manifest path exists at HEAD, the checker reads, strictly UTF-8 decodes, parses, and selects the schema version exclusively from that committed blob, whether it declares v1, v2, or an unsupported value. Checkout bytes never supply or override tracked Manifest semantics; a clean/smudge filter therefore cannot select, upgrade, or downgrade the validator. Invalid UTF-8, invalid JSON, an unsupported schema, a non-regular blob, or any Git/process failure produces `EVIDENCE-003 BLOCK` rather than an uncaught exception. The sole compatibility exception is a checkout v1 Manifest whose path has no entry at HEAD: this isolated legacy path strictly UTF-8 decodes the checkout and retains v1 validation. Invalid UTF-8/JSON, an untracked v2 or unknown-version Manifest still blocks, and no failure other than a confirmed absent HEAD path may enter the compatibility path.
7. Every artifact path is repository-relative, remains inside the same derived envelope root, and resolves literally to a regular tracked blob in the current HEAD. Its declared SHA-256 is streamed over the exact committed blob bytes returned by `git cat-file`, not over platform-dependent checkout bytes. UTF-8 or non-ASCII path components, spaces, binary NUL bytes, and large blobs do not change this rule.
8. The Manifest cannot list itself as an artifact. This avoids moving the self-reference problem from a commit hash to a file hash.
9. Artifact IDs and paths are unique, SHA-256 values use 64 uppercase hexadecimal characters, and each value matches the canonical Git blob bytes stored at the current HEAD.
10. The entire index/worktree is clean according to Git. Tracked modifications and non-ignored untracked files BLOCK. Attribute-aware `git diff HEAD` is used only to prove clean checkout/index state; it does not define Manifest semantics or artifact hashes. An ignored local build directory is not evidence unless explicitly declared and tracked.
11. Artifact/check/acceptance completeness, PASS evidence references, command/exit-code requirements, and BLOCK/NOT_VERIFIED reasons are validated exactly as for v1.

## Required negative cases

Governance tests must prove that v2 blocks at least: a missing commit, a non-ancestor commit, `audited_commit == HEAD`, any evidence-envelope change outside the derived root, a change outside the root that is later restored, an envelope merge commit, an untracked Manifest, an untracked artifact, an artifact hash mismatch, a dirty worktree, a non-canonical Manifest path, a self-listed Manifest, an attempted free-form path override, invalid Manifest UTF-8/JSON, and clean/smudge route attacks. Route tests must cover HEAD unknown to checkout v1/v2, HEAD v1 to checkout v2, and HEAD v2 to checkout v1; only the HEAD version may select the validator. Tests for equality, untracked artifact, self-list, outside-root, and unknown-to-v1 routing must isolate one target failure and prove that changing only that target flips the result to PASS.

Positive tests must also cover non-ASCII and spaced artifact paths, binary NUL data, streaming of a multi-megabyte blob, and a real SHA-256 repository when the installed Git supports it. Lack of SHA-256 repository support is reported as `NOT_VERIFIED`; the implementation must still derive and accept the object format rather than reject every non-40-character OID.

## Three-layer attestation boundary

Evidence closure has three non-recursive layers:

1. **Subject/Builder commit** — `audited_commit`; contains every source, test, specification, and Work Item change being reviewed, but not evidence that claims to validate a future commit.
2. **Evidence-envelope commit** — a strict descendant whose intervening history touches only `artifacts/evidence/<work_item>/**`; contains this Manifest and its hash-bound artifacts. Checks that require the final envelope commit itself remain `NOT_VERIFIED` inside the envelope.
3. **External Reviewer/CI attestation** — an independently immutable Review Report, PR check, signed attestation, or equivalent record that names the complete evidence-envelope commit OID. It may close final-envelope validation, `EVIDENCE-002`, or Reviewer PASS externally. It must not be written back into the same envelope and must not create a second recursive Manifest.

If repository policy later stores an external attestation in Git, that record belongs to a separately governed integration/review workflow which explicitly references the already immutable envelope commit; it does not retroactively become part of the envelope it attests.

## Evidence boundary

Passing v2 proves that the current HEAD contains an immutable, path-confined, hash-checked evidence envelope for the named audited commit. It does not prove semantic sufficiency, Reviewer PASS, Human Approval, or that a command was honest merely because a log says it passed. Those decisions remain independent layer-3 attestation work.
