# QiVision Evidence Manifest v0.1

Schema identifier: `qivision.evidence-manifest/1`

## Purpose

The manifest binds a Work Item's claimed results to one audited Builder commit and to hash-addressed local evidence. It prevents three mechanical failures:

- a PASS with no referenced evidence;
- logs produced for a different commit;
- evidence files changed after the report was written.

It does not prove that a test is semantically sufficient. The independent Reviewer still compares Work Item sections 6-8 with the commands, artifacts and observed behavior.

## Shape

```json
{
  "schema_version": "qivision.evidence-manifest/1",
  "work_item": "WI-EXAMPLE-001",
  "builder_commit": "full-git-sha",
  "artifacts": [
    {
      "id": "unit-log",
      "path": "artifacts/evidence/WI-EXAMPLE-001/unit.log",
      "sha256": "UPPERCASE_SHA256"
    }
  ],
  "required_checks": [
    {
      "id": "REQ-UNIT",
      "kind": "command",
      "command": "exact command line",
      "exit_code": 0,
      "status": "PASS",
      "evidence_ids": ["unit-log"]
    }
  ],
  "acceptance": [
    {
      "id": "AC-01",
      "status": "PASS",
      "evidence_ids": ["unit-log"]
    },
    {
      "id": "AC-02",
      "status": "NOT_VERIFIED",
      "reason": "Objective missing input"
    }
  ]
}
```

## Validation rules

1. `builder_commit` equals the audited worktree `HEAD`.
2. `work_item` equals the Work Item table ID when the table is present.
3. Artifact paths are repository-relative and cannot escape the repository root.
4. Every artifact exists and matches its SHA-256.
5. Artifact IDs are unique.
6. The number of `required_checks` is at least the number of lines marked `REQUIRED` in Work Item section 7.
7. The number of acceptance mappings is at least the number of numbered items in Work Item section 6.
8. Every PASS references one or more existing artifact IDs.
9. A command PASS includes the exact command and exit code `0`.
10. BLOCK and NOT_VERIFIED entries include a non-empty reason.

The manifest may include additional fields, but changing these rules or meanings requires a schema version change and review of the governance checker.

