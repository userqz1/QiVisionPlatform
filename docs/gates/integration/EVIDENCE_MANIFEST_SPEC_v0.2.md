# QiVision Evidence Manifest v0.2

Schema identifier: `qivision.evidence-manifest/2`

## Purpose

Evidence Manifest v2 binds a Work Item's audited subject commit to evidence files that are added in one or more later evidence-envelope commits. It removes the impossible v1 requirement for a tracked Manifest to contain the hash of the same commit that contains that Manifest, without weakening commit, path, artifact, or clean-worktree checks.

Version 2 does not change `qivision.evidence-manifest/1`. A v1 Manifest continues to use `builder_commit` and the v1 validation rules in [`EVIDENCE_MANIFEST_SPEC_v0.1.md`](./EVIDENCE_MANIFEST_SPEC_v0.1.md).

## Commit model

- `audited_commit` is the full Git commit ID of the Builder/subject state whose source, tests, contracts, Work Item, and other non-evidence changes are being audited.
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
  "audited_commit": "full-40-character-git-sha",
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
3. `audited_commit` is a full 40-character hexadecimal commit ID that exists in the repository.
4. `audited_commit` differs from and is an ancestor of the current evidence-envelope HEAD.
5. Every commit in `audited_commit..HEAD` has exactly one parent, and every path that each commit touches is inside `artifacts/evidence/<work_item>/`. The checker examines each commit rather than only the final tree diff, and disables rename detection so both an old and a new path are evaluated.
6. The canonical Manifest path must be added or changed after `audited_commit`. At the current HEAD it is a regular tracked file. `git status` and an attribute-aware `git diff HEAD` must show that the index/worktree has no semantic change relative to HEAD; platform checkout bytes such as CRLF are not evidence authority.
7. Every artifact path is repository-relative, remains inside the same derived envelope root, and is a regular tracked file in the current HEAD. Its declared SHA-256 is calculated over the exact committed bytes returned for `HEAD:<path>` by `git cat-file`, not over platform-dependent checkout bytes.
8. The Manifest cannot list itself as an artifact. This avoids moving the self-reference problem from a commit hash to a file hash.
9. Artifact IDs and paths are unique, SHA-256 values use 64 uppercase hexadecimal characters, and each value matches the canonical Git blob bytes stored at the current HEAD.
10. The entire worktree is clean. Tracked modifications and non-ignored untracked files BLOCK. An ignored local build directory is not evidence unless explicitly declared and tracked.
11. Artifact/check/acceptance completeness, PASS evidence references, command/exit-code requirements, and BLOCK/NOT_VERIFIED reasons are validated exactly as for v1.

## Required negative cases

Governance tests must prove that v2 blocks at least: a missing commit, a non-ancestor commit, `audited_commit == HEAD`, any evidence-envelope change outside the derived root, a change outside the root that is later restored, an envelope merge commit, an untracked Manifest, an untracked artifact, an artifact hash mismatch, a dirty worktree, a non-canonical Manifest path, a self-listed Manifest, and an attempted free-form path override.

## Evidence boundary

Passing v2 proves that the current HEAD contains an immutable, path-confined, hash-checked evidence envelope for the named audited commit. It does not prove semantic sufficiency, Reviewer PASS, Human Approval, or that a command was honest merely because a log says it passed. Those decisions remain independent review work.
