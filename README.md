# QiVision Platform

QiVision Platform is the cross-platform industrial vision application platform described in [`docs/architecture`](./docs/architecture/README.md).

This repository is currently at **P-002 Bootstrap**. It contains long-term directories, independent empty build targets, build/test entry points, governance rules, and work-item templates. It does not yet contain Runtime, Studio, SDK, plugin, or data-service product behavior.

## Bootstrap commands

Windows:

```powershell
cmake --preset windows-x64-debug
cmake --build --preset windows-x64-debug
ctest --preset windows-x64-debug
dotnet build QiVisionPlatform.sln --configuration Debug
```

Linux:

```bash
cmake --preset linux-x64-debug
cmake --build --preset linux-x64-debug
ctest --preset linux-x64-debug
dotnet build studio-dotnet/platform-client/QiVision.Platform.Client.csproj --configuration Debug
```

The .NET target framework is a provisional development baseline recorded in `Directory.Build.props`; it does not approve architecture decision D10 or create a deployment/support promise.

## Integrator review

Work Item branches are checked with `ci/governance-check.ps1`. The check enforces declared write sets and protected paths, validates local Markdown links and fences, detects dependency declarations forbidden during P-002, records real build execution, and emits a machine-readable plus human-readable report under the ignored `artifacts/` tree. See [`docs/gates/integration`](./docs/gates/integration/CLAUDE_TERRA_BATCH_1_REVIEW_PLAN.md).

## Ownership

- The Integrator is the only writer for root CMake, solution/workspace, CI entry points, and shared build/version manifests.
- A module Builder owns only the paths listed in its Work Item.
- Module-to-module dependencies are intentionally absent during P-002 and may be added only after the governing contract snapshot is approved.
- The existing QiVision algorithm repository remains separate and will be consumed only through the Runtime Algorithm Adapter.
