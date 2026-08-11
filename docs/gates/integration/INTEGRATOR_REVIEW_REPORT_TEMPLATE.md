# QiVision Integrator Review Report Template

## 1. Identity

| Field | Value |
|---|---|
| Work Item | `<ID>` |
| Builder branch / commit | `<branch>` / `<sha>` |
| Base ref / merge-base | `<ref>` / `<sha>` |
| Reviewer | `<independent identity>` |
| Review UTC | `<UTC>` |
| Contract snapshot/hash | `<paths + hashes>` |
| Automated report | `<path + hash>` |

## 2. Mechanical gate

| Check | Result | Evidence |
|---|---|---|
| Write set | PASS / BLOCK | `<report section>` |
| Protected paths | PASS / BLOCK | `<report section>` |
| Markdown | PASS / BLOCK | `<report section>` |
| P-002 isolation | PASS / BLOCK / N/A | `<report section>` |
| Required commands | PASS / BLOCK / NOT_VERIFIED | `<raw logs>` |
| Clean commit | PASS / BLOCK | `<git evidence>` |

## 3. Acceptance-to-evidence matrix

| Work Item acceptance item | Evidence | Result | Notes |
|---|---|---|---|
| `<section/item>` | `<command/artifact/hash>` | PASS / BLOCK / NOT_VERIFIED | `<why>` |

## 4. Findings

### F-001 — `<short title>`

- Severity: `P0 / P1 / P2 / P3`
- Status: `OPEN / CLOSED / ACCEPTED-BY-HUMAN`
- Exact location: `<file + clause/line>`
- Governing authority: `<contract/architecture/work item>`
- Observable consequence: `<failure, ambiguity, compatibility or safety effect>`
- Required correction: `<smallest testable correction>`
- Repair round for this root cause: `1 / 2`
- Evidence to close: `<command/artifact>`

## 5. Unverified and assumptions

| Item | Why not verified | Is it required now? | Closing input/owner |
|---|---|---|---|
| `<item>` | `<objective reason>` | Yes / No | `<input, not invented person>` |

## 6. Decision

- Reviewer result: `PASS / BLOCK`
- Merge recommendation: `MERGE / DO NOT MERGE`
- Human approval produced: **No**
- Remaining risks: `<list>`

Reviewer PASS means the Work Item may enter Integrator merge consideration. It never changes a contract or product decision to APPROVED.

