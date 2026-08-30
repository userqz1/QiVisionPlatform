# WI-PEP8-C-WORKBENCH-001 — Formal Product Composer

| field | value |
|---|---|
| status | IMPLEMENTED · BUILDER SELF-VERIFIED · AWAITING INDEPENDENT REVIEW |
| baseline | `main@40f18c5fa16532167a04f40ba1e99a03c96c604c` |
| decision | DR-PEP-016 / PEP8-C only |
| builder | Codex |
| branch | `codex/pep8-workbench-composer-001` |

## 1. Objective

Implement the formal Workbench Product Composer over the six approved Product Assembly APIs. The
page must edit only Product Component instances, typed parameters, approved relations and the
closed Product UI model. Catalog identity, validation, dependency resolution and persistence remain
owned by `IForgeApplication`; the Workbench must not reproduce those rules.

This card does not implement Runtime Workflow, Camera Viewer, third-party production payloads, raw
XAML/script/assembly loading, PEP8-D–G, merge or remote push.

## 2. Write set

The approved primary write set is:

- `pep-dotnet/src/QiVision.Pep.Workbench/ProductComposer/**`;
- `pep-dotnet/src/QiVision.Pep.Workbench/Views/**`;
- `pep-dotnet/src/QiVision.Pep.Workbench/Themes/**`;
- `pep-dotnet/tests/QiVision.Pep.Workbench.Conformance/**`;
- this Work Item.

Three existing Workbench files omitted by the path-level list in the start-closure card require a
minimal product wiring extension: `Gateway/IWorkbenchGateway.cs`, `Gateway/WorkbenchForgeGateway.cs`
and `ViewModels/ShellViewModel.cs`. The Gateway additions are exact one-to-one forwards for the six
already-approved Application operations; the Shell change registers one formal page. Creating a
second Application entrance instead would violate DR-PEP-016, so no private adapter or mirrored DTO
is introduced. `RenderGates.cs` is adjusted only to include the new formal page in the existing
theme/keyboard/virtualization gates and to avoid rereading one immutable Snapshot per theme.

Protected Contracts, Domain identity, Application implementation, Catalog/Validator/Resolver,
Storage, approved Schema/Golden/registries, Decisions, root solution and product repositories are
not modified.

## 3. Implemented semantics

- The sole Workbench Gateway maps all 32 `IForgeApplication` operations one-to-one, including the
  six Product Assembly operations. ViewModels do not access modules, Stores or filesystem paths.
- The component browser is a virtualized list of exact public Component Bundles bound to Product
  Catalog Snapshot v2. Snapshot change invalidates the cache; mismatch is displayed as `Stale` and
  is never silently rebound to current.
- Parameter controls are generated from the frozen Parameter Schema using a closed total mapping:
  boolean, integer, number, string, enum, resource-reference and secret-reference. Adding an
  ordinary parameter vector does not add a View/XAML/ViewModel branch.
- Editor Hints affect group/order/help and a whitelisted suggested editor only. Removing hints does
  not change semantic bytes or defaults.
- Local checks report only input-format feedback. Authoritative findings and the minimal conflict
  set come from Application validation/resolution responses.
- Save uses the public conditional Assembly save and reopens the result through the Gateway. Dirty,
  read-only, stale, error and load-generation behavior use the existing formal Workbench state
  system.
- Product UI editing is closed to Page/Region/Widget/Binding contract objects. No XAML, script,
  command text, assembly path, reflection type or arbitrary executable payload is accepted.

## 4. Required Conformance

- mechanical 32-to-32 Application/Gateway coverage;
- seven parameter kinds are total, deterministic and hint-independent semantically;
- real file Catalog → public Gateway → Composer → validate/save/reopen round trip;
- Catalog mutation after load produces a stable stale result without private re-resolution;
- eleven formal pages render in both themes;
- declarative keyboard reachability and both controlled negative mutations remain effective;
- a real 1,000-Component catalog is loaded through the public API and the Composer list realizes at
  most 200 containers at the top and middle viewport;
- Release root build, formal executable regression, formatting and write-set audit.

## 5. Evidence status

Evidence is Builder self-verification only. It must not be described as independent Reviewer PASS.
The 1,000-Component render gate is intentionally a heavy integrity test: its file Catalog validates
the requested Snapshot before and after every page. Its budget is not a product latency promise.

| evidence | result |
|---|---|
| Workbench Conformance | `34/34 PASS` |
| Product Composer round trip | real file Catalog → public Gateway → validate/save/reopen/stale `PASS` |
| render | `11 pages × 2 themes = 22 PNG`, all layout and rasterization complete |
| Composer virtualization | `1000` real components; `12` top / `11` mid-scroll containers, bound `200` |
| existing capability virtualization | `1003` capabilities; `19` top / `18` mid-scroll containers |
| keyboard | `11/11` pages; severed-host and degraded-mark negative controls both fail as required |
| Release solution build | `0 warning / 0 error` |
| formal executable regression | `28` suites, `313/313 PASS` |
| formatting / patch integrity | both changed projects `dotnet format --verify-no-changes`; `git diff --check` PASS |

This is Builder self-verification, not independent Reviewer PASS. It does not authorize merge or
unlock PEP8-D–G.

## 6. NOT_VERIFIED and retained boundaries

- real-display appearance across DPI/ClearType/GPU combinations;
- screen-reader announcement order;
- pointer hit testing and long-session interaction;
- production latency or throughput (no approved budget);
- any PEP8-D–G behavior.

The page and visual language remain implementation candidates, not a frozen external visual spec.
