# Test-data generation

Deterministic synthetic test data and dataset manifests for QiVision Gate A.
This is the **single authority** for test-data facts (`REM-009` §3.2); no second
dataset schema and no YAML test-data fact template exist.

Fact index: `docs/gates/test-data/TEST_DATA_REGISTRY.md`.
Derived readiness: `docs/gates/preparation/P004_READINESS.md` (not written here).

## Scope limits

* NOT the QiVision Recording Format and NOT a platform data encoding. Point/image
  payloads use `interim-test-encoding-v0`; Replay uses the registry-only
  `interim-test-replay-index-v0`. Neither may be promoted without its own specification.
* Everything generated here is SYNTHETIC. It must never be presented as real device
  output, real accuracy evidence or real performance evidence.
* Field semantics follow Data Contract CANDIDATE clauses (DC-1 ~ DC-14), which are NOT
  approved. Every manifest carries `revalidation_required: true`.

## Determinism

The PRNG is an explicit SplitMix64 implemented in `generate_testdata.py`, not Python's
`random`. Reproducibility is guaranteed only for the registered generator version,
parameters, seed and execution environment. Point-cloud geometry uses platform libm;
Windows/Linux byte identity remains `NOT_VERIFIED` until both hashes are recorded.

## Commands

    # small sample, payload committed
    python generate_testdata.py pointcloud --dataset-id <id> --width 64 --height 48 \
        --field-set xyz --seed 1001 --organized --invalid-ratio 0.08 \
        --out <payload> --payload-uri repo:<path> --committed-to-git \
        --manifest <manifest.json>

    # byte budget only, generates nothing
    python generate_testdata.py plan --width 2000 --height 1500 --field-set xyz --organized

    # manifest for a large dataset, payload NOT generated
    python generate_testdata.py plan-manifest --dataset-id <id> ... --manifest <manifest.json>

    # deterministic multi-frame 2D Replay fixture (minimum two frames)
    python generate_testdata.py replay2d --dataset-id <id> --width 64 --height 48 \
        --frame-count 4 --interval-ns 10000000 --seed 7001 \
        --frames-dir <payload-directory> --frames-uri-prefix repo:<payload-directory> \
        --index <index.json> --index-uri repo:<index.json> --committed-to-git \
        --manifest <manifest.json>

    # validate manifests (schema + licence/provenance + hash)
    python validate_datasets.py --dir tests/data-manifests/smoke \
        --dir tests/data-manifests/large --repo-root .

    # read a Replay back and recompute its structural summary FROM THE FRAME BYTES
    python read_replay.py tests/data-manifests/smoke/smoke-replay-2d-mono8.json --repo-root .

    # validator / generator / reader regression tests, including negative Replay tests
    python -m unittest discover -s tools/testdata-generation -p "test_*.py"

## Do not

* Do not commit large payloads. Only manifests, the generator and small smoke samples
  belong in Git; large payloads live behind a controlled artifact URI.
* Do not write local absolute paths into a manifest.
* Do not relabel generated data as `source_kind: real` — the validator rejects it.
* Do not use these datasets as formal Conformance evidence before DC v1.0 is approved.
