using System.Text.Json;
using QiVision.ProductLifecycle;

try
{
    var options = Parse(args);
    if (!options.Remove("--self-test") || !options.Remove("--product", out var product) || !options.Remove("--distribution", out var distribution) || options.Count != 0)
    {
        Console.Error.WriteLine("PEP6-C1 launcher supports only --self-test --product <id> --distribution <id>; activation is reserved for C2.");
        return 2;
    }
    var root = FindRoot();
    var installer = await ImmutableProductInstaller.OpenAsync(root);
    var verified = await installer.VerifyInstalledAsync(product, distribution);
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        status = "verified",
        verified.ProductId,
        verified.DistributionId,
        verified.CandidateId
    }));
    return 0;
}
catch (LifecycleException exception)
{
    Console.Error.WriteLine(JsonSerializer.Serialize(new { error_code = exception.Code, message = exception.Message }));
    return 1;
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
        if (index + 1 >= args.Length || !args[index].StartsWith("--", StringComparison.Ordinal) || !result.TryAdd(args[index], args[index + 1]))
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
