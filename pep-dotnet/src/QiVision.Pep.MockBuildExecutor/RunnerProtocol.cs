using System.Text.Json;
using QiVision.Pep.MockBuildRunner;

namespace QiVision.Pep.MockBuildExecutor;

internal sealed record RunnerReady(string Kind, int ChildProcessId, long ChildStartUtcTicks);
internal sealed record RunnerArtifact(string RelativePath, string MediaType, string BytesBase64);
internal sealed record RunnerResult(string Kind, IReadOnlyList<RunnerArtifact> Artifacts);

internal static class RunnerProtocol
{
    private static readonly HashSet<string> AllowedPaths =
    [
        "bin/mock-camera-viewer.exe",
        "bin/mock-camera-viewer.dll",
        "bin/mock-camera-viewer.deps.json",
        "bin/mock-camera-viewer.runtimeconfig.json",
        "config/product.json"
    ];

    public static RunnerReady ParseReady(string? line)
    {
        var ready = Deserialize<RunnerReady>(line, "ready");
        if (ready.ChildProcessId <= 0 || ready.ChildStartUtcTicks <= 0)
        {
            throw Failure("Runner READY identity is invalid.");
        }
        return ready;
    }

    public static IReadOnlyList<(string Path, string MediaType, byte[] Bytes)> ParseResult(string? line)
    {
        var result = Deserialize<RunnerResult>(line, "result");
        if (result.Artifacts.Count != AllowedPaths.Count)
        {
            throw Failure("Runner returned an unexpected artifact count.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var parsed = new List<(string, string, byte[])>();
        foreach (var artifact in result.Artifacts)
        {
            if (!AllowedPaths.Contains(artifact.RelativePath) ||
                !seen.Add(artifact.RelativePath) ||
                string.IsNullOrWhiteSpace(artifact.MediaType))
            {
                throw Failure("Runner returned an unknown or duplicate artifact.");
            }

            try
            {
                parsed.Add((artifact.RelativePath, artifact.MediaType, ReadClosedBytes(artifact)));
            }
            catch (FormatException exception)
            {
                throw Failure($"Runner returned invalid artifact bytes: {exception.Message}");
            }
        }

        return parsed;
    }

    private static byte[] ReadClosedBytes(RunnerArtifact artifact)
    {
        var expectedToken = "fixture:" + Path.GetFileName(artifact.RelativePath);
        if (artifact.RelativePath.StartsWith("bin/", StringComparison.Ordinal) &&
            string.Equals(artifact.BytesBase64, expectedToken, StringComparison.Ordinal))
        {
            using var stream = typeof(RunnerAssemblyMarker).Assembly.GetManifestResourceStream(
                "fixture." + Path.GetFileName(artifact.RelativePath))
                ?? throw Failure("The repository-owned product fixture is missing.");
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }
        return Convert.FromBase64String(artifact.BytesBase64);
    }

    private static T Deserialize<T>(string? line, string expectedKind)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            throw Failure("Runner closed its protocol stream unexpectedly.");
        }

        try
        {
            var value = JsonSerializer.Deserialize<T>(line)
                ?? throw Failure("Runner returned an empty protocol message.");
            var kind = typeof(T).GetProperty(nameof(RunnerReady.Kind))?.GetValue(value) as string;
            if (!string.Equals(kind, expectedKind, StringComparison.Ordinal))
            {
                throw Failure("Runner returned an unexpected protocol message.");
            }
            return value;
        }
        catch (JsonException exception)
        {
            throw Failure($"Runner returned malformed JSON: {exception.Message}");
        }
    }

    private static MockBuildExecutorException Failure(string message) =>
        new(MockBuildExecutorErrorCodes.RunnerProtocolFailure, message);
}
