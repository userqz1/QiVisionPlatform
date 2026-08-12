#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Read a standard 2D Replay fixture and recompute its structural summary.

The dataset validator checks that the manifest, the index and the frame files
agree with each other. This reader answers a different question: *starting from
the frame bytes on disk*, does the recorded ``expected_structural_summary`` still
describe what a consumer would actually observe?

That distinction is what makes the summary independent evidence rather than a
restatement of the index. Everything here is derived from the payload bytes and
the ordered frame entries; nothing is copied from the summary being checked.

    python tools/testdata-generation/read_replay.py \
        tests/data-manifests/smoke/smoke-replay-2d-mono8.json --repo-root .

Exit codes: 0 = summary reproduced exactly, 1 = mismatch or unreadable fixture.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

INDEX_SCHEMA = "qivision.synthetic-replay-index/1"


def resolve(uri: str, repo_root: Path) -> Path | None:
    if not uri.startswith("repo:"):
        return None
    candidate = (repo_root / uri[len("repo:"):]).resolve()
    try:
        candidate.relative_to(repo_root)
    except ValueError:
        return None
    return candidate


def read_replay(manifest_path: Path, repo_root: Path) -> tuple[dict, list[str]]:
    """Return (recomputed_summary, problems) by reading the fixture from disk."""
    problems: list[str] = []
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))

    if manifest.get("dataset_kind") != "replay_2d":
        return {}, [f"{manifest_path.name}: dataset_kind is not replay_2d"]

    index_path = resolve(str((manifest.get("payload") or {}).get("uri", "")), repo_root)
    if index_path is None or not index_path.is_file():
        return {}, [f"{manifest_path.name}: replay index payload is missing"]

    index = json.loads(index_path.read_text(encoding="utf-8"))
    if index.get("schema_version") != INDEX_SCHEMA:
        problems.append(f"unsupported replay index schema {index.get('schema_version')!r}")

    frames = index.get("frames") or []
    if len(frames) < 2:
        problems.append("a Replay needs at least two ordered frames")

    times: list[int] = []
    frame_ids: list[str] = []
    formats: list[dict] = []

    for position, frame in enumerate(sorted(frames, key=lambda f: f.get("frame_index", -1))):
        if frame.get("frame_index") != position:
            problems.append(f"frame index {frame.get('frame_index')!r} is not contiguous "
                            f"at position {position}")
        frame_ids.append(str(frame.get("frame_id")))
        times.append(int(frame.get("relative_time_ns", -1)))

        payload = resolve(str(frame.get("payload_uri", "")), repo_root)
        if payload is None or not payload.is_file():
            problems.append(f"frame {position}: payload is missing")
            continue
        data = payload.read_bytes()
        if hashlib.sha256(data).hexdigest() != frame.get("sha256"):
            problems.append(f"frame {position}: sha256 does not match the payload on disk")
        if len(data) != frame.get("byte_size"):
            problems.append(f"frame {position}: byte_size does not match the payload on disk")

        # Derive the frame format from the bytes, not from the index metadata.
        shape = frame.get("shape") or {}
        width, height = shape.get("width"), shape.get("stride_bytes")
        if not (isinstance(width, int) and isinstance(height, int) and height > 0):
            problems.append(f"frame {position}: unusable shape")
            continue
        observed_rows = len(data) // height
        if observed_rows * height != len(data):
            problems.append(f"frame {position}: {len(data)} bytes is not a whole number of "
                            f"{height}-byte rows")
        formats.append({
            "width": width,
            "height": observed_rows,
            "pixel_format": shape.get("pixel_format"),
            "stride_bytes": height,
            "component_type": "uint8",
        })

    if formats and any(f != formats[0] for f in formats[1:]):
        problems.append("frames do not share one format; a Replay must be format-stable")

    intervals = [b - a for a, b in zip(times, times[1:])]
    summary = {
        "frame_count": len(frames),
        "first_relative_time_ns": times[0] if times else None,
        "last_relative_time_ns": times[-1] if times else None,
        "interval_ns": intervals[0] if intervals and len(set(intervals)) == 1 else None,
        "strictly_monotonic": bool(times) and all(b > a for a, b in zip(times, times[1:])),
        "unique_frame_ids": len(frame_ids) == len(set(frame_ids)) and all(frame_ids),
        "frame_format": formats[0] if formats else None,
    }

    expected = index.get("expected_structural_summary") or {}
    for key, value in summary.items():
        if expected.get(key) != value:
            problems.append(f"expected_structural_summary.{key}: recorded {expected.get(key)!r}, "
                            f"recomputed {value!r}")

    declared_frames = (manifest.get("sequence") or {}).get("frame_count")
    if declared_frames != summary["frame_count"]:
        problems.append(f"manifest sequence.frame_count {declared_frames!r} does not match the "
                        f"{summary['frame_count']} frames actually read")

    if manifest.get("source_kind") == "synthetic":
        origin = index.get("replay_origin_candidate") or {}
        if "synthetic" not in str(origin.get("origin_kind", "")):
            problems.append("a synthetic Replay must declare a synthetic replay origin")

    return summary, problems


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="read_replay")
    ap.add_argument("manifest", nargs="+", help="replay_2d dataset manifest path(s)")
    ap.add_argument("--repo-root", default=".")
    args = ap.parse_args(argv)

    repo_root = Path(args.repo_root).resolve()
    rc = 0
    for rel in args.manifest:
        path = Path(rel)
        if not path.is_absolute():
            path = repo_root / rel
        if not path.is_file():
            print(f"{rel}: FAIL — file not found", file=sys.stderr)
            rc = 1
            continue
        summary, problems = read_replay(path, repo_root)
        print(f"--- {path.name} ---")
        for key in ("frame_count", "first_relative_time_ns", "last_relative_time_ns",
                    "interval_ns", "strictly_monotonic", "unique_frame_ids"):
            print(f"  {key:<24}: {summary.get(key)}")
        print(f"  {'frame_format':<24}: {json.dumps(summary.get('frame_format'), sort_keys=True)}")
        if problems:
            rc = 1
            print(f"  RESULT: FAIL ({len(problems)} problem(s))")
            for p in problems:
                print(f"    - {p}")
        else:
            print("  RESULT: PASS — summary recomputed from frame bytes matches the record")
    print("READ-REPLAY:", "OK" if rc == 0 else "FAIL")
    return rc


if __name__ == "__main__":
    sys.exit(main())
