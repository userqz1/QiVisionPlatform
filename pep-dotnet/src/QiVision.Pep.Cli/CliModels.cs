using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Errors;
using QiVision.Pep.Contracts.Serialization;
using QiVision.Pep.Domain.Operations;

namespace QiVision.Pep.Cli;

public static class CliExitCodes
{
    public const int Success = 0;
    public const int BusinessFailure = 1;
    public const int Usage = 2;
}

public sealed record CliResponse(ResponseDisposition Disposition, object? Value, PepError? Error)
{
    public static CliResponse From<T>(ResponseEnvelope<T> response) =>
        new(response.Disposition, response.Value, response.Error);
}

public sealed record CliExecution(CliResponse Response, int ExitCode)
{
    public static CliExecution From<T>(ResponseEnvelope<T> response)
    {
        var exitCode = response.Disposition == ResponseDisposition.Rejected
            ? response.Error?.Category == PepErrorCategory.Validation ? CliExitCodes.Usage : CliExitCodes.BusinessFailure
            : response.Value switch
            {
                DerivationOperationSnapshot { State: DerivationState.Failed or DerivationState.Canceled } => CliExitCodes.BusinessFailure,
                PublishOperationSnapshot { State: PublishState.Failed } => CliExitCodes.BusinessFailure,
                _ => CliExitCodes.Success
            };
        return new CliExecution(CliResponse.From(response), exitCode);
    }
}

public static class CliRenderer
{
    private static readonly JsonSerializerOptions HumanJson = new(PepContractJson.Options) { WriteIndented = true };

    public static async ValueTask WriteAsync(CliResponse response, bool json, TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(writer);
        if (json)
        {
            await writer.WriteLineAsync(JsonSerializer.Serialize(response, PepContractJson.Options)).ConfigureAwait(false);
            return;
        }

        await writer.WriteLineAsync(response.Disposition.ToString().ToUpperInvariant()).ConfigureAwait(false);
        if (response.Value is not null)
        {
            await writer.WriteLineAsync(JsonSerializer.Serialize(response.Value, response.Value.GetType(), HumanJson)).ConfigureAwait(false);
        }
        if (response.Error is not null)
        {
            await writer.WriteLineAsync(JsonSerializer.Serialize(response.Error, HumanJson)).ConfigureAwait(false);
        }
    }
}

public sealed class CliUsageException(string message) : ArgumentException(message);
