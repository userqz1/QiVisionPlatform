using System.IO;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace QiVision.D8B.ViewerSpike;

public partial class App : Application
{
    private string? smokeReportPath;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool smoke = e.Args.Length >= 2 && string.Equals(e.Args[0], "--smoke", StringComparison.OrdinalIgnoreCase);
        smokeReportPath = smoke ? e.Args[1] : null;
        ulong smokePointCount = GetArgument(e.Args, "--points", 1_000_000UL);
        int smokeDynamicHz = GetArgument(e.Args, "--hz", 0);
        string smokePath = GetStringArgument(e.Args, "--path", "both").ToLowerInvariant();
        if (smokePath is not ("both" or "hwnd" or "d3dimage"))
        {
            throw new ArgumentException("--path must be both, hwnd or d3dimage");
        }
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        var window = new MainWindow();
        if (!smoke)
        {
            window.Show();
            return;
        }

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        window.ShowInTaskbar = false;
        window.WindowStyle = WindowStyle.None;
        window.Left = -20_000;
        window.Top = -20_000;
        window.Width = 1000;
        window.Height = 700;
        window.ConfigurePath(smokePath);
        window.ApplyProfile(new ViewerProfile(smokePointCount, smokeDynamicHz));
        var runClock = Stopwatch.StartNew();
        window.Show();

        var timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(4)
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                (NativeMethods.NativeStats? hwnd, NativeMethods.NativeStats? d3dImage) = window.GetSmokeSnapshot();
                double elapsedSeconds = runClock.Elapsed.TotalSeconds;
                bool passed = (hwnd?.RenderedFrames ?? 1) > 0 && (d3dImage?.RenderedFrames ?? 1) > 0;
                WriteSmokeReport(new
                {
                    status = passed ? "PASS" : "BLOCK",
                    synthetic = true,
                    timing_scope = "CPU submission only",
                    execution_model = "native render thread with bounded latest-value profile commands; WPF only pulses/presents",
                    requested_point_count = smokePointCount,
                    requested_dynamic_hz = smokeDynamicHz,
                    requested_path = smokePath,
                    measurement_elapsed_seconds = elapsedSeconds,
                    hwnd = hwnd.HasValue ? ToSerializable(hwnd.Value, elapsedSeconds) : null,
                    d3dimage = d3dImage.HasValue ? ToSerializable(d3dImage.Value, elapsedSeconds) : null
                });
                window.Close();
                Shutdown(passed ? 0 : 2);
            }
            catch (Exception error)
            {
                WriteSmokeReport(new { status = "BLOCK", error = error.ToString() });
                window.Close();
                Shutdown(3);
            }
        };
        timer.Start();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (smokeReportPath is null)
        {
            return;
        }

        WriteSmokeReport(new { status = "BLOCK", error = e.Exception.ToString() });
        e.Handled = true;
        Shutdown(4);
    }

    private void WriteSmokeReport(object report)
    {
        if (smokeReportPath is null)
        {
            return;
        }
        string? directory = Path.GetDirectoryName(smokeReportPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
        File.WriteAllText(smokeReportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static object ToSerializable(NativeMethods.NativeStats stats, double elapsedSeconds) => new
    {
        point_count = stats.PointCount,
        rendered_frames = stats.RenderedFrames,
        uploaded_frames = stats.UploadedFrames,
        uploaded_bytes = stats.UploadedBytes,
        ui_presented_frames = stats.UiPresentedFrames,
        ui_present_skipped_frames = stats.UiPresentSkippedFrames,
        requested_dynamic_hz_native = stats.RequestedDynamicHz,
        achieved_render_fps = stats.RenderedFrames / elapsedSeconds,
        achieved_dynamic_upload_hz = Math.Max(0UL, stats.UploadedFrames - 1) / elapsedSeconds,
        last_render_submit_ms = stats.LastRenderSubmitMs,
        last_upload_submit_ms = stats.LastUploadSubmitMs
    };

    private static T GetArgument<T>(string[] args, string name, T fallback) where T : struct, IParsable<T>
    {
        int index = Array.FindIndex(args, value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length && T.TryParse(args[index + 1], null, out T value) ? value : fallback;
    }

    private static string GetStringArgument(string[] args, string name, string fallback)
    {
        int index = Array.FindIndex(args, value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
    }
}
