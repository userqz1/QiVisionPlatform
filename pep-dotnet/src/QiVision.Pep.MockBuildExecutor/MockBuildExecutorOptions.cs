namespace QiVision.Pep.MockBuildExecutor;

public sealed record MockBuildExecutorOptions
{
    public MockBuildExecutorOptions(TimeSpan cooperativeCancelWindow)
    {
        if (cooperativeCancelWindow <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(cooperativeCancelWindow));
        }

        CooperativeCancelWindow = cooperativeCancelWindow;
    }

    public TimeSpan CooperativeCancelWindow { get; }
}

public static class MockBuildExecutorErrorCodes
{
    public const string InvalidRequest = "PEP.MOCK_EXECUTOR.INVALID_REQUEST";
    public const string UnsupportedProfile = "PEP.MOCK_EXECUTOR.UNSUPPORTED_PROFILE";
    public const string OperationConflict = "PEP.MOCK_EXECUTOR.OPERATION_CONFLICT";
    public const string UnknownExecution = "PEP.MOCK_EXECUTOR.UNKNOWN_EXECUTION";
    public const string RunnerProtocolFailure = "PEP.MOCK_EXECUTOR.RUNNER_PROTOCOL_FAILURE";
}

public sealed class MockBuildExecutorException : Exception
{
    public MockBuildExecutorException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
