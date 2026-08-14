# PEP Workbench UI — Component Gallery Spike

An isolated feasibility harness for the PEP Workbench UI component system. It is **not** the
Workbench product implementation, and it is deliberately outside the product build graph: it has its
own solution (`QiVision.Pep.WorkbenchUi.slnx`), is not referenced by `QiVisionPlatform.sln`, and
takes no `ProjectReference` on `pep-dotnet` and no `PackageReference` on anything.

It answers four questions:

1. How should components split into generic / PEP-specific / future-subproduct?
2. Can one UI state model cover every page without per-page state vocabulary?
3. Does the "UI only calls the approved Application API and never reimplements business rules"
   boundary survive contact with an implementation?
4. Is plain .NET/WPF enough, with no third-party UI dependency?

Design, page mapping, build-vs-buy table, evidence and the architecture gaps it uncovered are in
[docs/pep/drafts/QiVision_PEP_Workbench_UI组件体系_v0.1.md](../../docs/pep/drafts/QiVision_PEP_Workbench_UI组件体系_v0.1.md).
Scope and acceptance are in
[docs/work-items/WI-PEP-WORKBENCH-UI-SPIKE-001.md](../../docs/work-items/WI-PEP-WORKBENCH-UI-SPIKE-001.md).

## Layout

| Project | TFM | Role |
|---|---|---|
| `src/QiVision.Pep.WorkbenchUi.Core` | `net10.0` | Headless presentation core: UI read-models, `IForgeGateway`, mock gateway, `IUiDispatcher`, async commands, every page ViewModel |
| `src/QiVision.Pep.WorkbenchUi.Gallery` | `net10.0-windows` | WPF: design tokens, generic controls, PEP component templates, 11 pages, off-screen render self-test |
| `tests/QiVision.Pep.WorkbenchUi.Tests` | `net10.0` | Console test runner, same convention as `pep-dotnet/tests/*` |

The core targets plain `net10.0` on purpose: the ViewModel layer must be constructible and testable
without WPF, a desktop session, or a Dispatcher. That constraint is what keeps business-shaped logic
out of the View.

## Build, test, render

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\spikes\pep-workbench-ui\build.ps1 -Configuration Release -RunTests -RunRenderSelfTest
```

Outputs go to `out/pep-workbench-ui-spike/` (gitignored, regenerable):
`evidence.log` and `render/*.png` (11 pages x 2 themes).

## Run interactively

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\spikes\pep-workbench-ui\build.ps1 -Run
```

Keyboard: `Ctrl+1..9` jump to a page, `Ctrl+B` collapse the rail, `Ctrl+D` toggle theme, `F5` reload.

## What the render self-test does and does not prove

`--render-selftest <dir>` composes the real shell with the real templates, measures, arranges and
rasterizes each page through `RenderTargetBitmap`, in both themes. No window is shown.

It **proves**: the visual tree builds, resources resolve, templates apply, bindings produce values,
and layout completes at a realistic size in both themes.

It **does not prove**: on-screen appearance on real hardware (DPI, ClearType, GPU compositing all
differ), interactive behaviour (hit-testing, focus traversal, scrolling, hover), or that
virtualization is actually active. Those stay `NOT_VERIFIED` until someone runs the app on a display.

## Data

All demonstration data is transcribed from `docs/pep/examples` (Mock Camera Viewer) and is
deterministic: no `Random`, no `DateTime.Now`, no `Guid.NewGuid`. The gallery does not contact a real
Forge, does not read or write a real repository, and does not implement product generation.
