#!/usr/bin/env python3
"""Regression tests for WI-P004-002 generator and validator."""

from __future__ import annotations

import importlib.util
import hashlib
import json
import math
import struct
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


generator = load_module("qivision_generate_testdata", HERE / "generate_testdata.py")
validator = load_module("qivision_validate_datasets", HERE / "validate_datasets.py")
reader = load_module("qivision_read_replay", HERE / "read_replay.py")


class ValidatorRegressionTests(unittest.TestCase):
    def setUp(self) -> None:
        self.image_manifest = REPO_ROOT / "tests/data-manifests/smoke/smoke-img-mono8.json"
        self.normal_manifest = (
            REPO_ROOT / "tests/data-manifests/smoke/smoke-pc-organized-xyz-normal-conf.json"
        )

    def validate_mutation(self, mutate) -> list[str]:
        manifest = json.loads(self.image_manifest.read_text(encoding="utf-8"))
        mutate(manifest)
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "mutated.json"
            path.write_text(json.dumps(manifest), encoding="utf-8")
            errors: list[str] = []
            validator.validate_manifest(path, REPO_ROOT, errors, [])
            return errors

    def test_single_image_cannot_masquerade_as_replay(self) -> None:
        errors = self.validate_mutation(lambda manifest: manifest.update({"dataset_kind": "replay_2d"}))
        self.assertTrue(any("single Image2D is not a Replay" in item for item in errors), errors)
        self.assertTrue(any("interim-test-replay-index-v0" in item for item in errors), errors)

    def test_mono8_float32_description_is_rejected(self) -> None:
        def mutate(manifest):
            manifest["payload"]["encoding_note"] = "little-endian float32 components"

        errors = self.validate_mutation(mutate)
        self.assertTrue(any("must not claim float32" in item for item in errors), errors)

    def test_mono8_byte_size_must_match_stride_and_height(self) -> None:
        def mutate(manifest):
            manifest["shape"]["stride_bytes"] += 1

        errors = self.validate_mutation(mutate)
        self.assertTrue(any("stride_bytes*height" in item for item in errors), errors)

    def test_non_unit_normal_is_rejected(self) -> None:
        manifest = json.loads(self.normal_manifest.read_text(encoding="utf-8"))
        source = REPO_ROOT / manifest["payload"]["uri"][len("repo:"):]
        payload = bytearray(source.read_bytes())
        component_count = len(manifest["field_set"])
        for offset in range(0, len(payload), component_count * 4):
            values = struct.unpack_from(f"<{component_count}f", payload, offset)
            if not any(math.isnan(value) for value in values):
                struct.pack_into("<f", payload, offset + manifest["field_set"].index("nz") * 4, 2.0)
                break
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            payload_path = root / "normal.f32"
            payload_path.write_bytes(payload)
            manifest["payload"]["uri"] = "repo:normal.f32"
            manifest["payload"]["committed_to_git"] = False
            manifest["payload"]["content_hash"]["value"] = hashlib.sha256(payload).hexdigest()
            manifest_path = root / "normal.json"
            manifest_path.write_text(json.dumps(manifest), encoding="utf-8")
            errors: list[str] = []
            validator.validate_manifest(manifest_path, root, errors, [])
            self.assertTrue(any("normals are not unit length" in item for item in errors), errors)

    def test_artifact_output_is_not_reported_as_git_committed(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            manifest_path = root / "artifact.json"
            rc = generator.main([
                "pointcloud", "--dataset-id", "artifact-case", "--width", "4", "--height", "3",
                "--field-set", "xyz", "--seed", "1", "--out", str(root / "artifact.f32"),
                "--payload-uri", "artifact://qivision/testdata/artifact-case.f32",
                "--manifest", str(manifest_path),
            ])
            self.assertEqual(0, rc)
            manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
            self.assertFalse(manifest["payload"]["committed_to_git"])

    def test_committed_flag_rejects_non_repo_uri(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            with self.assertRaises(SystemExit):
                generator.main([
                    "image", "--dataset-id", "bad-commit-claim", "--width", "4", "--height", "3",
                    "--seed", "1", "--out", str(root / "image.raw"),
                    "--payload-uri", "artifact://qivision/testdata/image.raw",
                    "--committed-to-git", "--manifest", str(root / "image.json"),
                ])


class ReplayGenerationTests(unittest.TestCase):
    @staticmethod
    def generate(root: Path) -> tuple[dict, dict]:
        frames = root / "smoke/payloads"
        index = root / "smoke/replay-index.json"
        manifest = root / "smoke/replay-manifest.json"
        rc = generator.main([
            "replay2d", "--dataset-id", "deterministic-replay", "--width", "32",
            "--height", "24", "--frame-count", "4", "--interval-ns", "10000000",
            "--seed", "7001", "--frames-dir", str(frames),
            "--frames-uri-prefix", "repo:smoke/payloads", "--index", str(index),
            "--index-uri", "repo:smoke/replay-index.json", "--manifest", str(manifest),
        ])
        if rc != 0:
            raise AssertionError(f"generator returned {rc}")
        return (json.loads(manifest.read_text(encoding="utf-8")),
                json.loads(index.read_text(encoding="utf-8")))

    def test_replay_is_deterministic_and_valid(self) -> None:
        with tempfile.TemporaryDirectory() as first_temp, tempfile.TemporaryDirectory() as second_temp:
            first_root = Path(first_temp)
            second_root = Path(second_temp)
            first_manifest, first_index = self.generate(first_root)
            second_manifest, second_index = self.generate(second_root)
            self.assertEqual(first_manifest["payload"]["content_hash"],
                             second_manifest["payload"]["content_hash"])
            self.assertEqual([frame["sha256"] for frame in first_index["frames"]],
                             [frame["sha256"] for frame in second_index["frames"]])
            errors: list[str] = []
            validator.validate_manifest(first_root / "smoke/replay-manifest.json",
                                        first_root, errors, [])
            self.assertEqual([], errors)


class ReplayReaderTests(unittest.TestCase):
    """The Replay summary must be reproducible from the frame bytes, not just self-consistent."""

    COMMITTED = REPO_ROOT / "tests/data-manifests/smoke/smoke-replay-2d-mono8.json"

    def test_committed_replay_summary_is_reproducible(self) -> None:
        summary, problems = reader.read_replay(self.COMMITTED, REPO_ROOT)
        self.assertEqual([], problems)
        self.assertEqual(5, summary["frame_count"])
        self.assertTrue(summary["strictly_monotonic"])
        self.assertTrue(summary["unique_frame_ids"])

    def _sandbox(self, temp: str) -> Path:
        """Copy the committed fixture so mutations never touch the repository."""
        root = Path(temp)
        payloads = root / "tests/data-manifests/smoke/payloads"
        payloads.mkdir(parents=True)
        source = REPO_ROOT / "tests/data-manifests/smoke"
        for item in sorted((source / "payloads").iterdir()):
            if item.name.startswith("smoke-replay-2d-mono8"):
                (payloads / item.name).write_bytes(item.read_bytes())
        target = root / "tests/data-manifests/smoke/smoke-replay-2d-mono8.json"
        target.write_bytes(self.COMMITTED.read_bytes())
        return root

    def test_reader_detects_a_tampered_frame(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            root = self._sandbox(temp)
            frame = root / ("tests/data-manifests/smoke/payloads/"
                            "smoke-replay-2d-mono8-frame-002.raw")
            data = bytearray(frame.read_bytes())
            data[0] ^= 0xFF
            frame.write_bytes(bytes(data))
            _, problems = reader.read_replay(
                root / "tests/data-manifests/smoke/smoke-replay-2d-mono8.json", root)
            self.assertTrue(any("sha256 does not match" in p for p in problems), problems)

    def test_reader_detects_a_non_monotonic_timeline(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            root = self._sandbox(temp)
            index_path = root / ("tests/data-manifests/smoke/payloads/"
                                 "smoke-replay-2d-mono8.replay-index")
            index = json.loads(index_path.read_text(encoding="utf-8"))
            index["frames"][3]["relative_time_ns"] = index["frames"][1]["relative_time_ns"]
            index_path.write_text(json.dumps(index), encoding="utf-8")
            _, problems = reader.read_replay(
                root / "tests/data-manifests/smoke/smoke-replay-2d-mono8.json", root)
            self.assertTrue(any("strictly_monotonic" in p for p in problems), problems)

    def test_reader_detects_a_dropped_frame(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            root = self._sandbox(temp)
            index_path = root / ("tests/data-manifests/smoke/payloads/"
                                 "smoke-replay-2d-mono8.replay-index")
            index = json.loads(index_path.read_text(encoding="utf-8"))
            del index["frames"][2]
            index_path.write_text(json.dumps(index), encoding="utf-8")
            _, problems = reader.read_replay(
                root / "tests/data-manifests/smoke/smoke-replay-2d-mono8.json", root)
            self.assertTrue(any("frame_count" in p for p in problems), problems)

    def test_generate_then_read_round_trip(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            rc = generator.main([
                "replay2d", "--dataset-id", "roundtrip-replay", "--width", "32",
                "--height", "24", "--frame-count", "6", "--interval-ns", "20000000",
                "--seed", "7001", "--frames-dir", str(root / "payloads"),
                "--frames-uri-prefix", "repo:payloads", "--index", str(root / "index.json"),
                "--index-uri", "repo:index.json", "--manifest", str(root / "manifest.json"),
            ])
            self.assertEqual(0, rc)
            summary, problems = reader.read_replay(root / "manifest.json", root)
            self.assertEqual([], problems)
            self.assertEqual(6, summary["frame_count"])
            self.assertEqual(20000000, summary["interval_ns"])
            self.assertEqual(100000000, summary["last_relative_time_ns"])


if __name__ == "__main__":
    unittest.main()
