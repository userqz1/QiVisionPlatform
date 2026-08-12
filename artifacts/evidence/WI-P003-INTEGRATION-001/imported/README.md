# Imported historical logs — SUPERSEDED, not evidence for this branch

Produced by `claude/wi-p003-001@d7c252c` before this migration, kept for provenance only.

| File | Status | Why superseded |
|---|---|---|
| `validate-run.txt` | superseded | Records `manifest_sha256=a054145…`, the pre-migration corpus in which every seed still declared `contract_status: "candidate"`. The current corpus hashes to `0de0907…`. |
| `summarize-run.txt` | superseded | Predates the anonymised `case_id` result path and the `--anon-map` argument. |

The `a054145…` hash is still useful as a migration checkpoint: running `validate` on the
imported corpus *before* the status rewrite reproduced it exactly, which is what shows the
migration started from the recorded source state rather than from a re-derived one.

Current verification for this Work Item is the sibling `*.log` files in
`artifacts/evidence/WI-P003-INTEGRATION-001/`, hash-bound by
`docs/gates/review-eval/P003_EVIDENCE_MANIFEST.json`.

The originals remain recoverable from `claude/wi-p003-001`, which this Work Item does not
modify.
