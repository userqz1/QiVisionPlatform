# D8-B first functional smoke results

| Field | Value |
|---|---|
| Date (UTC) | 2026-08-12 |
| Build | Release, x64 |
| Native toolchain | Visual Studio 2022 Community / MSVC 19.44 / Windows SDK 10.0.26100.0 |
| Managed toolchain | .NET SDK 10.0.302, `net10.0-windows` development target |
| CMake | 4.3.3 |
| Data | Deterministic synthetic native point cloud, 16 bytes per point |
| Timing scope | CPU upload/render submission; no GPU timestamp queries |
| Window mode | Off-screen WPF functional smoke |

The selected .NET target is a local development choice for this isolated Spike. It does not decide D10 or the Studio product deployment target.

## Increment 1 · UI-thread baseline

| Points | Requested update | HwndHost render | HwndHost upload | D3DImage render | D3DImage upload | Result |
|---:|---:|---:|---:|---:|---:|---|
| 1,000,000 | static | 8.10 fps | 0 Hz | 8.10 fps | 0 Hz | functional PASS |
| 3,000,000 | 5 Hz | 7.92 fps | 3.74 Hz | 7.92 fps | 3.74 Hz | functional PASS; requested rate not met |
| 5,000,000 | static | 7.32 fps | 0 Hz | 7.32 fps | 0 Hz | functional PASS |
| 5,000,000 | 10 Hz | 8.04 fps | 7.61 Hz | 8.04 fps | 7.40 Hz | functional PASS; requested rate not met |
| 5,000,000 | 30 Hz | 8.01 fps | 7.79 Hz | 8.01 fps | 7.79 Hz | functional PASS; requested rate not met |

## What this proves

- Both host paths can create, update, render and destroy the same native D3D11 point renderer at up to five million synthetic points.
- The D3D11-to-D3D9Ex shared-surface interop required by `D3DImage` works on this development machine.
- No per-point managed object is required; point generation and GPU-buffer upload stay in native code.
- The automated report distinguishes requested rate from achieved rate and labels CPU submission timing honestly.

## What this does not prove

- The off-screen window is composition-throttled or otherwise not representative of a visible engineering workstation. Its roughly 8 fps result must not be used to accept or reject either host path.
- Increment 1 called point upload and render submission from WPF `CompositionTarget.Rendering`. The 5M/30 Hz run reached only about 7.8 uploads/s; that execution model was rejected and replaced in Increment 2.
- GPU frame time, present latency, UI input latency, resize behavior under load, device loss, airspace interaction and target-industrial-PC performance remain unverified.
- Synthetic points are not real sensor traffic and do not exercise `Viewer3D.Transport`.

## Decision after Increment 1

1. Move update/render ownership behind a native render thread or bounded command queue so the WPF UI thread only presents and sends controls. Implemented in Increment 2.
2. Add GPU timestamp queries and frame-latency percentiles rather than last-call CPU timings.
3. Run both panes visibly on the selected target industrial PC and capture popup, tooltip and drag-preview behavior.
4. Repeat 3M/5M at 1/5/10/30 Hz with the same timed script, then inject viewer stop, transport disconnect, resize and device-loss cases.

D8-B remained open after this baseline; Increment 2 below implements the first action without rewriting the original observations.

## Increment 2 · native render thread

The second increment uses one native render thread per active host path. Point-count and dynamic-rate commands are latest-value atomics, so a slow renderer cannot create an unbounded command queue. `D3DImage` presentation uses a non-blocking native lock: WPF skips a presentation pulse when the renderer owns the shared surface instead of waiting on the UI thread.

Two deterministic source frames are generated during initialization. Dynamic measurements alternate those pre-generated CPU frames, so the measured upload no longer includes synthetic point generation. This approximates an already-delivered Transport frame but does not test Transport itself.

| Path | Points | Requested update | Native render submissions | Achieved uploads | Last 80/48 MB upload | D3DImage WPF present/skip | Result |
|---|---:|---:|---:|---:|---:|---:|---|
| HwndHost | 3,000,000 | 5 Hz | 58.23/s | 4.57/s | 3.86 ms | n/a | functional PASS |
| D3DImage | 3,000,000 | 5 Hz | 52.26/s | 4.24/s | 5.09 ms | 37 / 1 | functional PASS |
| HwndHost | 5,000,000 | 10 Hz | 57.59/s | 8.29/s | 8.79 ms | n/a | functional PASS; requested rate not met |
| D3DImage | 5,000,000 | 10 Hz | 36.85/s | 5.52/s | 60.66 ms | 31 / 18 | functional PASS; requested rate not met |
| HwndHost | 5,000,000 | 30 Hz | 57.23/s | 19.22/s | 7.73 ms | n/a | functional PASS; requested rate not met |
| D3DImage | 5,000,000 | 30 Hz | 29.11–30.38/s | 9.77–10.20/s | 46.54–71.21 ms | 27–28 / 30–31 | functional PASS; requested rate not met |

The values are single short development-machine runs, except the repeated D3DImage 5M/30 Hz range, and are not percentiles. They are sufficient to reject the old UI-thread execution model and to retain both hosting paths for target-machine measurement. They are not sufficient to choose HwndHost: the D3DImage stalls still need GPU timestamps and synchronization analysis, while HwndHost still carries the unmeasured airspace product constraint.

## Updated next measurement increment

1. Add GPU timestamp queries, per-frame raw samples and P50/P95/P99 instead of last-call timings.
2. Record GPU, driver and display topology on the selected target industrial PC.
3. Run the paths separately for performance and together only for visual airspace interaction.
4. Capture popup, tooltip, drag-preview, resize and device-loss behavior in a visible session.
5. Determine whether the D3DImage 5M stalls originate in shared-surface synchronization, GPU back-pressure or vertex-buffer upload; do not compensate by blocking the WPF thread.
