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
        "FaultReportStatus BufferPool::report_holder_unresponsive(BufferHandle handle,",
        "    if (false) {\n"
        "        ++counters_.reclaim_denied_active_leases;\n"
        "        return ReclaimStatus::ActiveLeases;\n"
        "    }\n"
        "    return advance_generation_locked(slot);\n"
        "}\n"
        "\n"
        "FaultReportStatus BufferPool::report_holder_unresponsive(BufferHandle handle,",
    ),
    (
        "M3-timeout-reclaims",
        "claim 3: unresponsiveness alone must never reclaim",
        SRC,
        "    // Never a reclamation: unresponsiveness alone is not evidence that reuse is safe.\n"
        "    ++counters_.reclaim_denied_unconfirmed;\n"
        "    return FaultReportStatus::Accepted;",
        "    (void)advance_generation_locked(slot);\n"
        "    return FaultReportStatus::Accepted;",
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
    # --- mutations added for the review findings -----------------------------------
    (
        "M7-suspect-still-grants-leases",
        "RV finding 1: isolation must stop NEW capability (the original defect)",
        SRC,
        "            ++counters_.suspect_map_rejections;\n"
        "            return {MapStatus::SlotSuspect, ReadLease{}};",
        "            ++counters_.suspect_map_rejections;\n"
        "            break;",
    ),
    (
        "M8-fault-report-ignores-generation",
        "RV finding 2: a late event must not accuse the current tenant",
        SRC,
        "    if (slot.generation != handle.generation) {\n"
        "        ++counters_.stale_fault_reports_ignored;\n"
        "        return FaultReportStatus::StaleGeneration;\n"
        "    }",
        "    if (false) {\n"
        "        ++counters_.stale_fault_reports_ignored;\n"
        "        return FaultReportStatus::StaleGeneration;\n"
        "    }",
    ),
    (
        "M9-fault-report-accepts-any-state",
        "RV finding 2: Empty and Retired have no holder to suspect",
        SRC,
        "    if (slot.state == SlotState::Empty || slot.state == SlotState::Retired) {\n"
        "        ++counters_.stale_fault_reports_ignored;\n"
        "        return FaultReportStatus::NotApplicableState;\n"
        "    }",
        "    if (false) {\n"
        "        ++counters_.stale_fault_reports_ignored;\n"
        "        return FaultReportStatus::NotApplicableState;\n"
        "    }",
    ),
    (
        "M10-publish-always-succeeds",
        "RV finding 3: publishing must fail when the slot changed mid-write",
        SRC,
        "    if (slot.state != SlotState::Filling) {\n"
        "        // Isolation or reclamation happened mid-write. The write lease is given up,\n"
        "        // but the frame is discarded rather than published.\n"
        "        slot.write_lease_active = false;\n"
        "        ++counters_.publish_rejections;\n"
        "        return {PublishStatus::SlotNotFilling, {}};\n"
        "    }",
        "    if (false) {\n"
        "        slot.write_lease_active = false;\n"
        "        ++counters_.publish_rejections;\n"
        "        return {PublishStatus::SlotNotFilling, {}};\n"
        "    }",
    ),
    (
        "M11-recycle-ignores-generation",
        "RV finding 2: a late recycle must not retire the current tenant",
        SRC,
        "    if (slot.generation != handle.generation) {\n"
        "        return ReclaimStatus::StaleGeneration;\n"
        "    }\n"
        "    if (slot.state != SlotState::Published) {",
        "    if (false) {\n"
        "        return ReclaimStatus::StaleGeneration;\n"
        "    }\n"
        "    if (slot.state != SlotState::Published) {",
    ),
    (
        "M12-confirmation-ignores-generation",
        "RV finding 2: confirming a departed tenant must not reclaim the current one",
        SRC,
        "    if (slot.generation != handle.generation) {\n"
        "        ++counters_.stale_fault_reports_ignored;\n"
        "        return ReclaimStatus::StaleGeneration;\n"
        "    }",
        "    if (false) {\n"
        "        ++counters_.stale_fault_reports_ignored;\n"
        "        return ReclaimStatus::StaleGeneration;\n"
        "    }",
    ),
    # --- mutations added for the round-3 authorization -----------------------------
    (
        "M13-abandon-does-not-advance-generation",
        "round-3 point 1: abandon must advance the generation before reuse",
        SRC,
        "        (void)advance_generation_locked(slot);\n"
        "    }\n"
        "    // Suspect/Quarantined: the write lease is released, but the slot stays isolated.",
        "        slot.state = SlotState::Empty;\n"
        "    }\n"
        "    // Suspect/Quarantined: the write lease is released, but the slot stays isolated.",
    ),
    (
        "M14-fault-report-ignores-writer-token",
        "round-3 point 2: a fault report must bind the writer token, not just the generation",
        SRC,
        "    if (slot.writer_token != writer_token) {\n"
        "        ++counters_.stale_writer_token_rejections;\n"
        "        return FaultReportStatus::StaleWriterToken;\n"
        "    }",
        "    if (false) {\n"
        "        ++counters_.stale_writer_token_rejections;\n"
        "        return FaultReportStatus::StaleWriterToken;\n"
        "    }",
    ),
    (
        "M15-confirmation-ignores-writer-token",
        "round-3 point 2: confirmation must bind the writer token as well",
        SRC,
        "    if (slot.writer_token != writer_token) {\n"
        "        ++counters_.stale_writer_token_rejections;\n"
        "        return ReclaimStatus::StaleWriterToken;\n"
        "    }",
        "    if (false) {\n"
        "        ++counters_.stale_writer_token_rejections;\n"
        "        return ReclaimStatus::StaleWriterToken;\n"
        "    }",
    ),
    (
        "M16-quarantine-counter-inflates",
        "round-3 point 5: quarantine_events counts the transition, not repeat reports",
        SRC,
        "    if (slot.state != SlotState::Quarantined) {\n"
        "        slot.state = SlotState::Suspect;\n"
        "        if (slot.unresolved_suspicions >= config_.suspicion_limit_before_quarantine) {\n"
        "            slot.state = SlotState::Quarantined;\n"
        "            ++counters_.quarantine_events;\n"
        "        }\n"
        "    }",
        "    if (slot.state != SlotState::Retired) {\n"
        "        slot.state = SlotState::Suspect;\n"
        "        if (slot.unresolved_suspicions >= config_.suspicion_limit_before_quarantine) {\n"
        "            slot.state = SlotState::Quarantined;\n"
        "            ++counters_.quarantine_events;\n"
        "        }\n"
        "    }",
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
    for mut_id, claim, verdict, failing in results:
        print(f"\n{mut_id}  [{verdict}]")
        print(f"  {claim}")
        if failing:
            shown = failing[:6]
            for name in shown:
                print(f"    - {name}")
            if len(failing) > len(shown):
                print(f"    ... and {len(failing) - len(shown)} more")

    survived = [r for r in results if r[2] == "SURVIVED"]
    # A stale anchor is not a pass. It silently applies no mutation, so counting it as
    # "caught" would inflate the score exactly when the code moved out from under the
    # mutation - the false assurance this tool exists to prevent.
    broken = [r for r in results if r[2] in ("ANCHOR-ERROR", "BUILD-FAILED")]
    caught = [r for r in results if r[2] == "CAUGHT"]

    print(f"\n{len(caught)}/{len(results)} mutations caught")
    if broken:
        print(f"{len(broken)} mutation(s) did not run", file=sys.stderr)
        for mut_id, claim, verdict, _ in broken:
            print(f"  - {mut_id} [{verdict}]: {claim}", file=sys.stderr)
    if survived:
        print("SURVIVING MUTATIONS (the suite has a hole here):", file=sys.stderr)
        for mut_id, claim, _, _ in survived:
            print(f"  - {mut_id}: {claim}", file=sys.stderr)
    if survived or broken:
        return 1
    print("MUTATION CHECK: OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
