# QiVision Review Eval

Seed-defect corpus used to calibrate AI Reviewers before widening their authority.

Authority: `docs/architecture/QiVision_AI协作开发与审查规范_v0.1.md` §11 (Reviewer output
contract), §12 (seed categories), §14 (two-round BLOCK rule).
Gate document: `docs/gates/review-eval/REVIEW_EVAL_BASELINE.md`.

## Contract status

Every expected finding cites an **approved** clause and names the approving Decision
Record. DM-1~DM-16 are approved across `DR-DM-L-001`, `DR-DM-E-001` and `DR-DM-S-001`;
DC-1~DC-14 are approved across `DR-DC-S-001` and `DR-DC-T-001`.

`validate` enforces the pairing in both directions:

* `contract_status: "approved"` must cite a `DR-...` and must **not** still say
  `CANDIDATE` / `not approved` — that combination is stale status text and fails;
* `contract_status: "candidate"` must mark the clause as candidate / not approved.

A Decision Record's own exclusions still hold. `DR-DM-E-001` approves DM-6 and DM-10 but
explicitly does not approve a default persist-before-actuate, which is exactly what
SEED-004 expects a Reviewer to catch.

## Layout

    schema/     seed and result JSON Schemas
    seeds/      one directory per seed: seed.json + baseline/ + defect/   ← ANSWER SIDE
    packages/
      blind/    anonymised CASE-XXXXXXXX packages — the only tree you may hand over
      answer/   seed definitions, baselines and ANON_MAP.json — never hand over
    examples/   sample result files (EXAMPLE data, not measurements)
    tools/      review_eval.py + test_review_eval.py

## Anonymisation

A blind package is addressed by `CASE-` + `HMAC-SHA256(salt, seed_id)[:8]`. It contains
the defect source, a generic `PROMPT.md` and `BLIND_MANIFEST.json` (content hashes) —
and nothing else. The seed id, slug, coverage tag, category reference, title, expected
findings, severities, acceptable evidence, false-positive list, baseline and the
case-to-seed mapping stay on the answer side.

The separation is proved, not assumed: `package` scans the produced blind tree for every
one of those strings, in file contents *and* in paths, and fails if any appears.
`INDEX.json` is sorted by case id, so package order carries no seed ordering either.

Passing `--salt` changes every case id, which is what a real handover should do. The
default salt exists so the committed reference packages are reproducible by anyone.

## Commands

    python tools/review_eval.py validate

    python tools/review_eval.py package \
        --blind-out  tests/review-eval/packages/blind \
        --answer-out tests/review-eval/packages/answer [--salt <salt>]

    python tools/review_eval.py verify \
        --blind  tests/review-eval/packages/blind \
        --answer tests/review-eval/packages/answer

    python tools/review_eval.py summarize --results <resultsdir> \
        [--anon-map tests/review-eval/packages/answer/ANON_MAP.json]

    python tools/review_eval.py leak-sweep \
        --blind tests/review-eval/packages/blind

    python -m unittest discover -s tests/review-eval/tools -p "test_*.py"

Python 3 standard library only. Verified on Python 3.12.10 (Windows).

`validate` and `summarize` load and execute `seed.schema.json` and
`result.schema.json` respectively. Because this repository intentionally has no
third-party `jsonschema` dependency, `review_eval.py` implements only the controlled
subset currently used by those two files: `type`, `required`,
`additionalProperties` (boolean), `properties`, `enum`, `pattern`, `minItems`,
`items`, and `anyOf`, plus annotation keywords. This is not a general JSON Schema
Draft 2020-12 implementation. An unsupported keyword makes Schema loading fail rather
than being silently ignored.

`summarize` validates a complete result before identity resolution or aggregation.
An unreadable or Schema-invalid file is listed under `INVALID RESULTS`, excluded from
all counts and rates, and makes the command exit non-zero.

## Running a blind review

1. Hand the Reviewer **only** `packages/blind/CASE-XXXXXXXX/`.
2. The Reviewer reports a result carrying `case_id`, never `seed_id`.
3. Resolve and aggregate on the answer side with `summarize --anon-map`.

A result whose `case_id` is not in the map is reported as unresolved and excluded from
every rate. It is never counted as `missed`, and neither is an absent result file.

## Adding a seed

1. One primary root cause per seed. Do not stack unrelated flaws.
2. Every expected finding needs `contract_ref` (with its Decision Record),
   `observable_behaviour`, `required_correction` and `required_regression_test`.
3. Never write hints into `defect/` — `validate` fails the corpus on leak tokens.
4. Run `validate`, then `package`, then `verify`, and confirm the manifest hash and the
   committed packages change as expected.
