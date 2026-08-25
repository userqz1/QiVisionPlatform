using System.Text.Json;
using System.Security.Cryptography;
using QiVision.ProductLifecycle;

return await ProductCtl.RunAsync(args);

internal static class ProductCtl
{
    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            if (args.Length == 0) return Usage("A command is required.");
            var command = args[0];
            var options = ParseOptions(args[1..]);
            switch (command)
            {
                case "package-behavior":
                    {
                        var file = Required(options, "--file");
                        var expectedVersion = Required(options, "--expected-version");
                        RejectUnexpected(options);
                        var bytes = await File.ReadAllBytesAsync(Path.GetFullPath(file)).ConfigureAwait(false);
                        using var document = JsonDocument.Parse(bytes);
                        var behavior = document.RootElement;
                        var names = behavior.EnumerateObject().Select(property => property.Name).ToArray();
                        var expected = new[] { "schema", "product_id", "payload_version", "behavior" };
                        if (names.Length != expected.Length || names.Any(name => !expected.Contains(name, StringComparer.Ordinal)) ||
                            behavior.GetProperty("schema").GetString() != "qivision.package-runtime-behavior/v1" ||
                            behavior.GetProperty("product_id").GetString() != "qivision-product-lifecycle-kit" ||
                            behavior.GetProperty("payload_version").GetString() != expectedVersion ||
                            string.IsNullOrWhiteSpace(behavior.GetProperty("behavior").GetString()))
                            throw new InvalidDataException("Lifecycle runtime behavior resource is invalid or has the wrong version.");
                        Write(new
                        {
                            schema = "qivision.package-runtime-behavior-observation/v1",
                            product_id = "qivision-product-lifecycle-kit",
                            payload_version = expectedVersion,
                            behavior = behavior.GetProperty("behavior").GetString(),
                            resource_sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()
                        });
                        return 0;
                    }
                case "trust-bootstrap":
                    {
                        var root = Required(options, "--root");
                        var trustRoot = Required(options, "--trust-root");
                        RejectUnexpected(options);
                        if (File.Exists(Path.Combine(Path.GetFullPath(root), "product-lifecycle-root.json")))
                            throw new LifecycleException(LifecycleErrorCodes.IntegrityFailure, "Trust bootstrap is allowed only while creating a new Lifecycle root.");
                        var installer = await ImmutableProductInstaller.CreateAsync(root, initialTrustRoot: await File.ReadAllBytesAsync(trustRoot)).ConfigureAwait(false);
                        Write(installer.DescribeLocalTrust() ?? throw new LifecycleException(LifecycleErrorCodes.TrustFailure, "Trust bootstrap produced no local Trust Root."));
                        return 0;
                    }
                case "trust-status":
                    {
                        var root = OptionalRoot(options) ?? FindManagedRoot();
                        RejectUnexpected(options);
                        var installer = await ImmutableProductInstaller.OpenAsync(root).ConfigureAwait(false);
                        Write(installer.DescribeLocalTrust() ?? throw new LifecycleException(LifecycleErrorCodes.NotFound, "This Lifecycle root has no local Trust Root."));
                        return 0;
                    }
                case "trust-apply-update":
                    {
                        var update = Required(options, "--update");
                        var root = OptionalRoot(options) ?? FindManagedRoot();
                        RejectUnexpected(options);
                        var installer = await ImmutableProductInstaller.OpenAsync(root).ConfigureAwait(false);
                        Write(await installer.ApplyTrustUpdateAsync(await File.ReadAllBytesAsync(update)).ConfigureAwait(false));
                        return 0;
                    }
                case "install":
                    {
                        var source = Required(options, "--source");
                        var explicitRoot = OptionalRoot(options);
                        RejectUnexpected(options);
                        var root = explicitRoot ?? FindManagedRoot();
                        var installer = explicitRoot is not null &&
                            !File.Exists(Path.Combine(Path.GetFullPath(root), "product-lifecycle-root.json"))
                            ? await ImmutableProductInstaller.CreateAsync(root).ConfigureAwait(false)
                            : await ImmutableProductInstaller.OpenAsync(root).ConfigureAwait(false);
                        var result = await installer.InstallAsync(source).ConfigureAwait(false);
                        Write(result);
                        return 0;
                    }
                case "list":
                    {
                        var root = OptionalRoot(options) ?? FindManagedRoot();
                        RejectUnexpected(options);
                        var installer = await ImmutableProductInstaller.OpenAsync(root).ConfigureAwait(false);
                        Write(await installer.ListAsync().ConfigureAwait(false));
                        return 0;
                    }
                case "verify":
                    {
                        var product = Required(options, "--product");
                        var distribution = Required(options, "--distribution");
                        var root = OptionalRoot(options) ?? FindManagedRoot();
                        RejectUnexpected(options);
                        var installer = await ImmutableProductInstaller.OpenAsync(root).ConfigureAwait(false);
                        Write(await installer.VerifyInstalledAsync(product, distribution).ConfigureAwait(false));
                        return 0;
                    }
                case "activate":
                    {
                        var product = Required(options, "--product");
                        var distribution = Required(options, "--distribution");
                        var root = OptionalRoot(options) ?? FindManagedRoot();
                        RejectUnexpected(options);
                        var activation = await ProductActivationManager.OpenAsync(root).ConfigureAwait(false);
                        Write(await activation.ActivateAsync(product, distribution).ConfigureAwait(false));
                        return 0;
                    }
                case "rollback":
                    {
                        var product = Required(options, "--product");
                        var distribution = Required(options, "--distribution");
                        var root = OptionalRoot(options) ?? FindManagedRoot();
                        RejectUnexpected(options);
                        var activation = await ProductActivationManager.OpenAsync(root).ConfigureAwait(false);
                        Write(await activation.RollbackAsync(product, distribution).ConfigureAwait(false));
                        return 0;
                    }
                case "status":
                    {
                        var product = Required(options, "--product");
                        var root = OptionalRoot(options) ?? FindManagedRoot();
                        RejectUnexpected(options);
                        var activation = await ProductActivationManager.OpenAsync(root).ConfigureAwait(false);
                        Write(await activation.GetStatusAsync(product).ConfigureAwait(false));
                        return 0;
                    }
                default:
                    return Usage("Unknown command: " + command);
            }
        }
        catch (LifecycleException exception)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { error_code = exception.Code, message = exception.Message }));
            return 1;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or InvalidDataException or JsonException)
        {
            return Usage(exception.Message);
        }
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        if (args.Length % 2 != 0) throw new ArgumentException("Every option requires one value.");
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < args.Length; index += 2)
        {
            if (!args[index].StartsWith("--", StringComparison.Ordinal) || !result.TryAdd(args[index], args[index + 1]))
                throw new ArgumentException("Options must be unique --name value pairs.");
        }
        return result;
    }

    private static string Required(IDictionary<string, string> options, string name)
    {
        if (!options.Remove(name, out var value) || string.IsNullOrWhiteSpace(value)) throw new ArgumentException(name + " is required.");
        return value;
    }

    private static string? OptionalRoot(IDictionary<string, string> options)
    {
        if (!options.Remove("--root", out var value)) return null;
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("--root must not be empty.");
        return value;
    }

    private static void RejectUnexpected(IDictionary<string, string> options)
    {
        if (options.Count > 0) throw new ArgumentException("Unexpected option: " + options.Keys.Order().First());
    }

    private static string FindManagedRoot()
    {
        for (var current = new DirectoryInfo(AppContext.BaseDirectory); current is not null; current = current.Parent)
        {
            if (File.Exists(Path.Combine(current.FullName, "product-lifecycle-root.json"))) return current.FullName;
        }
        throw new LifecycleException(LifecycleErrorCodes.NotFound, "This productctl is not located inside a managed lifecycle root; only initial install accepts --root.");
    }

    private static void Write<T>(T value) => Console.WriteLine(JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));

    private static int Usage(string message)
    {
        Console.Error.WriteLine(message);
        Console.Error.WriteLine("Commands: trust-bootstrap --root <new-root> --trust-root <root.json> | trust-status [--root <root>] | trust-apply-update --update <update.json> [--root <root>] | install --source <verified-export> [--root <root>] | list [--root <root>] | verify --product <id> --distribution <id> [--root <root>] | activate --product <id> --distribution <id> [--root <root>] | rollback --product <id> --distribution <id> [--root <root>] | status --product <id> [--root <root>]");
        return 2;
    }
}
