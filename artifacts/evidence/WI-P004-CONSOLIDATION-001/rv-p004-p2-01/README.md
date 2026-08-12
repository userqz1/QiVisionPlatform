# RV-P004-P2-01 fix run — Evidence NOT_VERIFIED

Full re-run of the P-004 check set after `generation_status` was made a required,
never-inferred field. All 13 checks pass; every log records its exact command and exit
code.

## Why this run is not bound to an Evidence Manifest

`docs/gates/preparation/P004_EVIDENCE_MANIFEST.json` documents commit `f639702` and is
deliberately **left alone** by this fix:

* re-binding it to the fix commit would hit the same fixed-point limitation the manifest
  already describes — a manifest cannot hash itself — and Codex owns that problem in
  Evidence Manifest v2;
* writing an `EVIDENCE-003 PASS` for this commit would be a fabricated result.

So this fix commit is honestly **Evidence NOT_VERIFIED**. Two artifacts named by the
`f639702` manifest — `P004_READINESS.md` and `P004_READINESS.json` — legitimately changed
here, because the smoke manifests gained a field and their canonical hashes moved. Running
the governance checker against the old manifest therefore reports an artifact hash
mismatch; `governance-evidence-known-gap.log` captures that state rather than hiding it.

`governance-scope.log` is the check that is meaningful for this commit: scope, protected
paths and Markdown links.

## Logs

| Log | Check |
|---|---|
| `env-validate.log` | environment manifest schema + sensitive scan + identity uniqueness |
| `collect-linux-syntax.log` | `bash -n` on the Linux collector (syntax only, never executed on Linux) |
| `data-validate.log` | dataset schema + licence/provenance + hash + explicit `generation_status` |
| `replay-read.log` | 2D Replay read-back and summary recomputation from frame bytes |
| `testdata-tests.log` | generator / validator / reader suite (12) |
| `readiness-derive.log` | derived projection |
| `readiness-check.log` | drift check |
| `readiness-xref.log` | cross-reference integrity |
| `readiness-authority.log` | single-authority check |
| `readiness-tests.log` | readiness suite (46, of which 9 are new for RV-P004-P2-01) |
| `perf-ref-valid.log` | performance reference positive vector |
| `perf-ref-rejections.log` | 5 rejection vectors, all must fail |
| `governance-scope.log` | governance scope / protected paths / Markdown |
| `governance-evidence-known-gap.log` | the known, unhidden Evidence gap described above |

The derived aggregate is unchanged at **BLOCKED**: this fix closes a silent-default hole,
it does not move any Gate state.
