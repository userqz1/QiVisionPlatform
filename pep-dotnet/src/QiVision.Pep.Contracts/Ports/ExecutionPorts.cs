using QiVision.Pep.Contracts.Application;

namespace QiVision.Pep.Contracts.Ports;

public interface IBuildExecutor
{
    ValueTask<BuildExecutionHandle> StartAsync(string executionRequestJson, CancellationToken cancellationToken);
    ValueTask RequestCancelAsync(BuildExecutionHandle handle, CancellationToken cancellationToken);
    ValueTask<bool> ConfirmExitedAsync(BuildExecutionHandle handle, CancellationToken cancellationToken);
    ValueTask<BuildExecutionResult?> GetResultAsync(BuildExecutionHandle handle, CancellationToken cancellationToken);
}

public interface IConformanceProvider
{
    ValueTask<IReadOnlyList<string>> EnumerateChecksAsync(string planJson, CancellationToken cancellationToken);
    ValueTask<ConformanceResult> ExecuteAsync(string checkId, string inputJson, CancellationToken cancellationToken);
}

public interface ISigner
{
    ValueTask<SignatureResult> SignAsync(ReadOnlyMemory<byte> exactProjectionBytes, CancellationToken cancellationToken);
    ValueTask<bool> VerifyAsync(ReadOnlyMemory<byte> exactProjectionBytes, SignatureResult signature, CancellationToken cancellationToken);
    ValueTask<string> DescribeIdentityAsync(CancellationToken cancellationToken);
}

public interface IUtcClock
{
    DateTimeOffset UtcNow { get; }
    long MonotonicTimestamp { get; }
}

public interface IIdentifierGenerator
{
    string NewId(string kind);
}
