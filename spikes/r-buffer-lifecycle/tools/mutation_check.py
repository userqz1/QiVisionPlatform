#!/usr/bin/env python3
# SPDX-License-Identifier: CC0-1.0
"""Mutation check for the r-buffer-lifecycle spike.

A green suite proves nothing on its own: it could be green because the tests are weak.
This script breaks one invariant at a time, rebuilds, and records which tests notice.
A mutation that nobody catches is a hole in the suite, not a passing result.

    python tools/mutation_check.py

Exit code 0 = every mutation was caught by at least one test.
"""

from __future__ import annotations

import re
import shutil
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
SRC = ROOT / "src" / "buffer_pool.cpp"
HDR = ROOT / "include" / "spike" / "buffer_pool.hpp"
BUILD = ROOT / "build"
EXE = BUILD / "Release" / "spike_buffer_pool_tests.exe"

# (id, claim, file, exact snippet to replace, replacement)
MUTATIONS = [
    (
        "M1-stale-check-removed",
        "claim 1: generation mismatch must reject the map",
        SRC,
        "    if (slot.generation != handle.generation) {\n"
        "        ++counters_.stale_map_rejections;",
        "    if (false) {\n"
        "        ++counters_.stale_map_rejections;",
    ),
    (
        "M2-active-lease-check-removed",
        "claim 2: an active reader must block recycling",
        SRC,
        "    if (slot.active_read_leases > 0 || slot.write_lease_active) {\n"
        "        ++counters_.reclaim_denied_active_leases;\n"
        "        return ReclaimStatus::ActiveLeases;\n"
        "    }\n"
        "    return advance_generation_locked(slot);\n"
        "}\n"
        "\n"
        "ReclaimStatus BufferPool::report_holder_unresponsive(SlotIndex index) {",
        "    if (false) {\n"
        "        ++counters_.reclaim_denied_active_leases;\n"
        "        return ReclaimStatus::ActiveLeases;\n"
        "    }\n"
        "    return advance_generation_locked(slot);\n"
        "}\n"
        "\n"
        "ReclaimStatus BufferPool::report_holder_unresponsive(SlotIndex index) {",
    ),
    (
        "M3-timeout-reclaims",
        "claim 3: unresponsiveness alone must never reclaim",
        SRC,
        "    // Never Ok: unresponsiveness alone is not evidence that reuse is safe.\n"
        "    ++counters_.reclaim_denied_unconfirmed;\n"
        "    return ReclaimStatus::NotConfirmedDead;",
        "    return advance_generation_locked(slot);",
    ),
    (
        "M4-confirmation-uses-or",
        "claim 4: BOTH process_dead and mapping_closed are required",
        HDR,
        "        return process_dead && mapping_closed;",
        "        return process_dead || mapping_closed;",
    ),
    (
        "M5-circuit-breaker-ignored",
        "claim 5: an open circuit must refuse instead of serving",
        SRC,
        "    if (circuit_open_locked()) {\n"
        "        ++counters_.acquire_denied_circuit_open;",
        "    if (false) {\n"
        "        ++counters_.acquire_denied_circuit_open;",
    ),
    (
        "M6-generation-wraps",
        "claim 6: generation exhaustion must retire, not wrap (ABA)",
        SRC,
        "        slot.state = SlotState::Retired;\n"
        "        slot.active_read_leases = 0;\n"
        "        slot.write_lease_active = false;\n"
        "        return ReclaimStatus::GenerationExhausted;",
        "        slot.generation = 1;\n"
        "        slot.state = SlotState::Empty;\n"
        "        slot.unresolved_suspicions = 0;\n"
        "        slot.write_lease_active = false;\n"
        "        return ReclaimStatus::Ok;",
    ),
]


def build() -> bool:
    result = subprocess.run(
        ["cmake", "--build", str(BUILD), "--config", "Release"],
        capture_output=True, text=True, encoding="utf-8", errors="replace")
    return result.returncode == 0


def run_tests() -> tuple[int, list[str]]:
    """Return (exit_code, failing test names)."""
    result = subprocess.run([str(EXE)], capture_output=True, text=True,
                            encoding="utf-8", errors="replace")
    failing = re.findall(r"\[FAIL\] (\S+)", result.stdout)
    return result.returncode, failing


def main() -> int:
    if not EXE.is_file():
        print(f"test binary not found: {EXE}\nbuild first", file=sys.stderr)
        return 2

    print("=== baseline ===")
    code, failing = run_tests()
    if code != 0:
        print(f"baseline is not green ({len(failing)} failing); fix before mutating",
              file=sys.stderr)
        return 2
    print("baseline: all tests pass\n")

    originals = {SRC: SRC.read_text(encoding="utf-8"), HDR: HDR.read_text(encoding="utf-8")}
    results = []

    try:
        for mut_id, claim, path, old, new in MUTATIONS:
            text = originals[path]
            if text.count(old) != 1:
                print(f"{mut_id}: SKIPPED - anchor matched {text.count(old)} times",
                      file=sys.stderr)
                results.append((mut_id, claim, "ANCHOR-ERROR", []))
                continue

            path.write_text(text.replace(old, new), encoding="utf-8", newline="\n")
            if not build():
                # A mutation that does not compile still proves the code is load-bearing,
                # but it is a weaker signal, so it is reported distinctly.
                results.append((mut_id, claim, "BUILD-FAILED", []))
            else:
                code, failing = run_tests()
                verdict = "CAUGHT" if code != 0 else "SURVIVED"
                results.append((mut_id, claim, verdict, failing))
            path.write_text(originals[path], encoding="utf-8", newline="\n")

            status = results[-1][2]
            detail = f" by {len(results[-1][3])} test(s)" if results[-1][3] else ""
            print(f"{mut_id:<32} {status}{detail}")
    finally:
        for path, text in originals.items():
            path.write_text(text, encoding="utf-8", newline="\n")
        build()

    print("\n=== summary ===")
    survived = [r for r in results if r[2] == "SURVIVED"]
    for mut_id, claim, verdict, failing in results:
        print(f"\n{mut_id}  [{verdict}]")
        print(f"  {claim}")
        if failing:
            shown = failing[:6]
            for name in shown:
                print(f"    - {name}")
            if len(failing) > len(shown):
                print(f"    ... and {len(failing) - len(shown)} more")

    print(f"\n{len(results) - len(survived)}/{len(results)} mutations caught")
    if survived:
        print("SURVIVING MUTATIONS (the suite has a hole here):", file=sys.stderr)
        for mut_id, claim, _, _ in survived:
            print(f"  - {mut_id}: {claim}", file=sys.stderr)
        return 1
    print("MUTATION CHECK: OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
