#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mechanical acceptance tests for the P-004 single-authority consolidation.

These cover REM-009 §6 point by point. Every negative case builds a throwaway
copy of the fact layer and mutates *that*, so the repository tree is never
polluted by a test.

The positive control (``test_full_attestation_reaches_ready``) matters as much as
the negative ones: without it, an unconditional BLOCKED would pass every other
test in this file while proving nothing.

    python -m unittest tools/p004-readiness/test_p004_readiness.py
"""

from __future__ import annotations

import importlib.util
import json
import shutil
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO_ROOT = HERE.parents[1]


def load_module(name: str, path: Path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    assert spec.loader is not None
    spec.loader.exec_module(module)
    return module


readiness = load_module("qivision_p004_readiness", HERE / "p004_readiness.py")
env_validator = load_module("qivision_validate_manifest",
                            REPO_ROOT / "tools/environment-inventory/validate_manifest.py")
data_validator = load_module("qivision_validate_datasets",
                             REPO_ROOT / "tools/testdata-generation/validate_datasets.py")
generator = load_module("qivision_generate_testdata",
                        REPO_ROOT / "tools/testdata-generation/generate_testdata.py")


class FactSandbox:
    """A disposable copy of everything the projection reads."""

    COPIED = (
        "docs/gates/environment/manifests",
        "tests/data-manifests/smoke",
        "tests/data-manifests/large",
        "tests/data-manifests/schema",
        "tools/p004-readiness",
        "tools/environment-inventory",
        "tools/testdata-generation",
    )

    def __init__(self) -> None:
        self._temp = tempfile.TemporaryDirectory()
        self.root = Path(self._temp.name)
        for rel in self.COPIED:
            shutil.copytree(REPO_ROOT / rel, self.root / rel)
        prep = self.root / "docs/gates/preparation"
        prep.mkdir(parents=True, exist_ok=True)
        shutil.copy2(REPO_ROOT / readiness.ATTESTATIONS, prep / "P004_REVIEW_ATTESTATIONS.json")

    def close(self) -> None:
        self._temp.cleanup()

    # -- helpers -----------------------------------------------------------

    def read(self, rel: str) -> dict:
        return json.loads((self.root / rel).read_text(encoding="utf-8"))

    def write(self, rel: str, obj) -> None:
        path = self.root / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(obj, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    def derive(self) -> dict:
        projection, errors = readiness.build_projection(self.root)
        self.assert_no_fact_errors(errors)
        return projection

    def assert_no_fact_errors(self, errors) -> None:
        if errors:
            raise AssertionError(f"fact layer errors: {errors}")

    def status_of(self, projection: dict, requirement_id: str) -> str:
        for row in projection["rows"]:
            if row["requirement_id"] == requirement_id:
                return row["status"]
        raise AssertionError(f"requirement {requirement_id} not found")

    def row_of(self, projection: dict, requirement_id: str) -> dict:
        for row in projection["rows"]:
            if row["requirement_id"] == requirement_id:
                return row
        raise AssertionError(f"requirement {requirement_id} not found")

    def attest(self, fact_ref: dict, reviewed_by: str = "independent-reviewer-a",
               reviewer_is_builder: bool = False) -> None:
        """Record an attestation for a fact_ref taken from a derived row."""
        doc = self.read(readiness.ATTESTATIONS)
        entry = {
            "fact_ref": {k: v for k, v in fact_ref.items() if k != "path"},
            "reviewed_by": reviewed_by,
            "reviewed_utc": "2026-08-12T00:00:00Z",
            "reviewer_is_builder": reviewer_is_builder,
            "evidence_refs": ["artifacts/evidence/test/reviewer.log"],
        }
        doc["attestations"].append(entry)
        self.write(readiness.ATTESTATIONS, doc)

    def attest_everything(self, **kwargs) -> None:
        """Attest every registered fact, so only real gaps can still block."""
        facts = readiness.Facts(self.root)
        for env in facts.environments:
            self.attest({"kind": "environment", "registry_id": env["registry_id"],
                         "machine_id": env["machine_id"],
                         "manifest_hash": env["manifest_hash"]}, **kwargs)
        for ds in facts.datasets:
            self.attest({"kind": "test_data", "dataset_id": ds["dataset_id"],
                         "manifest_hash": ds["manifest_hash"]}, **kwargs)


class SandboxTestCase(unittest.TestCase):
    def setUp(self) -> None:
        self.sandbox = FactSandbox()
        self.addCleanup(self.sandbox.close)


# --------------------------------------------------------------- REM-009 §6.1 / §6.2


class AuthorityUniquenessTests(SandboxTestCase):
    """Exactly one environment authority and one test-data authority may exist."""

    def test_repository_has_one_authority_per_fact_kind(self) -> None:
        rc = readiness.cmd_authority(argparse_ns(repo_root=str(REPO_ROOT)))
        self.assertEqual(0, rc)

    def test_second_yaml_environment_fact_template_is_rejected(self) -> None:
        path = self.sandbox.root / "docs/gates/preparation/GATE_A_ENVIRONMENT_REGISTRY_TEMPLATE.yaml"
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text("machines:\n  - machine_label: tbd\n", encoding="utf-8")
        rc = readiness.cmd_authority(argparse_ns(repo_root=str(self.sandbox.root)))
        self.assertEqual(1, rc, "a second YAML environment fact template must fail the check")

    def test_second_yaml_testdata_fact_template_is_rejected(self) -> None:
        path = self.sandbox.root / "docs/gates/preparation/gate-a-testdata-registry.yaml"
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text("datasets: []\n", encoding="utf-8")
        rc = readiness.cmd_authority(argparse_ns(repo_root=str(self.sandbox.root)))
        self.assertEqual(1, rc, "a second YAML test-data fact template must fail the check")

    def test_second_dataset_schema_is_rejected(self) -> None:
        schema_dir = self.sandbox.root / "tests/data-manifests/schema"
        shutil.copy2(schema_dir / "dataset_manifest.schema.json",
                     schema_dir / "dataset_manifest_v2.schema.json")
        rc = readiness.cmd_authority(argparse_ns(repo_root=str(self.sandbox.root)))
        self.assertEqual(1, rc, "two dataset fact schemas must fail the check")


# --------------------------------------------------------------- REM-009 §2.1 identity


class EnvironmentIdentityTests(SandboxTestCase):
    def _validate(self, manifest: dict, name: str = "probe.json") -> list[str]:
        errors: list[str] = []
        path = self.sandbox.root / "docs/gates/environment/manifests" / name
        env_validator.validate_structure(manifest, path, errors, [])
        return errors

    def test_hostname_shaped_machine_id_is_rejected(self) -> None:
        m = self.sandbox.read("docs/gates/environment/manifests/windows-dev-01.json")
        m["machine_id"] = "DESKTOP-7QK2L1"
        errors = self._validate(m, "windows-dev-01.json")
        self.assertTrue(any("machine_id" in e for e in errors), errors)

    def test_machine_label_may_not_double_as_machine_id(self) -> None:
        m = self.sandbox.read("docs/gates/environment/manifests/windows-dev-01.json")
        m["machine_label"] = m["machine_id"]
        errors = self._validate(m, "windows-dev-01.json")
        self.assertTrue(any("display string" in e for e in errors), errors)

    def test_template_carrying_a_machine_id_is_rejected(self) -> None:
        m = self.sandbox.read("docs/gates/environment/manifests/target-ipc.template.json")
        m["machine_id"] = "ENV-M-0009"
        errors = self._validate(m, "target-ipc.template.json")
        self.assertTrue(any("template manifest must not carry machine_id" in e for e in errors),
                        errors)

    def test_template_renamed_to_an_instance_is_rejected(self) -> None:
        m = self.sandbox.read("docs/gates/environment/manifests/target-ipc.template.json")
        errors = self._validate(m, "target-ipc.json")
        self.assertTrue(any("not named *.template.json" in e for e in errors), errors)

    def test_duplicate_registry_id_is_rejected(self) -> None:
        base = self.sandbox.root / "docs/gates/environment/manifests"
        shutil.copy2(base / "windows-dev-01.json", base / "windows-dev-01-copy.json")
        rc = env_validator.main(["--dir", str(base)])
        self.assertEqual(1, rc, "two snapshots may not share one registry_id")

    def test_one_machine_id_with_conflicting_roles_is_rejected(self) -> None:
        base = self.sandbox.root / "docs/gates/environment/manifests"
        m = json.loads((base / "windows-dev-01.json").read_text(encoding="utf-8"))
        m["registry_id"] = "ENV-REG-20260812-0001"
        m["role"] = "runtime-target"
        (base / "windows-dev-02.json").write_text(json.dumps(m, indent=2, ensure_ascii=False),
                                                  encoding="utf-8")
        rc = env_validator.main(["--dir", str(base)])
        self.assertEqual(1, rc, "one machine_id must not carry two roles")


# --------------------------------------------------------------- REM-009 §6.5 planned


class PlannedAndNotRecordedTests(SandboxTestCase):
    """planned / not_recorded required items can never aggregate into READY."""

    def test_planned_dataset_stays_blocked_even_when_fully_attested(self) -> None:
        self.sandbox.attest_everything()
        projection = self.sandbox.derive()
        for requirement_id in ("P004-DATA-PC-3M-ORG", "P004-DATA-PC-3M-UNORG",
                               "P004-DATA-PC-5M-ORG"):
            row = self.sandbox.row_of(projection, requirement_id)
            self.assertEqual("BLOCKED", row["status"], requirement_id)
            self.assertTrue(any("planned" in r for r in row["blocking_reasons"]),
                            row["blocking_reasons"])
        self.assertEqual("BLOCKED", projection["aggregate_status"])

    def test_not_recorded_required_field_stays_blocked_even_when_attested(self) -> None:
        self.sandbox.attest_everything()
        projection = self.sandbox.derive()
        row = self.sandbox.row_of(projection, "P004-ENV-WIN-BUILD")
        self.assertEqual("BLOCKED", row["status"])
        self.assertTrue(any("not_recorded" in r for r in row["blocking_reasons"]),
                        row["blocking_reasons"])

    def test_template_cannot_satisfy_a_role_requirement(self) -> None:
        """Filling a template in does not turn it into a registered machine."""
        rel = "docs/gates/environment/manifests/linux-x64-builder.template.json"
        m = self.sandbox.read(rel)
        for section in ("os", "cpu", "memory"):
            for key, field in (m.get(section) or {}).items():
                if isinstance(field, dict) and field.get("status") == "not_recorded":
                    field["status"] = "observed"
                    field["value"] = "fabricated"
                    field["note"] = None
        self.sandbox.write(rel, m)
        projection = self.sandbox.derive()
        row = self.sandbox.row_of(projection, "P004-ENV-LINUX-BUILD")
        self.assertEqual("BLOCKED", row["status"])
        self.assertIsNone(row["fact_ref"])

    def test_missing_matrix_row_is_reported_not_silently_dropped(self) -> None:
        projection = self.sandbox.derive()
        row = self.sandbox.row_of(projection, "P004-DATA-PC-5M-UNORG")
        self.assertEqual("BLOCKED", row["status"])
        self.assertTrue(any("no registered dataset satisfies" in r
                            for r in row["blocking_reasons"]), row["blocking_reasons"])

    def test_five_million_cloud_does_not_satisfy_the_three_million_row(self) -> None:
        projection = self.sandbox.derive()
        for requirement_id, prefix in (("P004-DATA-PC-3M-ORG", "pc-3m"),
                                       ("P004-DATA-PC-3M-UNORG", "pc-3m")):
            ref = self.sandbox.row_of(projection, requirement_id)["fact_ref"]
            self.assertIsNotNone(ref, requirement_id)
            self.assertTrue(ref["dataset_id"].startswith(prefix),
                            f"{requirement_id} resolved to {ref['dataset_id']}")


# --------------------------------------------------------------- RV-P004-P2-01


class ExplicitGenerationStatusTests(SandboxTestCase):
    """generation_status must be stated, never inferred.

    Before this fix an absent value was read as 'generated' by both the dataset
    validator and the readiness projection, so a manifest that never claimed a payload
    was projected as payload-backed. Each test below removes or flips exactly one thing.
    """

    SMOKE = "tests/data-manifests/smoke/smoke-replay-2d-mono8.json"

    def _schema(self) -> dict:
        return self.sandbox.read("tests/data-manifests/schema/dataset_manifest.schema.json")

    def test_every_shipped_manifest_states_generation_status(self) -> None:
        for rel, expected in (("tests/data-manifests/smoke", "generated"),
                              ("tests/data-manifests/large", "planned")):
            paths = sorted((self.sandbox.root / rel).glob("*.json"))
            self.assertTrue(paths, rel)
            for path in paths:
                manifest = json.loads(path.read_text(encoding="utf-8"))
                self.assertEqual(expected, manifest.get("generation_status"), path.name)

    def test_deleting_generation_status_fails_dataset_validation(self) -> None:
        manifest = self.sandbox.read(self.SMOKE)
        del manifest["generation_status"]
        self.sandbox.write(self.SMOKE, manifest)
        errors: list[str] = []
        data_validator.validate_manifest(self.sandbox.root / self.SMOKE,
                                         self.sandbox.root, errors, [])
        self.assertTrue(any("generation_status must be stated explicitly" in e for e in errors),
                        errors)
        self.assertFalse(any("planned dataset" in e for e in errors),
                         f"an undeclared manifest must not be judged as planned: {errors}")

    def test_deleting_generation_status_fails_the_schema_required_check(self) -> None:
        manifest = self.sandbox.read(self.SMOKE)
        del manifest["generation_status"]
        errors: list[str] = []
        data_validator.validate_json_schema_subset(manifest, self._schema(), "probe", errors)
        self.assertTrue(any("missing schema-required property 'generation_status'" in e
                            for e in errors), errors)

    def test_deleting_generation_status_fails_readiness_derivation(self) -> None:
        manifest = self.sandbox.read(self.SMOKE)
        del manifest["generation_status"]
        self.sandbox.write(self.SMOKE, manifest)
        _, errors = readiness.build_projection(self.sandbox.root)
        self.assertTrue(any("generation_status must be stated explicitly" in e for e in errors),
                        errors)
        self.assertEqual(1, readiness.cmd_derive(argparse_ns(repo_root=str(self.sandbox.root))),
                         "derive must fail rather than default the missing value")

    def test_undeclared_manifest_is_not_counted_as_generated(self) -> None:
        manifest = self.sandbox.read(self.SMOKE)
        del manifest["generation_status"]
        self.sandbox.write(self.SMOKE, manifest)
        projection, _ = readiness.build_projection(self.sandbox.root)
        listed = {d["dataset_id"] for d in projection["fact_inventory"]["datasets"]}
        self.assertNotIn("smoke-replay-2d-mono8", listed,
                         "an undeclared manifest must not appear as a resolvable fact")

    def test_generated_flipped_to_planned_is_not_derived_as_generated(self) -> None:
        manifest = self.sandbox.read(self.SMOKE)
        manifest["generation_status"] = "planned"
        self.sandbox.write(self.SMOKE, manifest)

        projection = self.sandbox.derive()
        entry = next(d for d in projection["fact_inventory"]["datasets"]
                     if d["dataset_id"] == "smoke-replay-2d-mono8")
        self.assertEqual("planned", entry["generation_status"])

        row = self.sandbox.row_of(projection, "P004-DATA-REPLAY-2D")
        self.assertEqual("BLOCKED", row["status"])
        self.assertTrue(any("planned" in r for r in row["blocking_reasons"]),
                        row["blocking_reasons"])

    def test_planned_flip_stays_blocked_even_when_attested(self) -> None:
        """A payload hash still on disk must not rescue a manifest that declares planned."""
        manifest = self.sandbox.read(self.SMOKE)
        manifest["generation_status"] = "planned"
        self.sandbox.write(self.SMOKE, manifest)
        self.sandbox.attest_everything()
        row = self.sandbox.row_of(self.sandbox.derive(), "P004-DATA-REPLAY-2D")
        self.assertEqual("BLOCKED", row["status"])

    def test_removing_the_schema_required_constraint_flips_the_verdict(self) -> None:
        """Proves the required constraint is what catches the omission, not something else.

        With `generation_status` required, the undeclared manifest is rejected by the
        schema check. Drop it from `required` and the same manifest passes that check —
        the verdict flips, so the constraint is load-bearing rather than decorative.
        """
        manifest = self.sandbox.read(self.SMOKE)
        del manifest["generation_status"]

        strict = self._schema()
        self.assertIn("generation_status", strict["required"])
        strict_errors: list[str] = []
        data_validator.validate_json_schema_subset(manifest, strict, "probe", strict_errors)
        self.assertTrue(strict_errors, "the shipped schema must reject the omission")

        relaxed = self._schema()
        relaxed["required"] = [k for k in relaxed["required"] if k != "generation_status"]
        relaxed_errors: list[str] = []
        data_validator.validate_json_schema_subset(manifest, relaxed, "probe", relaxed_errors)
        self.assertEqual([], relaxed_errors,
                         "without the required constraint the omission goes unnoticed")

    def test_generator_states_generation_status_on_a_fresh_manifest(self) -> None:
        """A regenerated manifest must satisfy the new required field on its own."""
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            rc = generator.main([
                "replay2d", "--dataset-id", "status-roundtrip", "--width", "16",
                "--height", "12", "--frame-count", "3", "--interval-ns", "5000000",
                "--seed", "7001", "--frames-dir", str(root / "payloads"),
                "--frames-uri-prefix", "repo:payloads", "--index", str(root / "index.json"),
                "--index-uri", "repo:index.json", "--manifest", str(root / "manifest.json"),
            ])
            self.assertEqual(0, rc)
            manifest = json.loads((root / "manifest.json").read_text(encoding="utf-8"))
            self.assertEqual("generated", manifest["generation_status"])
            errors: list[str] = []
            data_validator.validate_json_schema_subset(manifest, self._schema(), "fresh", errors)
            self.assertEqual([], errors)


# --------------------------------------------------------------- REM-009 §6.6 synthetic


class SyntheticNeverRealTests(SandboxTestCase):
    def test_dataset_validator_rejects_generated_data_relabelled_as_real(self) -> None:
        rel = "tests/data-manifests/smoke/smoke-replay-2d-mono8.json"
        m = self.sandbox.read(rel)
        m["source_kind"] = "real"
        self.sandbox.write(rel, m)
        errors: list[str] = []
        data_validator.validate_manifest(self.sandbox.root / rel, self.sandbox.root, errors, [])
        self.assertTrue(any("must not be presented as real device output" in e for e in errors),
                        errors)

    def test_requirement_demanding_real_evidence_blocks_synthetic_data(self) -> None:
        spec = self.sandbox.read(readiness.REQUIREMENTS)
        for req in spec["requirements"]:
            if req["requirement_id"] == "P004-DATA-REPLAY-2D":
                req["real_device_evidence_required"] = True
        self.sandbox.write(readiness.REQUIREMENTS, spec)
        self.sandbox.attest_everything()
        projection = self.sandbox.derive()
        row = self.sandbox.row_of(projection, "P004-DATA-REPLAY-2D")
        self.assertEqual("BLOCKED", row["status"])
        self.assertTrue(any("real device evidence" in r for r in row["blocking_reasons"]),
                        row["blocking_reasons"])

    def test_synthetic_load_is_labelled_in_the_projection(self) -> None:
        projection = self.sandbox.derive()
        row = self.sandbox.row_of(projection, "P004-DATA-REPLAY-2D")
        self.assertTrue(any("SYNTHETIC" in n for n in row["notes"]), row["notes"])


# --------------------------------------------------------------- independent review


class AttestationTests(SandboxTestCase):
    def test_unattested_generated_dataset_is_not_verified_not_ready(self) -> None:
        projection = self.sandbox.derive()
        self.assertEqual("NOT_VERIFIED", self.sandbox.status_of(projection, "P004-DATA-REPLAY-2D"))

    def test_attestation_written_by_the_builder_is_ignored(self) -> None:
        projection = self.sandbox.derive()
        ref = self.sandbox.row_of(projection, "P004-DATA-REPLAY-2D")["fact_ref"]
        self.sandbox.attest(ref, reviewed_by="the-builder", reviewer_is_builder=True)
        projection = self.sandbox.derive()
        self.assertEqual("NOT_VERIFIED", self.sandbox.status_of(projection, "P004-DATA-REPLAY-2D"))

    def test_attestation_stops_counting_when_the_fact_changes(self) -> None:
        projection = self.sandbox.derive()
        ref = self.sandbox.row_of(projection, "P004-DATA-REPLAY-2D")["fact_ref"]
        self.sandbox.attest(ref)
        self.assertEqual("READY", self.sandbox.status_of(self.sandbox.derive(),
                                                         "P004-DATA-REPLAY-2D"))
        rel = "tests/data-manifests/smoke/smoke-replay-2d-mono8.json"
        m = self.sandbox.read(rel)
        m["dataset_version"] = "0.1.1"
        self.sandbox.write(rel, m)
        self.assertEqual("NOT_VERIFIED", self.sandbox.status_of(self.sandbox.derive(),
                                                                "P004-DATA-REPLAY-2D"))

    def test_full_attestation_reaches_ready(self) -> None:
        """Positive control: the machinery can produce READY, so BLOCKED means something."""
        projection = self.sandbox.derive()
        ref = self.sandbox.row_of(projection, "P004-DATA-REPLAY-2D")["fact_ref"]
        self.sandbox.attest(ref)
        row = self.sandbox.row_of(self.sandbox.derive(), "P004-DATA-REPLAY-2D")
        self.assertEqual("READY", row["status"])
        self.assertEqual("independent-reviewer-a", row["reviewed_by"])
        self.assertTrue(row["evidence_refs"])

    def test_aggregate_is_never_ready_while_one_row_blocks(self) -> None:
        self.sandbox.attest_everything()
        projection = self.sandbox.derive()
        self.assertIn("BLOCKED", [r["status"] for r in projection["rows"]])
        self.assertEqual("BLOCKED", projection["aggregate_status"])

    def test_review_requirement_blocks_while_facts_are_unattested(self) -> None:
        projection = self.sandbox.derive()
        row = self.sandbox.row_of(projection, "P004-REVIEW-INDEPENDENT")
        self.assertEqual("BLOCKED", row["status"])
        self.assertTrue(any("non-Builder review attestation" in r
                            for r in row["blocking_reasons"]), row["blocking_reasons"])


# --------------------------------------------------------------- cross reference


class CrossReferenceTests(SandboxTestCase):
    def _derive_to_disk(self) -> None:
        rc = readiness.cmd_derive(argparse_ns(repo_root=str(self.sandbox.root)))
        self.assertEqual(0, rc)

    def test_xref_passes_on_a_freshly_derived_report(self) -> None:
        self._derive_to_disk()
        self.assertEqual(0, readiness.cmd_xref(argparse_ns(repo_root=str(self.sandbox.root))))

    def test_xref_detects_a_fact_that_changed_after_the_report(self) -> None:
        self._derive_to_disk()
        rel = "tests/data-manifests/smoke/smoke-replay-2d-mono8.json"
        m = self.sandbox.read(rel)
        m["dataset_version"] = "9.9.9"
        self.sandbox.write(rel, m)
        self.assertEqual(1, readiness.cmd_xref(argparse_ns(repo_root=str(self.sandbox.root))),
                         "a drifted manifest_hash must fail the cross-reference check")

    def test_xref_rejects_a_hand_edited_ready(self) -> None:
        self._derive_to_disk()
        report = self.sandbox.read(readiness.REPORT_JSON)
        for row in report["rows"]:
            if row["requirement_id"] == "P004-DATA-REPLAY-2D":
                row["status"] = "READY"
        self.sandbox.write(readiness.REPORT_JSON, report)
        self.assertEqual(1, readiness.cmd_xref(argparse_ns(repo_root=str(self.sandbox.root))),
                         "READY without a valid attestation must fail the cross-reference check")

    def test_xref_rejects_an_unresolvable_reference(self) -> None:
        self._derive_to_disk()
        report = self.sandbox.read(readiness.REPORT_JSON)
        for row in report["rows"]:
            if row["requirement_id"] == "P004-ENV-WIN-BUILD":
                row["fact_ref"]["registry_id"] = "ENV-REG-20991231-9999"
        self.sandbox.write(readiness.REPORT_JSON, report)
        self.assertEqual(1, readiness.cmd_xref(argparse_ns(repo_root=str(self.sandbox.root))))

    def test_check_detects_a_hand_edited_markdown_report(self) -> None:
        self._derive_to_disk()
        md = self.sandbox.root / readiness.REPORT_MD
        md.write_text(md.read_text(encoding="utf-8").replace("**BLOCKED**", "**READY**"),
                      encoding="utf-8")
        self.assertEqual(1, readiness.cmd_check(argparse_ns(repo_root=str(self.sandbox.root))),
                         "a hand-edited readiness report must fail the drift check")

    def test_markdown_projection_ends_with_exactly_one_newline(self) -> None:
        projection = self.sandbox.derive()
        rendered = readiness.render_markdown(projection)
        self.assertTrue(rendered.endswith("\n"))
        self.assertFalse(rendered.endswith("\n\n"))

    def test_committed_report_matches_the_committed_facts(self) -> None:
        self.assertEqual(0, readiness.cmd_check(argparse_ns(repo_root=str(REPO_ROOT))))


# --------------------------------------------------------------- performance reports


class PerformanceReferenceTests(SandboxTestCase):
    def _check(self, report: dict) -> list[str]:
        return readiness.check_perf_reference(report, readiness.Facts(self.sandbox.root))

    def _valid_ref(self) -> dict:
        env = readiness.Facts(self.sandbox.root).environments[0]
        return {"registry_id": env["registry_id"], "machine_id": env["machine_id"],
                "manifest_hash": env["manifest_hash"]}

    def test_free_text_hardware_name_is_rejected(self) -> None:
        problems = self._check({"report_id": "A-302-BASELINE",
                                "hardware": "AMD Ryzen 9 laptop, RTX 5070 Ti"})
        self.assertTrue(any("no environment_ref" in p for p in problems), problems)

    def test_missing_machine_id_is_rejected(self) -> None:
        ref = self._valid_ref()
        ref.pop("machine_id")
        problems = self._check({"environment_ref": ref})
        self.assertTrue(any("machine_id is missing" in p for p in problems), problems)

    def test_missing_registry_id_is_rejected(self) -> None:
        ref = self._valid_ref()
        ref.pop("registry_id")
        problems = self._check({"environment_ref": ref})
        self.assertTrue(any("registry_id is missing" in p for p in problems), problems)

    def test_machine_id_not_matching_the_snapshot_is_rejected(self) -> None:
        ref = self._valid_ref()
        ref["machine_id"] = "ENV-M-9999"
        problems = self._check({"environment_ref": ref})
        self.assertTrue(any("does not match" in p for p in problems), problems)

    def test_snapshot_that_changed_after_the_report_is_rejected(self) -> None:
        ref = self._valid_ref()
        ref["manifest_hash"] = "0" * 64
        problems = self._check({"environment_ref": ref})
        self.assertTrue(any("since changed" in p for p in problems), problems)

    def test_unregistered_dataset_reference_is_rejected(self) -> None:
        problems = self._check({"environment_ref": self._valid_ref(),
                                "dataset_refs": [{"dataset_id": "not-registered"}]})
        self.assertTrue(any("does not resolve" in p for p in problems), problems)

    def test_fully_referenced_report_passes(self) -> None:
        facts = readiness.Facts(self.sandbox.root)
        dataset = facts.datasets[0]
        problems = self._check({
            "report_id": "A-302-BASELINE",
            "environment_ref": self._valid_ref(),
            "dataset_refs": [{"dataset_id": dataset["dataset_id"],
                              "manifest_hash": dataset["manifest_hash"]}],
        })
        self.assertEqual([], problems)


class argparse_ns:  # noqa: N801 - a tiny stand-in for argparse.Namespace
    def __init__(self, **kwargs) -> None:
        self.__dict__.update(kwargs)


if __name__ == "__main__":
    unittest.main()
