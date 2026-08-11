# Bootstrap CI entry points

P-002 keeps CI provider-neutral. A future Integrator may add a GitHub Actions, GitLab CI, Azure Pipelines, or internal runner adapter that invokes these scripts without changing their semantics.

- Windows: `pwsh -File ci/windows-bootstrap.ps1`
- Linux: `bash ci/linux-bootstrap.sh`

Raw logs and test reports belong under `artifacts/evidence/<work-item>/`; the directory is ignored until an Evidence Pack is intentionally published by the selected artifact system.
