#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Validate QiVision dataset manifests (WI-P004-002).

Checks required by WI-P004-002 §7:
  * Manifest schema validation                (REQUIRED)
  * Hash reproducibility on smoke samples     (REQUIRED)
  * License / provenance completeness         (REQUIRED)

Also enforces the acceptance scenarios in §6:
  * organized/unorganized invalid-point policy is declared and internally consistent
  * a dataset missing a license never enters the usable set
  * synthetic data can never be mistaken for real device output
  * planned (ungenerated) manifests never claim a content hash

Standard library only. Exit codes: 0 = OK, 1 = failure, 2 = usage error.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import struct
import sys
from pathlib import Path

SCHEMA_VERSION = "1.0"
VALID_SOURCE_KIND = {"real", "synthetic", "derived"}
VALID_LOGICAL_TYPE = {"PointCloud", "Image2D", "DepthMap"}
VALID_DATASET_KIND = {None, "single_sample", "replay_2d"}
REQUIRED_TOP = [
    "schema_version", "work_item", "dataset_id", "dataset_version", "source_kind",
    "license", "provenance", "payload", "logical_type", "shape",
    "invalid_value_policy", "candidate_contract_version", "revalidation_required",
]
REQUIRED_LICENSE = ["spdx_id", "holder", "redistribution", "third_party_content"]
REQUIRED_PROVENANCE = ["origin", "acquired_from_device", "contains_personal_data",
                       "contains_customer_data"]
REQUIRED_SYNTHETIC_PROVENANCE = ["generator_name", "generator_version", "algorithm", "seed"]


def _matches_type(value, expected: str) -> bool:
    """Return JSON type compatibility without treating bool as an integer."""
    return {
        "object": isinstance(value, dict),
        "array": isinstance(value, list),
        "string": isinstance(value, str),
        "integer": isinstance(value, int) and not isinstance(value, bool),
        "number": isinstance(value, (int, float)) and not isinstance(value, bool),
        "boolean": isinstance(value, bool),
        "null": value is None,
    }.get(expected, False)


def validate_json_schema_subset(instance, schema: dict, location: str, errors: list[str]) -> None:
    """Validate the JSON-Schema keywords used by dataset_manifest.schema.json.

    This deliberately small standard-library implementation supports only the keywords
    present in the checked-in schema: type, required, properties, const, enum, minimum,
    minLength, items, allOf and if/then. Encountering an unsupported assertion keyword
    must fail closed rather than silently weakening the required Schema check.
    """
    supported = {
        "$schema", "title", "description", "type", "required", "properties",
        "const", "enum", "minimum", "minLength", "items", "allOf", "if", "then",
    }
    unsupported = sorted(key for key in schema if key not in supported)
    if unsupported:
        errors.append(f"{location}: unsupported JSON-Schema keyword(s): {unsupported}")
        return

    expected_type = schema.get("type")
    if expected_type is not None:
        expected_types = expected_type if isinstance(expected_type, list) else [expected_type]
        if not any(_matches_type(instance, item) for item in expected_types):
            errors.append(f"{location}: expected JSON type {expected_types}")
            return
    if "const" in schema and instance != schema["const"]:
        errors.append(f"{location}: expected const value {schema['const']!r}")
    if "enum" in schema and instance not in schema["enum"]:
        errors.append(f"{location}: value is not in enum {schema['enum']!r}")
    if "minimum" in schema and isinstance(instance, (int, float)) and instance < schema["minimum"]:
        errors.append(f"{location}: value is below minimum {schema['minimum']}")
    if "minLength" in schema and isinstance(instance, str) and len(instance) < schema["minLength"]:
        errors.append(f"{location}: string is shorter than minLength {schema['minLength']}")
    if isinstance(instance, dict):
        for key in schema.get("required", []):
            if key not in instance:
                errors.append(f"{location}: missing schema-required property '{key}'")
        for key, child_schema in schema.get("properties", {}).items():
            if key in instance:
                validate_json_schema_subset(instance[key], child_schema,
                                            f"{location}.{key}", errors)
    if isinstance(instance, list) and "items" in schema:
        for index, value in enumerate(instance):
            validate_json_schema_subset(value, schema["items"], f"{location}[{index}]", errors)
    for child_schema in schema.get("allOf", []):
        validate_json_schema_subset(instance, child_schema, location, errors)
    if "if" in schema and "then" in schema:
        probe: list[str] = []
        validate_json_schema_subset(instance, schema["if"], location, probe)
        if not probe:
            validate_json_schema_subset(instance, schema["then"], location, errors)


def resolve_repo_uri(uri: str, repo_root: Path, rel: str, errors: list[str]) -> Path | None:
    if not uri.startswith("repo:"):
        return None
    candidate = (repo_root / uri[len("repo:"):]).resolve()
    try:
        candidate.relative_to(repo_root)
    except ValueError:
        errors.append(f"{rel}: repo URI escapes the repository root")
        return None
    return candidate


def validate_manifest(path: Path, repo_root: Path, errors: list, notes: list) -> dict | None:
    try:
        m = json.loads(path.read_text(encoding="utf-8"))
    except Exception as exc:  # noqa: BLE001
        errors.append(f"{path.name}: unreadable/invalid JSON: {exc}")
        return None

    rel = path.name
    for k in REQUIRED_TOP:
        if k not in m:
            errors.append(f"{rel}: missing required key '{k}'")

    if m.get("schema_version") != SCHEMA_VERSION:
        errors.append(f"{rel}: schema_version must be '{SCHEMA_VERSION}'")
    if m.get("source_kind") not in VALID_SOURCE_KIND:
        errors.append(f"{rel}: source_kind must be one of {sorted(VALID_SOURCE_KIND)}")
    if m.get("logical_type") not in VALID_LOGICAL_TYPE:
        errors.append(f"{rel}: logical_type must be one of {sorted(VALID_LOGICAL_TYPE)}")
    if m.get("dataset_kind") not in VALID_DATASET_KIND:
        errors.append(f"{rel}: dataset_kind must be single_sample or replay_2d when present")

    # --- license completeness (§6.5: no licence => not usable) ---
    lic = m.get("license") or {}
    for k in REQUIRED_LICENSE:
        if not lic.get(k):
            errors.append(f"{rel}: license.{k} is required — a dataset without complete "
                          f"licensing must not enter the usable set")

    # --- provenance completeness ---
    prov = m.get("provenance") or {}
    for k in REQUIRED_PROVENANCE:
        if k not in prov:
            errors.append(f"{rel}: provenance.{k} is required")
    if prov.get("contains_personal_data") is not False:
        errors.append(f"{rel}: provenance.contains_personal_data must be false")
    if prov.get("contains_customer_data") is not False:
        errors.append(f"{rel}: provenance.contains_customer_data must be false")

    # --- a machine-generated dataset can never be relabelled as real (§2, §6.4) ---
    # Without this, changing source_kind to "real" would silently skip every synthetic
    # check and let generated data be presented as device output.
    generator_fingerprint = any(prov.get(k) for k in ("generator_name", "generator_version", "seed"))
    if m.get("source_kind") == "real":
        if generator_fingerprint:
            errors.append(f"{rel}: source_kind='real' but provenance carries generator fingerprints "
                          f"({', '.join(k for k in ('generator_name','generator_version','seed') if prov.get(k))}) "
                          f"— generated data must not be presented as real device output")
        if m.get("synthetic_disclaimer"):
            errors.append(f"{rel}: source_kind='real' but a synthetic_disclaimer is present")
        if prov.get("acquired_from_device") is not True:
            errors.append(f"{rel}: source_kind='real' requires provenance.acquired_from_device = true")
        if not prov.get("device_identifier_class"):
            errors.append(f"{rel}: real dataset must record provenance.device_identifier_class "
                          f"(device class, not a serial number)")

    # --- synthetic must be unmistakable and reproducible (§6.4, §5) ---
    if m.get("source_kind") == "synthetic":
        if not m.get("synthetic_disclaimer"):
            errors.append(f"{rel}: synthetic dataset must carry synthetic_disclaimer")
        for k in REQUIRED_SYNTHETIC_PROVENANCE:
            if prov.get(k) in (None, ""):
                errors.append(f"{rel}: synthetic dataset must record provenance.{k}")
        if prov.get("acquired_from_device") is not False:
            errors.append(f"{rel}: synthetic dataset must have acquired_from_device = false")

    # --- payload + hash ---
    pay = m.get("payload") or {}
    ch = pay.get("content_hash") or {}
    # RV-P004-P2-01: generation_status is read, never inferred. Treating an absent value
    # as "generated" would have made a manifest that never states it look payload-backed,
    # which is the one thing the planned/generated split exists to prevent.
    generation_status = m.get("generation_status")
    if generation_status not in ("generated", "planned"):
        errors.append(f"{rel}: generation_status must be stated explicitly as 'generated' "
                      f"or 'planned'; got {generation_status!r}. A missing value is not "
                      f"read as 'generated'.")
    planned = generation_status == "planned"
    payload_path = None
    payload_uri = str(pay.get("uri", ""))
    if pay.get("committed_to_git") is True and not payload_uri.startswith("repo:"):
        errors.append(f"{rel}: committed_to_git=true requires a repo: payload URI")
    if planned:
        if ch.get("value") is not None:
            errors.append(f"{rel}: planned dataset must not claim a content_hash value")
        if ch.get("status") != "not_computed":
            errors.append(f"{rel}: planned dataset content_hash.status must be 'not_computed'")
        if pay.get("committed_to_git"):
            errors.append(f"{rel}: planned dataset must not be marked committed_to_git")
        if not m.get("reproduce_command"):
            errors.append(f"{rel}: planned dataset must record reproduce_command")
        notes.append(f"{rel}: PLANNED — payload not generated "
                     f"(~{pay.get('byte_size', 0) / 1048576:.1f} MiB budget)")
    else:
        if not ch.get("value"):
            errors.append(f"{rel}: generated dataset must carry a content_hash value")
        # Verify the hash against the committed payload when it lives in the repo.
        uri = payload_uri
        if uri.startswith("repo:"):
            p = resolve_repo_uri(uri, repo_root, rel, errors)
            if p is None:
                return m
            payload_path = p
            if not p.is_file():
                errors.append(f"{rel}: payload.uri points at {uri} but the file is missing")
            else:
                actual = hashlib.sha256(p.read_bytes()).hexdigest()
                if actual != ch.get("value"):
                    errors.append(f"{rel}: content_hash mismatch — manifest {ch.get('value')[:16]}… "
                                  f"vs actual {actual[:16]}…")
                if p.stat().st_size != pay.get("byte_size"):
                    errors.append(f"{rel}: byte_size mismatch — manifest {pay.get('byte_size')} "
                                  f"vs actual {p.stat().st_size}")

    # --- payload self-description and cross-field consistency ---
    encoding_note = str(pay.get("encoding_note", "")).lower()
    dataset_kind = m.get("dataset_kind")
    shape = m.get("shape") or {}
    if m.get("logical_type") == "Image2D" and dataset_kind != "replay_2d":
        width = shape.get("width")
        height = shape.get("height")
        stride = shape.get("stride_bytes")
        if shape.get("pixel_format") != "Mono8":
            errors.append(f"{rel}: current Image2D fixture validator requires pixel_format=Mono8")
        if pay.get("component_type") != "uint8":
            errors.append(f"{rel}: Mono8 payload.component_type must be uint8")
        if "mono8" not in encoding_note or "uint8" not in encoding_note:
            errors.append(f"{rel}: Mono8 encoding_note must explicitly describe Mono8 uint8 samples")
        if "float32" in encoding_note:
            errors.append(f"{rel}: Mono8 encoding_note must not claim float32 components")
        if not all(isinstance(v, int) and v > 0 for v in (width, height, stride)):
            errors.append(f"{rel}: Mono8 width, height and stride_bytes must be positive integers")
        else:
            if stride < width:
                errors.append(f"{rel}: Mono8 stride_bytes must be >= width")
            if pay.get("byte_size") != stride * height:
                errors.append(f"{rel}: Mono8 byte_size must equal stride_bytes*height "
                              f"({stride * height})")
            if shape.get("total_pixels") != width * height:
                errors.append(f"{rel}: Mono8 total_pixels must equal width*height "
                              f"({width * height})")

    if m.get("logical_type") == "PointCloud" and not planned:
        fields = m.get("field_set") or []
        stored = shape.get("stored_points")
        if pay.get("component_type") != "float32le":
            errors.append(f"{rel}: PointCloud payload.component_type must be float32le")
        if "float32" not in encoding_note:
            errors.append(f"{rel}: PointCloud encoding_note must explicitly describe float32 components")
        if isinstance(stored, int) and fields:
            expected_bytes = stored * len(fields) * 4
            if pay.get("byte_size") != expected_bytes:
                errors.append(f"{rel}: PointCloud byte_size must equal stored_points*fields*4 "
                              f"({expected_bytes})")
        if payload_path and payload_path.is_file() and all(name in fields for name in ("nx", "ny", "nz")):
            component_count = len(fields)
            nx_index, ny_index, nz_index = (fields.index(name) for name in ("nx", "ny", "nz"))
            bad_normals = 0
            valid_normals = 0
            max_error = 0.0
            for values in struct.iter_unpack(f"<{component_count}f", payload_path.read_bytes()):
                if any(math.isnan(value) for value in values):
                    continue
                valid_normals += 1
                length = math.sqrt(values[nx_index] ** 2 + values[ny_index] ** 2
                                   + values[nz_index] ** 2)
                error = abs(length - 1.0)
                max_error = max(max_error, error)
                if error > 1e-5:
                    bad_normals += 1
            if valid_normals == 0:
                errors.append(f"{rel}: normal field set has no valid normals")
            if bad_normals:
                errors.append(f"{rel}: {bad_normals}/{valid_normals} normals are not unit length "
                              f"within 1e-5 (max error {max_error:.6g})")

    # --- Replay2D fixture semantics ---
    if dataset_kind == "replay_2d":
        if m.get("logical_type") != "Image2D":
            errors.append(f"{rel}: replay_2d logical_type must be Image2D")
        if pay.get("encoding") != "interim-test-replay-index-v0":
            errors.append(f"{rel}: replay_2d must use interim-test-replay-index-v0")
        if pay.get("component_type") != "json-utf8":
            errors.append(f"{rel}: replay_2d payload.component_type must be json-utf8")
        if "not the qivision recording format" not in encoding_note:
            errors.append(f"{rel}: replay_2d encoding_note must deny Recording Format authority")
        sequence = m.get("sequence") or {}
        if not isinstance(sequence.get("frame_count"), int) or sequence.get("frame_count", 0) < 2:
            errors.append(f"{rel}: replay_2d requires sequence.frame_count >= 2; "
                          "a single Image2D is not a Replay")
        if payload_path and payload_path.is_file():
            try:
                index = json.loads(payload_path.read_text(encoding="utf-8"))
            except Exception as exc:  # noqa: BLE001
                errors.append(f"{rel}: replay index is not valid UTF-8 JSON: {exc}")
                index = {}
            if index.get("schema_version") != "qivision.synthetic-replay-index/1":
                errors.append(f"{rel}: unsupported replay fixture index schema")
            if "NOT QiVision Recording Format" not in str(index.get("format_status", "")):
                errors.append(f"{rel}: replay index must state it is not the Recording Format")
            origin = index.get("replay_origin_candidate") or {}
            for key in ("origin_kind", "source_recording_id", "source_run_id",
                        "source_clock_domain", "timestamp_semantics"):
                if not origin.get(key):
                    errors.append(f"{rel}: replay_origin_candidate.{key} is required")
            profile = index.get("comparison_profile") or {}
            if not profile.get("profile_id") or profile.get("status") not in {"CANDIDATE", "APPROVED"}:
                errors.append(f"{rel}: versioned comparison_profile id/status is required")
            frames = index.get("frames") or []
            if len(frames) < 2:
                errors.append(f"{rel}: replay index requires at least two ordered frames")
            if sequence.get("frame_count") != len(frames):
                errors.append(f"{rel}: sequence.frame_count does not match replay index")
            times = []
            frame_ids = []
            for expected_index, frame in enumerate(frames):
                if frame.get("frame_index") != expected_index:
                    errors.append(f"{rel}: replay frame indexes must be contiguous from zero")
                frame_ids.append(frame.get("frame_id"))
                timestamp = frame.get("relative_time_ns")
                if not isinstance(timestamp, int) or timestamp < 0:
                    errors.append(f"{rel}: frame {expected_index} relative_time_ns must be >= 0")
                else:
                    times.append(timestamp)
                if not frame.get("trigger_id"):
                    errors.append(f"{rel}: frame {expected_index} trigger_id is required")
                frame_uri = str(frame.get("payload_uri", ""))
                if not frame_uri.startswith("repo:"):
                    errors.append(f"{rel}: frame {expected_index} payload_uri must be repo-relative")
                    continue
                frame_path = resolve_repo_uri(frame_uri, repo_root,
                                              f"{rel}: frame {expected_index}", errors)
                if frame_path is None:
                    continue
                if not frame_path.is_file():
                    errors.append(f"{rel}: frame {expected_index} payload is missing")
                    continue
                frame_bytes = frame_path.read_bytes()
                if len(frame_bytes) != frame.get("byte_size"):
                    errors.append(f"{rel}: frame {expected_index} byte_size mismatch")
                if hashlib.sha256(frame_bytes).hexdigest() != frame.get("sha256"):
                    errors.append(f"{rel}: frame {expected_index} sha256 mismatch")
                frame_shape = frame.get("shape") or {}
                expected_size = frame_shape.get("stride_bytes", 0) * frame_shape.get("height", 0)
                if frame_shape.get("pixel_format") != "Mono8" or expected_size != len(frame_bytes):
                    errors.append(f"{rel}: frame {expected_index} Mono8 shape/size is inconsistent")
            if times and (times[0] != 0 or any(b <= a for a, b in zip(times, times[1:]))):
                errors.append(f"{rel}: replay relative timestamps must start at zero and increase strictly")
            if len(frame_ids) != len(set(frame_ids)) or any(not value for value in frame_ids):
                errors.append(f"{rel}: replay frame_id values must be non-empty and unique")
            expected = index.get("expected_structural_summary") or {}
            if expected.get("frame_count") != len(frames):
                errors.append(f"{rel}: expected_structural_summary.frame_count mismatch")
            if times:
                intervals = [b - a for a, b in zip(times, times[1:])]
                if expected.get("first_relative_time_ns") != times[0]:
                    errors.append(f"{rel}: expected_structural_summary first timestamp mismatch")
                if expected.get("last_relative_time_ns") != times[-1]:
                    errors.append(f"{rel}: expected_structural_summary last timestamp mismatch")
                if intervals and (len(set(intervals)) != 1
                                  or expected.get("interval_ns") != intervals[0]):
                    errors.append(f"{rel}: expected_structural_summary interval mismatch")
            if expected.get("strictly_monotonic") is not True:
                errors.append(f"{rel}: expected_structural_summary must require monotonic time")
            if expected.get("unique_frame_ids") is not True:
                errors.append(f"{rel}: expected_structural_summary must require unique frame IDs")
            if frames:
                actual_format = dict(frames[0].get("shape") or {})
                actual_format.pop("total_pixels", None)
                actual_format["component_type"] = "uint8"
                if expected.get("frame_format") != actual_format:
                    errors.append(f"{rel}: expected_structural_summary frame format mismatch")
    elif m.get("sequence") is not None:
        errors.append(f"{rel}: sequence metadata requires dataset_kind=replay_2d")

    # --- no local absolute paths (§5) ---
    raw = path.read_text(encoding="utf-8")
    for marker in (":\\\\", ":/Users/", "/home/", "file://"):
        if marker in raw:
            errors.append(f"{rel}: manifest contains a local absolute path marker '{marker}'")

    # --- invalid-value policy consistency (§6.3) ---
    if m.get("logical_type") == "PointCloud":
        organized = m.get("organized")
        policy = str(m.get("invalid_value_policy", ""))
        if organized and "NaN" not in policy:
            errors.append(f"{rel}: organized cloud must declare the NaN placeholder policy")
        if organized is False and "omitted" not in policy:
            errors.append(f"{rel}: unorganized cloud must declare that invalid points are omitted")
        shape = m.get("shape") or {}
        if organized and not planned:
            grid = shape.get("declared_grid") or {}
            expected = grid.get("width", 0) * grid.get("height", 0)
            if shape.get("stored_points") != expected:
                errors.append(f"{rel}: organized cloud must store width*height points "
                              f"({expected}), got {shape.get('stored_points')}")

    # --- candidate contract gate (§5) ---
    if "CANDIDATE" not in str(m.get("candidate_contract_version", "")).upper():
        errors.append(f"{rel}: candidate_contract_version must mark the contract as CANDIDATE")
    if m.get("revalidation_required") is not True:
        errors.append(f"{rel}: revalidation_required must be true while DC-1~DC-14 are unapproved")

    return m


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="validate_datasets")
    ap.add_argument("--dir", action="append", required=True,
                    help="directory of manifests (repeatable)")
    ap.add_argument("--repo-root", default=".")
    ap.add_argument("--schema", default="tests/data-manifests/schema/dataset_manifest.schema.json")
    args = ap.parse_args(argv)

    repo_root = Path(args.repo_root).resolve()
    errors: list[str] = []
    notes: list[str] = []
    schema_path = Path(args.schema)
    if not schema_path.is_absolute():
        schema_path = repo_root / schema_path
    try:
        schema = json.loads(schema_path.read_text(encoding="utf-8"))
    except Exception as exc:  # noqa: BLE001
        print(f"VALIDATE: FAIL (schema unreadable: {exc})", file=sys.stderr)
        return 1
    manifests = []
    for d in args.dir:
        for p in sorted(Path(d).glob("*.json")):
            m = validate_manifest(p, repo_root, errors, notes)
            if m:
                validate_json_schema_subset(m, schema, p.name, errors)
                manifests.append((p, m))

    if not manifests:
        errors.append("no manifests found")

    ids = {}
    for p, m in manifests:
        did = m.get("dataset_id")
        if did in ids:
            errors.append(f"duplicate dataset_id '{did}' in {p.name} and {ids[did]}")
        ids[did] = p.name

    # Counted by the stated value only. "not planned" is not the same claim as
    # "generated", so an undeclared manifest lands in its own bucket instead of
    # padding the generated count.
    generated = [m for _, m in manifests if m.get("generation_status") == "generated"]
    planned = [m for _, m in manifests if m.get("generation_status") == "planned"]
    undeclared = [m for _, m in manifests
                  if m.get("generation_status") not in ("generated", "planned")]
    real = [m for _, m in manifests if m.get("source_kind") == "real"]

    print(f"manifests   : {len(manifests)}")
    print(f"  generated : {len(generated)}")
    print(f"  planned   : {len(planned)}")
    print(f"  undeclared generation_status : {len(undeclared)}")
    print(f"  source_kind=real : {len(real)}")
    for n in notes:
        print(f"  {n}")
    print()
    if errors:
        print(f"VALIDATE: FAIL ({len(errors)} problem(s))", file=sys.stderr)
        for e in errors:
            print(f"  - {e}", file=sys.stderr)
        return 1
    print("VALIDATE: OK")
    if not real:
        print("NOTE: no real-device dataset is registered. Synthetic data must not be used "
              "as evidence of real sensor accuracy or performance (WI-P004-002 §2).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
