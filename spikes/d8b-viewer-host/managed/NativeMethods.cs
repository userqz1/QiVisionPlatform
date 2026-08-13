using System.Runtime.InteropServices;

namespace QiVision.D8B.ViewerSpike;

internal static partial class NativeMethods
{
    private const string LibraryName = "qivision_d8b_native.dll";

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeStats
    {
        internal ulong PointCount;
        internal ulong RenderedFrames;
        internal ulong UploadedFrames;
        internal ulong UploadedBytes;
        internal ulong UiPresentedFrames;
        internal ulong UiPresentSkippedFrames;
        internal uint RequestedDynamicHz;
        internal uint Reserved;
        internal double LastRenderSubmitMs;
        internal double LastUploadSubmitMs;
    }

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_create_hwnd")]
    internal static partial nint CreateHwnd(nint parentHwnd, uint width, uint height, ulong pointCount);

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_create_d3dimage")]
    internal static partial nint CreateD3DImage(uint width, uint height, ulong pointCount);

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_get_child_hwnd")]
    internal static partial nint GetChildHwnd(nint handle);

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_get_d3d9_surface")]
    internal static partial nint GetD3D9Surface(nint handle);

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_resize")]
    internal static partial int Resize(nint handle, uint width, uint height);

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_set_point_count")]
    internal static partial int SetPointCount(nint handle, ulong pointCount);

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_set_dynamic_rate")]
    internal static partial int SetDynamicRate(nint handle, uint dynamicHz);

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_update_points")]
    internal static partial int UpdatePoints(nint handle, ulong frameIndex);

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_render")]
    internal static partial int Render(nint handle, double elapsedSeconds);

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_try_begin_ui_present")]
    internal static partial int TryBeginUiPresent(nint handle);

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_end_ui_present")]
    internal static partial int EndUiPresent(nint handle);

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_get_stats")]
    internal static partial int GetStats(nint handle, out NativeStats stats);

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_destroy")]
    internal static partial void Destroy(nint handle);

    [LibraryImport(LibraryName, EntryPoint = "qv_d8b_last_error")]
    private static partial nint LastErrorPointer();

    internal static void ThrowIfFailed(int result, string operation)
    {
        if (result == 0)
        {
            return;
        }

        string detail = Marshal.PtrToStringUTF8(LastErrorPointer()) ?? "unknown native error";
        throw new InvalidOperationException($"{operation} failed: {detail}");
    }

    internal static nint RequireHandle(nint handle, string operation)
    {
        if (handle != nint.Zero)
        {
            return handle;
        }

        string detail = Marshal.PtrToStringUTF8(LastErrorPointer()) ?? "unknown native error";
        throw new InvalidOperationException($"{operation} failed: {detail}");
    }
}
