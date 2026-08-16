using System.Diagnostics;
using System.Text.Json;

if (args is ["--child"])
{
    await Task.Delay(Timeout.InfiniteTimeSpan);
    return 0;
}

using var child = StartFixedChild();
var ready = new RunnerReady("ready", child.Id, child.StartTime.ToUniversalTime().Ticks);
Console.WriteLine(JsonSerializer.Serialize(ready));

var command = await Console.In.ReadLineAsync();
if (string.Equals(command, "RUN", StringComparison.Ordinal))
{
    var result = new RunnerResult(
        "result",
        [
            new RunnerArtifact("bin/mock-camera-viewer.exe", "application/vnd.microsoft.portable-executable", Convert.ToBase64String("MZ-QIVISION-MOCK-CAMERA-VIEWER-V1\n"u8)),
            new RunnerArtifact("config/product.json", "application/json", Convert.ToBase64String("{\"product_id\":\"mock.camera-viewer\",\"version\":\"0.1.0\"}\n"u8))
        ]);
    Console.WriteLine(JsonSerializer.Serialize(result));
    StopChild(child);
    return 0;
}

// Deliberately do not treat a cooperative cancel request as proof that the
// process tree exited. The host's bounded cancellation path must fence and
// terminate this fixed tree, which is the behavior PEP3-C1 exists to prove.
await Task.Delay(Timeout.InfiniteTimeSpan);
return 130;

static Process StartFixedChild()
{
    var executable = Environment.ProcessPath
        ?? throw new InvalidOperationException("The fixed runner executable path is unavailable.");
    var startInfo = new ProcessStartInfo(executable)
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    startInfo.ArgumentList.Add("--child");
    return Process.Start(startInfo)
        ?? throw new InvalidOperationException("The fixed child process could not be started.");
}

static void StopChild(Process child)
{
    if (!child.HasExited)
    {
        child.Kill(entireProcessTree: true);
        child.WaitForExit();
    }
}

internal sealed record RunnerReady(string Kind, int ChildProcessId, long ChildStartUtcTicks);
internal sealed record RunnerArtifact(string RelativePath, string MediaType, string BytesBase64);
internal sealed record RunnerResult(string Kind, IReadOnlyList<RunnerArtifact> Artifacts);
