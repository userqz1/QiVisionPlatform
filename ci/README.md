# Bootstrap CI entry points

P-002 keeps CI provider-neutral. A future Integrator may add a GitHub Actions, GitLab CI, Azure Pipelines, or internal runner adapter that invokes these scripts without changing their semantics.

- Windows PowerShell: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File ci/windows-bootstrap.ps1`
- PowerShell 7 (when installed): `pwsh -NoProfile -File ci/windows-bootstrap.ps1`
- Linux: `bash ci/linux-bootstrap.sh`

`-ExecutionPolicy Bypass` applies only to the launched Windows PowerShell process. It does not modify user or machine policy.

Integrator governance check:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ci/governance-check.ps1 `
  -BaseRef main `
  -WorkItemPath docs/work-items/<work-item>.md `
  -ReportDirectory artifacts/evidence/<work-item>/integrator `
  -EnforceBootstrapIsolation
```

Use `-EnforceBootstrapIsolation` while the repository is in P-002; remove it only after the governing Gate explicitly permits module dependencies. Add `-RunBuild` when the review must execute the Bootstrap build. The governance report proves mechanical boundaries; it does not replace an independent semantic Reviewer or Human Contract Owner approval.

Raw logs and test reports belong under `artifacts/evidence/<work-item>/`; the directory is ignored until an Evidence Pack is intentionally published by the selected artifact system.
