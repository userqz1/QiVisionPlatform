using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using QiVision.Pep.ControlledBuild;
using QiVision.Pep.Deployment;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Domain.Identity;

try
{
    var options = Parse(args);
    var source = Path.GetFullPath(Required(options, "--source"));
    var sourceRevision = Required(options, "--source-revision");
    var output = Path.GetFullPath(Required(options, "--output"));
    var workspaceRoot = Path.GetFullPath(Required(options, "--workspace-root"));
    var thumbprint = WindowsCertificateStoreSigner.NormalizeThumbprint(Required(options, "--certificate-thumbprint"));
    var dotnet = Path.GetFullPath(Required(options, "--dotnet"));
    var sdkVersion = Required(options, "--sdk-version");
    var installedAdapterAssembly = Path.GetFullPath(Required(options, "--adapter-assembly"));
    if (options.Count != 0) throw new ArgumentException("Unexpected option: " + options.Keys.Order().First());
    if (!Directory.Exists(source) || !File.Exists(Path.Combine(source, "Program.cs")) ||
        !File.Exists(Path.Combine(source, "QiVision.ReferenceProduct.csproj")))
        throw new InvalidDataException("Reference Product source is incomplete.");
    if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
        throw new InvalidDataException("Acceptance profile output must be empty.");
    Directory.CreateDirectory(output);

    var contractRoot = Path.Combine(output, "build-contracts");
    var sourceSnapshot = Path.Combine(output, "reference-product-source");
    Directory.CreateDirectory(sourceSnapshot);
    var store = new FileBuildContractStore(contractRoot);
    var sourceFiles = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Program.cs"] = "text/x-csharp",
        ["QiVision.ReferenceProduct.csproj"] = "application/xml"
    };
    foreach (var relative in sourceFiles.Keys)
        File.Copy(Path.Combine(source, relative), Path.Combine(sourceSnapshot, relative), overwrite: false);
    var input = await store.CaptureInputAsync("qivision.reference-product", sourceRevision, sourceSnapshot, sourceFiles);
    if (!File.Exists(installedAdapterAssembly)) throw new FileNotFoundException("Installed adapter assembly is unavailable.", installedAdapterAssembly);
    var adapter = new FixedDotnetBuildToolAdapter(dotnet, sdkVersion);
    var profileNode = JsonNode.Parse((await adapter.CreateReferenceProfileAsync()).Span)!.AsObject();
    profileNode["adapter"]!["assembly_digest"] = Sha256Digest.Compute(await File.ReadAllBytesAsync(installedAdapterAssembly)).Tagged;
    var profile = await store.PutProfileAsync(CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(profileNode.ToJsonString())));
    var buildProfilePath = Path.Combine(output, "build-profile.json");
    await File.WriteAllBytesAsync(buildProfilePath, profile.CanonicalDocument);
    var toolchain = await adapter.DescribeToolchainClosureAsync();
    var toolchainClosurePath = Path.Combine(output, "toolchain-closure.json");
    await File.WriteAllBytesAsync(toolchainClosurePath, toolchain.CanonicalDocument);
    var signer = new WindowsCertificateStoreSigner("acceptance.targets.pep7.windows", thumbprint);
    var payload = new
    {
        build_contract_root = contractRoot,
        build_input_digest = input.Digest.Tagged,
        build_profile_digest = profile.Digest.Tagged,
        build_profile_path = buildProfilePath,
        toolchain_closure_path = toolchainClosurePath,
        adapter_assembly_path = installedAdapterAssembly,
        sdk_version = sdkVersion,
        workspace_root = workspaceRoot,
        dotnet_path = dotnet,
        trust_domain = "qivision.acceptance.windows",
        root_generation = 1,
        role = "targets",
        signers = new[] { new { key_id = "acceptance.targets.pep7.windows", certificate_thumbprint = thumbprint } }
    };
    var payloadBytes = CanonicalJson.Serialize(payload);
    var profileSignature = await signer.SignAsync(payloadBytes, default);
    var hostProfile = CanonicalJson.Serialize(new
    {
        schema = "qivision.production-candidate-host-profile/v1",
        payload,
        profile_signature = new
        {
            certificate_thumbprint = thumbprint,
            algorithm = profileSignature.Algorithm,
            signature_base64 = Convert.ToBase64String(profileSignature.Signature.Span)
        }
    });
    var hostProfilePath = Path.Combine(output, "production-host-profile.json");
    await File.WriteAllBytesAsync(hostProfilePath, hostProfile);

    using var certificate = WindowsCertificateStoreSigner.FindCertificate(thumbprint, requirePrivateKey: false);
    byte[] publicKey;
    if (certificate.GetRSAPublicKey() is { } rsa) { using (rsa) publicKey = rsa.ExportSubjectPublicKeyInfo(); }
    else if (certificate.GetECDsaPublicKey() is { } ecdsa) { using (ecdsa) publicKey = ecdsa.ExportSubjectPublicKeyInfo(); }
    else throw new CryptographicException("Acceptance certificate has no supported public key.");
    var now = DateTimeOffset.UtcNow;
    var trustRoot = CanonicalJson.Serialize(new
    {
        schema = "qivision.trust-root/v1",
        trust_domain = "qivision.acceptance.windows",
        root_generation = 1,
        previous_root_digest = (string?)null,
        valid_from_utc = now.AddMinutes(-5).UtcDateTime.ToString("O"),
        expires_utc = now.AddDays(7).UtcDateTime.ToString("O"),
        keys = new[]
        {
            new
            {
                key_id = "acceptance.targets.pep7.windows",
                algorithm = profileSignature.Algorithm,
                public_key_format = "spki-der",
                public_key_base64 = Convert.ToBase64String(publicKey),
                status = "active"
            }
        },
        roles = new[]
        {
            new { role = "root", threshold = 1, key_ids = new[] { "acceptance.targets.pep7.windows" } },
            new { role = "targets", threshold = 1, key_ids = new[] { "acceptance.targets.pep7.windows" } }
        }
    });
    var trustRootPath = Path.Combine(output, "trust-root.json");
    await File.WriteAllBytesAsync(trustRootPath, trustRoot);

    var repositoryRoot = FindRepositoryRoot(source);
    var definitionSource = Path.Combine(repositoryRoot, "pep-dotnet", "contracts", "product-definition", "v0.1", "vectors", "valid", "minimal.json");
    var definition = JsonNode.Parse(await File.ReadAllBytesAsync(definitionSource))!.AsObject();
    definition["identity"]!["product_id"] = "qivision.reference-product";
    definition["identity"]!["display_name"] = "QiVision Reference Product";
    definition["extensions"] = new JsonArray();
    var definitionPath = Path.Combine(output, "reference-product-definition.json");
    await File.WriteAllBytesAsync(definitionPath, CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(definition.ToJsonString())));

    Console.WriteLine(Encoding.UTF8.GetString(CanonicalJson.Serialize(new
    {
        schema = "qivision.pep7-installed-flow-input/v1",
        host_profile = hostProfilePath,
        trust_root = trustRootPath,
        definition = definitionPath,
        build_input_digest = input.Digest.Tagged,
        build_profile_digest = profile.Digest.Tagged,
        certificate_thumbprint = thumbprint
    })));
    return 0;
}
catch (Exception exception) when (exception is ArgumentException or InvalidDataException or CryptographicException)
{
    Console.Error.WriteLine(exception.Message);
    return 2;
}

static Dictionary<string, string> Parse(string[] arguments)
{
    if (arguments.Length % 2 != 0) throw new ArgumentException("Every option requires one value.");
    var result = new Dictionary<string, string>(StringComparer.Ordinal);
    for (var index = 0; index < arguments.Length; index += 2)
        if (!arguments[index].StartsWith("--", StringComparison.Ordinal) || !result.TryAdd(arguments[index], arguments[index + 1]))
            throw new ArgumentException("Options must be unique --name value pairs.");
    return result;
}

static string Required(IDictionary<string, string> options, string name)
{
    if (!options.Remove(name, out var value) || string.IsNullOrWhiteSpace(value)) throw new ArgumentException(name + " is required.");
    return value;
}

static string FindRepositoryRoot(string start)
{
    for (var current = new DirectoryInfo(start); current is not null; current = current.Parent)
        if (File.Exists(Path.Combine(current.FullName, "QiVisionPlatform.sln"))) return current.FullName;
    throw new InvalidDataException("Repository root is unavailable from the Reference Product source path.");
}
