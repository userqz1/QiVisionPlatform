using QiVision.Pep.Cli;

if (args.Length > 0 && string.Equals(args[0], "package-behavior", StringComparison.Ordinal))
    return await PackageBehaviorCommand.RunAsync(args[1..], Console.Out, Console.Error);

return await ForgeCliProgram.RunAsync(args, Console.Out, Console.Error);
