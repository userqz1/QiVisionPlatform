using System.Text.Json;

namespace QiVision.Pep.MockBuildExecutor;

internal sealed record RunnerReady(string Kind, int ChildProcessId, long ChildStartUtcTicks);
internal sealed record RunnerArtifact(string RelativePath, string MediaType, string BytesBase64);
internal sealed record RunnerResult(string Kind, IReadOnlyList<RunnerArtifact> Artifacts);

internal static class RunnerProtocol
{
    private static readonly HashSet<string> AllowedPaths =
    [
        "bin/mock-camera-viewer.exe",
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
                parsed.Add((artifact.RelativePath, artifact.MediaType, Convert.FromBase64String(artifact.BytesBase64)));
            }
            catch (FormatException exception)
            {
                throw Failure($"Runner returned invalid artifact bytes: {exception.Message}");
            }
        }

        return parsed;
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
