# WI-PEP8-B-MODEL-001 — Product Assembly Model

| field | value |
|---|---|
| status | IMPLEMENTED · REVIEW FINDINGS FIXED · AWAITING LIMITED RE-REVIEW |
| baseline | `main@e573a03b154c7f48d5154bd1dbdf12305df54e31` |
| decision | DR-PEP-016 / PEP8-B only |
| builder | Codex |

## 1. Objective

Implement the approved Product Component catalog, atomic Product Assembly Revision repository,
assembly validator/resolver, and the six real `IForgeApplication` operations. This card does not
implement Workbench Composer, Runtime Workflow, Camera Viewer, or third-party production payloads.

## 2. Write set

The production write set is exactly the PEP8-B set recorded by
`WI-PEP8-BC-START-CLOSURE-001`: the three new B modules and their Conformance projects, Product
Assembly application integration, this card, and root solution registration. The Architecture
Owner separately authorized narrow B4 compatibility updates in the PEP contract, Workbench and CLI
Conformance projects. Those updates only assert the B-to-C transition boundary and forward the six
read-only Application calls in a recording test adapter; CLI and Workbench product code remain
unchanged. `pep-dotnet/contracts/**`, Product Composition domain contracts, Runtime and product
repositories are protected.

## 3. Required semantics

- Catalog Snapshot v2 is computed only from the seven approved asset kinds and is byte stable.
- Component reads return exact Manifest, Parameter Schema and optional Editor Hints bundles.
- Product Assembly save is one file-backed, crash-safe, conditional Revision Bundle replacement.
- Validation reports closed, stable findings without selecting versions or generating defaults.
- Resolution performs deterministic exact-version dependency closure, conflict detection and full
  default expansion, then passes the PEP8-A verified-resolution gate.
- The sole `IForgeApplication` exposes all six approved operations; save is idempotent and stale
  Catalog snapshots fail with `PEP.RESOLVER.INPUT_INTEGRITY` / `product_catalog_snapshot_mismatch`.

## 4. Verification

Builder verification must include module Conformance, vertical model integration, Release solution
build, existing regression suites, write-set audit and a clean worktree. It must not be described as
an independent Reviewer PASS.

## 5. Builder progress

- Product Catalog / repository Conformance: `4/4 PASS`, including mid-read Catalog mutation rejection
  and immutable audit-byte binding for one Assembly Revision.
- Composition validation / resolution Conformance: `6/6 PASS`, including two instances sharing one
  Parameter Schema, frozen value-rule reuse and Catalog mutation during Resolve.
- Six-operation Host integration across restart: `1/1 PASS`.
- Release root solution build: `0 warning / 0 error`.
- Existing PEP contract regression: `68/68 PASS`; Workbench B-to-C transition regression:
  `32/32 PASS`; CLI transition regression: `9/9 PASS`. The six Product Assembly Composer operations
  are present on `IForgeApplication`, absent from the pre-Composer Workbench Gateway, and exempt
  from CLI command coverage without changing either product frontend.
- Full formal executable regression: `28` suites, `311/311 PASS`.
- Product Assembly save uses the additive `OperationKind.ProductAssemblySave` durable idempotency
  partition authorized by the Architecture Owner. Missing keys and audit-actor mismatch are rejected;
  same key + same request replays the first canonical response across Host restart; same key + changed
  request returns `PEP.IDEMPOTENCY.CONFLICT` with zero visible Assembly write. The Operation Event and
  application machine Schema allow-lists are unchanged.
- Release root solution build: `0 warning / 0 error`; `dotnet format --verify-no-changes` and
  `git diff --check`: PASS.
- No PEP8-C Composer, PEP8-D～G, Runtime Workflow, Camera Viewer, third-party package, merge or
  remote push is included. This evidence is Builder self-verification, not an independent Reviewer
  PASS.

## 6. Independent review findings and repair

The first independent review of `main@e573a03b..5d9c92a` returned `BLOCK` with four P1 findings.
This branch now contains a focused repair candidate for limited re-review:

- **RV-PEP8B-P1-01**: `SaveProductAssemblyAsync` now owns first creation, including concurrent
  create convergence and durable replay across Host restart. Integration no longer seeds the
  repository through its Port.
- **RV-PEP8B-P1-02**: repository create and conditional-save paths bind one Assembly Revision to
  one exact canonical stored document. Exact replay is zero-write idempotent; equal revision with
  different actor/time audit bytes fails closed with zero durable change.
- **RV-PEP8B-P1-03**: Validator checks every supplied parameter override by reusing the frozen
  PEP8-A verified-resolution value rules. Kind, integer range, enum membership and string
  constraints produce stable `parameter_value_constraint` findings at exact parameter paths;
  Resolver returns a deterministic conflict instead of leaking an application transition error.
- **RV-PEP8B-P1-04**: Catalog list, Validator and Resolver recheck the requested Catalog Snapshot
  after completing their reads. Controlled mid-read mutation tests prove an old Snapshot ID cannot
  label new Catalog content. Resolver dependency paging also rejects repeated cursors.

These are Builder repairs and self-verification evidence only. They are not an independent
Reviewer `PASS`, do not authorize merge, and do not unlock PEP8-C or PEP8-D～G.

The limited re-review of `5d9c92a..a657b69` closed P1-02 through P1-04 but found one remaining
P1-01 serialization window: a first-create request whose initial read occurs after the winner has
already committed could be rejected by the all-zero expected revision before exact replay was
recognized. The follow-up repair moves exact same-revision/same-byte replay ahead of expected-
revision CAS in the repository. Controlled tests now cover both a deliberately late sequential
first-create request and recovery from `Assembly committed + idempotency entry still pending` across
Host restart. This follow-up remains Builder self-verification pending a final limited re-review.
