# AGENTS.md — QiVision Platform code repository

## Repository state

This repository is in **P-002 Bootstrap**. Product implementation has not started. Until the Gate A entry conditions in `docs/architecture/QiVision_Gate_A_实施准备与任务依赖_v0.1.md` are satisfied, only contract work, repository bootstrap, Review Eval, test-data preparation, and isolated spikes are allowed.

## Authority order

1. `docs/architecture/QiVision通用视觉平台_总体架构设计_v0.4.md` — product and architecture trunk.
2. Approved snapshots of the five long-term contracts under `contracts/` and their Decision Records.
3. `docs/architecture/QiVision_模块边界与依赖规则_v0.1.md` and module `MODULE.md` files.
4. Gate, Work Item, ADR, and Review Report for the active task.
5. Implementation details.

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

## Architecture invariants

- Studio is Windows C#/.NET/WPF; Runtime is C++ and supports Windows/Linux.
- Studio and Runtime are always separate processes and communicate through Platform Protocol.
- WPF, vendor SDKs, and QiVision algorithm internals do not enter Runtime Core or long-term contracts.
- Studio does not load algorithm DLLs, device SDKs, or Runtime plugins.
- Algorithm C ABI, Platform Protocol, Platform SDK, Plugin SDK, and Algorithm SDK remain distinct interfaces/products.
- Production, Preview, Recording Staging, and isolated Plugin/Export resources remain bounded and separated.
- No global catch-all DataManager and no file-as-runtime-bus design.

More detailed instructions may appear in a module-local `AGENTS.md`; the narrowest applicable file wins unless it conflicts with an approved higher authority.
