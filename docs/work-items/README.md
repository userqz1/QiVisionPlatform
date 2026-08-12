# Work Items

Every active task must use one Work Item, one Builder, an independent Reviewer, and an isolated branch/worktree.

## Claude first batch

These four tasks have disjoint write sets and may be prepared concurrently:

1. [`WI-D8A-001`](./WI-D8A-001_Independent_Review.md) — read-only D8-A review and unsigned Decision Record draft.
2. [`WI-D8B-SPIKE-001`](./WI-D8B-SPIKE-001_Viewer_Host_Comparison.md) — isolated same-core HwndHost/D3DImage feasibility and evidence harness; never a product dependency or final D8-B decision by itself.
   - [`WI-D8B-SPIKE-002`](./WI-D8B-SPIKE-002_Native_Render_Thread.md) — native render-thread and separate-host measurement increment; preserves WI-D8B-SPIKE-001 evidence rather than rewriting it.
3. [`WI-P003-001`](./WI-P003-001_Review_Eval_Baseline.md) — Review Eval seed corpus and report format.
4. [`WI-P004-001`](./WI-P004-001_Environment_Inventory.md) — Windows/Linux/target-hardware environment inventory.
5. [`WI-P004-002`](./WI-P004-002_Test_Data_Registry.md) — licensed Replay and explicitly synthetic 2D/3D test-data registry.

None of these tasks may modify root build files, contract source documents, or mark a human decision as approved.

## Terra independent contract-analysis batch

These two L3 tasks use separate worktrees and may run concurrently with the Claude preparation batch:

1. [`WI-DCS-001`](./WI-DCS-001_Independent_Decision_Analysis.md) — independent decision argument pack for `DC-S = {DC-1..8, DC-11, DC-12}`.
2. [`WI-CONTRACT-XCHECK-001`](./WI-CONTRACT-XCHECK-001_Minimal_Candidates.md) — cross-document consistency review of the three minimal contract candidates.

Both tasks are read-only with respect to contract and architecture source documents. Their outputs are review inputs, not approvals or source corrections.

## Integrator and architecture work

1. [`WI-P002-INT-001`](./WI-P002-INT-001_Integrator_Governance.md) — repeatable mechanical review harness and first-batch integration gate.
2. [`WI-HW-ARCH-001`](./WI-HW-ARCH-001_Hardware_Integration_Candidate.md) — hardware integration architecture and Device/Industrial I/O Profile candidate.

Both remain in Review until an independent Reviewer evaluates their evidence. Candidate architecture and profile text do not authorize A-2xx implementation.

## Runtime module design work

1. [`WI-RBASE-MOD-001`](./WI-RBASE-MOD-001_RBase_Module_Candidate.md) — proposed R-BASE stable-leaf boundary; prevents common/utils growth and does not authorize product implementation.
2. [`WI-RBASE-REV-001`](./WI-RBASE-REV-001_RBase_Review_Remediation.md) — candidate remediation for the initial-capability authorization and first-Admission index gaps found by `RV-RBASE-001`; limited review only, not product implementation or `EVIDENCE-002` closure.

The R-BASE item remains Active until its candidate and Evidence Manifest pass independent review. It does not authorize A-2xx product implementation.
