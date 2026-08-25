using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

return args switch
{
    ["--self-test", "--manifest", var manifest] => SelfTest(manifest),
    ["--manifest", var manifest, "--self-test"] => SelfTest(manifest),
    ["--debug-run", "--manifest", var manifest] => DebugRun(manifest),
    _ => Usage()
};

static int SelfTest(string manifestArgument)
{
    try
    {
        var identity = Validate(manifestArgument);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schema = "qivision.product-ready/v1",
            product = identity.ProductId,
            distribution_id = identity.DistributionId,
            capability = "legacy-mock-camera-viewer",
            mode = "self_test",
            status = "ready"
        }));
        Console.WriteLine("MOCK_CAMERA_VIEWER_SELF_TEST_PASS");
        return 0;
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine("MOCK_CAMERA_VIEWER_SELF_TEST_FAIL: " + exception.Message);
        return 1;
    }
}

static int DebugRun(string manifestArgument)
{
    try
    {
        Validate(manifestArgument);
        Console.WriteLine("MOCK_CAMERA_VIEWER_READY");
        while (Console.ReadLine() is { } command)
        {
            if (string.Equals(command, "STOP", StringComparison.Ordinal))
            {
                Console.WriteLine("MOCK_CAMERA_VIEWER_STOPPED");
                return 0;
            }
            Console.WriteLine("MOCK_CAMERA_VIEWER_IGNORED_COMMAND");
        }
        return 0;
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine("MOCK_CAMERA_VIEWER_DEBUG_RUN_FAIL: " + exception.Message);
        return 1;
    }
}

static (string ProductId, string DistributionId) Validate(string manifestArgument)
{
    var root = Path.GetFullPath(Environment.CurrentDirectory);
    var manifestPath = Path.GetFullPath(Path.Combine(root, manifestArgument));
    var expectedManifest = Path.Combine(root, "distribution-manifest.json");
    if (!string.Equals(manifestPath, expectedManifest, StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidDataException("The manifest must be the local distribution-manifest.json.");
    }

    using var document = JsonDocument.Parse(File.ReadAllBytes(manifestPath));
    var value = document.RootElement;
    RequireExact(value,
    [
        "schema", "distribution_projection", "variant_projection", "distribution_id", "product_id",
        "product_version", "release_channel", "variant_id", "platform_release_id", "target",
        "payload_manifest_digest", "packaging_profile_id", "packaging_profile_version", "capabilities",
        "extensions", "payloads", "build_record_locator", "created_utc", "signature_algorithm",
        "signer_key_id", "signature"
    ]);
    Require(value, "schema", "pep.distribution-manifest/v1");
    Require(value, "product_id", "mock.camera-viewer");
    Require(value, "product_version", "0.1.0");
    Require(value, "target", "windows-x64");

    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var payload in value.GetProperty("payloads").EnumerateArray())
    {
        RequireExact(payload, ["path", "type", "media_type", "sha256", "size_bytes"]);
        var relative = payload.GetProperty("path").GetString() ?? string.Empty;
        if (Path.IsPathFullyQualified(relative) || relative.Contains('\\') ||
            relative.Split('/').Any(segment => segment is "" or "." or "..") || !seen.Add(relative))
        {
            throw new InvalidDataException("A payload path is not canonical: " + relative);
        }
        var full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
        {
            throw new InvalidDataException("A payload is missing or escapes the installation: " + relative);
        }
        var bytes = File.ReadAllBytes(full);
        var expectedSize = payload.GetProperty("size_bytes").GetInt64();
        var expectedDigest = payload.GetProperty("sha256").GetString() ?? string.Empty;
        var actualDigest = "sha256:" + Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (bytes.LongLength != expectedSize || !string.Equals(actualDigest, expectedDigest, StringComparison.Ordinal))
        {
            throw new InvalidDataException("A payload failed size/hash verification: " + relative);
        }
    }

    var productPath = Path.Combine(root, "config", "product.json");
    using var product = JsonDocument.Parse(File.ReadAllBytes(productPath));
    RequireExact(product.RootElement, ["product_id", "version"]);
    Require(product.RootElement, "product_id", "mock.camera-viewer");
    Require(product.RootElement, "version", "0.1.0");
    return (
        value.GetProperty("product_id").GetString()!,
        value.GetProperty("distribution_id").GetString()!);
}

static int Usage()
{
    Console.Error.WriteLine("Usage: mock-camera-viewer.exe (--self-test|--debug-run) --manifest distribution-manifest.json");
    return 2;
}

static void Require(JsonElement element, string name, string expected)
{
    if (!string.Equals(element.GetProperty(name).GetString(), expected, StringComparison.Ordinal))
    {
        throw new InvalidDataException(name + " does not match the approved product identity.");
    }
}

static void RequireExact(JsonElement element, IReadOnlyCollection<string> expected)
{
    if (element.ValueKind != JsonValueKind.Object)
    {
        throw new InvalidDataException("An expected object is not an object.");
    }
    var actual = element.EnumerateObject().Select(property => property.Name).ToArray();
    if (actual.Length != expected.Count || actual.Distinct(StringComparer.Ordinal).Count() != actual.Length ||
        actual.Any(name => !expected.Contains(name, StringComparer.Ordinal)))
    {
        throw new InvalidDataException("An object has missing, duplicate, or unknown fields.");
    }
}
