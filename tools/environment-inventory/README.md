# Environment Inventory

Read-only collectors and validators that produce auditable environment manifests for
QiVision Gate A. This is the **single authority** for environment facts (`REM-009` §3.1);
no second environment registry template exists in any markup.

Fact index: `docs/gates/environment/ENVIRONMENT_INVENTORY.md`.
Derived readiness: `docs/gates/preparation/P004_READINESS.md` (not written here).

## Guarantees

* Read-only. No installs, registry writes, driver or service changes.
* Normal user rights. Elevation is never requested.
* Host name, user name, MAC, machine-id, serial numbers and keys are never read.
  Machine identity comes from the operator via `-MachineId` / `--machine-id`.
* Every field carries `status` (observed / declared / not_recorded), the exact
  `source_command` and a UTC `collected_at`.
* An unreadable field stays `not_recorded` with a `note`. Nothing is guessed.

## Identity model

| Field | Pattern | Meaning |
|---|---|---|
| `machine_id` | `^ENV-M-[0-9]{4}$` | Stable machine identity. Opaque by design, so a host name or hardware model cannot be used as one. |
| `registry_id` | `^ENV-REG-[0-9]{8}-[0-9]{4}$` | One auditable snapshot. Performance reports cite this exact value. |
| `machine_label` | `^[a-z0-9][a-z0-9-]{1,30}$`, optional | Human display string. **Never** a reference key. |
| `template_id` | `^ENV-TPL-[a-z0-9-]+$` | Templates only. A template carries no `machine_id` and no `registry_id`. |
| `manifest_kind` | `instance` \| `template` | Must agree with the `*.template.json` file naming. |

`manifest_hash` is the SHA-256 of the canonical-JSON manifest object, printed by the
validator. Hashing the parsed object rather than the file bytes keeps the reference
stable across formatting changes, so it breaks only when a fact changes.

## Commands

    powershell.exe -NoProfile -ExecutionPolicy Bypass -File collect_windows.ps1 \
        -MachineId ENV-M-0001 -RegistryId ENV-REG-20260811-0001 \
        -Role windows-dev -MachineLabel dev-win-01 -OutFile <manifest.json>

    ./collect_linux.sh --machine-id ENV-M-0002 --registry-id ENV-REG-20260811-0002 \
        --role linux-builder --out <manifest.json> [--machine-label linux-build-01]

    python validate_manifest.py --dir docs/gates/environment/manifests

Roles: `windows-dev`, `linux-builder`, `target-ipc`, `studio-workstation`,
`runtime-target`, `viewer3d-target`.

`validate_manifest.py` performs the schema check, the sensitive-field scan and the
registry identity check in one run. It fails if a manifest declares a `not_recorded`
field that is absent from `not_recorded_reasons` (or the reverse), if two snapshots
share a `registry_id`, or if one `machine_id` is registered under two roles.

## Templates

`*.template.json` files are empty shells for machines that do not exist yet. The
validator rejects a template that carries a machine identity or any `observed` field,
and the readiness projection ignores anything that is not `manifest_kind: instance`.
Filling a template in therefore never turns it into a registered machine.

## Do not

* Do not add fields that read identity (hostname, user, MAC, serial, UUID).
* Do not reference a machine by `machine_label` — use `machine_id` / `registry_id`.
* Do not infer GPU or CPU performance from a model name; record the fact only.
* Do not turn a `not_recorded` field into a guess.
