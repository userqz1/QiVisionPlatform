# Work Items

- [WI-GOV-PS51-001 · Bootstrap path normalization fix](WI-GOV-PS51-001_Bootstrap_Path_Normalization_Fix.md)

Every active task must use one Work Item, one Builder, an independent Reviewer, and an isolated branch/worktree.

## Claude first batch

These preparation tasks use explicit write sets and may run concurrently only when those write sets remain disjoint:

1. [`WI-D8A-001`](./WI-D8A-001_Independent_Review.md) — read-only D8-A review and unsigned Decision Record draft.
2. [`WI-D8A-SCOPE-001`](./WI-D8A-SCOPE-001_Transport_Scope_Consistency.md) — repairs the omitted independent Transport responsibility in the D8-A approval scope; it does not select a transport implementation or approve D8-A.
3. [`WI-D8A-APPROVAL-001`](./WI-D8A-APPROVAL-001_Publish_Decision_Record.md) — publishes the Human Architecture Owner approval for D8-A.1 through D8-A.7 and updates status indexes only.
4. [`WI-D8B-SPIKE-001`](./WI-D8B-SPIKE-001_Viewer_Host_Comparison.md) — isolated same-core HwndHost/D3DImage feasibility and evidence harness; never a product dependency or final D8-B decision by itself.
   - [`WI-D8B-SPIKE-002`](./WI-D8B-SPIKE-002_Native_Render_Thread.md) — native render-thread and separate-host measurement increment; preserves WI-D8B-SPIKE-001 evidence rather than rewriting it.
5. [`WI-P003-001`](./WI-P003-001_Review_Eval_Baseline.md) — Review Eval seed corpus and report format.
6. [`WI-P004-001`](./WI-P004-001_Environment_Inventory.md) — Windows/Linux/target-hardware environment inventory.
7. [`WI-P004-002`](./WI-P004-002_Test_Data_Registry.md) — licensed Replay and explicitly synthetic 2D/3D test-data registry.

None of these tasks may modify root build files, contract source documents, or mark a human decision as approved.

## Terra independent contract-analysis batch

These two L3 tasks use separate worktrees and may run concurrently with the Claude preparation batch:

1. [`WI-DCS-001`](./WI-DCS-001_Independent_Decision_Analysis.md) — independent decision argument pack for `DC-S = {DC-1..8, DC-11, DC-12}`.
2. [`WI-CONTRACT-XCHECK-001`](./WI-CONTRACT-XCHECK-001_Minimal_Candidates.md) — cross-document consistency review of the three minimal contract candidates.

Both tasks are read-only with respect to contract and architecture source documents. Their outputs are review inputs, not approvals or source corrections.

## Contract source remediation

1. [`WI-DCS-PREAPPROVAL-001`](./WI-DCS-PREAPPROVAL-001_Semantic_Clarifications.md) — the single-writer DC-S pre-approval edit that narrows DC-1, defines camera/projection origins, completes organized-point invalidity, and records the DC-12 to DC-14 dependency. It keeps every DC item unapproved.
2. [`WI-DCS-APPROVAL-001`](./WI-DCS-APPROVAL-001_Publish_Decision_Record.md) — publishes the Human Architecture Owner approval for DC-1～8 and DC-11～12 while leaving DC-T and the complete Data Contract Gate open.
3. [`WI-DCT-PREAPPROVAL-001`](./WI-DCT-PREAPPROVAL-001_Time_Lineage_Comparison.md) — closes clock-mapping, event-time, stream-instance, and ComparisonProfile ambiguities while leaving all four DC-T items unapproved.
4. [`WI-DCT-APPROVAL-001`](./WI-DCT-APPROVAL-001_Publish_v1_Snapshot.md) — publishes DC-T approval and the composed Data Contract v1.0 semantic snapshot without satisfying the remaining Gate A conditions.
5. [`WI-DML-PREAPPROVAL-001`](./WI-DML-PREAPPROVAL-001_Lifecycle_Pools_Publication.md) — closed DM-L Seal/Publish/abandonment, cross-process reuse, shared-pool capacity, and non-blocking publication ambiguities; candidate approved by `DR-DM-L-001`.
6. [`WI-DML-APPROVAL-001`](./WI-DML-APPROVAL-001_Publish_Decision_Record.md) — publishes Human Approval for DM-1～DM-5, DM-14 and DM-16 while leaving DM-E/DM-S and Gate A open.
7. [`WI-GATEA-CLOSURE-001`](./WI-GATEA-CLOSURE-001_Remaining_Contracts_and_Entry_Evidence.md) — publishes Human Approval for DM-E/DM-S and the A-102～A-104 Gate A minimum scopes through five separate Decision Records; other Gate A entries remain open.

## Integrator and architecture work

1. [`WI-P002-INT-001`](./WI-P002-INT-001_Integrator_Governance.md) — repeatable mechanical review harness and first-batch integration gate.
2. [`WI-EVIDENCE-MANIFEST-V2-001`](./WI-EVIDENCE-MANIFEST-V2-001.md) — separates the audited subject commit from its strictly path-confined, tracked evidence-envelope HEAD without changing Evidence Manifest v1.
3. [`WI-HW-ARCH-001`](./WI-HW-ARCH-001_Hardware_Integration_Candidate.md) — hardware integration architecture and Device/Industrial I/O Profile candidate.
4. [`WI-RDEV-MOD-001`](./WI-RDEV-MOD-001_RDevice_Module_Candidate.md) — R-DEVICE existence and MODULE sections 1–4 approved by [`DR-RDEV-001`](../../decisions/DR-RDEV-001.md); no ABI or implementation approval.
5. [`WI-GOV-FAST-REVIEW-001`](./WI-GOV-FAST-REVIEW-001.md) — F0～F3 risk-tiered review inheritance and a conservative local classifier; it never produces PASS or Human Approval.

Both remain in Review until an independent Reviewer evaluates their evidence. Candidate architecture and profile text do not authorize A-2xx implementation.

## Algorithm integration preparation

1. [`WI-ALGABI-001`](./WI-ALGABI-001_C_ABI_Inventory.md) — read-only inventory of the existing QiVision public C ABI, with deterministic source hashes and Algorithm Adapter risk evidence.

This task observes the existing algorithm ABI only. It does not define a platform contract, implement the Runtime Algorithm Adapter, or authorize A-2xx production work.

## Runtime module design work

1. [`WI-RBASE-MOD-001`](./WI-RBASE-MOD-001_RBase_Module_Candidate.md) — proposed R-BASE stable-leaf boundary; prevents common/utils growth and does not authorize product implementation.
2. [`WI-RBASE-REV-001`](./WI-RBASE-REV-001_RBase_Review_Remediation.md) — candidate remediation for the initial-capability authorization and first-Admission index gaps found by `RV-RBASE-001`; limited review only, not product implementation or `EVIDENCE-002` closure.
3. [`WI-RWORKFLOW-MOD-001`](./WI-RWORKFLOW-MOD-001_RWorkflow_Module_Candidate.md) — proposed Inspection Workflow Engine boundary; keeps plugins, devices, protocol, preview and persistence behind injected ports and does not authorize A-203 implementation.

Module-candidate review establishes design readiness only. Implementation-period Conformance, Windows/Linux and performance evidence are collected by the corresponding A-2xx work item; they do not trigger repeated full-document reviews of an accepted candidate. No module candidate authorizes A-2xx product implementation by itself.

## Documentation work

1. [`WI-DOC-VIS-001`](./WI-DOC-VIS-001_Architecture_Visualization.md) — Mermaid navigation diagrams for the trunk, module-boundary and data-management documents.
2. [`WI-STUDIO-UI-ARCH-001`](./WI-STUDIO-UI-ARCH-001_Studio_UI_Node_Editor_Architecture.md) — Studio UI component ownership, graphical workflow/node editor, property editor, Undo/Redo, Viewer integration and replaceable canvas boundary.
3. [`WI-PEP-MOTHER-PRODUCT-V1-001`](./WI-PEP-MOTHER-PRODUCT-V1-001.md) and [`WI-PEP-DOC-CLOSURE-001`](./WI-PEP-DOC-CLOSURE-001.md) — completed PEP mother-product architecture and semantic closure, approved by [`DR-PEP-001`](../../decisions/DR-PEP-001.md).
4. [`WI-PEP-AUTHORITY-MIGRATION-001`](./WI-PEP-AUTHORITY-MIGRATION-001.md) — one-time authority/index migration after PEP approval; it does not change Platform Core contracts.
5. [`WI-DOC-UML2-MIGRATION-001`](./WI-DOC-UML2-MIGRATION-001.md) — repository-wide migration of 60 active Mermaid diagram blocks to semantically typed UML 2.0/PlantUML; historical Mermaid delivery records remain unchanged.
6. [`WI-PEP-UML2-4PLUS1-VIEWS-001`](./WI-PEP-UML2-4PLUS1-VIEWS-001.md) — PEP use-case-driven UML 2.0 4+1 navigation views and use-case-to-API/module/evidence traceability; it adds no product semantics or implementation scope.

Diagrams only restate clauses and tables that already exist. This item changes no architecture semantics, approval state, decision id or product boundary, and authorizes no implementation.

`WI-STUDIO-UI-ARCH-001` produces a contract-adjacent architecture candidate, not Studio code and not a D9 vendor decision. Its Builder may only consume unapproved Workflow/Project/Data semantics as explicitly labelled candidates; it must not create a sixth long-term contract or allow UI components to own Runtime execution semantics.

## PEP implementation

1. [`WI-PEP0-001`](./WI-PEP0-001_Public_Contract_Foundation.md) — the single-writer Product Definition/DTO/Port/Error/identity/state/conformance foundation approved by [`DR-PEP-001`](../../decisions/DR-PEP-001.md). **PEP-0 is complete** (merged, Conformance 39/39).
2. [`WI-PEP1-FCATALOG-001`](./WI-PEP1-FCATALOG-001.md), [`WI-PEP1-FVALIDATOR-001`](./WI-PEP1-FVALIDATOR-001.md), [`WI-PEP1-FRESOLVER-001`](./WI-PEP1-FRESOLVER-001.md) and [`WI-PEP1-INTEGRATION-001`](./WI-PEP1-INTEGRATION-001.md) — **PEP-1 is complete** under [`DR-PEP-002`](../../decisions/DR-PEP-002.md): all three modules and the cross-module integration passed independent review and merged at `2a7f611` (Release 0 warning / 0 error; 66/66 conformance PASS; frozen Plan digest reproduced through the real file Catalog).
3. [`WI-PEP2-START-CLOSURE-001`](./WI-PEP2-START-CLOSURE-001.md) — **PEP-2 is complete**: CM-3, F-MATERIALIZER, F-PROVENANCE, crash-safe file stores, owner-lease recovery and [`WI-PEP2-INTEGRATION-001`](./WI-PEP2-INTEGRATION-001.md) are merged; PEP2-E independently passed and the full suite is 99/99 PASS.
4. [`WI-PEP3-START-CLOSURE-001`](./WI-PEP3-START-CLOSURE-001.md) — **PEP-3 is complete**: PEP3-A～E independently passed and merged into local `main@ee813cb`; later phases are governed by their own Decision Records.
5. [`WI-PEP3-CONTRACT-001`](./WI-PEP3-CONTRACT-001.md) — PEP3-A public DTO/Port, in-memory adapter, Candidate sealed-content read, Release writer fencing, and four machine-contract families; independent Reviewer PASS, merged into local main at `a1f04f9`.
6. [`WI-PEP3-INFRASTRUCTURE-001`](./WI-PEP3-INFRASTRUCTURE-001.md) — PEP3-B file Staging, PublishOperation, Idempotency, Event, and Release stores; independent Reviewer PASS, merged into local main with 112/112 tests.
7. [`WI-PEP3-CONFORMANCE-001`](./WI-PEP3-CONFORMANCE-001.md) — PEP3-C2 deterministic four-layer check scheduling, blocking evaluation, and canonical v1 report; independent Reviewer PASS, merged into local main after 115/115 aggregate regression.
8. [`WI-PEP3-APPLICATION-001`](./WI-PEP3-APPLICATION-001.md) — PEP3-E single `IForgeApplication`, DR-PEP-008 Catalog Snapshot implementation and final file-backed derivation/publish integration; independent Reviewer PASS and merged at `ee813cb`.
9. [`WI-PEP4-START-CLOSURE-001`](./WI-PEP4-START-CLOSURE-001.md) and [`WI-PEP4-INTEGRATION-001`](./WI-PEP4-INTEGRATION-001.md) — **PEP-4 implementation is complete locally**: formal Host, F-CLI, Workbench and shared-model integration build cleanly and the 19 PEP programs pass 225/225; the documented Reviewer-role consolidation does not unlock PEP-5.
10. [`WI-PEP5-START-CLOSURE-001`](./WI-PEP5-START-CLOSURE-001.md) and [`WI-PEP5-IMPLEMENTATION-001`](./WI-PEP5-IMPLEMENTATION-001.md) — **PEP-5 and the PEP first stage are complete on local `main@91becb9e`** under [DR-PEP-010](../../decisions/DR-PEP-010.md): the verified export API, zero-PEP-dependency executable fixture, and CLI/Workbench offline-distribution E2E passed `228/228`; the Codex role waiver is limited to PEP-5, is recorded as Builder self-verification rather than independent Reviewer PASS, and no remote push occurred.
11. [`WI-PEP6-START-CLOSURE-001`](./WI-PEP6-START-CLOSURE-001.md) — **PEP-6 IMPLEMENTED / PILOT READY** under [DR-PEP-011](../../decisions/DR-PEP-011.md) and the exact [DR-PEP-012](../../decisions/DR-PEP-012.md) role waiver: operational queries, storage/health hardening, zero-PEP Product Lifecycle Kit, immutable install, activation/rollback and [dual-frontend offline pilot integration](./WI-PEP6-D-PILOT-INTEGRATION-001.md) are complete. Evidence is Builder self-verification, never independent Reviewer PASS; 22 programs pass 253/253 and no remote push occurred. Sudden-power-loss durability remains NOT_VERIFIED, and the first real product remains separately gated.
12. [`WI-CAMERA-VIEWER-MVP-START-CLOSURE-001`](./WI-CAMERA-VIEWER-MVP-START-CLOSURE-001.md) — **APPROVED / CV-A1a AUTHORIZED** by [DR-CV-001](../../decisions/DR-CV-001.md): selects Camera Viewer as the first formal derived-product direction; separates signed Product Launch facts, Engineering Kit, development run configuration, resolved run plan, durable session, local supervision, Platform Protocol and Device Profile. Only CV-A1a machine contracts are unlocked; CV-A1b～E remain locked.
13. [`WI-PEP-PRODUCT-COMPLETENESS-001`](./WI-PEP-PRODUCT-COMPLETENESS-001.md) — PEP product-level closure: real user-journey matrix, corrected quick start, root registration of Product Run Conformance, and one-command internal-pilot acceptance/package generation; it changes no public contract and does not unlock Camera Viewer product code.
14. [`WI-PEP-PILOT-PACKAGE-CLOSURE-001`](./WI-PEP-PILOT-PACKAGE-CLOSURE-001.md) — closes exact clean-tree provenance and transferable pilot packaging: separate Authoring/Lifecycle ZIPs, per-file hashes, explicit lifecycle roots, and package-only install/upgrade/rollback/offline-launch acceptance; production trust remains separately blocked.
15. [`WI-PEP7-PRODUCTION-CANDIDATE-START-CLOSURE-001`](./WI-PEP7-PRODUCTION-CANDIDATE-START-CLOSURE-001.md) — **APPROVED BY DR-PEP-013**: verifier-owned trust, versioned signature/root/update/provenance contracts, controlled real-build profiles, self-contained Windows delivery and clean-machine acceptance. [DR-PEP-014](../../decisions/DR-PEP-014.md) separately grants the PEP-7 Builder/Integrator/self-verification waiver without changing scope or calling it independent Reviewer PASS.
16. [`WI-PEP7-A-TRUST-BUILD-CONTRACT-001`](./WI-PEP7-A-TRUST-BUILD-CONTRACT-001.md) — **IMPLEMENTED / MERGED LOCALLY**: five closed machine contracts and Golden, trust-neutral `ISigner`, target-local `ITrustPolicyVerifier`, legacy Mock identity compatibility, and the exact B2 Build Port migration plan. Human-approved Builder self-verification is `272/272` and unlocked B1/B2/C0.
17. [`WI-PEP7-B1-TRUST-VERIFIER-001`](./WI-PEP7-B1-TRUST-VERIFIER-001.md) — **IMPLEMENTED / MERGED LOCALLY**: target-local threshold trust, acceptance signature envelope, root rotation/revocation/expiry/rollback checks, and offline Lifecycle enforcement. Human-approved Builder self-verification is `276/276`.
18. [`WI-PEP7-B2-CONTROLLED-BUILD-001`](./WI-PEP7-B2-CONTROLLED-BUILD-001.md) — **IMPLEMENTED / BUILDER SELF-VERIFIED**: immutable Build Input/Profile, request v2, fixed real-child Adapter, zero-business Reference Product and build provenance; 24 programs pass `284/284`; not an independent Reviewer PASS.
19. [`WI-PEP7-C0-INSTALLER-SELECTION-001`](./WI-PEP7-C0-INSTALLER-SELECTION-001.md) — **IMPLEMENTED / BUILDER SELF-VERIFIED**: equal-content MSIX/MSI comparison and non-elevated dual-product MSI install/repair/upgrade/rollback/uninstall evidence select MSI/WiX 5 for C1; MSIX lifecycle, Authenticode, ICE and clean-VM claims remain explicitly unverified.
20. [`WI-PEP7-C1-WINDOWS-DELIVERY-001`](./WI-PEP7-C1-WINDOWS-DELIVERY-001.md) — **IMPLEMENTED / MERGED LOCALLY**: controlled offline runtime-pack provenance, four self-contained win-x64 applications, separate Authoring/Lifecycle MSI, acceptance Authenticode, stable component identities, scoped ICE and full per-user install/repair/upgrade/rollback/uninstall evidence; commercial trust and clean-VM acceptance remain unverified.
21. [`WI-PEP7-D-PRODUCTION-CANDIDATE-001`](./WI-PEP7-D-PRODUCTION-CANDIDATE-001.md) — **HISTORICAL SELF-VERIFICATION / LATER EXTERNAL BLOCK**: `c7ff017e…` produced 25-program `287/287` Builder evidence, but the later external Pro review found eight P1 integration/evidence gaps. It is superseded as a current readiness claim by item 22.
22. [`WI-PEP7-PRO-REVIEW-CLOSURE-001`](./WI-PEP7-PRO-REVIEW-CLOSURE-001.md) — **IMPLEMENTED / COMMIT-SPECIFIC FORMAL ACCEPTANCE**: closes the external Pro review's eight P1 findings with package-only formal Host/Trust, accepted build binding, preauthorized toolchain closure, transactional MSI rollback, version consistency, Product Ready launch, a closed evidence archive, and zero certificate/private-key delta. Builder self-verification only; not independent Reviewer PASS.
23. [`WI-PEP8-START-CLOSURE-001`](./WI-PEP8-START-CLOSURE-001.md) — **APPROVED BY DR-PEP-015 / PEP8-S+A AUTHORIZED**: records the next major goal as component-driven product assembly; separates PEP Product Components from child-product Runtime Nodes, defines schema-driven controls and Product UI Composition, gates third-party UI/Schema candidates behind isolated Spikes, and keeps Camera Viewer locked until the zero-business Reference Product proves the mother-product path.
24. [`WI-PEP8-A-CONTRACT-001`](./WI-PEP8-A-CONTRACT-001.md) — **INDEPENDENT LIMITED REVIEW PASS / MERGED LOCALLY**: Product Component、Parameter Schema、Composition、Product UI、Editor Hint、Product Definition v0.2、迁移与身份投影已在 `main@2496ee4` 收口；三个 P1 与一个 P2 全部 CLOSED，v0.1/Golden 保持冻结。
25. [`WI-PEP8-BC-START-CLOSURE-001`](./WI-PEP8-BC-START-CLOSURE-001.md) — **DRAFT / NOT APPROVED**: proposes a single-writer BC-0 Application contract bridge, deterministic Component Catalog/Validator/Resolver, and an API-only Workbench Product Composer with zero new third-party packages; PEP8-B～G remain locked pending DR-PEP-016 approval.
