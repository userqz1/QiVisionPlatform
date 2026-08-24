# PEP-7 Installer Selection Spike

## Status

Isolated evidence only. The Spike itself does not approve a production installer; its evidence is consumed by
[ADR-PEP7-C0-INSTALLER-001](../../docs/architecture/decisions/ADR-PEP7-C0-INSTALLER-001.md), which selects MSI/WiX 5
for PEP7-C1 under DR-PEP-013/014.

## Question

Can the two previously accepted Pilot ZIP packages be transformed without content loss into locally buildable MSIX and MSI candidates using tools already installed on the build host?

## In scope

- verify the exact accepted input ZIP SHA-256 values before use;
- create unsigned MSIX candidates with the installed Windows SDK `MakeAppx`;
- unpack each MSIX and compare every accepted payload file by relative path, size, and SHA-256;
- create unsigned MSI candidates with the installed WiX Toolset;
- attempt WiX ICE validation and record an environment-level inability separately from a package failure;
- record tool identity, package hashes, and explicit `NOT_VERIFIED` claims in `result.json`.

## Out of scope

- installation into Windows;
- certificate creation, import, trust, or signing;
- upgrade, rollback, repair, and uninstall;
- dependency download or restore;
- production identity, publisher, install location, or technology selection;
- any change to PEP production contracts or product code.

## Inputs

The script accepts only the Pilot packages already verified at source commit `478dcc0a627c603cd74b2c5515a51b6d612fbf4d`:

| Package | Expected SHA-256 |
|---|---|
| QiVision PEP Authoring Pilot | `e889c5e5015140b72e7df25316695745fef6283d7a6d5ceba908705cf0e26c72` |
| Product Lifecycle Kit Pilot | `dd29373b4abf49886e7494a780a8c35506a5ca62de412d275a72d90a92463c66` |

## Run

```powershell
./Invoke-Pep7InstallerSelectionSpike.ps1 `
  -AuthoringArchive <path-to-authoring-pilot.zip> `
  -LifecycleArchive <path-to-lifecycle-kit-pilot.zip> `
  -OutputRoot <safe-output-directory>
```

The output directory is intentionally untracked. A successful run writes `result.json` and prints `PEP7_INSTALLER_SELECTION_SPIKE_PASS`.

After that static run, execute the current-user MSI lifecycle probe from a **non-elevated** PowerShell:

```powershell
./Invoke-Pep7MsiLifecycleProbe.ps1 -SelectionOutputRoot <selection-output-directory>
```

It creates versioned probe MSIs for both products and executes install v1, exact repair, upgrade v2, explicit rollback to
v1, and uninstall. Its output is also intentionally untracked.

## Observed result — 2026-08-24

The Spike completed on the local Windows host with Windows SDK `10.0.26100.0` packaging tools and WiX `5.0.2`:

| Candidate | Build | Static content proof | Signature | Install lifecycle |
|---|---|---|---|---|
| Authoring MSIX | PASS | unpacked payload matched all `82/82` accepted files by path, size, and SHA-256 | NOT_VERIFIED | NOT_VERIFIED |
| Lifecycle MSIX | PASS | unpacked payload matched all `14/14` accepted files by path, size, and SHA-256 | NOT_VERIFIED | NOT_VERIFIED |
| Authoring MSI | PASS | decompiled MSI File table contained `82/82` payload files | NOT_VERIFIED | NOT_VERIFIED |
| Lifecycle MSI | PASS | decompiled MSI File table contained `14/14` payload files | NOT_VERIFIED | NOT_VERIFIED |

WiX ICE validation could not run because the host reported that the Windows Installer service was unavailable (`WIX0217`, exit `217`). This is recorded as environment-level `NOT_VERIFIED`; the Spike does not convert it into either an MSI PASS or a package defect.

The run result retained outside Git records the four candidate hashes. Those hashes identify that single run only; this Spike does not claim reproducible installer bytes because neither packaging format has yet received a production reproducibility contract.

## MSI lifecycle result — 2026-08-24

The lifecycle probe ran from a non-elevated process and passed for both product boundaries:

| Product | Install | Exact repair | Upgrade | Explicit rollback | Uninstall residue |
|---|---|---|---|---|---|
| PEP Authoring | PASS | PASS | `1.0.0 → 2.0.0` PASS | remove v2 + install v1 PASS | install root absent |
| Product Lifecycle Kit | PASS | PASS | `1.0.0 → 2.0.0` PASS | remove v2 + install v1 PASS | install root absent |

At every installed version the original 82/82 or 14/14 payload files matched by path, size and SHA-256. A private
`.qivision-installer-version` file is probe metadata and is excluded from that accepted payload comparison.

MSIX installation remains `NOT_VERIFIED`: the unsigned executable package was correctly rejected by Windows because it
lacked the special unsigned OID/publisher identity, and the temporary signing attempt did not produce a stable lifecycle
result. The package and temporary certificate stores were checked after the attempt: no test Appx package or temporary
certificate remained. This is not classified as an MSIX product defect.

Normalized run facts are retained in [`evidence/selection-result.json`](./evidence/selection-result.json) and
[`evidence/msi-lifecycle-result.json`](./evidence/msi-lifecycle-result.json). Packages and verbose logs remain outside Git.

## Interpretation rule

Successful static packaging answers only the original Spike question. The separate lifecycle probe adds local MSI
install/repair/upgrade/rollback/uninstall evidence, but it still does not prove commercial certificate trust, clean-machine
acceptance, all-users deployment or transaction-failure rollback. If ICE validation is unavailable, it remains
`NOT_VERIFIED`, not silently treated as a package pass or failure. PEP7-C1 must close Authenticode, self-contained runtime,
ICE and clean-environment acceptance before PEP7-D.
