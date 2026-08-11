# P-002 Bootstrap Evidence

Status: **Windows evidence complete; Linux evidence not yet recorded.**

This record proves only the repository bootstrap. It does not approve D10, any contract decision, or any product implementation.

## Scope

- Repository root: `C:\Users\zqfly\dev\QiVisionPlatform`
- Long-term directory layout is present.
- Root CMake and .NET build entry points are present.
- Native areas are independent empty targets; no module dependency graph has been encoded.
- Managed projects are empty projects; no `ProjectReference` has been added.
- Provider-neutral Windows and Linux bootstrap scripts are present.

## Windows verification

The following commands must succeed from the repository root:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\ci\windows-bootstrap.ps1
```

The script performs:

1. CMake configure using `windows-x64-debug`.
2. Build of all empty native bootstrap targets.
3. CTest repository-layout verification.
4. Build of all seven empty .NET projects.

Observed toolchain during bootstrap preparation:

- CMake `4.3.3`
- Visual Studio 2022 Community / MSVC `19.44`
- .NET SDK `10.0.302`, selected by `global.json`

Observed result in the final repository path on 2026-08-11:

- Native empty targets: PASS
- Repository layout test: PASS (`1/1`)
- Managed empty projects: PASS (`0` warnings, `0` errors)

The Windows script normalizes duplicate process-level `Path`/`PATH` variables before invoking MSBuild. This is a process-local compatibility measure for automated environments and does not modify machine or user environment variables.

## Linux verification

Status: `NOT_VERIFIED`.

The repository contains Linux configure/build/test presets and `ci/linux-bootstrap.sh`, but this evidence record must not claim Linux compatibility until it has run in a registered Linux x64 environment. WI-P004-001 owns that environment inventory.

## Explicit exclusions

- No Runtime, Studio, Viewer, SDK, plugin, or data-service behavior is implemented.
- No cross-module dependency declaration is approved by this bootstrap.
- The development `TargetFramework` value is provisional and is not D10 approval.
- Contract candidates under `docs/architecture/` remain candidates until their Decision Records are signed by the Human Contract Owner.
