# Work Items

Every active task must use one Work Item, one Builder, an independent Reviewer, and an isolated branch/worktree.

## Claude first batch

These four tasks have disjoint write sets and may be prepared concurrently:

1. [`WI-D8A-001`](./WI-D8A-001_Independent_Review.md) — read-only D8-A review and unsigned Decision Record draft.
2. [`WI-P003-001`](./WI-P003-001_Review_Eval_Baseline.md) — Review Eval seed corpus and report format.
3. [`WI-P004-001`](./WI-P004-001_Environment_Inventory.md) — Windows/Linux/target-hardware environment inventory.
4. [`WI-P004-002`](./WI-P004-002_Test_Data_Registry.md) — licensed Replay and explicitly synthetic 2D/3D test-data registry.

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

## Algorithm integration preparation

1. [`WI-ALGABI-001`](./WI-ALGABI-001_C_ABI_Inventory.md) — read-only inventory of the existing QiVision public C ABI, with deterministic source hashes and Algorithm Adapter risk evidence.

This task observes the existing algorithm ABI only. It does not define a platform contract, implement the Runtime Algorithm Adapter, or authorize A-2xx production work.
