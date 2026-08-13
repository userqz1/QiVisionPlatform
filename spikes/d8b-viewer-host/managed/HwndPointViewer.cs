using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace QiVision.D8B.ViewerSpike;

public sealed class HwndPointViewer : HwndHost
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private nint renderer;
    private ulong pointCount = 1_000_000;
    private int dynamicHz;

    internal event EventHandler<string>? StatsUpdated;

    internal NativeMethods.NativeStats GetStatsSnapshot()
    {
        NativeMethods.ThrowIfFailed(NativeMethods.GetStats(renderer, out NativeMethods.NativeStats stats), "HwndHost get smoke stats");
        return stats;
    }

    internal void SetProfile(ViewerProfile profile)
    {
        pointCount = profile.PointCount;
        dynamicHz = profile.DynamicHz;
        if (renderer != nint.Zero)
        {
            NativeMethods.ThrowIfFailed(NativeMethods.SetPointCount(renderer, pointCount), "HwndHost set point count");
            NativeMethods.ThrowIfFailed(NativeMethods.SetDynamicRate(renderer, (uint)profile.DynamicHz), "HwndHost set dynamic rate");
        }
    }

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        uint width = PixelWidth(ActualWidth);
        uint height = PixelWidth(ActualHeight);
        renderer = NativeMethods.RequireHandle(
            NativeMethods.CreateHwnd(hwndParent.Handle, width, height, pointCount),
            "create HwndHost renderer");
        NativeMethods.ThrowIfFailed(NativeMethods.SetDynamicRate(renderer, (uint)dynamicHz), "HwndHost initialize dynamic rate");
        nint child = NativeMethods.RequireHandle(NativeMethods.GetChildHwnd(renderer), "get child HWND");
        CompositionTarget.Rendering += OnRendering;
        return new HandleRef(this, child);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        CompositionTarget.Rendering -= OnRendering;
        if (renderer != nint.Zero)
        {
            NativeMethods.Destroy(renderer);
            renderer = nint.Zero;
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (renderer != nint.Zero)
        {
            NativeMethods.ThrowIfFailed(
                NativeMethods.Resize(renderer, PixelWidth(sizeInfo.NewSize.Width), PixelWidth(sizeInfo.NewSize.Height)),
                "resize HwndHost renderer");
        }
    }

    private void OnRendering(object? sender, EventArgs args)
    {
        if (renderer == nint.Zero)
        {
            return;
        }

        double elapsed = clock.Elapsed.TotalSeconds;
        NativeMethods.ThrowIfFailed(NativeMethods.Render(renderer, elapsed), "HwndHost render");
        if ((ulong)(elapsed * 60) % 15 == 0)
        {
            PublishStats();
        }
    }

    private void PublishStats()
    {
        NativeMethods.ThrowIfFailed(NativeMethods.GetStats(renderer, out NativeMethods.NativeStats stats), "HwndHost get stats");
        StatsUpdated?.Invoke(this,
            $"points={stats.PointCount:N0} frames={stats.RenderedFrames:N0} render-submit={stats.LastRenderSubmitMs:F2} ms " +
            $"upload-submit={stats.LastUploadSubmitMs:F2} ms uploaded={stats.UploadedBytes / (1024.0 * 1024.0):F1} MiB native-thread");
    }

    private static uint PixelWidth(double value) => (uint)Math.Clamp((int)Math.Ceiling(value), 1, 8192);
}
