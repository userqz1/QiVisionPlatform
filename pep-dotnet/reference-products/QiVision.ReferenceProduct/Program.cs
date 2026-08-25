using System.Text.Json;

const string productId = "qivision.reference-product";

if (args is ["--probe"])
{
    WriteReady(productId, "probe");
    return 0;
}

var values = args.ToList();
var selfTest = values.Remove("--self-test");
if (!RemoveOption(values, "--manifest", out var manifestPath) || values.Count != 0)
{
    Console.Error.WriteLine("Usage: QiVision.ReferenceProduct --manifest <distribution-manifest.json> [--self-test]");
    return 2;
}

try
{
    var fullManifest = Path.GetFullPath(manifestPath!);
    using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(fullManifest));
    var root = document.RootElement;
    if (!root.TryGetProperty("product_id", out var product) ||
        !string.Equals(product.GetString(), productId, StringComparison.Ordinal) ||
        !root.TryGetProperty("distribution_id", out var distribution) ||
        string.IsNullOrWhiteSpace(distribution.GetString()))
    {
        Console.Error.WriteLine("The launch manifest does not bind the Reference Product identity.");
        return 3;
    }

    WriteReady(productId, selfTest ? "self_test" : "launch", distribution.GetString());
    if (selfTest) return 0;

    await Task.Delay(Timeout.InfiniteTimeSpan);
    return 0;
}
catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException or ArgumentException)
{
    Console.Error.WriteLine(exception.Message);
    return 3;
}

static void WriteReady(string product, string mode, string? distribution = null) =>
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        schema = "qivision.product-ready/v1",
        product,
        distribution_id = distribution,
        capability = "zero-business-build-proof",
        mode,
        status = "ready"
    }));

static bool RemoveOption(List<string> values, string name, out string? value)
{
    var index = values.FindIndex(item => string.Equals(item, name, StringComparison.Ordinal));
    if (index < 0 || index + 1 >= values.Count || values[index + 1].StartsWith("--", StringComparison.Ordinal))
    {
        value = null;
        return false;
    }
    value = values[index + 1];
    values.RemoveRange(index, 2);
    return !values.Contains(name, StringComparer.Ordinal);
}
