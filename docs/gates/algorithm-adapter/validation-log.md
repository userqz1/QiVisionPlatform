# WI-ALGABI-001 Validation Log

| Field | Value |
|---|---|
| Work Item | `WI-ALGABI-001` |
| Source repository | `QiVision` |
| Source revision | `3210516726cce2523b79016279f9e2247377e650` |
| Inventory fingerprint | `8fac080a6fa7224e5514d99b89e0d35d1bf21b4e93c7bd83362dc9d6c9d1199a` |
| Platform product build | `NOT_APPLICABLE` — read-only preparation tool and evidence only |
| Independent Reviewer | `NOT_VERIFIED` — Builder may not self-review |

## Required checks

### Parser unit and negative tests

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\algorithm-abi-inventory\Test-AlgorithmCAbiInventory.ps1
```

Result: `PASS`, exit `0`.

```text
PASS Test-AlgorithmCAbiInventory
Fingerprint=35a9da6819bd750803920c243d619090e7da613e37133d471be3b0d07f6e3ec9
Declarations=6 Errors=3 Warnings=2
```

The fixture proves single-line and multiline parsing, deterministic fingerprints, duplicate-symbol detection, missing calling-convention detection, non-`QV_*` export detection, Umbrella omission detection and export-map comment drift detection.

### Real public CAPI scan

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\algorithm-abi-inventory\Invoke-QiVisionCAbiInventory.ps1 -SourceRoot C:\Users\zqfly\Desktop\QiVision -OutputDirectory .\docs\gates\algorithm-adapter
```

Result: `PASS`, exit `0`.

```text
Fingerprint      : 8fac080a6fa7224e5514d99b89e0d35d1bf21b4e93c7bd83362dc9d6c9d1199a
HeaderCount      : 29
DeclarationCount : 596
ErrorCount       : 0
WarningCount     : 3
```

### Repeat fingerprint, JSON, source hashes and sensitive paths

The scanner was run a second time into ignored `artifacts/algorithm-abi-repeat`. The second fingerprint was identical.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\algorithm-abi-inventory\Test-AlgorithmCAbiEvidence.ps1 -SourceRoot C:\Users\zqfly\Desktop\QiVision
```

Result: `PASS`, exit `0`.

```text
PASS Test-AlgorithmCAbiEvidence
Fingerprint=8fac080a6fa7224e5514d99b89e0d35d1bf21b4e93c7bd83362dc9d6c9d1199a
SourceFiles=30 Declarations=596 Warnings=3
```

This check parses the committed JSON, compares the repeat fingerprint, recalculates all 30 source hashes, requires the scanned source paths to be clean at the recorded revision and rejects local absolute user paths.

## Observed warnings

1. `qivision_c_exports.map` comment states 26 `QV_*` symbols while the public headers declare 596 unique functions.
2. `Display.h` is not included by `QiVisionC.h`.
3. `Window.h` is not included by `QiVisionC.h`.

These are recorded observations, not automatic ABI defects. Their intent requires later owner confirmation and binary export evidence.

## Execution-environment note

The managed outer shell printed PowerShell profile execution-policy warnings before escalated commands. Each tested script was explicitly launched with `powershell.exe -NoProfile -ExecutionPolicy Bypass`; the script exit codes and outputs above are from that inner process.

## Repository checks

The pre-commit repository validation produced:

```text
PASS git-diff-check
PASS powershell-ast scripts=3
PASS utf8-strict files=10
PASS markdown-links files=44
PASS markdown-fences files=44
```

The conflict-term scan found only explicit boundary statements: the output does not claim `APPROVED`, Data Contract v1.0, Platform Protocol payload, Plugin ABI or Recording Format authority.

Integrator governance was run against the committed implementation tree and `main` before final handoff:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\ci\governance-check.ps1 -BaseRef main -WorkItemPath docs\work-items\WI-ALGABI-001_C_ABI_Inventory.md -ReportDirectory artifacts\algorithm-abi-governance -EnforceBootstrapIsolation
```

```text
[PASS] LAYOUT-001: 46 required long-term paths are present.
[PASS] DOC-001: 42 Markdown files have paired fences and resolvable local links.
[PASS] BOOT-001: No target_link_libraries, add_dependencies, or ProjectReference declarations were found in 17 build files.
[PASS] SCOPE-002: No protected path was changed.
[PASS] SCOPE-003: Every changed file is inside write_set.
[PASS] EVIDENCE-001: Work Item contains acceptance, required-command, evidence, stop-condition, and Done sections.
[NOT_VERIFIED] EVIDENCE-002: Independent Reviewer still required.
[NOT_VERIFIED] BUILD-001: Build not requested; product build is NOT_APPLICABLE for this read-only preparation task.
[PASS] GIT-001: Working tree is clean.
Overall: NOT_VERIFIED
```

`Overall: NOT_VERIFIED` is expected: the mechanical gate cannot replace the required independent Reviewer, and this Work Item does not request a product build.
