# WI-D8B-SPIKE-002 · Native render-thread increment

| Field | Value |
|---|---|
| Work Item | `WI-D8B-SPIKE-002` |
| Risk | L3 · Native concurrency / WPF-D3DImage interop |
| Builder | Codex root |
| Reviewer | New independent semantic and evidence review required |
| Base | `codex/d8b-viewer-spike-001@353103a` |
| Status | Review · isolated Spike |
| Product authorization | None |

## 1. Goal

Replace the rejected WPF UI-thread upload/render baseline with a native render thread and bounded latest-value commands, then measure each host path separately so two concurrent five-million-point renderers do not contaminate the comparison.

## 2. Non-goals

- Do not choose D8-B or approve either host path.
- Do not define the product Viewer ABI, Transport, queue budget or GPU backend.
- Do not treat off-screen development-machine results as target-PC evidence.
- Do not optimize away an observed D3DImage stall before its source is measured.

## 3. Inputs

- WI-D8B-SPIKE-001 and commit `353103a` provide the functional two-path baseline.
- The first 5M/30 Hz run reached about 7.8 UI-thread uploads/s and demonstrated that the execution model must change.
- D8-B still requires visible airspace and target-machine evidence.

## 4. Write scope

```yaml
write_set:
  - spikes/d8b-viewer-host/**
  - docs/work-items/WI-D8B-SPIKE-001_Viewer_Host_Comparison.md
  - docs/work-items/WI-D8B-SPIKE-002_Native_Render_Thread.md
  - docs/work-items/README.md
  - artifacts/evidence/WI-D8B-SPIKE-002/**
read_only:
  - docs/architecture/**
protected:
  - AGENTS.md
  - docs/architecture/**
  - contracts/**
  - viewer-native/**
  - studio-dotnet/**
  - runtime-cpp/**
  - CMakeLists.txt
  - CMakePresets.json
  - QiVisionPlatform.sln
```

## 5. Constraints

- One native Core implementation remains shared by both host targets.
- Dynamic point frames are pre-generated before the timed interval; measured upload must not include synthetic generation.
- Profile commands are latest-value bounded state, not an unbounded queue.
- WPF must not wait for the native render mutex during normal D3DImage presentation; a busy surface skips that presentation pulse.
- Stats reads must not wait for the render/upload critical section.
- Performance modes activate only one host path; `both` is visual/functional only.

## 6. Acceptance

1. Native and managed Release builds pass with warnings treated as errors.
2. 1M static `both` mode creates and exits both paths.
3. Separate 3M/5 Hz and 5M/10/30 Hz reports are exported for each host path.
4. The WPF UI thread no longer generates points, uploads vertex buffers or submits native rendering.
5. D3DImage skips a native-busy presentation instead of waiting for the render mutex.
6. Results state that HwndHost airspace and D3DImage stalls remain open.

## 7. Required commands

```text
Standalone Release build: REQUIRED
Hidden both-path functional smoke: REQUIRED
Separate host performance-profile smoke: REQUIRED
Structure/boundary validation: REQUIRED
Independent semantic and evidence review: REQUIRED before merge
```

## 8. Evidence

The new Evidence Manifest must bind the Increment 2 commit and must not overwrite or reinterpret the WI-D8B-SPIKE-001 Manifest. Raw JSON includes requested host path, achieved native render/upload rates and D3DImage present/skip counts.

## 9. Stop conditions

- Async work requires a public product ABI or root build change.
- The UI path blocks on the native render mutex.
- The two host paths no longer share the same native Renderer.
- A measured stall is hidden by relabeling or discarded samples.

## 10. Done

- [x] Native render thread and bounded commands implemented.
- [x] Separate host modes implemented.
- [x] Functional and dynamic development-machine smoke completed.
- [x] Limitations and observed stalls recorded.
- [ ] Increment 2 Evidence Manifest bound to commit.
- [ ] Independent Reviewer PASS.
