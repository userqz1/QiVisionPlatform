#!/usr/bin/env bash
# Read-only Linux environment inventory for QiVision Gate A (WI-P004-001).
#
# Guarantees, by construction:
#   * Read-only. No installs, no service changes, no sysctl writes.
#   * Runs as a normal user. Never invokes sudo.
#   * Never reads hostname, user name, MAC address, machine-id, serials or keys.
#     Machine identity is supplied by the operator via --machine-id.
#   * Every field records status (observed / not_recorded), source command and UTC time.
#   * A field that cannot be read stays not_recorded. Nothing is guessed.
#
# Identity model (REM-009 section 2.1): --machine-id is the stable machine identity,
# --registry-id identifies this one auditable snapshot, and --machine-label is an
# optional human display string that must never be used as a reference key.
#
# Usage:
#   ./collect_linux.sh --machine-id ENV-M-0002 --registry-id ENV-REG-20260811-0002 \
#       --role linux-builder --out out.json [--machine-label linux-build-01]
#
# STATUS: written but NOT EXECUTED — no Linux runner exists at the time of
# WI-P004-001. See docs/gates/environment/ENVIRONMENT_INVENTORY.md.

set -uo pipefail

MACHINE_ID=""; REGISTRY_ID=""; MACHINE_LABEL=""; ROLE=""; OUT=""
while [ $# -gt 0 ]; do
  case "$1" in
    --machine-id)    MACHINE_ID="$2";    shift 2 ;;
    --registry-id)   REGISTRY_ID="$2";   shift 2 ;;
    --machine-label) MACHINE_LABEL="$2"; shift 2 ;;
    --role)          ROLE="$2";          shift 2 ;;
    --out)           OUT="$2";           shift 2 ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
done
[ -n "$MACHINE_ID" ] && [ -n "$REGISTRY_ID" ] && [ -n "$ROLE" ] && [ -n "$OUT" ] || {
  echo "usage: $0 --machine-id <ENV-M-NNNN> --registry-id <ENV-REG-YYYYMMDD-NNNN>" \
       "--role <linux-builder|target-ipc|runtime-target|viewer3d-target|studio-workstation|windows-dev>" \
       "--out <file> [--machine-label <label>]" >&2; exit 2; }
# The opaque identity patterns make a hostname or user name unusable as an identity.
printf '%s' "$MACHINE_ID"  | grep -Eq '^ENV-M-[0-9]{4}$' || {
  echo "machine-id must match ^ENV-M-[0-9]{4}$" >&2; exit 2; }
printf '%s' "$REGISTRY_ID" | grep -Eq '^ENV-REG-[0-9]{8}-[0-9]{4}$' || {
  echo "registry-id must match ^ENV-REG-[0-9]{8}-[0-9]{4}$" >&2; exit 2; }
if [ -n "$MACHINE_LABEL" ]; then
  printf '%s' "$MACHINE_LABEL" | grep -Eq '^[a-z0-9][a-z0-9-]{1,30}$' || {
    echo "machine-label must match ^[a-z0-9][a-z0-9-]{1,30}$" >&2; exit 2; }
  MACHINE_LABEL_JSON="\"$MACHINE_LABEL\""
else
  MACHINE_LABEL_JSON="null"
fi

COLLECTED_AT="$(date -u +%Y-%m-%dT%H:%M:%SZ)"

json_escape() { python3 -c 'import json,sys; print(json.dumps(sys.stdin.read().strip()))' 2>/dev/null \
                 || sed -e 's/\/\\/g' -e 's/"/\\"/g' -e 's/^/"/' -e 's/$/"/'; }

# emit_field <name> <source_command> <command...>
emit_field() {
  local name="$1"; local src="$2"; shift 2
  local value status note
  if value="$("$@" 2>/dev/null)" && [ -n "$value" ]; then
    status="observed"; note="null"; value="$(printf '%s' "$value" | json_escape)"
  else
    status="not_recorded"; value="null"; note='"command unavailable or produced no value"'
  fi
  printf '    "%s": { "value": %s, "status": "%s", "source_command": "%s", "collected_at": "%s", "note": %s }' \
         "$name" "$value" "$status" "$src" "$COLLECTED_AT" "$note"
}

mkdir -p "$(dirname "$OUT")"
{
  printf '{\n'
  printf '  "schema_version": "1.1",\n'
  printf '  "work_item": "WI-P004-001",\n'
  printf '  "manifest_kind": "instance",\n'
  printf '  "registry_id": "%s",\n' "$REGISTRY_ID"
  printf '  "machine_id": "%s",\n' "$MACHINE_ID"
  printf '  "machine_label": %s,\n' "$MACHINE_LABEL_JSON"
  printf '  "role": "%s",\n' "$ROLE"
  printf '  "collected_at_utc": "%s",\n' "$COLLECTED_AT"
  printf '  "collector": { "script": "tools/environment-inventory/collect_linux.sh", "read_only": true, "elevated": false, "privacy_note": "Hostname, user name, MAC, machine-id, serials and keys are never read. machine_id, registry_id and machine_label are operator-supplied." },\n'

  printf '  "os": {\n'
  emit_field "distribution" "cat /etc/os-release | grep PRETTY_NAME" sh -c 'grep -m1 PRETTY_NAME /etc/os-release | cut -d= -f2- | tr -d \"'; printf ',\n'
  emit_field "kernel"       "uname -sr"          uname -sr; printf ',\n'
  emit_field "architecture" "uname -m"           uname -m; printf ',\n'
  emit_field "glibc"        "ldd --version"      sh -c 'ldd --version | head -1'; printf '\n  },\n'

  printf '  "cpu": {\n'
  emit_field "model"     "lscpu | grep 'Model name'" sh -c "lscpu | sed -n 's/^Model name:[[:space:]]*//p'"; printf ',\n'
  emit_field "cores"     "nproc --all"               nproc --all; printf '\n  },\n'

  printf '  "memory": {\n'
  emit_field "total_kb" "grep MemTotal /proc/meminfo" sh -c "sed -n 's/^MemTotal:[[:space:]]*\([0-9]*\).*/\1/p' /proc/meminfo"; printf '\n  },\n'

  printf '  "gpu": {\n'
  emit_field "controllers" "lspci | grep -Ei 'vga|3d|display'" sh -c "lspci 2>/dev/null | grep -Ei 'vga|3d|display'"; printf ',\n'
  emit_field "nvidia_driver" "nvidia-smi --query-gpu=name,driver_version --format=csv,noheader" \
             sh -c "nvidia-smi --query-gpu=name,driver_version --format=csv,noheader"; printf '\n  },\n'

  printf '  "toolchain": {\n'
  emit_field "gcc"    "gcc --version"    sh -c 'gcc --version | head -1'; printf ',\n'
  emit_field "clang"  "clang --version"  sh -c 'clang --version | head -1'; printf ',\n'
  emit_field "cmake"  "cmake --version"  sh -c 'cmake --version | head -1'; printf ',\n'
  emit_field "ninja"  "ninja --version"  ninja --version; printf ',\n'
  emit_field "dotnet" "dotnet --version" dotnet --version; printf ',\n'
  emit_field "git"    "git --version"    git --version; printf ',\n'
  emit_field "python" "python3 --version" python3 --version; printf '\n  },\n'

  printf '  "locale": {\n'
  emit_field "lang" "printf %%s \"\$LANG\"" sh -c 'printf %s "${LANG:-}"'; printf '\n  },\n'

  printf '  "observability": {\n'
  emit_field "perf"     "command -v perf"     sh -c 'command -v perf >/dev/null && echo present'; printf ',\n'
  emit_field "strace"   "command -v strace"   sh -c 'command -v strace >/dev/null && echo present'; printf '\n  },\n'

  printf '  "declared": {},\n'
  printf '  "not_recorded_reasons": []\n'
  printf '}\n'
} > "$OUT"

echo "manifest written: $OUT"
echo "NOTE: run tools/environment-inventory/validate_manifest.py afterwards;"
echo "      it recomputes not_recorded_reasons consistency and scans for sensitive fields."
