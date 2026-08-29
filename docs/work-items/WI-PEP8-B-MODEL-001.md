# WI-PEP8-B-MODEL-001 — Product Assembly Model

| field | value |
|---|---|
| status | IMPLEMENTED · BUILDER SELF-VERIFIED · AWAITING INDEPENDENT REVIEW |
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

- Product Catalog / repository Conformance: `2/2 PASS`.
- Composition validation / resolution Conformance: `3/3 PASS`, including two instances sharing one
  Parameter Schema.
- Six-operation Host integration across restart: `1/1 PASS`.
- Release root solution build: `0 warning / 0 error`.
- Existing PEP contract regression: `68/68 PASS`; Workbench B-to-C transition regression:
  `32/32 PASS`; CLI transition regression: `9/9 PASS`. The six Product Assembly Composer operations
  are present on `IForgeApplication`, absent from the pre-Composer Workbench Gateway, and exempt
  from CLI command coverage without changing either product frontend.
- Full formal executable regression: `28` suites, `306/306 PASS`.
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
