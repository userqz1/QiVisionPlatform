#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Deterministic synthetic test-data generator for QiVision Gate A (WI-P004-002).

Generates point clouds and 2D images together with a dataset manifest.

Scope limits (WI-P004-002 §2 / §9)
----------------------------------
* This is NOT the QiVision Recording Format and NOT a platform data encoding.
  Payloads use an interim, test-only layout tagged `interim-test-encoding-v0`
  and described entirely by the manifest. Nothing here may be promoted to a
  platform format without its own specification.
* Everything produced is SYNTHETIC. It must never be presented as real device
  output, real accuracy evidence or real performance evidence.
* Field semantics follow Data Contract CANDIDATE clauses (DC-1 ~ DC-14), which are
  NOT approved. Manifests record `revalidation_required` accordingly.

Determinism
-----------
The PRNG is an explicit SplitMix64 implemented here, not Python's `random`. The checked
hash claim is scoped to the registered generator version and execution environment.
Point-cloud geometry uses platform libm (`sin`, `cos`, `sqrt`), so cross-OS byte identity
is NOT claimed until Windows/Linux evidence exists. Manifests bind the produced bytes.

Standard library only.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import struct
import sys
from pathlib import Path

GENERATOR_NAME = "qivision-testdata-generator"
GENERATOR_VERSION = "0.2.0"
ENCODING_TAG = "interim-test-encoding-v0"
CANDIDATE_CONTRACT = "DC-1~DC-14 (CANDIDATE — not approved)"

MASK64 = (1 << 64) - 1


class SplitMix64:
    """Explicit, portable PRNG. Documented so any language can reproduce the payload."""

    def __init__(self, seed: int) -> None:
        self.state = seed & MASK64

    def next_u64(self) -> int:
        self.state = (self.state + 0x9E3779B97F4A7C15) & MASK64
        z = self.state
        z = ((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9) & MASK64
        z = ((z ^ (z >> 27)) * 0x94D049BB133111EB) & MASK64
        return z ^ (z >> 31)

    def unit(self) -> float:
        """Uniform in [0,1) using the top 53 bits — exactly representable in float64."""
        return (self.next_u64() >> 11) * (1.0 / (1 << 53))

    def uniform(self, lo: float, hi: float) -> float:
        return lo + (hi - lo) * self.unit()


# --------------------------------------------------------------------------- layout

# Field sets required by Gate A A-303 (3D Viewer test matrix).
FIELD_SETS = {
    "xyz": ["x", "y", "z"],
    "xyz_rgb": ["x", "y", "z", "r", "g", "b"],
    "xyz_normal_confidence": ["x", "y", "z", "nx", "ny", "nz", "confidence"],
}

# All components are float32 little-endian in the interim encoding. RGB is stored as
# float32 in 0..255 rather than uint8 so the interim layout stays single-typed; the
# platform encoding is out of scope here and will differ.
COMPONENT_BYTES = 4


def field_names(field_set: str) -> list[str]:
    try:
        return FIELD_SETS[field_set]
    except KeyError:
        raise SystemExit(f"unknown field_set '{field_set}'; expected {sorted(FIELD_SETS)}")


# --------------------------------------------------------------------------- geometry

def generate_pointcloud(width: int, height: int, field_set: str, seed: int,
                        organized: bool, invalid_ratio: float) -> tuple[bytes, dict]:
    """Synthesise a wave-surface point cloud.

    Organized clouds keep `index = row * width + col` and mark invalid points with NaN
    in every component, preserving the pixel correspondence required by DC-7 (candidate).
    Unorganized clouds omit invalid points entirely — no NaN placeholders — also DC-7.
    """
    names = field_names(field_set)
    rng = SplitMix64(seed)
    out = bytearray()
    total = width * height
    valid = 0
    invalid = 0

    for i in range(total):
        row, col = divmod(i, width)
        # Deterministic invalidity decision, drawn before any coordinate value so the
        # decision stream does not depend on the field set.
        is_invalid = rng.unit() < invalid_ratio

        if is_invalid:
            invalid += 1
            if organized:
                # NaN placeholder keeps the index aligned with the source DepthMap.
                out += struct.pack("<%df" % len(names), *([float("nan")] * len(names)))
            # Unorganized: emit nothing at all.
            continue

        valid += 1
        # Coordinates in millimetres (DC-1 candidate: fixed mm).
        x = (col - width / 2.0) * 0.5
        y = (row - height / 2.0) * 0.5
        z = 300.0 + 12.0 * math.sin(col * 0.05) * math.cos(row * 0.05) + rng.uniform(-0.2, 0.2)

        normal_components = None
        if "nx" in names:
            raw_nx = -0.6 * math.cos(col * 0.05)
            raw_ny = -0.6 * math.cos(row * 0.05)
            raw_nz = 1.0
            normal_length = math.sqrt(raw_nx * raw_nx + raw_ny * raw_ny + raw_nz * raw_nz)
            normal_components = {
                "nx": raw_nx / normal_length,
                "ny": raw_ny / normal_length,
                "nz": raw_nz / normal_length,
            }

        values: list[float] = []
        for n in names:
            if n == "x":
                values.append(x)
            elif n == "y":
                values.append(y)
            elif n == "z":
                values.append(z)
            elif n == "r":
                values.append(float((col * 3) % 256))
            elif n == "g":
                values.append(float((row * 5) % 256))
            elif n == "b":
                values.append(float((col + row) % 256))
            elif n in {"nx", "ny", "nz"}:
                assert normal_components is not None
                values.append(normal_components[n])
            elif n == "confidence":
                values.append(round(rng.uniform(0.30, 1.0), 6))
            else:
                raise SystemExit(f"unhandled field '{n}'")
        out += struct.pack("<%df" % len(values), *values)

    stats = {
        "declared_grid": {"width": width, "height": height},
        "total_grid_cells": total,
        "valid_points": valid,
        "invalid_points": invalid,
        "stored_points": total if organized else valid,
    }
    return bytes(out), stats


def generate_image2d(width: int, height: int, seed: int) -> tuple[bytes, dict]:
    """Synthesise a Mono8 test image: gradient + checker + deterministic noise.

    Image2D has no invalid-value concept (DC-6 candidate); every pixel is valid.
    """
    rng = SplitMix64(seed)
    out = bytearray()
    for row in range(height):
        for col in range(width):
            base = (col * 255) // max(width - 1, 1)
            checker = 40 if ((col // 16) + (row // 16)) % 2 == 0 else 0
            noise = int(rng.unit() * 12.0)
            out.append(max(0, min(255, base - checker + noise)))
    return bytes(out), {
        "width": width, "height": height,
        "pixel_format": "Mono8",
        "stride_bytes": width,
        "total_pixels": width * height,
    }


# --------------------------------------------------------------------------- manifest

def build_manifest(dataset_id: str, logical_type: str, payload: bytes, stats: dict,
                   *, field_set: str | None, organized: bool | None, seed: int,
                   params: dict, payload_uri: str, payload_committed: bool) -> dict:
    return {
        "schema_version": "1.0",
        "work_item": "WI-P004-002",
        "dataset_id": dataset_id,
        "dataset_version": "0.1.0",
        "source_kind": "synthetic",
        "synthetic_disclaimer": (
            "SYNTHETIC DATA. Generated by a deterministic script. This is NOT real "
            "device output and must never be used as evidence of real sensor accuracy, "
            "real noise characteristics or real device performance."
        ),
        "license": {
            "spdx_id": "CC0-1.0",
            "holder": "QiVision Platform project",
            "redistribution": "unrestricted within the project",
            "third_party_content": "none",
        },
        "provenance": {
            "origin": "generated in-repository",
            "generator_name": GENERATOR_NAME,
            "generator_version": GENERATOR_VERSION,
            "algorithm": "SplitMix64 PRNG + analytic wave surface / gradient-checker",
            "seed": seed,
            "parameters": params,
            "acquired_from_device": False,
            "contains_personal_data": False,
            "contains_customer_data": False,
        },
        "payload": {
            "uri": payload_uri,
            "committed_to_git": payload_committed,
            "encoding": ENCODING_TAG,
            "encoding_note": (
                "Interim test-only layout: little-endian float32 components in field "
                "order, no header, no padding. NOT the QiVision Recording Format and "
                "not a platform data encoding."
                if logical_type == "PointCloud" else
                "Interim test-only Mono8 layout: one uint8 sample per pixel, row-major, "
                "stride_bytes bytes per row, no header, no padding. NOT the QiVision "
                "Recording Format and not a platform data encoding."
            ),
            "component_type": "float32le" if logical_type == "PointCloud" else "uint8",
            "byte_size": len(payload),
            "content_hash": {"algorithm": "sha256", "value": hashlib.sha256(payload).hexdigest()},
        },
        "logical_type": logical_type,
        "shape": stats,
        "field_set": field_names(field_set) if field_set else None,
        "field_set_name": field_set,
        "organized": organized,
        "invalid_value_policy": (
            "organized: invalid points are NaN in every component and keep index = row*width+col"
            if organized else
            "unorganized: invalid points are omitted entirely; no NaN placeholders"
        ) if logical_type == "PointCloud" else "not applicable: Image2D has no invalid-value concept",
        "units": {"length": "mm", "angle": "radian"} if logical_type == "PointCloud" else {},
        "candidate_contract_version": CANDIDATE_CONTRACT,
        "revalidation_required": True,
        "revalidation_reason": (
            "Data Contract DC-1~DC-14 are not approved. This dataset must be regenerated "
            "or re-verified against the approved v1.0 snapshot before it can serve as "
            "formal Gate evidence (WI-P004-002 §5)."
        ),
        # Always stated, never inferred. The plan path overwrites this with "planned",
        # which keeps the key in the same position for both kinds of manifest.
        "generation_status": "generated",
    }


# --------------------------------------------------------------------------- commands

def cmd_pointcloud(args) -> int:
    if args.committed_to_git and not args.payload_uri.startswith("repo:"):
        raise SystemExit("--committed-to-git requires a repo: payload URI")
    payload, stats = generate_pointcloud(args.width, args.height, args.field_set,
                                         args.seed, args.organized, args.invalid_ratio)
    params = {
        "width": args.width, "height": args.height, "field_set": args.field_set,
        "organized": args.organized, "invalid_ratio": args.invalid_ratio,
    }
    manifest = build_manifest(
        args.dataset_id, "PointCloud", payload, stats,
        field_set=args.field_set, organized=args.organized, seed=args.seed,
        params=params, payload_uri=args.payload_uri,
        payload_committed=args.committed_to_git,
    )
    if args.out:
        Path(args.out).parent.mkdir(parents=True, exist_ok=True)
        Path(args.out).write_bytes(payload)
    Path(args.manifest).parent.mkdir(parents=True, exist_ok=True)
    Path(args.manifest).write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
                                   encoding="utf-8")
    print(f"{args.dataset_id}: stored_points={stats['stored_points']} "
          f"bytes={len(payload)} sha256={manifest['payload']['content_hash']['value'][:16]}…")
    return 0


def cmd_image(args) -> int:
    if args.committed_to_git and not args.payload_uri.startswith("repo:"):
        raise SystemExit("--committed-to-git requires a repo: payload URI")
    payload, stats = generate_image2d(args.width, args.height, args.seed)
    params = {"width": args.width, "height": args.height}
    manifest = build_manifest(
        args.dataset_id, "Image2D", payload, stats,
        field_set=None, organized=None, seed=args.seed,
        params=params, payload_uri=args.payload_uri,
        payload_committed=args.committed_to_git,
    )
    if args.out:
        Path(args.out).parent.mkdir(parents=True, exist_ok=True)
        Path(args.out).write_bytes(payload)
    Path(args.manifest).parent.mkdir(parents=True, exist_ok=True)
    Path(args.manifest).write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
                                   encoding="utf-8")
    print(f"{args.dataset_id}: pixels={stats['total_pixels']} bytes={len(payload)} "
          f"sha256={manifest['payload']['content_hash']['value'][:16]}…")
    return 0


def cmd_replay2d(args) -> int:
    """Generate a deterministic multi-frame 2D Replay test fixture.

    The JSON index and raw frames are a registry-only fixture. They deliberately do not
    define the QiVision Recording Format, Replay protocol, DataRef or production IDs.
    """
    if args.frame_count < 2:
        raise SystemExit("replay2d requires --frame-count >= 2; one Image2D is not a Replay")
    if args.interval_ns <= 0:
        raise SystemExit("replay2d requires --interval-ns > 0")
    if args.committed_to_git and not args.index_uri.startswith("repo:"):
        raise SystemExit("--committed-to-git requires a repo: Replay index URI")

    frames_dir = Path(args.frames_dir)
    frames_dir.mkdir(parents=True, exist_ok=True)
    frame_shape = {
        "width": args.width,
        "height": args.height,
        "pixel_format": "Mono8",
        "stride_bytes": args.width,
        "component_type": "uint8",
    }
    members = []
    for index in range(args.frame_count):
        frame_seed = args.seed + index
        payload, stats = generate_image2d(args.width, args.height, frame_seed)
        filename = f"{args.dataset_id}-frame-{index:03d}.raw"
        (frames_dir / filename).write_bytes(payload)
        members.append({
            "frame_index": index,
            "frame_id": f"{args.dataset_id}:frame:{index:03d}",
            "relative_time_ns": index * args.interval_ns,
            "trigger_id": f"synthetic-trigger-{index:03d}",
            "seed": frame_seed,
            "payload_uri": f"{args.frames_uri_prefix.rstrip('/')}/{filename}",
            "byte_size": len(payload),
            "sha256": hashlib.sha256(payload).hexdigest(),
            "shape": stats,
        })

    expected = {
        "frame_count": args.frame_count,
        "first_relative_time_ns": 0,
        "last_relative_time_ns": (args.frame_count - 1) * args.interval_ns,
        "interval_ns": args.interval_ns,
        "strictly_monotonic": True,
        "unique_frame_ids": True,
        "frame_format": frame_shape,
    }
    index_document = {
        "schema_version": "qivision.synthetic-replay-index/1",
        "dataset_id": args.dataset_id,
        "format_status": "TEST FIXTURE ONLY — NOT QiVision Recording Format",
        "replay_origin_candidate": {
            "origin_kind": "synthetic_sequence",
            "source_recording_id": f"synthetic:{args.dataset_id}:0.1.0",
            "source_run_id": f"synthetic:{args.dataset_id}:run:000",
            "source_clock_domain": "synthetic_monotonic",
            "timestamp_semantics": "relative fixture time; not device or UTC time",
        },
        "comparison_profile": {
            "profile_id": "qivision.replay-structure/1",
            "status": "CANDIDATE",
            "mode": "structural_exact",
            "strict_fields": [
                "frame_index", "frame_id", "relative_time_ns", "trigger_id",
                "payload_uri", "byte_size", "sha256", "shape",
            ],
            "numeric_tolerance": "not_applicable_to_mono8_fixture",
        },
        "expected_structural_summary": expected,
        "frames": members,
    }
    index_bytes = (json.dumps(index_document, ensure_ascii=False, indent=2,
                              sort_keys=True) + "\n").encode("utf-8")
    Path(args.index).parent.mkdir(parents=True, exist_ok=True)
    Path(args.index).write_bytes(index_bytes)

    manifest = build_manifest(
        args.dataset_id, "Image2D", index_bytes,
        {"frame_count": args.frame_count, "frame_shape": frame_shape},
        field_set=None, organized=None, seed=args.seed,
        params={"width": args.width, "height": args.height,
                "frame_count": args.frame_count, "interval_ns": args.interval_ns},
        payload_uri=args.index_uri, payload_committed=args.committed_to_git,
    )
    manifest["dataset_kind"] = "replay_2d"
    manifest["payload"].update({
        "encoding": "interim-test-replay-index-v0",
        "encoding_note": (
            "UTF-8 JSON index over ordered Mono8 fixture frames. TEST FIXTURE ONLY; "
            "NOT the QiVision Recording Format, protocol or platform data encoding."
        ),
        "component_type": "json-utf8",
    })
    manifest["sequence"] = {
        "index_schema_version": index_document["schema_version"],
        "frame_count": args.frame_count,
        "comparison_profile_id": index_document["comparison_profile"]["profile_id"],
        "replay_origin_status": "CANDIDATE",
    }
    manifest["invalid_value_policy"] = "not applicable: all Mono8 fixture pixels are valid"
    Path(args.manifest).parent.mkdir(parents=True, exist_ok=True)
    Path(args.manifest).write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
                                   encoding="utf-8")
    print(f"{args.dataset_id}: frames={args.frame_count} interval_ns={args.interval_ns} "
          f"index_sha256={manifest['payload']['content_hash']['value'][:16]}…")
    return 0


def cmd_plan(args) -> int:
    """Compute the byte budget of a large dataset WITHOUT generating it."""
    names = field_names(args.field_set)
    total = args.width * args.height
    stored = total if args.organized else int(total * (1.0 - args.invalid_ratio))
    payload_bytes = stored * len(names) * COMPONENT_BYTES
    print(json.dumps({
        "field_set": args.field_set,
        "components_per_point": len(names),
        "grid": {"width": args.width, "height": args.height},
        "total_grid_cells": total,
        "organized": args.organized,
        "invalid_ratio": args.invalid_ratio,
        "stored_points_estimate": stored,
        "payload_bytes_estimate": payload_bytes,
        "payload_mib_estimate": round(payload_bytes / (1024 * 1024), 1),
    }, ensure_ascii=False, indent=2))
    return 0


def cmd_plan_manifest(args) -> int:
    """Emit a manifest for a large dataset WITHOUT generating the payload.

    content_hash stays null with status `not_computed`. WI-P004-002 §7 marks large-data
    generation OPTIONAL on the first pass; a planned manifest must never be mistaken for
    a produced dataset, so the generation status is explicit and the reproduce command is
    recorded verbatim.
    """
    names = field_names(args.field_set)
    total = args.width * args.height
    stored = total if args.organized else int(round(total * (1.0 - args.invalid_ratio)))
    payload_bytes = stored * len(names) * COMPONENT_BYTES

    manifest = build_manifest(
        args.dataset_id, "PointCloud", b"", {
            "declared_grid": {"width": args.width, "height": args.height},
            "total_grid_cells": total,
            "valid_points": "not_computed",
            "invalid_points": "not_computed",
            "stored_points": stored,
            "stored_points_is_estimate": True,
        },
        field_set=args.field_set, organized=args.organized, seed=args.seed,
        params={"width": args.width, "height": args.height, "field_set": args.field_set,
                "organized": args.organized, "invalid_ratio": args.invalid_ratio},
        payload_uri=args.payload_uri, payload_committed=False,
    )
    manifest["payload"]["byte_size"] = payload_bytes
    manifest["payload"]["byte_size_is_estimate"] = True
    manifest["payload"]["content_hash"] = {
        "algorithm": "sha256", "value": None, "status": "not_computed",
        "note": "Payload not generated on this pass (WI-P004-002 §7: large-data generation OPTIONAL).",
    }
    manifest["generation_status"] = "planned"
    manifest["generation_note"] = (
        "PLANNED, NOT GENERATED. No payload exists at payload.uri yet. This manifest "
        "records the intended parameters and byte budget only."
    )
    manifest["reproduce_command"] = (
        "python tools/testdata-generation/generate_testdata.py pointcloud "
        f"--dataset-id {args.dataset_id} --width {args.width} --height {args.height} "
        f"--field-set {args.field_set} --seed {args.seed}"
        + (" --organized" if args.organized else "")
        + f" --invalid-ratio {args.invalid_ratio}"
        f" --out <payload-path> --payload-uri {args.payload_uri} --manifest <manifest-path>"
    )

    Path(args.manifest).parent.mkdir(parents=True, exist_ok=True)
    Path(args.manifest).write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
                                   encoding="utf-8")
    print(f"{args.dataset_id}: PLANNED stored~{stored} "
          f"bytes~{payload_bytes} ({payload_bytes / (1024 * 1024):.1f} MiB) hash=not_computed")
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="generate_testdata")
    sub = ap.add_subparsers(dest="cmd", required=True)

    pc = sub.add_parser("pointcloud")
    pc.add_argument("--dataset-id", required=True)
    pc.add_argument("--width", type=int, required=True)
    pc.add_argument("--height", type=int, required=True)
    pc.add_argument("--field-set", required=True, choices=sorted(FIELD_SETS))
    pc.add_argument("--seed", type=int, required=True)
    pc.add_argument("--organized", action="store_true")
    pc.add_argument("--invalid-ratio", type=float, default=0.0)
    pc.add_argument("--out", default=None, help="payload path; omit to emit manifest only")
    pc.add_argument("--payload-uri", required=True)
    pc.add_argument("--committed-to-git", action="store_true",
                    help="declare that the repo: payload is intentionally committed")
    pc.add_argument("--manifest", required=True)
    pc.set_defaults(func=cmd_pointcloud)

    im = sub.add_parser("image")
    im.add_argument("--dataset-id", required=True)
    im.add_argument("--width", type=int, required=True)
    im.add_argument("--height", type=int, required=True)
    im.add_argument("--seed", type=int, required=True)
    im.add_argument("--out", default=None)
    im.add_argument("--payload-uri", required=True)
    im.add_argument("--committed-to-git", action="store_true",
                    help="declare that the repo: payload is intentionally committed")
    im.add_argument("--manifest", required=True)
    im.set_defaults(func=cmd_image)

    replay = sub.add_parser("replay2d", help="deterministic multi-frame Mono8 Replay fixture")
    replay.add_argument("--dataset-id", required=True)
    replay.add_argument("--width", type=int, required=True)
    replay.add_argument("--height", type=int, required=True)
    replay.add_argument("--frame-count", type=int, required=True)
    replay.add_argument("--interval-ns", type=int, required=True)
    replay.add_argument("--seed", type=int, required=True)
    replay.add_argument("--frames-dir", required=True)
    replay.add_argument("--frames-uri-prefix", required=True)
    replay.add_argument("--index", required=True)
    replay.add_argument("--index-uri", required=True)
    replay.add_argument("--committed-to-git", action="store_true",
                        help="declare that the repo: Replay index and frames are committed")
    replay.add_argument("--manifest", required=True)
    replay.set_defaults(func=cmd_replay2d)

    pl = sub.add_parser("plan", help="byte budget only; generates nothing")
    pl.add_argument("--width", type=int, required=True)
    pl.add_argument("--height", type=int, required=True)
    pl.add_argument("--field-set", required=True, choices=sorted(FIELD_SETS))
    pl.add_argument("--organized", action="store_true")
    pl.add_argument("--invalid-ratio", type=float, default=0.0)
    pl.set_defaults(func=cmd_plan)

    pm = sub.add_parser("plan-manifest", help="manifest with budget only; payload NOT generated")
    pm.add_argument("--dataset-id", required=True)
    pm.add_argument("--width", type=int, required=True)
    pm.add_argument("--height", type=int, required=True)
    pm.add_argument("--field-set", required=True, choices=sorted(FIELD_SETS))
    pm.add_argument("--seed", type=int, required=True)
    pm.add_argument("--organized", action="store_true")
    pm.add_argument("--invalid-ratio", type=float, default=0.0)
    pm.add_argument("--payload-uri", required=True)
    pm.add_argument("--manifest", required=True)
    pm.set_defaults(func=cmd_plan_manifest)

    args = ap.parse_args(argv)
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
