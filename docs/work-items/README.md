# Work Items

Every active task must use one Work Item, one Builder, an independent Reviewer, and an isolated branch/worktree.

## Claude first batch

These four tasks have disjoint write sets and may be prepared concurrently:

1. [`WI-D8A-001`](./WI-D8A-001_Independent_Review.md) — read-only D8-A review and unsigned Decision Record draft.
2. [`WI-P003-001`](./WI-P003-001_Review_Eval_Baseline.md) — Review Eval seed corpus and report format.
3. [`WI-P004-001`](./WI-P004-001_Environment_Inventory.md) — Windows/Linux/target-hardware environment inventory.
4. [`WI-P004-002`](./WI-P004-002_Test_Data_Registry.md) — licensed Replay and explicitly synthetic 2D/3D test-data registry.

None of these tasks may modify root build files, contract source documents, or mark a human decision as approved.
