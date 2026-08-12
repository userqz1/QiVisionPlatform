# P-004 readiness projection

The single derived readiness source for Gate A P-004 (`REM-009` §1). It computes
status from the registered facts and stores none of its own.

    docs/gates/environment/manifests/**  ─┐
                                          ├─► p004_readiness.py ─► docs/gates/preparation/P004_READINESS.{md,json}
    tests/data-manifests/**              ─┘

## What this layer may and may not hold

* **May** hold: requirement definitions, references (`registry_id` / `machine_id`,
  `dataset_id` + `manifest_hash`), derived status, blocking reasons, evidence
  references and independent-review records.
* **May not** hold: a second copy of any machine configuration, dataset content or
  payload hash. If a value is a fact, it lives in the fact layer and is referenced.

`requirements.json` states *what Gate A needs*. It contains no machine values and no
dataset values — only predicates over the facts.

## Commands

    # recompute and write the report (this is the only writer of P004_READINESS.*)
    python tools/p004-readiness/p004_readiness.py derive --repo-root .

    # fail if the committed report drifted from the facts or was hand-edited
    python tools/p004-readiness/p004_readiness.py check --repo-root .

    # fail if any reference does not resolve, or a READY has no valid attestation
    python tools/p004-readiness/p004_readiness.py xref --repo-root .

    # fail if a second fact authority or fact template appears
    python tools/p004-readiness/p004_readiness.py authority --repo-root .

    # a performance report must cite registry_id + machine_id, not a hardware name
    python tools/p004-readiness/p004_readiness.py check-perf-ref \
        tests/p004-readiness/perf-ref-samples/valid-reference.json --repo-root .

    # negative + positive control suite
    python -m unittest discover -s tools/p004-readiness -p "test_*.py"

## Two orthogonal state axes

| Axis | Values | Written by |
|---|---|---|
| Source fact state | `observed` `declared` `not_recorded` `planned` `generated` `real` | collectors, generators |
| Derived Gate state | `DRAFT` `BLOCKED` `NOT_VERIFIED` `READY` `NOT_APPLICABLE` | this tool only |

A derived state never writes back onto a fact, and `synthetic` is never rewritten
as `real`.

## Invariants the tool enforces

1. A required field that is `not_recorded` forces `BLOCKED`, whatever else is true.
2. A `planned` dataset forces `BLOCKED`: there is no payload to hash.
3. A `*.template.json` shell carries no `machine_id`, so it can never resolve as a
   machine — filling its fields in does not change that.
4. A fact with no valid non-Builder attestation reaches `NOT_VERIFIED` at best.
5. An attestation pins the fact's `manifest_hash`; if the fact changes afterwards
   the attestation stops counting.
6. Aggregation takes the most conservative row. `NOT_APPLICABLE` is excluded, never
   counted as a pass, and must come from an explicit Gate scope decision or waiver.
7. Exact matrix sizes: a 5 M cloud does not satisfy the 3 M requirement.

## Adding a requirement

Edit `requirements.json` and re-run `derive`. Do not add machine or dataset values
to it — express the need as a predicate and let the fact layer answer it.
