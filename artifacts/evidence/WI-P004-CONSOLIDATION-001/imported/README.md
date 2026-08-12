# Imported historical logs — SUPERSEDED, not evidence for this branch

These files were produced by the source branches before the P-004 consolidation.
`REM-009` §3.1 / §3.2 require the source `evidence/` directories to move into the
Evidence Pack and to stop acting as a second source of truth. They are kept here for
provenance only.

| File | Source | Status |
|---|---|---|
| `environment/collect-windows-run.txt` | `claude/wi-p004-001@dc25990` | superseded |
| `environment/collect-linux-syntax.txt` | `claude/wi-p004-001@dc25990` | superseded |
| `environment/validate-run.txt` | `claude/wi-p004-001@dc25990` | superseded |
| `test-data/payload-hashes-v0.2.txt` | `claude/wi-p004-002-clean@5afceeb` | superseded |
| `test-data/validate-run-v0.2.txt` | `claude/wi-p004-002-clean@5afceeb` | superseded |

**Why superseded.** The environment logs describe runs against manifest schema `1.0`,
which used `machine_label` as the machine identity. That schema no longer exists, so
those runs are not reproducible on this branch and must not be read as current
verification. The test-data logs predate `read_replay.py` and the consolidated
check set.

Current verification for this Work Item is the sibling `*.log` files in
`artifacts/evidence/WI-P004-CONSOLIDATION-001/`, hash-bound by
`docs/gates/preparation/P004_EVIDENCE_MANIFEST.json`（历史v1记录，不是当前合并候选权威）；当前权威为同一Evidence根下的`evidence-manifest.json`（v2）。

The originals remain recoverable from the source branches, which this Work Item does
not modify.
