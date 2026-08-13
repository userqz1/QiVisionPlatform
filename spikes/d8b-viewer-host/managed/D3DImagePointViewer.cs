using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace QiVision.D8B.ViewerSpike;

public sealed class D3DImagePointViewer : Image, IDisposable
{
    private readonly D3DImage image = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private nint renderer;
    private ulong pointCount = 1_000_000;
    private int dynamicHz;
    private int width = 1;
    private int height = 1;
    private bool active = true;
    private bool disposed;

    public D3DImagePointViewer()
    {
        Source = image;
        Stretch = Stretch.Fill;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        image.IsFrontBufferAvailableChanged += OnFrontBufferAvailabilityChanged;
    }

    internal event EventHandler<string>? StatsUpdated;

    internal void SetActive(bool value) => active = value;

    internal NativeMethods.NativeStats GetStatsSnapshot()
    {
        NativeMethods.ThrowIfFailed(NativeMethods.GetStats(renderer, out NativeMethods.NativeStats stats), "D3DImage get smoke stats");
        return stats;
    }

    internal void SetProfile(ViewerProfile profile)
    {
        pointCount = profile.PointCount;
        dynamicHz = profile.DynamicHz;
        if (renderer != nint.Zero)
        {
            NativeMethods.ThrowIfFailed(NativeMethods.SetPointCount(renderer, pointCount), "D3DImage set point count");
            NativeMethods.ThrowIfFailed(NativeMethods.SetDynamicRate(renderer, (uint)profile.DynamicHz), "D3DImage set dynamic rate");
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        int newWidth = PixelWidth(sizeInfo.NewSize.Width);
        int newHeight = PixelWidth(sizeInfo.NewSize.Height);
        if (renderer != nint.Zero && (newWidth != width || newHeight != height))
        {
            RecreateTarget(newWidth, newHeight);
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        if (renderer != nint.Zero || disposed || !active)
        {
            return;
        }

        width = PixelWidth(ActualWidth);
        height = PixelWidth(ActualHeight);
        renderer = NativeMethods.RequireHandle(NativeMethods.CreateD3DImage((uint)width, (uint)height, pointCount), "create D3DImage renderer");
        NativeMethods.ThrowIfFailed(NativeMethods.SetDynamicRate(renderer, (uint)dynamicHz), "D3DImage initialize dynamic rate");
        BindSurface();
        CompositionTarget.Rendering += OnRendering;
    }

    private void OnUnloaded(object sender, RoutedEventArgs args) => Dispose();

    private void OnFrontBufferAvailabilityChanged(object? sender, DependencyPropertyChangedEventArgs args)
    {
        if (image.IsFrontBufferAvailable && renderer != nint.Zero)
        {
            BindSurface();
        }
    }

    private void OnRendering(object? sender, EventArgs args)
    {
        if (renderer == nint.Zero || disposed || !image.IsFrontBufferAvailable)
        {
            return;
        }

        double elapsed = clock.Elapsed.TotalSeconds;
        NativeMethods.ThrowIfFailed(NativeMethods.Render(renderer, elapsed), "D3DImage render");
        int acquired = NativeMethods.TryBeginUiPresent(renderer);
        if (acquired < 0)
        {
            NativeMethods.ThrowIfFailed(acquired, "D3DImage acquire presentation surface");
        }
        if (acquired == 1)
        {
            try
            {
                image.Lock();
                try
                {
                    image.AddDirtyRect(new Int32Rect(0, 0, width, height));
                }
                finally
                {
                    image.Unlock();
                }
            }
            finally
            {
                NativeMethods.ThrowIfFailed(NativeMethods.EndUiPresent(renderer), "D3DImage release presentation surface");
            }
        }

        if ((ulong)(elapsed * 60) % 15 == 0)
        {
            PublishStats();
        }
    }

    private void RecreateTarget(int newWidth, int newHeight)
    {
        image.Lock();
        image.SetBackBuffer(D3DResourceType.IDirect3DSurface9, nint.Zero);
        image.Unlock();
        NativeMethods.ThrowIfFailed(NativeMethods.Resize(renderer, (uint)newWidth, (uint)newHeight), "resize D3DImage renderer");
        width = newWidth;
        height = newHeight;
        BindSurface();
    }

    private void BindSurface()
    {
        nint surface = NativeMethods.RequireHandle(NativeMethods.GetD3D9Surface(renderer), "get shared D3D9 surface");
        image.Lock();
        image.SetBackBuffer(D3DResourceType.IDirect3DSurface9, surface, true);
        image.Unlock();
    }

    private void PublishStats()
    {
        NativeMethods.ThrowIfFailed(NativeMethods.GetStats(renderer, out NativeMethods.NativeStats stats), "D3DImage get stats");
        StatsUpdated?.Invoke(this,
            $"points={stats.PointCount:N0} frames={stats.RenderedFrames:N0} render-submit={stats.LastRenderSubmitMs:F2} ms " +
            $"upload-submit={stats.LastUploadSubmitMs:F2} ms presented={stats.UiPresentedFrames:N0} skipped={stats.UiPresentSkippedFrames:N0}");
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        CompositionTarget.Rendering -= OnRendering;
        image.IsFrontBufferAvailableChanged -= OnFrontBufferAvailabilityChanged;
        if (renderer != nint.Zero)
        {
            if (image.IsFrontBufferAvailable)
            {
                image.Lock();
                image.SetBackBuffer(D3DResourceType.IDirect3DSurface9, nint.Zero);
                image.Unlock();
            }
            NativeMethods.Destroy(renderer);
            renderer = nint.Zero;
        }
        GC.SuppressFinalize(this);
    }

    private static int PixelWidth(double value) => Math.Clamp((int)Math.Ceiling(value), 1, 8192);
}
