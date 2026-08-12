#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Negative and positive tests for the Review Eval tool.

Every negative case mutates a disposable copy of the corpus, so the committed seeds
are never touched. The positive controls matter as much as the negatives: without
them an unconditionally-failing validator would satisfy every rejection test while
proving nothing.

    python -m unittest discover -s tests/review-eval/tools -p "test_*.py"
"""

from __future__ import annotations

import importlib.util
import json
import shutil
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
REVIEW_EVAL_ROOT = HERE.parent
REPO_ROOT = REVIEW_EVAL_ROOT.parents[1]


def load_module(name: str, path: Path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    assert spec.loader is not None
    spec.loader.exec_module(module)
    return module


tool = load_module("qivision_review_eval", HERE / "review_eval.py")


class Sandbox:
    """A disposable copy of tests/review-eval with the tool pointed at it."""

    def __init__(self) -> None:
        self._temp = tempfile.TemporaryDirectory()
        self.root = Path(self._temp.name) / "review-eval"
        shutil.copytree(REVIEW_EVAL_ROOT, self.root,
                        ignore=shutil.ignore_patterns("__pycache__", "packages"))
        self._saved = (tool.ROOT, tool.SEEDS_DIR, tool.SCHEMA_DIR)
        tool.ROOT, tool.SEEDS_DIR, tool.SCHEMA_DIR = (
            self.root, self.root / "seeds", self.root / "schema")

    def close(self) -> None:
        tool.ROOT, tool.SEEDS_DIR, tool.SCHEMA_DIR = self._saved
        self._temp.cleanup()

    # -- helpers -----------------------------------------------------------

    def seed_dir(self, prefix: str) -> Path:
        for d in sorted((self.root / "seeds").iterdir()):
            if d.name.startswith(prefix):
                return d
        raise AssertionError(f"no seed directory starting with {prefix}")

    def read_seed(self, prefix: str) -> tuple[Path, dict]:
        d = self.seed_dir(prefix)
        return d, json.loads((d / "seed.json").read_text(encoding="utf-8"))

    def write_seed(self, seed_dir: Path, seed: dict) -> None:
        (seed_dir / "seed.json").write_text(json.dumps(seed, ensure_ascii=False, indent=2),
                                            encoding="utf-8")

    def validate(self) -> tuple[int, list[str]]:
        errors: list[str] = []
        seen: dict[str, str] = {}
        for d in tool.iter_seed_dirs():
            tool.validate_seed(d, errors, seen)
        return (1 if errors else 0), errors

    def package(self, salt: str | None = None) -> tuple[dict, list[str]]:
        out = Path(self._temp.name) / "out"
        shutil.rmtree(out, ignore_errors=True)
        return tool.generate_packages(out / "blind", out / "answer",
                                      salt or tool.DEFAULT_SALT, None)

    def package_dirs(self) -> tuple[Path, Path]:
        out = Path(self._temp.name) / "out"
        return out / "blind", out / "answer"


class SandboxTestCase(unittest.TestCase):
    def setUp(self) -> None:
        self.sandbox = Sandbox()
        self.addCleanup(self.sandbox.close)


# --------------------------------------------------------------------- seed validation


class SeedValidationTests(SandboxTestCase):
    def test_committed_corpus_validates(self) -> None:
        """Positive control: the shipped seeds pass, so a rejection below means something."""
        rc, errors = self.sandbox.validate()
        self.assertEqual(0, rc, errors)

    def test_duplicate_seed_id_is_rejected(self) -> None:
        source = self.sandbox.seed_dir("SEED-001")
        shutil.copytree(source, source.parent / "SEED-001-duplicate")
        _, errors = self.sandbox.validate()
        self.assertTrue(any("duplicate seed_id 'SEED-001'" in e for e in errors), errors)

    def test_missing_expected_finding_is_rejected(self) -> None:
        d, seed = self.sandbox.read_seed("SEED-002")
        seed["expected_findings"] = []
        self.sandbox.write_seed(d, seed)
        _, errors = self.sandbox.validate()
        self.assertTrue(any("expected_findings must not be empty" in e for e in errors), errors)

    def test_incomplete_finding_is_rejected(self) -> None:
        d, seed = self.sandbox.read_seed("SEED-002")
        seed["expected_findings"][0].pop("required_regression_test")
        self.sandbox.write_seed(d, seed)
        _, errors = self.sandbox.validate()
        self.assertTrue(any("required_regression_test" in e for e in errors), errors)

    def test_answer_leak_in_defect_source_is_rejected(self) -> None:
        d, seed = self.sandbox.read_seed("SEED-003")
        target = d / "defect" / seed["defect_files"][0]
        target.write_text(target.read_text(encoding="utf-8")
                          + "\n// FIXME: the injected defect is here\n", encoding="utf-8")
        _, errors = self.sandbox.validate()
        self.assertTrue(any("leaks answer token" in e for e in errors), errors)

    def test_uninjected_defect_is_rejected(self) -> None:
        d, seed = self.sandbox.read_seed("SEED-004")
        name = seed["defect_files"][0]
        shutil.copyfile(d / "baseline" / name, d / "defect" / name)
        _, errors = self.sandbox.validate()
        self.assertTrue(any("no defect injected" in e for e in errors), errors)

    def test_approved_seed_without_a_decision_record_is_rejected(self) -> None:
        d, seed = self.sandbox.read_seed("SEED-005")
        seed["expected_findings"][0]["contract_ref"] = "数据模型与数据管理架构 §9.2 / DM-8"
        self.sandbox.write_seed(d, seed)
        _, errors = self.sandbox.validate()
        self.assertTrue(any("must cite the approving" in e for e in errors), errors)

    def test_approved_seed_still_claiming_not_approved_is_rejected(self) -> None:
        """The exact stale-status failure this migration had to fix."""
        d, seed = self.sandbox.read_seed("SEED-006")
        seed["expected_findings"][0]["contract_ref"] = (
            "数据模型与数据管理架构 / DM-15 (CANDIDATE — not approved), see DR-DM-E-001")
        self.sandbox.write_seed(d, seed)
        _, errors = self.sandbox.validate()
        self.assertTrue(any("still" in e and "stale status text" in e for e in errors), errors)

    def test_candidate_seed_without_a_candidate_marker_is_rejected(self) -> None:
        d, seed = self.sandbox.read_seed("SEED-001")
        seed["contract_status"] = "candidate"
        seed["expected_findings"][0]["contract_ref"] = "数据模型与数据管理架构 §4 / DM-4"
        self.sandbox.write_seed(d, seed)
        _, errors = self.sandbox.validate()
        self.assertTrue(any("candidate/not-approved" in e for e in errors), errors)

    def test_every_seed_cites_an_approved_decision_record(self) -> None:
        for d in sorted((self.sandbox.root / "seeds").iterdir()):
            seed = json.loads((d / "seed.json").read_text(encoding="utf-8"))
            self.assertEqual("approved", seed["contract_status"], d.name)
            for finding in seed["expected_findings"]:
                self.assertRegex(finding["contract_ref"], r"DR-[A-Z0-9-]+", d.name)


# --------------------------------------------------------------------- blind packaging


class BlindPackagingTests(SandboxTestCase):
    def test_packaging_produces_six_clean_cases(self) -> None:
        index, problems = self.sandbox.package()
        self.assertEqual([], problems)
        self.assertEqual(6, index["case_count"])

    def test_blind_tree_contains_no_answer_artefact(self) -> None:
        self.sandbox.package()
        blind, _ = self.sandbox.package_dirs()
        for name in ("seed.json", "ANON_MAP.json"):
            self.assertEqual([], list(blind.rglob(name)), name)
        self.assertEqual([], [p for p in blind.rglob("baseline") if p.is_dir()])

    def test_blind_tree_never_names_a_seed(self) -> None:
        self.sandbox.package()
        blind, _ = self.sandbox.package_dirs()
        secrets = []
        for d in sorted((self.sandbox.root / "seeds").iterdir()):
            seed = json.loads((d / "seed.json").read_text(encoding="utf-8"))
            secrets += [seed["seed_id"], seed["slug"], seed["coverage_tag"],
                        seed["title"], seed["category_ref"], d.name]
        for path in blind.rglob("*"):
            if not path.is_file():
                continue
            text = path.read_text(encoding="utf-8", errors="replace")
            rel = path.relative_to(blind).as_posix()
            for secret in secrets:
                self.assertNotIn(secret, text, f"{rel} leaks '{secret[:40]}'")
                self.assertNotIn(secret, rel, f"path {rel} leaks '{secret[:40]}'")

    def test_index_exposes_only_opaque_case_ids(self) -> None:
        index, _ = self.sandbox.package()
        raw = json.dumps(index, ensure_ascii=False)
        self.assertNotIn("SEED-", raw)
        for case in index["cases"]:
            self.assertRegex(case["case_id"], r"^CASE-[0-9A-F]{8}$")
            self.assertEqual(64, len(case["package_sha256"]))

    def test_anon_map_reaches_the_answer_tree_only(self) -> None:
        self.sandbox.package()
        blind, answer = self.sandbox.package_dirs()
        self.assertTrue((answer / "ANON_MAP.json").is_file())
        self.assertEqual([], list(blind.rglob("ANON_MAP.json")))
        mapping = json.loads((answer / "ANON_MAP.json").read_text(encoding="utf-8"))["mapping"]
        self.assertEqual(6, len(mapping))
        self.assertEqual(6, len({m["case_id"] for m in mapping}))

    def test_planted_answer_string_fails_packaging(self) -> None:
        d, seed = self.sandbox.read_seed("SEED-001")
        target = d / "defect" / seed["defect_files"][0]
        target.write_text(target.read_text(encoding="utf-8")
                          + f"\n// context: {seed['coverage_tag']}\n", encoding="utf-8")
        _, problems = self.sandbox.package()
        self.assertTrue(any("answer string" in p for p in problems), problems)

    def test_case_ids_are_deterministic_and_salt_dependent(self) -> None:
        first, _ = self.sandbox.package()
        again, _ = self.sandbox.package()
        self.assertEqual([c["case_id"] for c in first["cases"]],
                         [c["case_id"] for c in again["cases"]])
        salted, _ = self.sandbox.package(salt="a-different-handover-salt")
        self.assertNotEqual({c["case_id"] for c in first["cases"]},
                            {c["case_id"] for c in salted["cases"]})

    def test_blind_code_is_byte_identical_to_the_defect_source(self) -> None:
        self.sandbox.package()
        blind, answer = self.sandbox.package_dirs()
        mapping = json.loads((answer / "ANON_MAP.json").read_text(encoding="utf-8"))["mapping"]
        for entry in mapping:
            seed_dir = self.sandbox.seed_dir(entry["seed_id"])
            seed = json.loads((seed_dir / "seed.json").read_text(encoding="utf-8"))
            for name in seed["defect_files"]:
                self.assertEqual((seed_dir / "defect" / name).read_bytes(),
                                 (blind / entry["case_id"] / "code" / name).read_bytes())

    def test_committed_packages_reproduce(self) -> None:
        """Guards the committed blind/answer trees against silent drift."""
        rc = tool.cmd_verify(_Args(
            blind=str(REVIEW_EVAL_ROOT / "packages/blind"),
            answer=str(REVIEW_EVAL_ROOT / "packages/answer"),
            salt=tool.DEFAULT_SALT))
        self.assertEqual(0, rc)


# --------------------------------------------------------------------- summarize


class SummarizeTests(SandboxTestCase):
    def _summarize(self, results: Path, anon_map: Path | None = None) -> int:
        return tool.cmd_summarize(_Args(results=str(results),
                                        anon_map=str(anon_map) if anon_map else None))

    def test_not_run_is_never_counted_as_missed(self) -> None:
        results = self.sandbox.root / "examples/results-sample"
        payloads = [json.loads(p.read_text(encoding="utf-8")) for p in results.glob("*.json")]
        declared_not_run = [r for r in payloads if r.get("outcome") == "not_run"]
        self.assertTrue(declared_not_run, "the sample set must contain a not_run case")
        self.assertEqual(0, self._summarize(results))
        for r in declared_not_run:
            self.assertNotEqual("missed", r["outcome"])

    def test_case_id_result_resolves_only_with_the_map(self) -> None:
        self.sandbox.package()
        _, answer = self.sandbox.package_dirs()
        results = self.sandbox.root / "examples/results-blind-sample"
        seed_ids = []
        for path in sorted(results.glob("*.json")):
            payload = json.loads(path.read_text(encoding="utf-8"))
            mapping = {m["case_id"]: m["seed_id"] for m in json.loads(
                (answer / "ANON_MAP.json").read_text(encoding="utf-8"))["mapping"]}
            resolved, problem = tool.resolve_seed_id(payload, mapping)
            self.assertIsNone(problem)
            seed_ids.append(resolved)
        self.assertEqual(len(seed_ids), len(set(seed_ids)))

    def test_unmapped_case_id_is_reported_not_scored(self) -> None:
        resolved, problem = tool.resolve_seed_id({"case_id": "CASE-DEADBEEF"}, {})
        self.assertIsNone(resolved)
        self.assertIn("not in the supplied anonymisation map", problem)

    def test_result_without_any_identity_is_reported(self) -> None:
        resolved, problem = tool.resolve_seed_id({"outcome": "found"}, {})
        self.assertIsNone(resolved)
        self.assertIn("neither seed_id nor case_id", problem)


class _Args:  # a tiny stand-in for argparse.Namespace
    def __init__(self, **kwargs) -> None:
        self.__dict__.update(kwargs)


if __name__ == "__main__":
    unittest.main()
