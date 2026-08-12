#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Validate QiVision environment manifests and scan them for sensitive fields.

This file is the single authority for the environment-fact schema (REM-009 §3.1).
No second environment registry template (YAML or otherwise) may exist.

WI-P004-001 §7 requires: manifest schema validation (REQUIRED) and a
sensitive-field scan (REQUIRED). REM-009 §2.1 additionally requires stable,
non-sensitive identities:

  * ``machine_id``    — stable machine identity (``ENV-M-NNNN``). The opaque
    pattern makes a host name, user name or hardware model unusable as identity.
  * ``registry_id``   — identity of one auditable fact snapshot
    (``ENV-REG-YYYYMMDD-NNNN``). Performance reports cite this exact value.
  * ``machine_label`` — optional human display string. Never a reference key.
  * ``manifest_kind`` — ``instance`` (a real machine) or ``template`` (an empty
    shell). A template carries no machine identity at all, so it can never be
    resolved as an environment fact by the readiness projection.

Standard library only. No third-party dependencies.

Usage
-----
    python validate_manifest.py <manifest.json> [<manifest.json> ...]
    python validate_manifest.py --dir docs/gates/environment/manifests

Exit codes: 0 = all manifests valid and clean, 1 = problem found, 2 = usage error.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
from pathlib import Path

SCHEMA_VERSION = "1.1"
VALID_STATUS = {"observed", "declared", "not_recorded"}
VALID_ROLES = {"windows-dev", "linux-builder", "target-ipc",
               "studio-workstation", "runtime-target", "viewer3d-target"}
VALID_MANIFEST_KIND = {"instance", "template"}
MACHINE_LABEL_RE = re.compile(r"^[a-z0-9][a-z0-9-]{1,30}$")
MACHINE_ID_RE = re.compile(r"^ENV-M-[0-9]{4}$")
REGISTRY_ID_RE = re.compile(r"^ENV-REG-[0-9]{8}-[0-9]{4}$")
TEMPLATE_ID_RE = re.compile(r"^ENV-TPL-[a-z0-9][a-z0-9-]{1,40}$")
UTC_RE = re.compile(r"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$")

TOP_LEVEL_REQUIRED = [
    "schema_version", "work_item", "manifest_kind", "role",
    "collected_at_utc", "collector", "not_recorded_reasons",
]
SECTION_KEYS = ["os", "cpu", "memory", "gpu", "display", "toolchain", "locale", "observability"]


def canonical_manifest_hash(manifest: dict) -> str:
    """SHA-256 over a canonical JSON rendering of the manifest object.

    Hashing the parsed object rather than the file bytes keeps the identity stable
    across indentation and key-order changes, so a reference from the readiness
    projection breaks only when a *fact* changes.
    """
    payload = json.dumps(manifest, sort_keys=True, separators=(",", ":"),
                         ensure_ascii=False).encode("utf-8")
    return hashlib.sha256(payload).hexdigest()

# --- sensitive-field patterns (WI-P004-001 §2 / §6.2) -----------------------------
# Each entry: (label, compiled pattern, short explanation)
SENSITIVE_PATTERNS = [
    ("windows-user-profile-path",
     re.compile(r"[A-Za-z]:\\+Users\\+(?!Public\b|Default\b|All\s+Users\b)[^\\\"/]+"),
     "a Windows user profile path reveals the account name"),
    ("unix-home-path",
     re.compile(r"/home/(?!runner\b)[A-Za-z0-9._-]+"),
     "a Unix home path reveals the account name"),
    ("mac-address",
     re.compile(r"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b"),
     "MAC addresses are hardware identifiers"),
    ("uuid-like-identifier",
     re.compile(r"\b[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\b"),
     "a UUID may be a machine or install identifier"),
    ("serial-number-field",
     re.compile(r"\"[^\"]*(serial|SerialNumber|uuid|UUID|product_?id|ProductId)[^\"]*\"\s*:", re.IGNORECASE),
     "serial / product-id fields must not be collected"),
    ("credential-like-field",
     re.compile(r"\"[^\"]*(password|secret|token|api[_-]?key|private[_-]?key|credential)[^\"]*\"\s*:",
                re.IGNORECASE),
     "credential-shaped field name"),
    ("pem-block",
     re.compile(r"-----BEGIN [A-Z ]*PRIVATE KEY-----"),
     "embedded private key material"),
]


def walk_fields(node, path=""):
    """Yield (path, field_dict) for every leaf that looks like a manifest field."""
    if isinstance(node, dict):
        if "status" in node and "source_command" in node:
            yield path, node
            return
        for k, v in node.items():
            yield from walk_fields(v, f"{path}.{k}" if path else k)
    elif isinstance(node, list):
        for i, v in enumerate(node):
            yield from walk_fields(v, f"{path}[{i}]")


def validate_identity(m: dict, path: Path, errors: list) -> None:
    """Enforce the REM-009 §2.1 identity model.

    An instance owns a machine identity and a snapshot identity; a template owns
    neither. Keeping the two shapes disjoint is what stops an empty template from
    being resolved as a machine by anything downstream.
    """
    kind = m.get("manifest_kind")
    if kind not in VALID_MANIFEST_KIND:
        errors.append(f"manifest_kind must be one of {sorted(VALID_MANIFEST_KIND)}, got {kind!r}")
        return

    # The file name and the declared kind must agree, so a template cannot be
    # renamed into an instance (or the reverse) without the validator noticing.
    named_template = path.name.endswith(".template.json")
    if named_template and kind != "template":
        errors.append(f"file is named *.template.json but manifest_kind is {kind!r}")
    if not named_template and kind == "template":
        errors.append("manifest_kind is 'template' but the file is not named *.template.json")

    if kind == "instance":
        if not MACHINE_ID_RE.match(str(m.get("machine_id", ""))):
            errors.append(f"machine_id {m.get('machine_id')!r} must match ^ENV-M-[0-9]{{4}}$ — "
                          f"a host name, user name or hardware model is not an identity")
        if not REGISTRY_ID_RE.match(str(m.get("registry_id", ""))):
            errors.append(f"registry_id {m.get('registry_id')!r} must match "
                          f"^ENV-REG-[0-9]{{8}}-[0-9]{{4}}$")
        if m.get("template_id") is not None:
            errors.append("an instance manifest must not carry template_id")
        label = m.get("machine_label")
        if label is not None:
            if not MACHINE_LABEL_RE.match(str(label)):
                errors.append(f"machine_label {label!r} must match ^[a-z0-9][a-z0-9-]{{1,30}}$")
            if label == m.get("machine_id"):
                errors.append("machine_label must not duplicate machine_id — the label is a "
                              "display string, not a reference key")
    else:
        if not TEMPLATE_ID_RE.match(str(m.get("template_id", ""))):
            errors.append(f"template_id {m.get('template_id')!r} must match "
                          f"^ENV-TPL-[a-z0-9][a-z0-9-]{{1,40}}$")
        for forbidden in ("machine_id", "registry_id", "machine_label"):
            if m.get(forbidden) is not None:
                errors.append(f"template manifest must not carry {forbidden} — a template is not "
                              f"a machine and must never resolve as an environment fact")
        observed = [p for p, f in walk_fields({k: m.get(k) for k in SECTION_KEYS if k in m})
                    if f.get("status") == "observed"]
        if observed:
            errors.append(f"template manifest must not contain observed fields: {observed[:5]}")


def validate_structure(m: dict, path: Path, errors: list, warnings: list) -> None:
    for key in TOP_LEVEL_REQUIRED:
        if key not in m:
            errors.append(f"missing top-level key '{key}'")

    if m.get("schema_version") != SCHEMA_VERSION:
        errors.append(f"schema_version must be '{SCHEMA_VERSION}', got {m.get('schema_version')!r}")
    if m.get("work_item") != "WI-P004-001":
        warnings.append(f"work_item is {m.get('work_item')!r}, expected 'WI-P004-001'")
    validate_identity(m, path, errors)
    if m.get("role") not in VALID_ROLES:
        errors.append(f"role must be one of {sorted(VALID_ROLES)}, got {m.get('role')!r}")
    if not UTC_RE.match(str(m.get("collected_at_utc", ""))):
        errors.append(f"collected_at_utc must be UTC ISO-8601 'YYYY-MM-DDTHH:MM:SSZ', got {m.get('collected_at_utc')!r}")

    collector = m.get("collector") or {}
    if collector.get("read_only") is not True:
        errors.append("collector.read_only must be true — the collector must not modify the system")
    if collector.get("elevated") is not False:
        errors.append("collector.elevated must be false — collection must run without administrator rights")

    # Every field must carry status + source_command + collected_at.
    field_count = 0
    for path, field in walk_fields({k: m.get(k) for k in SECTION_KEYS if k in m}):
        field_count += 1
        if field.get("status") not in VALID_STATUS:
            errors.append(f"{path}: status must be one of {sorted(VALID_STATUS)}, got {field.get('status')!r}")
        if not field.get("source_command"):
            errors.append(f"{path}: source_command is required")
        if not UTC_RE.match(str(field.get("collected_at", ""))):
            errors.append(f"{path}: collected_at must be UTC ISO-8601")
        if field.get("status") == "not_recorded":
            if field.get("value") is not None:
                errors.append(f"{path}: not_recorded field must have value null")
            if not field.get("note"):
                errors.append(f"{path}: not_recorded field must carry a note explaining why")
        if field.get("status") == "observed" and field.get("value") is None:
            errors.append(f"{path}: observed field must not have a null value")
    if field_count == 0:
        errors.append("manifest contains no collectable fields")

    # The declared not_recorded_reasons list must match reality.
    actual_gaps = {
        path for path, f in walk_fields({k: m.get(k) for k in SECTION_KEYS if k in m})
        if f.get("status") == "not_recorded"
    }
    declared_gaps = {r.get("field") for r in (m.get("not_recorded_reasons") or [])}
    for missing in sorted(actual_gaps - declared_gaps):
        errors.append(f"not_recorded field '{missing}' is absent from not_recorded_reasons")
    for extra in sorted(declared_gaps - actual_gaps):
        errors.append(f"not_recorded_reasons lists '{extra}' but that field is not not_recorded")


def scan_sensitive(raw: str, errors: list) -> list:
    hits = []
    for label, pattern, why in SENSITIVE_PATTERNS:
        for match in pattern.finditer(raw):
            snippet = match.group(0)
            # Redact the hit itself so the report never reproduces the sensitive value.
            redacted = snippet[:6] + "…[redacted]" if len(snippet) > 6 else "[redacted]"
            hits.append((label, redacted, why))
    for label, redacted, why in hits:
        errors.append(f"SENSITIVE {label}: {redacted} — {why}")
    return hits


def validate_file(path: Path, loaded: list | None = None) -> int:
    errors: list[str] = []
    warnings: list[str] = []
    try:
        raw = path.read_text(encoding="utf-8")
    except UnicodeDecodeError as exc:
        print(f"{path.name}: FAIL — not valid UTF-8: {exc}", file=sys.stderr)
        return 1
    try:
        m = json.loads(raw)
    except json.JSONDecodeError as exc:
        print(f"{path.name}: FAIL — invalid JSON: {exc}", file=sys.stderr)
        return 1

    validate_structure(m, path, errors, warnings)
    hits = scan_sensitive(raw, errors)
    if loaded is not None:
        loaded.append((path, m))

    gaps = m.get("not_recorded_reasons") or []
    print(f"--- {path.name} ---")
    print(f"  manifest_kind   : {m.get('manifest_kind')}")
    if m.get("manifest_kind") == "template":
        print(f"  template_id     : {m.get('template_id')}")
    else:
        print(f"  registry_id     : {m.get('registry_id')}")
        print(f"  machine_id      : {m.get('machine_id')}")
        print(f"  machine_label   : {m.get('machine_label')}  (display only)")
    print(f"  role            : {m.get('role')}")
    print(f"  collected_at_utc: {m.get('collected_at_utc')}")
    print(f"  manifest_hash   : {canonical_manifest_hash(m)}")
    print(f"  not_recorded    : {len(gaps)}  {[g.get('field') for g in gaps]}")
    print(f"  sensitive hits  : {len(hits)}")
    for w in warnings:
        print(f"  WARN: {w}")
    if errors:
        print(f"  RESULT: FAIL ({len(errors)} problem(s))")
        for e in errors:
            print(f"    - {e}")
        return 1
    print("  RESULT: PASS (schema valid, no sensitive fields)")
    return 0


def validate_identity_uniqueness(loaded: list) -> list[str]:
    """registry_id and template_id must be unique across the registry directory.

    machine_id may legitimately repeat: successive snapshots of the same machine
    share it. What must never repeat is the snapshot identity a report cites.
    """
    errors: list[str] = []
    for key in ("registry_id", "template_id"):
        seen: dict[str, str] = {}
        for path, m in loaded:
            value = m.get(key)
            if not value:
                continue
            if value in seen:
                errors.append(f"duplicate {key} '{value}' in {path.name} and {seen[value]}")
            seen[value] = path.name
    # A machine may have many snapshots, but not two different roles under one id.
    roles: dict[str, tuple[str, str]] = {}
    for path, m in loaded:
        mid = m.get("machine_id")
        if not mid:
            continue
        role = str(m.get("role"))
        if mid in roles and roles[mid][0] != role:
            errors.append(f"machine_id '{mid}' is registered with conflicting roles "
                          f"'{roles[mid][0]}' ({roles[mid][1]}) and '{role}' ({path.name})")
        roles.setdefault(mid, (role, path.name))
    return errors


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="validate_manifest")
    ap.add_argument("manifests", nargs="*", help="manifest JSON paths")
    ap.add_argument("--dir", help="validate every *.json in this directory")
    args = ap.parse_args(argv)

    paths: list[Path] = [Path(p) for p in args.manifests]
    if args.dir:
        paths.extend(sorted(Path(args.dir).glob("*.json")))
    if not paths:
        ap.error("no manifest given")

    rc = 0
    loaded: list = []
    for p in paths:
        if not p.is_file():
            print(f"{p}: FAIL — file not found", file=sys.stderr)
            rc = 1
            continue
        rc |= validate_file(p, loaded)
        print()

    identity_errors = validate_identity_uniqueness(loaded)
    if identity_errors:
        rc = 1
        print("--- registry identity ---")
        for e in identity_errors:
            print(f"    - {e}")
        print()

    instances = sum(1 for _, m in loaded if m.get("manifest_kind") == "instance")
    templates = len(loaded) - instances
    print(f"instances: {instances}   templates: {templates} (templates are not environment facts)")
    print("OVERALL:", "PASS" if rc == 0 else "FAIL")
    return rc


if __name__ == "__main__":
    sys.exit(main())
