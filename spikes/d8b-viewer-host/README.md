# D8-B Viewer Host Comparison Spike

This is an isolated feasibility harness. It is not part of `viewer-native/`, `studio-dotnet/`, the root solution, or the product dependency graph.

It compares two WPF hosting paths using the same native D3D11 point renderer and the same explicitly synthetic point generator:

- native child HWND hosted by `HwndHost`;
- composited D3D11 BGRA render target shared with Direct3D9Ex and exposed to WPF through `D3DImage`.

The harness reports CPU-side upload submission and render submission time. These numbers are not GPU timestamps and must not be used as final D8-B performance evidence. The first baseline used synchronous WPF UI-thread submission; the second increment moves rendering and dynamic upload to one native thread per active path and uses bounded latest-value profile commands. WPF only sends control pulses and, for `D3DImage`, attempts a non-blocking surface presentation.

## Build

Run from a normal PowerShell prompt; the script locates Visual Studio through `vswhere`.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\spikes\d8b-viewer-host\build.ps1 -Configuration Release
```

The script configures this directory as a standalone CMake project, builds the native DLL, builds the WPF harness, and copies the DLL beside the managed executable. It never changes the root CMake or solution.

## Run

```powershell
.\out\d8b-viewer-spike\managed\QiVision.D8B.ViewerSpike.exe
```

The point counts and update rates are synthetic profiles. Record target hardware, GPU, driver, display topology and build type before treating any run as evidence.

An automated functional smoke can be run without an interactive window:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\spikes\d8b-viewer-host\build.ps1 -Configuration Release -RunSmoke -SmokePointCount 5000000 -SmokeDynamicHz 30 -SmokePath hwnd
```

`-SmokePath` accepts `hwnd`, `d3dimage` or `both`. Performance profiles must run one path at a time; `both` is for functional and visual comparison because simultaneous five-million-point generators compete for the same machine resources.

The off-screen smoke is suitable for lifecycle and data-path checks only. WPF may throttle an off-screen composition target, so its visible presentation count is not a display-performance verdict. See [SMOKE_RESULTS.md](SMOKE_RESULTS.md) for the current bounded findings and remaining tests.
