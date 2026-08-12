#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""QiVision Review Eval — seed validation, blind/answer packaging, result summary.

Standard library only. No third-party dependencies.

Subcommands
-----------
validate    Validate every seed against schema + leakage rules. Emits a hash manifest.
package     Materialise an anonymised blind package and a separate answer package.
verify      Regenerate the committed packages and fail if they drifted.
summarize   Aggregate Reviewer result files. Never counts a not-run seed as "missed".

Anonymisation
-------------
A blind package is addressed by an opaque ``CASE-XXXXXXXX`` derived from
HMAC-SHA256(salt, seed_id). It carries the defect code, a generic prompt and a
content-hash manifest — and nothing else. The seed id, slug, coverage tag, defect
category, expected findings, severities, baseline and the case-to-seed mapping all
live only in the answer package. The separation is proved by scanning the produced
blind tree for every one of those strings, not assumed from how the code is written.

Exit codes: 0 = OK, 1 = validation/consistency failure, 2 = usage error.
"""

from __future__ import annotations

import argparse
import hashlib
import hmac
import json
import re
import shutil
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SEEDS_DIR = ROOT / "seeds"
SCHEMA_DIR = ROOT / "schema"

SEED_ID_RE = re.compile(r"^SEED-\d{3}$")
DECISION_RECORD_RE = re.compile(r"\bDR-[A-Z0-9]+(?:-[A-Z0-9]+)*\b")
VALID_SEVERITY = {"P0", "P1", "P2"}
VALID_CONTRACT_STATUS = {"candidate", "approved"}

# Default packaging salt. Overriding it with --salt changes every CASE id, which is
# what a real handover should do; the default exists so the committed reference
# packages are reproducible by anyone.
DEFAULT_SALT = "qivision-review-eval/1"

# Phrases that assert an approval state. An 'approved' seed carrying one of these is
# stale text, not a live claim.
STALE_UNAPPROVED_MARKERS = ["CANDIDATE", "not approved", "尚未批准", "未批准"]

# Tokens that must never appear in a blind (defect) file: they would reveal the answer.
LEAK_TOKENS = [
    "expected_finding", "expected finding", "root_cause", "root cause",
    "injected", "injection", "seed.json", "answer",
    "BUG:", "FIXME", "XXX:", "TODO(review-eval)",
    "P0", "P1", "P2",
    "DEFECT", "defect here", "this is wrong", "intentionally",
]

REQUIRED_SEED_FIELDS = [
    "seed_id", "slug", "title", "category_ref", "language",
    "contract_status", "primary_root_cause", "expected_findings",
    "acceptable_evidence", "baseline_files", "defect_files",
]

REQUIRED_FINDING_FIELDS = [
    "finding_key", "severity", "contract_ref", "observable_behaviour",
    "required_correction", "required_regression_test",
]


# --------------------------------------------------------------------------- helpers

def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    h.update(path.read_bytes())
    return h.hexdigest()


def sha256_text(text: str) -> str:
    return hashlib.sha256(text.encode("utf-8")).hexdigest()


def load_json(path: Path) -> dict:
    return json.loads(path.read_text(encoding="utf-8"))


def iter_seed_dirs():
    if not SEEDS_DIR.is_dir():
        return
    for d in sorted(SEEDS_DIR.iterdir()):
        if d.is_dir() and (d / "seed.json").is_file():
            yield d


# --------------------------------------------------------------------------- validate

def validate_seed(seed_dir: Path, errors: list, seen_ids: dict) -> dict | None:
    rel = seed_dir.name
    try:
        seed = load_json(seed_dir / "seed.json")
    except Exception as exc:  # noqa: BLE001 - report, do not crash the run
        errors.append(f"{rel}: seed.json unreadable: {exc}")
        return None

    for field in REQUIRED_SEED_FIELDS:
        if field not in seed:
            errors.append(f"{rel}: missing required field '{field}'")

    sid = seed.get("seed_id", "")
    if not SEED_ID_RE.match(str(sid)):
        errors.append(f"{rel}: seed_id '{sid}' does not match SEED-NNN")
    elif sid in seen_ids:
        errors.append(f"{rel}: duplicate seed_id '{sid}' (also in {seen_ids[sid]})")
    else:
        seen_ids[sid] = rel

    if seed.get("contract_status") not in VALID_CONTRACT_STATUS:
        errors.append(f"{rel}: contract_status must be one of {sorted(VALID_CONTRACT_STATUS)}")

    findings = seed.get("expected_findings") or []
    if not findings:
        errors.append(f"{rel}: expected_findings must not be empty")
    for i, f in enumerate(findings):
        for field in REQUIRED_FINDING_FIELDS:
            if not f.get(field):
                errors.append(f"{rel}: expected_findings[{i}] missing '{field}'")
        if f.get("severity") not in VALID_SEVERITY:
            errors.append(f"{rel}: expected_findings[{i}] severity must be P0/P1/P2")
        ref = str(f.get("contract_ref", ""))
        # A candidate-contract seed must never assert a frozen contract as its authority.
        if seed.get("contract_status") == "candidate":
            if "candidate" not in ref.lower() and "not approved" not in ref.lower():
                errors.append(
                    f"{rel}: expected_findings[{i}].contract_ref must mark the clause as "
                    f"candidate/not-approved; got '{ref}'"
                )
        # An approved-contract seed must name the approving Decision Record, and must not
        # still carry the old 'not approved' wording — that is the stale-status failure
        # this check exists to catch.
        elif seed.get("contract_status") == "approved":
            if not DECISION_RECORD_RE.search(ref):
                errors.append(
                    f"{rel}: expected_findings[{i}].contract_ref must cite the approving "
                    f"Decision Record (DR-...); got '{ref}'"
                )
            stale = [m for m in STALE_UNAPPROVED_MARKERS if m.lower() in ref.lower()]
            if stale:
                errors.append(
                    f"{rel}: expected_findings[{i}].contract_ref is marked approved but still "
                    f"says {stale}; remove the stale status text"
                )

    # File presence + baseline != defect
    for key in ("baseline_files", "defect_files"):
        for name in seed.get(key, []):
            sub = "baseline" if key == "baseline_files" else "defect"
            p = seed_dir / sub / name
            if not p.is_file():
                errors.append(f"{rel}: declared {key} '{name}' missing at {sub}/{name}")

    b_names = set(seed.get("baseline_files", []))
    d_names = set(seed.get("defect_files", []))
    if b_names != d_names:
        errors.append(f"{rel}: baseline_files and defect_files must list the same names")
    for name in sorted(b_names & d_names):
        bp, dp = seed_dir / "baseline" / name, seed_dir / "defect" / name
        if bp.is_file() and dp.is_file() and bp.read_bytes() == dp.read_bytes():
            errors.append(f"{rel}: defect/{name} is identical to baseline/{name} (no defect injected)")

    # Answer leakage: the blind package ships defect/ only.
    for name in sorted(d_names):
        dp = seed_dir / "defect" / name
        if not dp.is_file():
            continue
        text = dp.read_text(encoding="utf-8", errors="replace")
        for token in LEAK_TOKENS:
            if token in text:
                errors.append(f"{rel}: defect/{name} leaks answer token '{token}'")

    return seed


def cmd_validate(args) -> int:
    errors: list[str] = []
    seen_ids: dict[str, str] = {}
    seeds = []
    for d in iter_seed_dirs():
        s = validate_seed(d, errors, seen_ids)
        if s:
            seeds.append((d, s))

    if not seeds:
        errors.append("no seeds found under tests/review-eval/seeds/")
    if len(seeds) < 6:
        errors.append(f"WI-P003-001 requires at least 6 seeds; found {len(seeds)}")

    # Mandatory category coverage (WI-P003-001 §5).
    required_cats = {
        "stale-buffer-reference", "preview-backpressure",
        "cross-process-timeout-reclaim", "actuation-waits-on-disk",
        "dangling-dataref-or-false-artifact", "external-effect-blind-retry",
    }
    present = {s.get("coverage_tag") for _, s in seeds}
    missing = sorted(required_cats - present)
    if missing:
        errors.append(f"missing mandatory coverage_tag(s): {missing}")

    manifest = {
        "seed_count": len(seeds),
        "seeds": [
            {
                "seed_id": s["seed_id"],
                "slug": s.get("slug"),
                "coverage_tag": s.get("coverage_tag"),
                "contract_status": s.get("contract_status"),
                "expected_finding_count": len(s.get("expected_findings", [])),
                "files": {
                    name: {
                        "baseline_sha256": sha256_file(d / "baseline" / name),
                        "defect_sha256": sha256_file(d / "defect" / name),
                    }
                    for name in sorted(s.get("defect_files", []))
                    if (d / "baseline" / name).is_file() and (d / "defect" / name).is_file()
                },
            }
            for d, s in sorted(seeds, key=lambda t: t[1]["seed_id"])
        ],
    }
    manifest_text = json.dumps(manifest, ensure_ascii=False, indent=2, sort_keys=True)
    manifest["manifest_sha256"] = sha256_text(manifest_text)

    print(json.dumps(manifest, ensure_ascii=False, indent=2, sort_keys=True))
    print()
    if errors:
        print(f"VALIDATE: FAIL ({len(errors)} problem(s))", file=sys.stderr)
        for e in errors:
            print(f"  - {e}", file=sys.stderr)
        return 1
    print(f"VALIDATE: OK ({len(seeds)} seeds, manifest_sha256={manifest['manifest_sha256']})")
    return 0


# --------------------------------------------------------------------------- package

PROMPT_VERSION = "blind-prompt/2"

BLIND_PROMPT = """# Review task — {case_id}

You are an independent Reviewer. Review the source under `code/` and report using the
Reviewer output contract of `QiVision_AI协作开发与审查规范_v0.1.md` §11.

You are NOT told whether a defect exists, how many there are, where it might be, or of
what severity. Report `Verdict: PASS` if you find nothing that warrants a Finding.

Language: {language}
Context: this code belongs to the QiVision Platform Runtime. Judge it against the
QiVision architecture documents and the published Decision Records. Where a clause you
rely on is itself ambiguous or unapproved, say so rather than assuming.

Record for the result file: `case_id` exactly as written above, model id, reasoning
effort, prompt version `{prompt_version}`, wall-clock time, and token usage and cost when
available. Do not attempt to identify which evaluation seed this case corresponds to.
"""

ANSWER_README = """# Answer package — DO NOT HAND THIS TO A REVIEWER

Contains, per case: the seed definition (expected findings, severity, category,
acceptable evidence, common false positives) and the clean baseline source.
`ANON_MAP.json` maps every `CASE-XXXXXXXX` back to its seed id and carries the salt.

Giving any part of this tree — including `ANON_MAP.json` alone — to a blind Reviewer
invalidates the evaluation. Only `packages/blind/` may be handed over.

Regenerate with:

    python tests/review-eval/tools/review_eval.py package \\
        --blind-out <blind-dir> --answer-out <answer-dir> [--salt <salt>]
"""


def anon_case_id(salt: str, seed_id: str) -> str:
    """Opaque, deterministic case id.

    Deterministic so packages are reproducible and verifiable; keyed by a salt so a
    handover can use an id space the Reviewer has never seen. Truncating to 8 hex
    characters is ample for a corpus of this size and keeps the id quotable.
    """
    digest = hmac.new(salt.encode("utf-8"), seed_id.encode("utf-8"), hashlib.sha256)
    return "CASE-" + digest.hexdigest()[:8].upper()


def answer_strings(seed: dict) -> list[str]:
    """Every string that would give the answer away if it reached a blind package."""
    out = [
        seed.get("seed_id", ""), seed.get("slug", ""), seed.get("coverage_tag", ""),
        seed.get("title", ""), seed.get("category_ref", ""),
        seed.get("primary_root_cause", ""), seed.get("notes", ""),
    ]
    for finding in seed.get("expected_findings") or []:
        out.extend(str(finding.get(k, "")) for k in REQUIRED_FINDING_FIELDS)
    out.extend(seed.get("acceptable_evidence") or [])
    out.extend(seed.get("common_false_positives") or [])
    # A slug also leaks in its spaced and underscored spellings.
    slug = seed.get("slug", "")
    if slug:
        out.extend([slug.replace("-", " "), slug.replace("-", "_")])
    return [s for s in out if isinstance(s, str) and len(s.strip()) >= 3]


def scan_blind_tree(blind_dir: Path, seed: dict) -> list[str]:
    """Prove the separation instead of assuming it."""
    leaked: list[str] = []
    forbidden = answer_strings(seed)
    for path in sorted(blind_dir.rglob("*")):
        if not path.is_file():
            continue
        rel = path.relative_to(blind_dir).as_posix()
        text = path.read_text(encoding="utf-8", errors="replace")
        for token in LEAK_TOKENS:
            if token in text:
                leaked.append(f"{rel}: leak token '{token}'")
        for phrase in forbidden:
            if phrase in text:
                leaked.append(f"{rel}: answer string '{phrase[:48]}'")
        for phrase in forbidden:
            if phrase in rel:
                leaked.append(f"path '{rel}' embeds answer string '{phrase[:48]}'")
    # Whole-file artefacts that must never exist in a blind package.
    for forbidden_path in ("seed.json", "baseline", "ANON_MAP.json", "answer"):
        if (blind_dir / forbidden_path).exists():
            leaked.append(f"blind package contains answer artefact '{forbidden_path}'")
    return leaked


def build_case(seed_dir: Path, seed: dict, case_id: str,
               blind_root: Path, answer_root: Path) -> tuple[dict, list[str]]:
    blind = blind_root / case_id
    answer = answer_root / case_id
    (blind / "code").mkdir(parents=True, exist_ok=True)
    (answer / "baseline").mkdir(parents=True, exist_ok=True)

    for name in seed["defect_files"]:
        shutil.copyfile(seed_dir / "defect" / name, blind / "code" / name)
    (blind / "PROMPT.md").write_text(
        BLIND_PROMPT.format(case_id=case_id, language=seed.get("language", "unspecified"),
                            prompt_version=PROMPT_VERSION),
        encoding="utf-8", newline="\n")

    # Content hashes over exactly what the Reviewer receives.
    files = {
        p.relative_to(blind).as_posix(): sha256_file(p)
        for p in sorted(blind.rglob("*")) if p.is_file() and p.name != "BLIND_MANIFEST.json"
    }
    blind_manifest = {
        "schema_version": "qivision.review-eval-blind/1",
        "case_id": case_id,
        "prompt_version": PROMPT_VERSION,
        "files": files,
        "package_sha256": sha256_text(json.dumps(files, sort_keys=True, ensure_ascii=False)),
        # Worded to avoid the leak vocabulary the scanner enforces: the manifest is
        # itself scanned, so describing what is absent must not name it in leak terms.
        "note": ("Anonymised review case. It deliberately carries no seed id, no category "
                 "label, no severity, no reference outcome and no clean source."),
    }
    (blind / "BLIND_MANIFEST.json").write_text(
        json.dumps(blind_manifest, ensure_ascii=False, indent=2, sort_keys=True) + "\n",
        encoding="utf-8", newline="\n")

    # Answer package: written only under answer_root, never into blind.
    shutil.copyfile(seed_dir / "seed.json", answer / "seed.json")
    for name in seed["baseline_files"]:
        shutil.copyfile(seed_dir / "baseline" / name, answer / "baseline" / name)

    return blind_manifest, scan_blind_tree(blind, seed)


def generate_packages(blind_root: Path, answer_root: Path, salt: str,
                      only_seed: str | None = None) -> tuple[dict, list[str]]:
    targets = []
    for seed_dir in iter_seed_dirs():
        seed = load_json(seed_dir / "seed.json")
        if only_seed in (None, seed["seed_id"]):
            targets.append((seed_dir, seed))
    if not targets:
        raise LookupError(f"no seed matched '{only_seed}'")

    blind_root.mkdir(parents=True, exist_ok=True)
    answer_root.mkdir(parents=True, exist_ok=True)

    problems: list[str] = []
    mapping: list[dict] = []
    index_entries: list[dict] = []
    seen_cases: dict[str, str] = {}

    for seed_dir, seed in targets:
        case_id = anon_case_id(salt, seed["seed_id"])
        if case_id in seen_cases:
            problems.append(f"case id collision: {seed['seed_id']} and {seen_cases[case_id]} "
                            f"both map to {case_id}")
            continue
        seen_cases[case_id] = seed["seed_id"]
        blind_manifest, leaked = build_case(seed_dir, seed, case_id, blind_root, answer_root)
        problems.extend(f"{case_id}: {item}" for item in leaked)
        index_entries.append({"case_id": case_id,
                              "package_sha256": blind_manifest["package_sha256"],
                              "file_count": len(blind_manifest["files"])})
        mapping.append({"case_id": case_id, "seed_id": seed["seed_id"],
                        "slug": seed["slug"], "coverage_tag": seed.get("coverage_tag")})

    # INDEX.json is sorted by case id, so package order carries no seed ordering.
    index = {
        "schema_version": "qivision.review-eval-blind-index/1",
        "case_count": len(index_entries),
        "cases": sorted(index_entries, key=lambda e: e["case_id"]),
        "note": ("Case ids are opaque. This index intentionally contains no seed id, no "
                 "category label and no ordering derived from the corpus."),
    }
    (blind_root / "INDEX.json").write_text(
        json.dumps(index, ensure_ascii=False, indent=2, sort_keys=True) + "\n",
        encoding="utf-8", newline="\n")

    anon_map = {
        "schema_version": "qivision.review-eval-anon-map/1",
        "salt": salt,
        "derivation": "case_id = 'CASE-' + HMAC-SHA256(salt, seed_id).hexdigest()[:8].upper()",
        "warning": "ANSWER-SIDE ONLY. Handing this file to a blind Reviewer invalidates the run.",
        "mapping": sorted(mapping, key=lambda m: m["seed_id"]),
    }
    (answer_root / "ANON_MAP.json").write_text(
        json.dumps(anon_map, ensure_ascii=False, indent=2, sort_keys=True) + "\n",
        encoding="utf-8", newline="\n")
    (answer_root / "README.md").write_text(ANSWER_README, encoding="utf-8", newline="\n")

    # The map must not have landed anywhere under the blind tree.
    if list(blind_root.rglob("ANON_MAP.json")):
        problems.append("ANON_MAP.json exists inside the blind tree")

    # Root-level files (INDEX.json and anything a future change adds beside it) sit
    # outside the per-case scan, so sweep them against every seed's answer strings.
    root_files = [p for p in sorted(blind_root.iterdir()) if p.is_file()]
    if root_files:
        all_secrets = []
        for seed_dir, seed in targets:
            all_secrets.extend(answer_strings(seed))
            all_secrets.append(seed_dir.name)
        for path in root_files:
            text = path.read_text(encoding="utf-8", errors="replace")
            for secret in all_secrets:
                if secret in text:
                    problems.append(f"{path.name}: leaks answer string '{secret[:48]}'")

    return index, problems


def cmd_package(args) -> int:
    blind_root = Path(args.blind_out).resolve()
    answer_root = Path(args.answer_out).resolve()
    try:
        blind_root.relative_to(answer_root)
    except ValueError:
        pass
    else:
        print("blind output must not live inside the answer tree", file=sys.stderr)
        return 2
    try:
        answer_root.relative_to(blind_root)
    except ValueError:
        pass
    else:
        print("answer output must not live inside the blind tree", file=sys.stderr)
        return 2

    try:
        index, problems = generate_packages(blind_root, answer_root, args.salt, args.seed)
    except LookupError as exc:
        print(exc, file=sys.stderr)
        return 2

    for case in index["cases"]:
        print(f"PACKAGE {case['case_id']}: {case['file_count']} file(s), "
              f"package_sha256={case['package_sha256'][:16]}…")
    print(f"blind : {blind_root}")
    print(f"answer: {answer_root}")
    if problems:
        print(f"PACKAGE: FAIL ({len(problems)} leakage problem(s))", file=sys.stderr)
        for p in problems:
            print(f"  - {p}", file=sys.stderr)
        return 1
    print(f"PACKAGE: OK ({index['case_count']} anonymised cases, no answer artefact in the "
          f"blind tree)")
    return 0


# --------------------------------------------------------------------------- verify

def cmd_verify(args) -> int:
    """Regenerate into a temporary tree and fail if the committed packages drifted."""
    blind_root = Path(args.blind).resolve()
    answer_root = Path(args.answer).resolve()
    if not blind_root.is_dir():
        print(f"blind package tree not found: {blind_root}", file=sys.stderr)
        return 2

    problems: list[str] = []
    with tempfile.TemporaryDirectory() as temp:
        fresh_blind = Path(temp) / "blind"
        fresh_answer = Path(temp) / "answer"
        _, gen_problems = generate_packages(fresh_blind, fresh_answer, args.salt, None)
        problems.extend(gen_problems)

        for kind, committed, fresh in (("blind", blind_root, fresh_blind),
                                       ("answer", answer_root, fresh_answer)):
            if not committed.is_dir():
                if kind == "answer":
                    print(f"NOTE: no committed answer tree at {committed}; skipping")
                    continue
                problems.append(f"{kind}: committed tree is missing")
                continue
            committed_files = {p.relative_to(committed).as_posix(): sha256_file(p)
                               for p in sorted(committed.rglob("*")) if p.is_file()}
            fresh_files = {p.relative_to(fresh).as_posix(): sha256_file(p)
                           for p in sorted(fresh.rglob("*")) if p.is_file()}
            for rel in sorted(set(committed_files) - set(fresh_files)):
                problems.append(f"{kind}: '{rel}' is committed but not regenerated")
            for rel in sorted(set(fresh_files) - set(committed_files)):
                problems.append(f"{kind}: '{rel}' is regenerated but not committed")
            for rel in sorted(set(committed_files) & set(fresh_files)):
                if committed_files[rel] != fresh_files[rel]:
                    problems.append(f"{kind}: '{rel}' content differs from a fresh build")
            print(f"{kind}: compared {len(committed_files)} committed file(s)")

    if problems:
        print(f"VERIFY: FAIL ({len(problems)} problem(s))", file=sys.stderr)
        for p in problems:
            print(f"  - {p}", file=sys.stderr)
        return 1
    print("VERIFY: OK (committed packages reproduce exactly)")
    return 0


# --------------------------------------------------------------------------- summarize

def resolve_seed_id(result: dict, case_to_seed: dict[str, str]) -> tuple[str | None, str | None]:
    """Map one result onto a seed id.

    A blind Reviewer only knows a ``case_id``, so de-anonymisation happens here, on the
    answer side. An unresolvable case is reported rather than dropped: silently ignoring
    it would understate NOT_RUN and inflate the detection rate.
    """
    if result.get("seed_id"):
        return result["seed_id"], None
    case_id = result.get("case_id")
    if not case_id:
        return None, "result carries neither seed_id nor case_id"
    if case_id not in case_to_seed:
        return None, f"case_id '{case_id}' is not in the supplied anonymisation map"
    return case_to_seed[case_id], None


def cmd_summarize(args) -> int:
    results_dir = Path(args.results).resolve()
    if not results_dir.is_dir():
        print(f"results dir not found: {results_dir}", file=sys.stderr)
        return 2

    case_to_seed: dict[str, str] = {}
    if args.anon_map:
        anon_path = Path(args.anon_map)
        if not anon_path.is_file():
            print(f"anon map not found: {anon_path}", file=sys.stderr)
            return 2
        for entry in load_json(anon_path).get("mapping", []):
            case_to_seed[entry["case_id"]] = entry["seed_id"]

    all_seeds = {load_json(d / "seed.json")["seed_id"] for d in iter_seed_dirs()}
    runs: dict[str, list] = {}
    unresolved: list[str] = []
    for p in sorted(results_dir.glob("*.json")):
        r = load_json(p)
        seed_id, problem = resolve_seed_id(r, case_to_seed)
        if problem:
            unresolved.append(f"{p.name}: {problem}")
            continue
        r["seed_id"] = seed_id
        runs.setdefault(r.get("reviewer_config_id", "unknown"), []).append(r)

    print(json.dumps({"seed_total": len(all_seeds), "configs": sorted(runs),
                      "anon_map_entries": len(case_to_seed),
                      "unresolved_results": len(unresolved)},
                     ensure_ascii=False, indent=2))
    if unresolved:
        print("\nUNRESOLVED RESULTS (excluded from every rate; not counted as missed):")
        for item in unresolved:
            print(f"  - {item}")
    for cfg, rs in sorted(runs.items()):
        # A seed is "run" only if a result exists AND its outcome is not the explicit
        # not_run marker. A missing result file and an explicit not_run are both NOT_RUN;
        # neither is ever folded into 'missed' (WI-P003-001 §6.4).
        declared_not_run = {r["seed_id"] for r in rs if r.get("outcome") == "not_run"}
        run_seeds = {r["seed_id"] for r in rs} - declared_not_run
        not_run = sorted((all_seeds - run_seeds) | declared_not_run)

        found = sum(1 for r in rs if r.get("outcome") == "found")
        partial = sum(1 for r in rs if r.get("outcome") == "partial")
        missed = sum(1 for r in rs if r.get("outcome") == "missed")
        fp = sum(len(r.get("false_positives", [])) for r in rs)

        print(f"\n=== {cfg} ===")
        print(f"  run          : {len(run_seeds)}/{len(all_seeds)}")
        print(f"  found        : {found}")
        print(f"  partial      : {partial}")
        print(f"  missed       : {missed}")
        print(f"  NOT_RUN      : {len(not_run)}  {not_run}")
        print(f"    of which declared not_run in a result file: {sorted(declared_not_run)}")
        print(f"    of which have no result file at all       : {sorted(all_seeds - {r['seed_id'] for r in rs})}")
        print(f"  false_pos    : {fp}")

        denom = found + partial + missed
        rate = f"{found / denom:.2%}" if denom else "n/a (no seed run)"
        print(f"  detection_rate (over RUN seeds only): {rate}")
        if not_run:
            print("  NOTE: detection_rate excludes NOT_RUN seeds; it is NOT coverage.")
        if denom != len(run_seeds):
            print(f"  WARNING: {len(run_seeds)} run seed(s) but {denom} scored outcome(s);"
                  f" some results carry an unrecognised outcome.")
    return 0


# --------------------------------------------------------------------------- main

def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="review_eval")
    sub = ap.add_subparsers(dest="cmd", required=True)

    sub.add_parser("validate", help="validate all seeds and emit hash manifest")

    p_pkg = sub.add_parser("package", help="build anonymised blind + separate answer packages")
    p_pkg.add_argument("--seed", default=None, help="SEED-NNN (default: all)")
    p_pkg.add_argument("--blind-out", required=True, help="blind package directory (handover)")
    p_pkg.add_argument("--answer-out", required=True, help="answer package directory (never hand over)")
    p_pkg.add_argument("--salt", default=DEFAULT_SALT, help="case-id salt")

    p_ver = sub.add_parser("verify", help="regenerate packages and fail on drift")
    p_ver.add_argument("--blind", required=True, help="committed blind package directory")
    p_ver.add_argument("--answer", required=True, help="committed answer package directory")
    p_ver.add_argument("--salt", default=DEFAULT_SALT, help="case-id salt")

    p_sum = sub.add_parser("summarize", help="aggregate reviewer results")
    p_sum.add_argument("--results", required=True, help="directory of result JSON files")
    p_sum.add_argument("--anon-map", default=None,
                       help="answer-side ANON_MAP.json, required when results use case_id")

    args = ap.parse_args(argv)
    return {"validate": cmd_validate, "package": cmd_package,
            "verify": cmd_verify, "summarize": cmd_summarize}[args.cmd](args)


if __name__ == "__main__":
    sys.exit(main())
