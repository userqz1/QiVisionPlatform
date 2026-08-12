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

## Observed runs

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
- The current prototype calls point upload and render submission from WPF `CompositionTarget.Rendering`. The 5M/30 Hz run reached only about 7.8 uploads/s; this execution model is not acceptable as the candidate production threading model.
- GPU frame time, present latency, UI input latency, resize behavior under load, device loss, airspace interaction and target-industrial-PC performance remain unverified.
- Synthetic points are not real sensor traffic and do not exercise `Viewer3D.Transport`.

## Next measurement increment

1. Move update/render ownership behind a native render thread or bounded command queue so the WPF UI thread only presents and sends controls.
2. Add GPU timestamp queries and frame-latency percentiles rather than last-call CPU timings.
3. Run both panes visibly on the selected target industrial PC and capture popup, tooltip and drag-preview behavior.
4. Repeat 3M/5M at 1/5/10/30 Hz with the same timed script, then inject viewer stop, transport disconnect, resize and device-loss cases.

Until those steps are complete, D8-B remains open and this document is functional Spike evidence only.
