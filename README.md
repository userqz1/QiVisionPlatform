# QiVision Platform

QiVision Platform is the cross-platform industrial vision application platform described in [`docs/architecture`](./docs/architecture/README.md).

**QiVision PEP（Product Engineering Platform）是内部母产品**：它通过 PEP Workbench（显示别名 `QiVision Forge Studio`）和 QiVision Forge Engine 消费 Platform Core 资产，生成可独立安装运行的 Product Distribution。权威产品/架构入口见 [`docs/pep`](./docs/pep/README.md)。

Repository Bootstrap and the approved Gate A contract snapshots are complete. The repository now contains the architecture baseline, machine-readable contract projections, reviewed module candidates, integration tooling, and isolated technical spikes. Product implementation starts per Work Item; the spikes under `spikes/` are evidence and are not linked into product targets.

Start here:

- [QiVision PEP mother-product architecture](./docs/pep/README.md)
- [QiVision PEP product completeness and user journeys](./docs/pep/QiVision_PEP_产品完成度与用户旅程_v0.1.md)
- [QiVision PEP runnable implementation and quick start](./pep-dotnet/README.md)
- [Architecture and document index](./docs/architecture/README.md)
- [UML 2.0 diagram profile](./docs/architecture/QiVision_UML2_图示规范_v1.0.md)
- [Implementation architecture and interface overview](./docs/architecture/QiVision_平台实现架构与接口总览_v0.1.md)
- [Runtime module index](./docs/modules/README.md)
- [Gate A entry status](./docs/gates/preparation/GATE_A_ENTRY_STATUS.md)

## Baseline build commands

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

## PEP internal-pilot acceptance

On Windows, the following command requires an exact clean commit, performs a non-incremental build,
executes the six product-level PEP journeys, and emits two separately deployable pilot packages:

```powershell
$commit = (git rev-parse HEAD).Trim()
.\pep-dotnet\Invoke-PepProductAcceptance.ps1 -ExpectedCommit $commit
```

The result contains a PEP Authoring package and a separate Product Lifecycle Kit. The acceptance
re-extracts both archives and proves install, activation, v2 upgrade, rollback and offline launch
without using build-output tools. It remains a Mock internal pilot, not a commercial release.

## Integrator review

Work Item branches are checked with `ci/governance-check.ps1`. The check enforces declared write sets and protected paths, validates local Markdown links and fences, detects dependency declarations forbidden during P-002, records real build execution, and emits a machine-readable plus human-readable report under the ignored `artifacts/` tree. See [`docs/gates/integration`](./docs/gates/integration/CLAUDE_TERRA_BATCH_1_REVIEW_PLAN.md).

## Ownership

- The Integrator is the only writer for root CMake, solution/workspace, CI entry points, and shared build/version manifests.
- A module Builder owns only the paths listed in its Work Item.
- Module-to-module dependencies are added only by an authorized implementation Work Item after its governing contract snapshot and direct dependencies are ready.
- The existing QiVision algorithm repository remains separate and will be consumed only through the Runtime Algorithm Adapter.
