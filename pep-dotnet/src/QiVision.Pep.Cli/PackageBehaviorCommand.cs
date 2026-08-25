using System.Security.Cryptography;
using System.Text.Json;

namespace QiVision.Pep.Cli;

internal static class PackageBehaviorCommand
{
    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error)
    {
        try
        {
            var options = Parse(args);
            var file = Required(options, "--file");
            var expectedVersion = Required(options, "--expected-version");
            if (options.Count != 0) throw new ArgumentException("Unexpected option: " + options.Keys.Order().First());
            var bytes = await File.ReadAllBytesAsync(Path.GetFullPath(file)).ConfigureAwait(false);
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            var names = root.EnumerateObject().Select(property => property.Name).ToArray();
            var expected = new[] { "schema", "product_id", "payload_version", "behavior" };
            if (names.Length != expected.Length || names.Any(name => !expected.Contains(name, StringComparer.Ordinal)) ||
                root.GetProperty("schema").GetString() != "qivision.package-runtime-behavior/v1" ||
                root.GetProperty("product_id").GetString() != "qivision-pep-authoring" ||
                root.GetProperty("payload_version").GetString() != expectedVersion ||
                string.IsNullOrWhiteSpace(root.GetProperty("behavior").GetString()))
                throw new InvalidDataException("Authoring runtime behavior resource is invalid or has the wrong version.");
            await output.WriteLineAsync(JsonSerializer.Serialize(new
            {
                schema = "qivision.package-runtime-behavior-observation/v1",
                product_id = "qivision-pep-authoring",
                payload_version = expectedVersion,
                behavior = root.GetProperty("behavior").GetString(),
                resource_sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()
            })).ConfigureAwait(false);
            return 0;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidDataException or IOException or JsonException)
        {
            await error.WriteLineAsync(exception.Message).ConfigureAwait(false);
            return 2;
        }
    }

    private static Dictionary<string, string> Parse(string[] args)
    {
        if (args.Length % 2 != 0) throw new ArgumentException("Every option requires one value.");
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < args.Length; index += 2)
            if (!args[index].StartsWith("--", StringComparison.Ordinal) || !result.TryAdd(args[index], args[index + 1]))
                throw new ArgumentException("Options must be unique --name value pairs.");
        return result;
    }

    private static string Required(IDictionary<string, string> options, string name) =>
        options.Remove(name, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new ArgumentException(name + " is required.");
}
