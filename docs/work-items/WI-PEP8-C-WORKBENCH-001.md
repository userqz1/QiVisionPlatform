# WI-PEP8-C-WORKBENCH-001 — Formal Product Composer

| field | value |
|---|---|
| status | IMPLEMENTED · PRODUCT-EXIT SAME-ACTOR VERIFIED · READY FOR LOCAL MERGE |
| baseline | `main@40f18c5fa16532167a04f40ba1e99a03c96c604c` |
| decision | DR-PEP-016 / PEP8-C only |
| builder | Codex |
| branch | `codex/pep8-workbench-composer-001` |
| product-exit baseline | `main@ca4553dfb4fd363525c3624b82ea9721942712b8` |
| product-exit branch | `codex/pep8c-product-exit-001` |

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

The later product-level exit exercise explicitly extended this card by one internal Application
sample fixture: `ForgeBundledSampleCatalog.cs`. It adds only the five immutable Mock authoring
assets needed to make the already-approved public Composer path reachable on a fresh installation;
it does not change `IForgeApplication`, a public DTO, Schema, identity projection, Resolver rule,
Store, build, package or publish behavior. The matching Shell text, Composer choice presentation
and Conformance fixture are the only other implementation changes in that exit repair.

## 3. Implemented semantics

- The sole Workbench Gateway maps all 32 `IForgeApplication` operations one-to-one, including the
  six Product Assembly operations. ViewModels do not access modules, Stores or filesystem paths.
- The component browser is a virtualized list of exact public Component Bundles bound to Product
  Catalog Snapshot v2. The complete exact Snapshot is retained for Assembly identity binding;
  user filter text changes only the visible list. Snapshot change invalidates the cache; mismatch
  is displayed as `Stale` and is never silently rebound to current.
- A missing Assembly has a real first-create path. The user supplies exact Product Composition and
  Product UI Composition references; the Workbench uses the frozen `ProductDefinitionV02Migration`
  to migrate the existing v0.1 Definition into the Bundle-owned v0.2 document, reads both exact
  assets through the public Gateway and creates through `SaveProductAssemblyAsync`. It does not
  create a second v0.2 Definition repository or synthesize implicit/current asset choices.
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
- Product UI editing is closed to Shell Template/Page/Region/Widget/Binding contract objects, with
  add/edit/remove and durable save/reopen coverage for Page, Region and Widget. Widget type,
  binding kind and access use the closed contract enumerations. No XAML, script, command text,
  assembly path, reflection type or arbitrary executable payload is accepted.

## 4. Required Conformance

- mechanical 32-to-32 Application/Gateway coverage;
- seven parameter kinds are total, deterministic and hint-independent semantically;
- real file Catalog → public Gateway → Composer first-create → validate/save/reopen round trip;
- a display filter that hides the referenced Component must not affect exact Assembly binding;
- Page/Region/Widget/Binding add, edit, remove, save and reopen must preserve the closed model;
- Catalog mutation after load produces a stable stale result without private re-resolution;
- eleven formal pages render in both themes;
- declarative keyboard reachability and all three controlled negative mutations remain effective,
  including a loaded Composer save-action degradation;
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
| formal Release product-exit journey | fresh root → 13-asset Mock preparation → Definition → Assembly → invalid/valid parameter → save → normal exit → restart/reopen `PASS` |
| Product Composer round trip | first-create migration → public save → filter isolation → parameter/UI add/edit/remove → two save/reopen cycles → stale `PASS` |
| render | `11 pages × 2 themes = 22 PNG`, all layout and rasterization complete |
| Composer virtualization | `1000` real components; `12` top / `11` mid-scroll containers, bound `200` |
| existing capability virtualization | `1003` capabilities; `19` top / `18` mid-scroll containers |
| keyboard | `11/11` pages; Composer `40/40`; severed-host, generic degraded-mark and Composer-save degradation all fail as required |
| Release solution build | `0 warning / 0 error` |
| formal executable regression | `28` suites, `313/313 PASS` |
| formatting / patch integrity | both changed projects `dotnet format --verify-no-changes`; `git diff --check` PASS |

This is Builder self-verification, not independent Reviewer PASS. It does not authorize merge or
unlock PEP8-D–G.

## 6. Same-actor waiver closure

The Human Architecture Owner explicitly authorized Codex to continue the large goal, perform the
remaining review itself and make the local merge decision while the owner was away. This is a
same-actor Builder/Reviewer/Integrator waiver for this PEP8-C closure only. The outcome below is
therefore **not** an independent Reviewer PASS.

The same-actor semantic review of the original implementation identified four reproducible P1
findings; all four are closed in the final candidate:

1. first Assembly creation existed only in test setup — closed by the explicit-reference,
   frozen-migration, public-save journey and a stale first-create caller convergence scenario;
2. display filtering was also used for Assembly identity binding — closed by retaining the full
   Snapshot for binding and applying filtering only to `AvailableComponents`;
3. Product UI editing added fixed Page/Widget shapes only — closed by full closed-field editing and
   Page/Region/Widget add/remove with durable two-step save/reopen evidence;
4. keyboard evidence covered only the refresh action — closed by 40 declared loaded-state Composer
   actions, the first-create state gate and a Composer-specific controlled degradation.

No P0/P1 remains in the approved PEP8-C scope. The merge decision may be made under the Human
waiver after tree identity and clean-worktree checks. Remote push and PEP8-D–G remain prohibited.

## 7. NOT_VERIFIED and retained boundaries

- real-display appearance across DPI/ClearType/GPU combinations;
- screen-reader announcement order;
- pointer hit testing and long-session interaction;
- production latency or throughput (no approved budget);
- any PEP8-D–G behavior.

The page and visual language remain implementation candidates, not a frozen external visual spec.

## 8. Product-level exit acceptance

The formal executable was rebuilt and exercised against a brand-new data root instead of the
repository-seeded Conformance fixture. The first run exposed a real product blocker: the explicit
Mock preparation action installed only the eight pre-PEP8 assets, so Product Composer had no
Product Component, Product Composition or Product UI Composition to select. The automated round
trip had passed because its test fixture privately seeded those resources.

The blocker is closed without adding a private Composer path:

- the explicit Mock action now installs 13 immutable assets, including the five PEP8 authoring
  assets required by the same public Catalog and Gateway used by the formal Workbench;
- first-create presents exact Product Composition and Product UI identities from public Catalog
  pages instead of requiring users to copy six opaque identity fields by hand; a sole exact
  immutable choice is selected automatically, while multiple choices require an explicit user
  selection and are never interpreted as implicit current;
- the real first-use Conformance scenario now creates and reopens the first Assembly without any
  repository preseed.

The product journey was then run manually in the formal Release executable with
`--internal-pilot` on a fresh root:

1. explicitly prepare the Mock sample and create `mock.camera-viewer@0.1.0`;
2. create its Product Assembly through Product Composer and the public Gateway;
3. set `frame-rate-limit=999` and observe the authoritative `PEP.SCHEMA.INVALID` finding;
4. correct it to `60`, set `display-label=viewer-alpha`, then validate and resolve with no finding;
5. save the Assembly, observe a new revision, close the window normally and verify the process
   exits;
6. restart against the same root, reopen the Assembly and observe the same saved revision plus
   `viewer-alpha` and `60`.

This is same-actor product-exit verification, not an independent Reviewer PASS. The sample remains
Mock, untrusted and nonproduction; no derivation, publish or Runtime Workflow is triggered
implicitly. PEP8-D–G remain locked.
