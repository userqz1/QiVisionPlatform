# AGENTS.md — QiVision Platform code repository

## Repository state

Repository Bootstrap and the Gate A contract snapshots are complete. [DR-PEP-001](./decisions/DR-PEP-001.md) approves QiVision PEP as the internal mother product and unlocks only the single-writer PEP-0 scope. Product implementation may start per Work Item when its direct dependencies and applicable local gates are satisfied.

## Authority order

1. `docs/pep/QiVision_PEP_总体架构_v1.0.md` and `DR-PEP-001` — mother-product and product-engineering authority.
2. `docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md` — Platform Core architecture authority.
3. Approved snapshots of the five long-term Platform Core contracts under `contracts/` and their Decision Records.
4. PEP Application/Identity scope approved by `DR-PEP-001`, Platform Core module boundaries, and module `MODULE.md` files.
5. Gate, Work Item, ADR, Review Report, and implementation details for the active task.

Candidate documents and Reviewer PASS do not equal human approval. A-2xx code may consume only the explicit Gate A contract scope approved by a Human Contract Owner.

## Protected write set

Only the designated Integrator may modify:

- `/CMakeLists.txt`, `/CMakePresets.json` and `/cmake/**`;
- `/QiVisionPlatform.sln`, `/Directory.Build.props`, `/global.json`;
- `/ci/**` and shared build/version manifests;
- root repository governance files;
- shared generated-code configuration.

Only the designated Contract Editor may modify an active contract write set. Builders must not edit `contracts/**`, public IDL/Schema/headers, Decision Records, Golden baselines, signing configuration, or another module's files unless the Work Item explicitly grants that path.

## P-002 restrictions

- Empty targets must not declare module dependencies.
- Do not add `target_link_libraries`, `add_dependencies`, `.NET ProjectReference`, public IDL, generated code, or Runtime behavior during Bootstrap.
- The TargetFramework in `Directory.Build.props` is replaceable development configuration and is not D10 approval.
- Do not copy the existing QiVision algorithm implementation into this repository.
- Do not introduce a package manager, network dependency, commercial component, or license obligation without an authorized Work Item.

## Task execution

- One Work Item has one Builder and an independent Reviewer.
- Each Work Item declares `write_set`, `read_only`, and `protected` paths.
- Use a separate branch/worktree for each Builder; never share a writable working directory.
- Record exact commands and raw logs in the Evidence Pack. Never report an unrun test as passed.
- If the same root-cause Finding remains BLOCK after one repair and a second review, stop before a third automatic attempt and escalate to the Orchestrator.
- Root integration follows the dependency DAG only for tasks connected by a dependency path. Independent siblings with disjoint write sets may merge in completion order.

## Git management and publishing

- Use the locally installed `git` command for repository status, branches, worktrees, commits, merges, tags, fetches, and pushes.
- GitHub CLI (`gh`), browser automation, and GitHub plugins are not prerequisites for ordinary repository management or a direct push to an already configured remote.
- A push to any remote still requires explicit user authorization for the exact repository and scope. After a push, verify that the remote ref equals the approved local commit.
- Use pull-request or other GitHub-platform tooling only when the user explicitly requests that platform workflow.

## Review priority: architecture semantics first

- Human and AI review must focus first on observable correctness, architecture/module boundaries, approved contract semantics, memory/concurrency safety, data integrity, compatibility, cross-platform behavior, security, and measured performance where a budget exists.
- Only a demonstrated P0/P1 defect in those areas may block implementation or merge. A finding must cite an applicable requirement and an observable failure path; document neatness or reviewer preference is not sufficient.
- Markdown layout, wording polish, link presentation, file naming, heading order, Base64/encoding representation, hashes, evidence-envelope shape, and report formatting are mechanical safeguards, not architecture priorities. They should be automated or recorded as non-blocking maintenance.
- A mechanical issue may block only when it demonstrates actual loss/corruption, makes a required machine-consumed artifact unreadable or ambiguous, breaks the build/test path, violates security, or makes an approval/audit source unrecoverable. Otherwise it must not trigger repeated Builder/Reviewer cycles.
- Missing evidence makes only the unsupported claim `NOT_VERIFIED`; it does not automatically block unrelated implementation. Evidence depth must be proportional to the Work Item's actual risk.
- An isolated Spike ends when it answers its stated technical question and records unresolved production requirements. It is not polished into product code through repeated review.
- Review inheritance is allowed only from an exact, recoverable reviewed base. A finding-only repair or proven no-semantic-change edit may use limited diff review: inspect the exact diff, original failure path, direct consumers, sensitive regression, and protected-surface conservation. Do not re-review unchanged blobs.
- Automatically escalate to full contract/system review when a change touches public DTO/Port/API, Schema/IDL/ABI, identity/canonicalization, state machines, concurrency/lease/outbox, crash recovery, durable storage/atomic visibility, signing/licensing/security, release binding, cross-platform boundaries, Decision Records, or phase authorization.
- A merge whose tree is byte-identical to an already reviewed branch tip needs only merge-identity, parent, conflict, protected-surface, and regression verification. P2 or presentation-only concerns must not start another Builder/Reviewer cycle.

## Architecture invariants

- Studio is Windows C#/.NET/WPF; Runtime is C++ and supports Windows/Linux.
- Studio and Runtime are always separate processes and communicate through Platform Protocol.
- WPF, vendor SDKs, and QiVision algorithm internals do not enter Runtime Core or long-term contracts.
- Studio does not load algorithm DLLs, device SDKs, or Runtime plugins.
- Algorithm C ABI, Platform Protocol, Platform SDK, Plugin SDK, and Algorithm SDK remain distinct interfaces/products.
- Production, Preview, Recording Staging, and isolated Plugin/Export resources remain bounded and separated.
- No global catch-all DataManager and no file-as-runtime-bus design.

More detailed instructions may appear in a module-local `AGENTS.md`; the narrowest applicable file wins unless it conflicts with an approved higher authority.
