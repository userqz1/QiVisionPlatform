# WI-P002-INT-001 Evidence Summary

| Field | Value |
|---|---|
| Work Item | `WI-P002-INT-001` |
| Builder | Codex / Integrator |
| Tested main HEAD | `671b7062b95db2cd408c7f9ddb701711c7296c89` |
| Automated schema | `qivision.integrator-review/1` |
| Result | Mechanical checks **PASS**; independent semantic review pending |

## Commands and results

Governance unit and negative-path tests:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\governance\Test-QiVisionGovernance.Tests.ps1
```

Result: `PASS: governance unit and negative-path tests.` The test proves recursive/literal/wildcard scope matching, allowed paths, write-set violations, protected-path violations and the deliberate `NOT_VERIFIED` evidence boundary.

Real Work Item dry-run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass `
  -File tools\governance\Invoke-QiVisionGovernanceCheck.ps1 `
  -RepositoryRoot C:\Users\zqfly\dev\QiVisionPlatform-worktrees\wi-d8a-001 `
  -BaseRef main `
  -WorkItemPath docs\work-items\WI-D8A-001_Independent_Review.md `
  -EnforceBootstrapIsolation
```

Tested Builder commit: `0578076c240e4ffb7da92f872833a92eca68d02d`. Result: layout, Markdown, Bootstrap isolation, protected paths, write set, Work Item evidence shape and clean Git state PASS; semantic evidence and product build remained `NOT_VERIFIED` as required for this invocation. This was a tool dry-run, not the independent semantic review of D8-A.

Full main check and Windows Bootstrap:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ci\governance-check.ps1 `
  -ReportDirectory artifacts\evidence\WI-P002-INT-001\integrator `
  -EnforceBootstrapIsolation `
  -RunBuild
```

Observed result:

| Check | Result |
|---|---|
| 46 required repository paths | PASS |
| 37 Markdown files, local links and fences | PASS |
| 17 build files, no P-002 dependency declarations | PASS |
| CMake/MSVC empty targets | PASS |
| CTest repository layout | PASS (`1/1`) |
| Seven .NET empty projects | PASS (`0` warnings, `0` errors) |
| Clean Git state | PASS |

## Raw local evidence

The raw files are intentionally under ignored `artifacts/` storage. Their hashes allow later publication or comparison without committing machine-local build logs.

| File | SHA-256 | Bytes |
|---|---|---:|
| `bootstrap-build.log` | `EB889072B93060537A64E89132438DD90535762617518AD82A17E29CFEEE750E` | 3642 |
| `integrator-review.json` | `54A81444E5BC176DAEA8ABF4B227FA162A83323F51AD3D8747BE5F3B449E7D9F` | 7503 |
| `integrator-review.md` | `085059525519CB0C61596E137FC9AF1F00ACECF6126B1CAB1213C57C0C887B6D` | 1084 |

## Remaining gate

This evidence proves the mechanics and executed Bootstrap only. `WI-P002-INT-001` remains in Review until an independent Reviewer reads the implementation, tests the report boundary and confirms that no automatic result can become Human APPROVED.

## Evidence Manifest validator rerun

After adding `qivision.evidence-manifest/1` validation, the full check was repeated at main HEAD `8c0356df6f088a793f0cd28fcffdbce26e3c2bda`. All repository, documentation, P-002 isolation, Windows Bootstrap and clean-state checks passed again. Governance unit tests also passed with positive hash-bound evidence and negative hash-mismatch cases.

| v2 local evidence | SHA-256 | Bytes |
|---|---|---:|
| `integrator-v2/bootstrap-build.log` | `5DDF28EEE8BDA99A446D3031CB2DB74813E4E28D67FA0445658BD3C4CC371545` | 3642 |
| `integrator-v2/integrator-review.json` | `9C7047AAFFF9D8BE0A758DF8A1E12B67DADFF1171C83BB69878B7D3DC1166573` | 7534 |
| `integrator-v2/integrator-review.md` | `0BC640B04720F5F9C14991024F3C50516E0C32B984517EA857059C608825FA43` | 1084 |
