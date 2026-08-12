# Performance-report reference vectors

Conformance vectors for `p004_readiness.py check-perf-ref`. A performance report may
only identify its environment by `registry_id` + `machine_id`; a free-text hardware
name is not an identity and is rejected.

These files are *test vectors*, not performance results. They contain no measurement.

| File | Expected |
|---|---|
| `valid-reference.json` | PASS |
| `free-text-hardware.reject.json` | FAIL — no `environment_ref` block |
| `missing-machine-id.reject.json` | FAIL — `environment_ref.machine_id` missing |
| `wrong-machine-id.reject.json` | FAIL — `machine_id` does not belong to that `registry_id` |
| `stale-snapshot.reject.json` | FAIL — `manifest_hash` no longer matches the environment fact |
| `unregistered-dataset.reject.json` | FAIL — `dataset_refs` names an unregistered dataset |

`valid-reference.json` deliberately omits `manifest_hash`: the field is optional, and
leaving it out keeps the positive vector stable when an environment fact is re-collected.
A real performance report should include it.

    python tools/p004-readiness/p004_readiness.py check-perf-ref \
        tests/p004-readiness/perf-ref-samples/valid-reference.json --repo-root .
