using QiVision.Pep.Application;

namespace QiVision.Pep.Cli;

public static class ForgeCliProgram
{
    public static async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        try
        {
            var invocation = CliInvocation.Parse(args);
            if (invocation.ShowHelp)
            {
                await output.WriteLineAsync(CliInvocation.Usage).ConfigureAwait(false);
                return CliExitCodes.Success;
            }

            using var interrupt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            ConsoleCancelEventHandler handler = (_, eventArgs) =>
            {
                eventArgs.Cancel = true;
                interrupt.Cancel();
            };
            Console.CancelKeyPress += handler;
            try
            {
                await using var host = new ForgeHost(invocation.CreateHostOptions());
                await host.StartAsync(interrupt.Token).ConfigureAwait(false);
                var result = await new ForgeCli(host.Application)
                    .ExecuteAsync(invocation.CommandArguments, interrupt.Token)
                    .ConfigureAwait(false);
                await CliRenderer.WriteAsync(result.Response, invocation.Json, output).ConfigureAwait(false);
                return result.ExitCode;
            }
            finally
            {
                Console.CancelKeyPress -= handler;
            }
        }
        catch (CliUsageException exception)
        {
            await error.WriteLineAsync(exception.Message).ConfigureAwait(false);
            await error.WriteLineAsync("Run 'qivision-pep --help' for command syntax.").ConfigureAwait(false);
            return CliExitCodes.Usage;
        }
        catch (OperationCanceledException)
        {
            await error.WriteLineAsync("Operation canceled.").ConfigureAwait(false);
            return CliExitCodes.BusinessFailure;
        }
        catch (Exception exception)
        {
            await error.WriteLineAsync($"CLI host failure: {exception.GetType().Name}: {exception.Message}").ConfigureAwait(false);
            return CliExitCodes.BusinessFailure;
        }
    }
}
