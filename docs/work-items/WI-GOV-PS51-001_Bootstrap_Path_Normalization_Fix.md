# WI-GOV-PS51-001 · Bootstrap path normalization fix

| Field | Value |
|---|---|
| Work Item | `WI-GOV-PS51-001` |
| Risk | L2 · Governance false result / checker crash |
| Builder | Codex root |
| Reviewer | Independent limited review required |
| Base | `main@70700dd` |
| Status | Review |

## 1. Goal

Make `Test-QiVisionBootstrapIsolation` executable under Windows PowerShell 5.1 by passing an explicit `char[]` to `String.TrimStart`, and lock the behavior with positive and negative regression cases that include a non-ASCII directory.

## 2. Non-goals

- Do not change Bootstrap dependency policy.
- Do not change write-set, protected-path or Evidence semantics.
- Do not suppress an actual dependency violation.

## 3. Input

The D8-B isolated Spike reproduced a `System.Char` conversion exception before BOOT-001 could return a result. Direct inspection located the exception at path normalization in `Test-QiVisionBootstrapIsolation`.

## 4. Write scope

```yaml
write_set:
  - tools/governance/QiVision.Governance.psm1
  - tests/governance/Test-QiVisionGovernance.Tests.ps1
  - docs/work-items/WI-GOV-PS51-001_Bootstrap_Path_Normalization_Fix.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-GOV-PS51-001/**
read_only:
  - docs/architecture/**
protected:
  - contracts/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
  - Directory.Build.props
```

## 5. Constraints

- Keep Windows PowerShell 5.1 compatibility.
- Normalize only the relative path representation; do not alter file discovery or dependency patterns.
- The regression must prove both PASS for an isolated build target and BLOCK for a forbidden dependency declaration.

## 6. Acceptance

1. Governance unit and negative-path tests pass under Windows PowerShell 5.1.
2. `-EnforceBootstrapIsolation` returns BOOT-001 instead of throwing.
3. A non-ASCII path does not prevent normalization.
4. A forbidden `target_link_libraries` declaration still returns BLOCK.

## 7. Required commands

```text
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/governance/Test-QiVisionGovernance.Tests.ps1: REQUIRED
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/governance/Invoke-QiVisionGovernanceCheck.ps1 -RepositoryRoot <worktree> -EnforceBootstrapIsolation: REQUIRED
Independent limited review: REQUIRED before merge
```

## 8. Evidence

Evidence Manifest binds the repair commit, validation log and four acceptance mappings. Reviewer must confirm that policy semantics did not change.

## 9. Stop conditions

- The repair requires relaxing Bootstrap isolation.
- The same PowerShell compatibility root cause remains after one repair round.
- The diff expands beyond the declared write set.

## 10. Done

- [x] Explicit `char[]` normalization fix added.
- [x] Positive and negative regression added.
- [x] Local unit/negative test passes.
- [ ] Independent limited review passes.
