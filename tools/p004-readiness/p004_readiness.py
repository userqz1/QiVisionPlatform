#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Derive the single P-004 readiness projection from the registered facts.

REM-009 puts three kinds of information under exactly one authority each:

  environment facts   docs/gates/environment/manifests/**  + tools/environment-inventory/**
  test-data facts     tests/data-manifests/**              + tools/testdata-generation/**
  P-004 readiness     this tool, rendered into docs/gates/preparation/P004_READINESS.md

The readiness layer stores no machine configuration, no dataset content and no
payload hash of its own. It references ``registry_id`` / ``machine_id`` for an
environment fact and ``dataset_id`` + ``manifest_hash`` for a data fact, and it
recomputes those hashes on every run, so a fact cannot drift underneath a report
that claims to describe it.

Subcommands
-----------
    derive          recompute the projection and write the report + JSON sidecar
    check           recompute and fail if the committed report has drifted
    xref            cross-reference integrity only (identities and hashes)
    authority       assert one authority per fact kind and no second fact template
    check-perf-ref  a performance report must cite registry_id + machine_id

Standard library only. Exit codes: 0 = OK, 1 = problem found, 2 = usage error.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
from pathlib import Path

# Derived Gate states. REM-009 section 2.2 keeps these disjoint from the source
# fact states (observed / declared / not_recorded / planned / generated / real);
# a Gate state may never be written back onto a fact.
GATE_STATES = ("DRAFT", "BLOCKED", "NOT_VERIFIED", "READY", "NOT_APPLICABLE")

ENV_MANIFEST_DIR = "docs/gates/environment/manifests"
DATA_MANIFEST_DIRS = ("tests/data-manifests/smoke", "tests/data-manifests/large")
REPORT_MD = "docs/gates/preparation/P004_READINESS.md"
REPORT_JSON = "docs/gates/preparation/P004_READINESS.json"
ATTESTATIONS = "docs/gates/preparation/P004_REVIEW_ATTESTATIONS.json"
REQUIREMENTS = "tools/p004-readiness/requirements.json"

PROJECTION_SCHEMA = "qivision.p004-readiness/1"


# --------------------------------------------------------------------------- hashing


def canonical_hash(obj) -> str:
    """SHA-256 over canonical JSON. Identical to the environment validator's rule."""
    payload = json.dumps(obj, sort_keys=True, separators=(",", ":"),
                         ensure_ascii=False).encode("utf-8")
    return hashlib.sha256(payload).hexdigest()


def load_json(path: Path):
    return json.loads(path.read_text(encoding="utf-8"))


# --------------------------------------------------------------------------- facts


class Facts:
    """Everything the projection is allowed to read, loaded once and hashed."""

    def __init__(self, repo_root: Path) -> None:
        self.repo_root = repo_root
        self.errors: list[str] = []
        self.environments: list[dict] = []
        self.datasets: list[dict] = []
        self.attestations: list[dict] = []
        self._load_environments()
        self._load_datasets()
        self._load_attestations()

    def _load_environments(self) -> None:
        base = self.repo_root / ENV_MANIFEST_DIR
        for path in sorted(base.glob("*.json")):
            manifest = load_json(path)
            entry = {
                "path": path.relative_to(self.repo_root).as_posix(),
                "manifest_kind": manifest.get("manifest_kind"),
                "registry_id": manifest.get("registry_id"),
                "machine_id": manifest.get("machine_id"),
                "template_id": manifest.get("template_id"),
                "role": manifest.get("role"),
                "manifest_hash": canonical_hash(manifest),
                "raw": manifest,
            }
            # A template is not a machine. Dropping it here is what makes it
            # structurally impossible for an empty shell to satisfy a requirement.
            if entry["manifest_kind"] != "instance":
                continue
            if not entry["registry_id"] or not entry["machine_id"]:
                self.errors.append(f"{entry['path']}: instance manifest without a stable identity")
                continue
            self.environments.append(entry)

    def _load_datasets(self) -> None:
        for rel in DATA_MANIFEST_DIRS:
            base = self.repo_root / rel
            if not base.is_dir():
                continue
            for path in sorted(base.glob("*.json")):
                manifest = load_json(path)
                rel_path = path.relative_to(self.repo_root).as_posix()
                # RV-P004-P2-01: the projection reads generation_status, it never assumes
                # one. An absent value used to be read as "generated", which let a manifest
                # that never claimed a payload be projected as payload-backed.
                generation_status = manifest.get("generation_status")
                if generation_status not in ("generated", "planned"):
                    self.errors.append(
                        f"{rel_path}: generation_status must be stated explicitly as "
                        f"'generated' or 'planned'; got {generation_status!r}. The "
                        f"projection does not default it.")
                    continue
                self.datasets.append({
                    "path": rel_path,
                    "dataset_id": manifest.get("dataset_id"),
                    "generation_status": generation_status,
                    "manifest_hash": canonical_hash(manifest),
                    "raw": manifest,
                })

    def _load_attestations(self) -> None:
        path = self.repo_root / ATTESTATIONS
        if not path.is_file():
            self.errors.append(f"{ATTESTATIONS} is missing; independent review cannot be assessed")
            return
        doc = load_json(path)
        if doc.get("schema_version") != "qivision.p004-review-attestations/1":
            self.errors.append(f"{ATTESTATIONS}: unsupported schema_version")
            return
        self.attestations = doc.get("attestations") or []

    # -- lookups -----------------------------------------------------------

    def environments_for_role(self, role: str) -> list[dict]:
        return [e for e in self.environments if e["role"] == role]

    def attestation_for(self, fact_ref: dict) -> dict | None:
        """Return a valid non-Builder attestation for this exact fact, else None.

        An attestation only counts when it names the same identity *and* the same
        manifest hash. A fact that changed after review is an unreviewed fact.
        """
        for att in self.attestations:
            ref = att.get("fact_ref") or {}
            if ref.get("kind") != fact_ref.get("kind"):
                continue
            if fact_ref.get("kind") == "environment":
                same = (ref.get("registry_id") == fact_ref.get("registry_id")
                        and ref.get("machine_id") == fact_ref.get("machine_id"))
            else:
                same = ref.get("dataset_id") == fact_ref.get("dataset_id")
            if not same:
                continue
            if ref.get("manifest_hash") != fact_ref.get("manifest_hash"):
                continue
            if not att.get("reviewed_by") or not att.get("reviewed_utc"):
                continue
            if att.get("reviewer_is_builder") is not False:
                continue
            return att
        return None


# --------------------------------------------------------------------------- helpers


def field_status(manifest: dict, dotted: str) -> tuple[str, str]:
    """Return (status, note) for a manifest field path.

    ``os`` addresses a whole section that is itself one field; ``toolchain.cmake``
    addresses a leaf inside a section. A path that does not exist is reported as
    ``absent`` rather than silently treated as recorded.
    """
    node = manifest
    for part in dotted.split("."):
        if not isinstance(node, dict) or part not in node:
            return "absent", f"field '{dotted}' is not present in the manifest"
        node = node[part]
    if isinstance(node, dict) and "status" in node:
        return str(node["status"]), str(node.get("note") or "")
    return "absent", f"field '{dotted}' is not a collectable field"


def nominal_points(manifest: dict) -> int:
    """The matrix size a cloud declares, independent of how many points it stores.

    An unorganized 3-million-point cloud stores fewer than 3 000 000 points because
    invalid ones are omitted, so ``stored_points`` cannot identify a matrix row.
    """
    shape = manifest.get("shape") or {}
    for key in ("total_grid_cells", "stored_points"):
        value = shape.get(key)
        if isinstance(value, int):
            return value
    return 0


def dataset_matches(manifest: dict, match: dict) -> bool:
    if "dataset_kind" in match and manifest.get("dataset_kind") != match["dataset_kind"]:
        return False
    if "logical_type" in match and manifest.get("logical_type") != match["logical_type"]:
        return False
    if "organized" in match and manifest.get("organized") is not match["organized"]:
        return False
    # Exact, not "at least": the Gate A matrix rows for 3 M and 5 M are distinct
    # requirements, so a 5 M cloud must never be counted as satisfying the 3 M row.
    if "nominal_points" in match and nominal_points(manifest) != match["nominal_points"]:
        return False
    if "required_field_set" in match:
        fields = set(manifest.get("field_set") or [])
        if not set(match["required_field_set"]).issubset(fields):
            return False
    if "min_frame_count" in match:
        sequence = manifest.get("sequence") or {}
        if not isinstance(sequence.get("frame_count"), int):
            return False
        if sequence["frame_count"] < match["min_frame_count"]:
            return False
    return True


# --------------------------------------------------------------------------- projection


def project_environment(req: dict, facts: Facts) -> dict:
    role = req["match"]["role"]
    candidates = facts.environments_for_role(role)
    blocking: list[str] = []
    notes: list[str] = []

    if not candidates:
        return {
            "fact_ref": None,
            "status": "BLOCKED",
            "blocking_reasons": [
                f"no registered environment instance declares role '{role}'. "
                f"A *.template.json shell carries no machine_id and is not a fact."
            ],
            "notes": notes,
        }

    # Several snapshots of one machine are legal; the newest registry_id wins and
    # the rest are recorded as superseded so nothing silently disappears.
    candidates = sorted(candidates, key=lambda e: e["registry_id"], reverse=True)
    chosen = candidates[0]
    for other in candidates[1:]:
        notes.append(f"superseded snapshot {other['registry_id']} ({other['path']})")

    fact_ref = {
        "kind": "environment",
        "registry_id": chosen["registry_id"],
        "machine_id": chosen["machine_id"],
        "manifest_hash": chosen["manifest_hash"],
        "path": chosen["path"],
    }

    declared_only: list[str] = []
    for dotted in req.get("required_fields", []):
        status, note = field_status(chosen["raw"], dotted)
        if status == "not_recorded":
            blocking.append(f"required field '{dotted}' is not_recorded"
                            + (f" ({note})" if note else ""))
        elif status == "absent":
            blocking.append(f"required field '{dotted}' is absent from the manifest")
        elif status == "declared":
            declared_only.append(dotted)
    if declared_only:
        notes.append("declared but not observed: " + ", ".join(declared_only))

    return {"fact_ref": fact_ref, "status": None, "blocking_reasons": blocking, "notes": notes}


def project_test_data(req: dict, facts: Facts) -> dict:
    match = req["match"]
    blocking: list[str] = []
    notes: list[str] = []
    candidates = [d for d in facts.datasets if dataset_matches(d["raw"], match)]

    if not candidates:
        return {
            "fact_ref": None,
            "status": "BLOCKED",
            "blocking_reasons": [
                "no registered dataset satisfies "
                + json.dumps(match, sort_keys=True, ensure_ascii=False)
            ],
            "notes": notes,
        }

    # Deterministic choice: a dataset with a payload beats a planned one, then the
    # closest field-set match beats a wider one, then dataset_id breaks the tie.
    required_fields = set(match.get("required_field_set") or [])

    def rank(entry: dict) -> tuple:
        raw = entry["raw"]
        planned = entry["generation_status"] == "planned"
        extra_fields = len(set(raw.get("field_set") or []) - required_fields)
        return (planned, extra_fields, entry["dataset_id"])

    candidates = sorted(candidates, key=rank)
    chosen = candidates[0]
    manifest = chosen["raw"]
    others = [c["dataset_id"] for c in candidates[1:]]
    if others:
        notes.append("other candidates: " + ", ".join(others))

    fact_ref = {
        "kind": "test_data",
        "dataset_id": chosen["dataset_id"],
        "manifest_hash": chosen["manifest_hash"],
        "path": chosen["path"],
    }

    source_kind = manifest.get("source_kind")
    if chosen["generation_status"] == "planned":
        blocking.append("dataset is 'planned': no payload exists and no content hash can be "
                        "recomputed")
    else:
        content_hash = ((manifest.get("payload") or {}).get("content_hash") or {}).get("value")
        if not content_hash:
            blocking.append("dataset has no content hash")

    if req.get("real_device_evidence_required") and source_kind != "real":
        blocking.append(f"requirement asks for real device evidence but the dataset is "
                        f"'{source_kind}'")
    if source_kind == "synthetic":
        notes.append("SYNTHETIC: valid as an entry load, never as evidence of real sensor "
                     "accuracy, noise or device performance")

    rates = req.get("required_dynamic_rates_hz")
    if rates:
        declared = ((manifest.get("dynamic_sequence") or {}).get("rates_hz")) or []
        missing = [r for r in rates if r not in declared]
        if missing:
            blocking.append(f"dynamic replacement rates {missing} Hz are not declared by the "
                            f"dataset manifest (dynamic_sequence.rates_hz)")

    if manifest.get("revalidation_required") is True:
        notes.append("revalidation_required: the Data Contract snapshot this dataset was built "
                     "against is a CANDIDATE")

    return {"fact_ref": fact_ref, "status": None, "blocking_reasons": blocking, "notes": notes}


def project_review(facts: Facts) -> dict:
    covered = len(facts.attestations)
    total = len(facts.environments) + len(facts.datasets)
    if covered == 0:
        return {
            "fact_ref": None,
            "status": "BLOCKED",
            "blocking_reasons": [
                f"0 of {total} registered facts carry a non-Builder review attestation "
                f"({ATTESTATIONS})"
            ],
            "notes": [],
        }
    stale = []
    for att in facts.attestations:
        ref = att.get("fact_ref") or {}
        probe = dict(ref)
        if facts.attestation_for(probe) is None:
            stale.append(ref)
    blocking = []
    if stale:
        blocking.append(f"{len(stale)} attestation(s) do not resolve to a current fact hash")
    if covered < total:
        blocking.append(f"only {covered} of {total} registered facts are attested")
    return {"fact_ref": None, "status": None, "blocking_reasons": blocking, "notes": []}


def finalise_status(row: dict, facts: Facts) -> str:
    """Apply the invariants that keep an unproven fact out of READY.

    Three of them are the whole point of the consolidation:
      * anything blocking stays BLOCKED;
      * a fact with no valid non-Builder attestation can reach NOT_VERIFIED at best;
      * an attestation must match the *current* manifest hash to count at all.
    """
    if row["blocking_reasons"]:
        return "BLOCKED"
    if row.get("status") in GATE_STATES:
        return row["status"]
    fact_ref = row.get("fact_ref")
    if fact_ref is None:
        # Only the review requirement reaches here with no blocking reason.
        return "NOT_VERIFIED"
    attestation = facts.attestation_for(fact_ref)
    if attestation is None:
        return "NOT_VERIFIED"
    return "READY"


def aggregate(rows: list[dict]) -> str:
    """Most conservative wins. NOT_APPLICABLE is ignored, never counted as pass."""
    considered = [r["status"] for r in rows if r["status"] != "NOT_APPLICABLE"]
    if any(s == "BLOCKED" for s in considered):
        return "BLOCKED"
    if any(s in ("DRAFT", "NOT_VERIFIED") for s in considered):
        return "NOT_VERIFIED"
    if not considered:
        return "BLOCKED"
    return "READY"


def build_projection(repo_root: Path) -> tuple[dict, list[str]]:
    facts = Facts(repo_root)
    spec = load_json(repo_root / REQUIREMENTS)
    rows: list[dict] = []

    for req in spec["requirements"]:
        domain = req["fact_domain"]
        if domain == "environment":
            partial = project_environment(req, facts)
        elif domain == "test_data":
            partial = project_test_data(req, facts)
        elif domain == "review":
            partial = project_review(facts)
        else:
            partial = {"fact_ref": None, "status": "DRAFT",
                       "blocking_reasons": [f"unknown fact_domain '{domain}'"], "notes": []}

        row = {
            "requirement_id": req["requirement_id"],
            "title": req["title"],
            "scope_role_or_dataset": req["scope_role_or_dataset"],
            "fact_domain": domain,
            "fact_ref": partial["fact_ref"],
            "status": partial.get("status"),
            "blocking_reasons": partial["blocking_reasons"],
            "notes": partial["notes"],
            "evidence_refs": [],
            "reviewed_by": None,
            "reviewed_utc": None,
        }
        attestation = facts.attestation_for(row["fact_ref"]) if row["fact_ref"] else None
        if attestation:
            row["reviewed_by"] = attestation.get("reviewed_by")
            row["reviewed_utc"] = attestation.get("reviewed_utc")
            row["evidence_refs"] = list(attestation.get("evidence_refs") or [])
        row["status"] = finalise_status(row, facts)
        rows.append(row)

    projection = {
        "schema_version": PROJECTION_SCHEMA,
        "work_item": spec["work_item"],
        "requirements_spec_hash": canonical_hash(spec),
        "fact_inventory": {
            "environment_instances": [
                {"registry_id": e["registry_id"], "machine_id": e["machine_id"],
                 "role": e["role"], "manifest_hash": e["manifest_hash"], "path": e["path"]}
                for e in facts.environments
            ],
            "datasets": [
                {"dataset_id": d["dataset_id"], "manifest_hash": d["manifest_hash"],
                 "source_kind": d["raw"].get("source_kind"),
                 "generation_status": d["generation_status"],
                 "path": d["path"]}
                for d in facts.datasets
            ],
        },
        "rows": rows,
        "aggregate_status": aggregate(rows),
    }
    return projection, facts.errors


# --------------------------------------------------------------------------- rendering


def render_markdown(projection: dict) -> str:
    rows = projection["rows"]
    counts = {state: sum(1 for r in rows if r["status"] == state) for state in GATE_STATES}
    lines: list[str] = []
    add = lines.append

    add("# P-004 就绪投影（派生，不是事实来源）")
    add("")
    add("<!-- GENERATED FILE — do not edit by hand.")
    add("     Regenerate: python tools/p004-readiness/p004_readiness.py derive --repo-root .")
    add("     Drift check: python tools/p004-readiness/p004_readiness.py check --repo-root . -->")
    add("")
    add("| 项目 | 值 |")
    add("|---|---|")
    add(f"| Schema | `{projection['schema_version']}` |")
    add(f"| Work Item | `{projection['work_item']}` |")
    add(f"| 需求规格哈希 | `{projection['requirements_spec_hash'][:16]}…` |")
    add(f"| **聚合状态** | **{projection['aggregate_status']}** |")
    add("")
    add("本文件由 `tools/p004-readiness/p004_readiness.py` 从已登记事实计算得出。"
        "它**不保存**第二份机器配置、数据内容或载荷哈希，只引用 "
        "`registry_id` / `machine_id`（环境）与 `dataset_id` + `manifest_hash`（数据）。"
        "环境事实的唯一权威是 `docs/gates/environment/manifests/**` + "
        "`tools/environment-inventory/**`；测试数据事实的唯一权威是 "
        "`tests/data-manifests/**` + `tools/testdata-generation/**`。")
    add("")
    add("派生 Gate 状态取值只有 `DRAFT/BLOCKED/NOT_VERIFIED/READY/NOT_APPLICABLE`，"
        "与来源事实状态（`observed/declared/not_recorded/planned/generated/real`）正交，"
        "**不得反写回事实**，也**不得把 `synthetic` 转写成 `real`**。")
    add("")
    add("## 1. 状态汇总")
    add("")
    add("| 状态 | 条目数 |")
    add("|---|---:|")
    for state in GATE_STATES:
        add(f"| `{state}` | {counts[state]} |")
    add("")
    add(f"聚合规则：任一必需项 `BLOCKED` 则总体 `BLOCKED`；无阻断但存在 `DRAFT`/`NOT_VERIFIED` "
        f"时总体不得为 `READY`。当前总体为 **{projection['aggregate_status']}**。")
    add("")
    add("## 2. 就绪投影")
    add("")
    add("| requirement_id | scope | fact_ref | status | reviewed_by | reviewed_utc |")
    add("|---|---|---|---|---|---|")
    for row in rows:
        ref = row["fact_ref"]
        if ref is None:
            ref_text = "—"
        elif ref["kind"] == "environment":
            ref_text = f"`{ref['registry_id']}` / `{ref['machine_id']}` @ `{ref['manifest_hash'][:12]}…`"
        else:
            ref_text = f"`{ref['dataset_id']}` @ `{ref['manifest_hash'][:12]}…`"
        add(f"| `{row['requirement_id']}` | `{row['scope_role_or_dataset']}` | {ref_text} | "
            f"**{row['status']}** | {row['reviewed_by'] or '—'} | {row['reviewed_utc'] or '—'} |")
    add("")
    add("## 3. 阻断原因")
    add("")
    any_blocking = False
    for row in rows:
        if not row["blocking_reasons"]:
            continue
        any_blocking = True
        add(f"### `{row['requirement_id']}` — {row['title']}")
        add("")
        for reason in row["blocking_reasons"]:
            add(f"- {reason}")
        add("")
    if not any_blocking:
        add("无。")
        add("")
    add("## 4. 备注")
    add("")
    noted = False
    for row in rows:
        if not row["notes"]:
            continue
        noted = True
        add(f"- `{row['requirement_id']}`: " + "；".join(row["notes"]))
    if not noted:
        add("无。")
    add("")
    add("## 5. 事实清单（只列身份与哈希）")
    add("")
    add("### 5.1 环境实例")
    add("")
    add("| registry_id | machine_id | role | manifest_hash | 路径 |")
    add("|---|---|---|---|---|")
    for env in projection["fact_inventory"]["environment_instances"]:
        add(f"| `{env['registry_id']}` | `{env['machine_id']}` | `{env['role']}` | "
            f"`{env['manifest_hash'][:16]}…` | `{env['path']}` |")
    if not projection["fact_inventory"]["environment_instances"]:
        add("| — | — | — | — | 无已登记实例 |")
    add("")
    add("模板文件（`*.template.json`）不带 `machine_id`/`registry_id`，"
        "不是环境事实，也不出现在本表。")
    add("")
    add("### 5.2 数据集")
    add("")
    add("| dataset_id | source_kind | generation_status | manifest_hash |")
    add("|---|---|---|---|")
    for ds in projection["fact_inventory"]["datasets"]:
        add(f"| `{ds['dataset_id']}` | `{ds['source_kind']}` | `{ds['generation_status']}` | "
            f"`{ds['manifest_hash'][:16]}…` |")
    add("")
    add("## 6. 本文件不能证明什么")
    add("")
    add("- 不宣称 Gate A 入口已满足，也不解除 DC/DM、人类角色、D8-A、Review Eval 等其他入口条件；")
    add("- 不把开发机 `observed` 解释为代表性目标工控机 `READY`；")
    add("- 不把 `synthetic` 或 `planned` 数据解释为真实设备证据；")
    add("- `reviewed_by` / `reviewed_utc` 只记录独立复核发生过，不等于架构批准；")
    add("- `NOT_APPLICABLE` 必须来自明确的 Gate 范围决定或 Waiver，Builder 不得自行填写。")
    add("")
    return "\n".join(lines) + "\n"


# --------------------------------------------------------------------------- commands


def cmd_derive(args) -> int:
    repo_root = Path(args.repo_root).resolve()
    projection, errors = build_projection(repo_root)
    if errors:
        for e in errors:
            print(f"  - {e}", file=sys.stderr)
        print("DERIVE: FAIL (fact layer is inconsistent)", file=sys.stderr)
        return 1
    # newline="\n" so the file on disk matches what Git stores. Without it the reports
    # are written with platform line endings, and every Git invocation warns about the
    # pending renormalisation — noise that also breaks callers which redirect stderr.
    (repo_root / REPORT_JSON).write_text(
        json.dumps(projection, indent=2, ensure_ascii=False) + "\n",
        encoding="utf-8", newline="\n")
    (repo_root / REPORT_MD).write_text(render_markdown(projection),
                                       encoding="utf-8", newline="\n")
    for row in projection["rows"]:
        print(f"  {row['status']:<15} {row['requirement_id']}")
    print(f"AGGREGATE: {projection['aggregate_status']}")
    print(f"written: {REPORT_JSON}")
    print(f"written: {REPORT_MD}")
    return 0


def cmd_check(args) -> int:
    repo_root = Path(args.repo_root).resolve()
    projection, errors = build_projection(repo_root)
    problems = list(errors)

    json_path = repo_root / REPORT_JSON
    md_path = repo_root / REPORT_MD
    if not json_path.is_file() or not md_path.is_file():
        print("CHECK: FAIL (derived report is missing; run 'derive')", file=sys.stderr)
        return 1
    committed = load_json(json_path)
    if canonical_hash(committed) != canonical_hash(projection):
        problems.append("committed P004_READINESS.json does not match the recomputed projection")
    if md_path.read_text(encoding="utf-8") != render_markdown(projection):
        problems.append("committed P004_READINESS.md does not match the rendered projection")

    if problems:
        print(f"CHECK: FAIL ({len(problems)} problem(s))", file=sys.stderr)
        for p in problems:
            print(f"  - {p}", file=sys.stderr)
        return 1
    print(f"CHECK: OK (report matches the facts; aggregate {projection['aggregate_status']})")
    return 0


def cmd_xref(args) -> int:
    """Every reference in the report must resolve to a fact that still hashes the same."""
    repo_root = Path(args.repo_root).resolve()
    facts = Facts(repo_root)
    problems = list(facts.errors)

    json_path = repo_root / REPORT_JSON
    if not json_path.is_file():
        print("XREF: FAIL (derived report is missing; run 'derive')", file=sys.stderr)
        return 1
    report = load_json(json_path)

    env_by_registry = {e["registry_id"]: e for e in facts.environments}
    data_by_id = {d["dataset_id"]: d for d in facts.datasets}
    resolved = 0

    for row in report.get("rows", []):
        ref = row.get("fact_ref")
        if ref is None:
            continue
        if ref["kind"] == "environment":
            env = env_by_registry.get(ref["registry_id"])
            if env is None:
                problems.append(f"{row['requirement_id']}: registry_id '{ref['registry_id']}' "
                                f"does not resolve to a registered environment instance")
                continue
            if env["machine_id"] != ref["machine_id"]:
                problems.append(f"{row['requirement_id']}: machine_id mismatch — report says "
                                f"'{ref['machine_id']}', fact says '{env['machine_id']}'")
            if env["manifest_hash"] != ref["manifest_hash"]:
                problems.append(f"{row['requirement_id']}: environment manifest_hash drifted "
                                f"since the report was written")
            resolved += 1
        else:
            ds = data_by_id.get(ref["dataset_id"])
            if ds is None:
                problems.append(f"{row['requirement_id']}: dataset_id '{ref['dataset_id']}' "
                                f"does not resolve to a registered dataset manifest")
                continue
            if ds["manifest_hash"] != ref["manifest_hash"]:
                problems.append(f"{row['requirement_id']}: dataset manifest_hash drifted since "
                                f"the report was written")
            resolved += 1

    # No READY may exist without a matching attestation, whatever the file says.
    for row in report.get("rows", []):
        if row.get("status") != "READY":
            continue
        if row.get("fact_ref") is None or facts.attestation_for(row["fact_ref"]) is None:
            problems.append(f"{row['requirement_id']}: status READY without a valid non-Builder "
                            f"attestation for the current fact hash")

    print(f"resolved fact references: {resolved}")
    if problems:
        print(f"XREF: FAIL ({len(problems)} problem(s))", file=sys.stderr)
        for p in problems:
            print(f"  - {p}", file=sys.stderr)
        return 1
    print("XREF: OK")
    return 0


FACT_TEMPLATE_MARKERS = re.compile(
    r"(environment_registry|environment-registry|testdata_registry|testdata-registry|"
    r"ENVIRONMENT_REGISTRY|TESTDATA_REGISTRY)", re.IGNORECASE)


def cmd_authority(args) -> int:
    """Assert exactly one authority per fact kind and no competing fact template."""
    repo_root = Path(args.repo_root).resolve()
    problems: list[str] = []

    expected = {
        "environment validator": ["tools/environment-inventory/validate_manifest.py"],
        "environment instance directory": [ENV_MANIFEST_DIR],
        "dataset schema": ["tests/data-manifests/schema/dataset_manifest.schema.json"],
        "dataset validator": ["tools/testdata-generation/validate_datasets.py"],
        "derived readiness report": [REPORT_MD, REPORT_JSON],
    }
    for label, paths in expected.items():
        for rel in paths:
            if not (repo_root / rel).exists():
                problems.append(f"{label}: expected authority path '{rel}' is missing")

    # A second environment or test-data *fact* template — in any markup — would
    # recreate the duplicate-authority problem REM-009 exists to remove.
    for pattern in ("**/*.yaml", "**/*.yml"):
        for path in sorted((repo_root / "docs").glob(pattern)):
            text = path.read_text(encoding="utf-8", errors="replace")
            if FACT_TEMPLATE_MARKERS.search(path.name) or FACT_TEMPLATE_MARKERS.search(text):
                problems.append(f"second fact template found: "
                                f"{path.relative_to(repo_root).as_posix()} — environment facts "
                                f"are JSON manifests and test-data facts are dataset manifests")

    # Only one schema may define dataset facts.
    schema_dir = repo_root / "tests/data-manifests/schema"
    schemas = sorted(schema_dir.glob("*.schema.json")) if schema_dir.is_dir() else []
    if len(schemas) != 1:
        problems.append(f"expected exactly one dataset fact schema, found {len(schemas)}")

    print(f"authority paths checked: {sum(len(v) for v in expected.values())}")
    if problems:
        print(f"AUTHORITY: FAIL ({len(problems)} problem(s))", file=sys.stderr)
        for p in problems:
            print(f"  - {p}", file=sys.stderr)
        return 1
    print("AUTHORITY: OK (one environment authority, one test-data authority, "
          "one derived readiness report)")
    return 0


def check_perf_reference(report: dict, facts: Facts) -> list[str]:
    """A performance report must cite a registered snapshot, not a hardware name."""
    problems: list[str] = []
    ref = report.get("environment_ref")
    if not isinstance(ref, dict):
        return ["performance report has no environment_ref block: it must cite registry_id and "
                "machine_id, not a free-text hardware name"]
    for key in ("registry_id", "machine_id"):
        if not ref.get(key):
            problems.append(f"performance report environment_ref.{key} is missing")
    if problems:
        return problems
    env = next((e for e in facts.environments if e["registry_id"] == ref["registry_id"]), None)
    if env is None:
        return [f"environment_ref.registry_id '{ref['registry_id']}' does not resolve to a "
                f"registered environment instance"]
    if env["machine_id"] != ref["machine_id"]:
        problems.append(f"environment_ref.machine_id '{ref['machine_id']}' does not match "
                        f"registry_id '{ref['registry_id']}' (registered: '{env['machine_id']}')")
    if ref.get("manifest_hash") and ref["manifest_hash"] != env["manifest_hash"]:
        problems.append("environment_ref.manifest_hash does not match the current environment "
                        "manifest: the report describes a snapshot that has since changed")
    for dataset_ref in report.get("dataset_refs") or []:
        ds = next((d for d in facts.datasets
                   if d["dataset_id"] == dataset_ref.get("dataset_id")), None)
        if ds is None:
            problems.append(f"dataset_ref '{dataset_ref.get('dataset_id')}' does not resolve to a "
                            f"registered dataset manifest")
            continue
        if dataset_ref.get("manifest_hash") and dataset_ref["manifest_hash"] != ds["manifest_hash"]:
            problems.append(f"dataset_ref '{dataset_ref['dataset_id']}' manifest_hash has drifted")
    return problems


def cmd_check_perf_ref(args) -> int:
    repo_root = Path(args.repo_root).resolve()
    facts = Facts(repo_root)
    rc = 0
    for rel in args.report:
        path = Path(rel)
        if not path.is_absolute():
            path = repo_root / rel
        if not path.is_file():
            print(f"{rel}: FAIL — file not found", file=sys.stderr)
            rc = 1
            continue
        problems = check_perf_reference(load_json(path), facts)
        if problems:
            rc = 1
            print(f"--- {path.name}: FAIL ({len(problems)} problem(s))", file=sys.stderr)
            for p in problems:
                print(f"    - {p}", file=sys.stderr)
        else:
            print(f"--- {path.name}: PASS (cites a registered registry_id + machine_id)")
    print("PERF-REF:", "OK" if rc == 0 else "FAIL")
    return rc


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="p004_readiness")
    ap.add_argument("--repo-root", default=".")
    sub = ap.add_subparsers(dest="command", required=True)
    for name, handler in (("derive", cmd_derive), ("check", cmd_check),
                          ("xref", cmd_xref), ("authority", cmd_authority)):
        p = sub.add_parser(name)
        p.add_argument("--repo-root", default=".")
        p.set_defaults(func=handler)
    p = sub.add_parser("check-perf-ref")
    p.add_argument("report", nargs="+")
    p.add_argument("--repo-root", default=".")
    p.set_defaults(func=cmd_check_perf_ref)

    args = ap.parse_args(argv)
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
