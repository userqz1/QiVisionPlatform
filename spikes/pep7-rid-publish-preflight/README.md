# PEP-7 win-x64 self-contained publish preflight

## Status

Isolated evidence only. This Spike does not download dependencies, alter NuGet sources, or authorize PEP7-C.

## Question

Can the current build host publish the PEP Authoring applications and Product Lifecycle tools as `.NET 10` `win-x64` self-contained binaries without acquiring new runtime packs?

## Evidence

The repository pins SDK `10.0.302`. A `win-x64` restore graph generated on 2026-08-24 requested the following exact packages:

- `Microsoft.NETCore.App.Runtime.win-x64@10.0.10`
- `Microsoft.WindowsDesktop.App.Runtime.win-x64@10.0.10`
- `Microsoft.AspNetCore.App.Runtime.win-x64@10.0.10`

None exists in the user NuGet cache or installed SDK packs. A restore with unavailable network and the existing Visual Studio offline source failed with `NU1101` for these packages. Therefore the answer on this host is **no**: a self-contained production package cannot yet be produced without controlled dependency acquisition.

## Required production closure

PEP7-C must not use an implicit developer-machine restore. Its build profile must identify:

1. the exact runtime package IDs and versions;
2. an approved source or mirrored immutable package set;
3. package SHA-256 or an equivalent locked integrity record;
4. a restore lock and an offline replay test;
5. a clean-host launch test with no machine-wide .NET dependency.

This finding does not justify manually copying files from `C:\Program Files\dotnet\shared`: those files are installed shared frameworks, not the approved self-contained runtime-pack input and provenance chain.

## Run

```powershell
./Invoke-Pep7RidPublishPreflight.ps1 -PackageRoot <effective-NuGet-package-cache>
```

Exit `0` means all three exact runtime-pack directories are already present in the configured NuGet package cache. Exit `2` means controlled acquisition is still required. The output JSON remains untracked evidence.
