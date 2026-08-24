using System.Diagnostics;
using System.Text.Json;
using QiVision.ProductLifecycle;

try
{
    var options = Parse(args);
    var selfTest = options.Remove("--self-test");
    if (!options.Remove("--product", out var product))
    {
        Console.Error.WriteLine("Usage: qivision-product-launcher --product <id> [--root <root>] [--self-test]");
        return 2;
    }
    var root = options.Remove("--root", out var explicitRoot)
        ? explicitRoot
        : FindRoot();

    // Retain C1's explicit verification mode for diagnostic compatibility. C2's normal launch
    // path omits --distribution and always resolves the durable active pointer.
    if (options.Remove("--distribution", out var explicitDistribution))
    {
        if (!selfTest || options.Count != 0)
        {
            Console.Error.WriteLine("Explicit --distribution is allowed only with --self-test.");
            return 2;
        }
        var installer = await ImmutableProductInstaller.OpenAsync(root);
        var verified = await installer.VerifyInstalledAsync(product, explicitDistribution);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = "verified",
            verified.ProductId,
            verified.DistributionId,
            verified.CandidateId
        }));
        return 0;
    }
    if (options.Count != 0)
    {
        Console.Error.WriteLine("Unexpected option: " + options.Keys.Order().First());
        return 2;
    }

    var activation = await ProductActivationManager.OpenAsync(root);
    var active = await activation.GetRequiredActiveAsync(product);
    if (active.Version.ExecutablePaths.Count != 1)
        throw new LifecycleException(LifecycleErrorCodes.IntegrityFailure,
            "The active version must contain exactly one executable payload for the first-phase launcher.");
    var executable = Path.GetFullPath(Path.Combine(
        active.Version.VersionDirectory,
        active.Version.ExecutablePaths[0].Replace('/', Path.DirectorySeparatorChar)));
    var versionPrefix = Path.TrimEndingDirectorySeparator(active.Version.VersionDirectory) + Path.DirectorySeparatorChar;
    if (!executable.StartsWith(versionPrefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(executable))
        throw new LifecycleException(LifecycleErrorCodes.IntegrityFailure, "The active executable path is invalid.");

    var start = new ProcessStartInfo(executable)
    {
        WorkingDirectory = active.Version.VersionDirectory,
        UseShellExecute = false,
        CreateNoWindow = selfTest,
        RedirectStandardOutput = selfTest,
        RedirectStandardError = selfTest
    };
    if (selfTest)
    {
        start.ArgumentList.Add("--self-test");
        start.ArgumentList.Add("--manifest");
        start.ArgumentList.Add("distribution-manifest.json");
    }
    using var process = Process.Start(start)
        ?? throw new LifecycleException(LifecycleErrorCodes.IoFailure, "The active product process could not be started.");
    if (!selfTest)
    {
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            status = "started",
            active.ProductId,
            active.DistributionId,
            active.Generation,
            process_id = process.Id
        }));
        return 0;
    }
    var output = await process.StandardOutput.ReadToEndAsync();
    var error = await process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    Console.Write(output);
    if (process.ExitCode != 0)
    {
        Console.Error.Write(error);
        return process.ExitCode;
    }
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        status = "started_and_verified",
        active.ProductId,
        active.DistributionId,
        active.Generation
    }));
    return 0;
}
catch (LifecycleException exception)
{
    Console.Error.WriteLine(JsonSerializer.Serialize(new { error_code = exception.Code, message = exception.Message }));
    return 1;
}
catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
{
    Console.Error.WriteLine(exception.Message);
    return 2;
}

static Dictionary<string, string> Parse(string[] args)
{
    var result = new Dictionary<string, string>(StringComparer.Ordinal);
    for (var index = 0; index < args.Length;)
    {
        if (args[index] == "--self-test")
        {
            if (!result.TryAdd(args[index], "true")) throw new ArgumentException("Duplicate --self-test.");
            index++;
            continue;
        }
        if (index + 1 >= args.Length || !args[index].StartsWith("--", StringComparison.Ordinal) ||
            !result.TryAdd(args[index], args[index + 1]))
            throw new ArgumentException("Options must be unique and complete.");
        index += 2;
    }
    return result;
}

static string FindRoot()
{
    for (var current = new DirectoryInfo(AppContext.BaseDirectory); current is not null; current = current.Parent)
    {
        if (File.Exists(Path.Combine(current.FullName, "product-lifecycle-root.json"))) return current.FullName;
    }
    throw new LifecycleException(LifecycleErrorCodes.NotFound, "Launcher is not located in a managed lifecycle root.");
}
