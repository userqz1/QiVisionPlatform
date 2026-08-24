using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace QiVision.ProductLifecycle;

public sealed class ImmutableProductInstaller
{
    private const string RootMarkerName = "product-lifecycle-root.json";
    private const string RootSchema = "qivision.product-lifecycle-root/v1";
    private const string OperationSchema = "qivision.install-operation/v1";
    private readonly ExportVerifier _verifier;
    private readonly Func<DateTimeOffset> _utcNow;

    private ImmutableProductInstaller(string root, ExportVerifier verifier, Func<DateTimeOffset> utcNow)
    {
        Root = root;
        _verifier = verifier;
        _utcNow = utcNow;
    }

    public string Root { get; }

    public static async ValueTask<ImmutableProductInstaller> CreateAsync(
        string newRoot,
        CancellationToken cancellationToken = default,
        Func<DateTimeOffset>? utcNow = null,
        ReadOnlyMemory<byte>? initialTrustRoot = null)
    {
        var root = FileSafety.NormalizeNewRoot(newRoot);
        try
        {
            Directory.CreateDirectory(root);
            FileSafety.RejectReparse(new DirectoryInfo(root));
            Directory.CreateDirectory(FileSafety.ResolveContained(root, "products"));
            Directory.CreateDirectory(FileSafety.ResolveContained(root, "operations"));
            var clock = utcNow ?? (() => DateTimeOffset.UtcNow);
            var trust = initialTrustRoot is null
                ? null
                : await LocalArtifactTrustPolicyVerifier.BootstrapAsync(root, initialTrustRoot.Value, clock, cancellationToken).ConfigureAwait(false);
            var marker = CanonicalJson.Canonicalize(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object?>
            {
                ["schema"] = RootSchema
            }));
            await WriteNewThroughAsync(FileSafety.ResolveContained(root, RootMarkerName), marker, cancellationToken).ConfigureAwait(false);
            return new ImmutableProductInstaller(root, trust is null ? new ExportVerifier() : new ExportVerifier(trust), clock);
        }
        catch (LifecycleException) { throw; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LifecycleException(LifecycleErrorCodes.IoFailure, "The lifecycle root could not be initialized.", exception);
        }
    }

    public static async ValueTask<ImmutableProductInstaller> OpenAsync(
        string existingRoot,
        CancellationToken cancellationToken = default,
        Func<DateTimeOffset>? utcNow = null)
    {
        var root = FileSafety.NormalizeExistingRoot(existingRoot);
        try
        {
            var markerPath = FileSafety.ResolveContained(root, RootMarkerName);
            FileSafety.RejectReparse(new FileInfo(markerPath));
            var marker = await File.ReadAllBytesAsync(markerPath, cancellationToken).ConfigureAwait(false);
            var canonical = CanonicalJson.Canonicalize(marker);
            if (!canonical.AsSpan().SequenceEqual(marker)) throw FileSafety.Integrity("Lifecycle root marker is not canonical.");
            using var document = JsonDocument.Parse(canonical);
            var properties = document.RootElement.EnumerateObject().ToArray();
            if (properties.Length != 1 || properties[0].Name != "schema" || properties[0].Value.GetString() != RootSchema)
                throw FileSafety.Integrity("Lifecycle root marker is invalid.");
            FileSafety.RejectReparse(new DirectoryInfo(FileSafety.ResolveContained(root, "products")));
            FileSafety.RejectReparse(new DirectoryInfo(FileSafety.ResolveContained(root, "operations")));
            var clock = utcNow ?? (() => DateTimeOffset.UtcNow);
            var trust = await LocalArtifactTrustPolicyVerifier.OpenOrNullAsync(root, clock, cancellationToken).ConfigureAwait(false);
            return new ImmutableProductInstaller(root, trust is null ? new ExportVerifier() : new ExportVerifier(trust), clock);
        }
        catch (LifecycleException) { throw; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new LifecycleException(LifecycleErrorCodes.IntegrityFailure, "Lifecycle root validation failed.", exception);
        }
    }

    public async ValueTask<InstallResult> InstallAsync(
        string sourceDirectory,
        CancellationToken cancellationToken = default,
        InstallCrashPoint crashPoint = InstallCrashPoint.None)
    {
        try
        {
            return await InstallCoreAsync(sourceDirectory, cancellationToken, crashPoint).ConfigureAwait(false);
        }
        catch (LifecycleException) { throw; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LifecycleException(LifecycleErrorCodes.IoFailure, "The immutable install file operation failed.", exception);
        }
    }

    public LocalArtifactTrustState? DescribeLocalTrust() => _verifier.DescribeLocalTrust();

    public ValueTask<ArtifactTrustUpdateResult> ApplyTrustUpdateAsync(
        ReadOnlyMemory<byte> trustUpdateBytes,
        CancellationToken cancellationToken = default) =>
        _verifier.ApplyTrustUpdateAsync(trustUpdateBytes, cancellationToken);

    private async ValueTask<InstallResult> InstallCoreAsync(
        string sourceDirectory,
        CancellationToken cancellationToken,
        InstallCrashPoint crashPoint)
    {
        RejectSourceInsideRoot(sourceDirectory);
        var export = await _verifier.VerifyAsync(sourceDirectory, cancellationToken).ConfigureAwait(false);
        var operationId = ComputeOperationId(export);
        var productRoot = FileSafety.ResolveContained(Root, "products", FileSafety.SafeId(export.ProductId, "product_id"));
        var versionsRoot = FileSafety.ResolveContained(productRoot, "versions");
        FileSafety.EnsureSafeDirectoryChain(Root, versionsRoot);
        var versionPath = FileSafety.ResolveContained(versionsRoot, FileSafety.SafeId(export.DistributionId, "distribution_id"));
        var pendingPath = FileSafety.ResolveContained(productRoot, ".install-" + operationId + ".pending");
        var operationPath = FileSafety.ResolveContained(Root, "operations", operationId + ".json");
        var lockPath = FileSafety.ResolveContained(Root, "operations", operationId + ".lock");

        await using var operationLock = await AcquireLockAsync(lockPath, cancellationToken).ConfigureAwait(false);
        var existingOperation = await ReadOperationOrNullAsync(operationPath, cancellationToken).ConfigureAwait(false);
        if (existingOperation is not null) ValidateOperationIdentity(existingOperation, operationId, export);
        var replayed = existingOperation is not null || Directory.Exists(versionPath);
        var operation = existingOperation ?? new InstallOperation(
            OperationSchema,
            operationId,
            export.ProductId,
            export.DistributionId,
            export.TreeDigest,
            InstallOperationState.Started,
            NormalizeUtc(_utcNow()),
            null);
        if (existingOperation is null)
            await WriteNewThroughAsync(operationPath, WriteOperation(operation), cancellationToken).ConfigureAwait(false);

        if (operation.State == InstallOperationState.Completed)
        {
            var installed = await VerifyInstalledCoreAsync(versionPath, export, cancellationToken).ConfigureAwait(false);
            return new InstallResult(operationId, installed, true);
        }

        if (Directory.Exists(versionPath))
        {
            var installed = await VerifyInstalledCoreAsync(versionPath, export, cancellationToken).ConfigureAwait(false);
            if (crashPoint == InstallCrashPoint.AfterVersionVisible) throw new InjectedLifecycleCrashException(nameof(InstallCrashPoint.AfterVersionVisible));
            await FinalizeOperationAsync(operationPath, operation, cancellationToken).ConfigureAwait(false);
            return new InstallResult(operationId, installed, replayed);
        }

        if (!Directory.Exists(pendingPath)) Directory.CreateDirectory(pendingPath);
        FileSafety.RejectReparse(new DirectoryInfo(pendingPath));
        foreach (var item in export.Files.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            var target = FileSafety.ResolveContained(pendingPath, item.Key.Replace('/', Path.DirectorySeparatorChar));
            var parent = Directory.GetParent(target) ?? throw FileSafety.Invalid("An installed file has no parent.");
            FileSafety.EnsureSafeDirectoryChain(pendingPath, parent.FullName);
            await WriteExactReplayAsync(target, item.Value, cancellationToken).ConfigureAwait(false);
        }
        await VerifyInstalledCoreAsync(pendingPath, export, cancellationToken).ConfigureAwait(false);
        if (crashPoint == InstallCrashPoint.BeforeVersionVisible) throw new InjectedLifecycleCrashException(nameof(InstallCrashPoint.BeforeVersionVisible));

        try
        {
            Directory.Move(pendingPath, versionPath);
        }
        catch (IOException) when (Directory.Exists(versionPath))
        {
            await VerifyInstalledCoreAsync(versionPath, export, cancellationToken).ConfigureAwait(false);
        }
        var result = await VerifyInstalledCoreAsync(versionPath, export, cancellationToken).ConfigureAwait(false);
        if (crashPoint == InstallCrashPoint.AfterVersionVisible) throw new InjectedLifecycleCrashException(nameof(InstallCrashPoint.AfterVersionVisible));
        await FinalizeOperationAsync(operationPath, operation, cancellationToken).ConfigureAwait(false);
        return new InstallResult(operationId, result, replayed);
    }

    public async ValueTask<InstalledVersion> VerifyInstalledAsync(
        string productId,
        string distributionId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await VerifyInstalledPublicCoreAsync(productId, distributionId, cancellationToken).ConfigureAwait(false);
        }
        catch (LifecycleException) { throw; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LifecycleException(LifecycleErrorCodes.IoFailure, "Installed version verification could not read local files.", exception);
        }
    }

    private async ValueTask<InstalledVersion> VerifyInstalledPublicCoreAsync(
        string productId,
        string distributionId,
        CancellationToken cancellationToken)
    {
        var versionPath = VersionPath(productId, distributionId);
        if (!Directory.Exists(versionPath)) throw FileSafety.NotFound("The installed version does not exist.");
        var export = await _verifier.VerifyAsync(versionPath, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(export.ProductId, productId, StringComparison.Ordinal) ||
            !string.Equals(export.DistributionId, distributionId, StringComparison.Ordinal))
            throw FileSafety.Integrity("Installed version path and content identities do not agree.");
        return ToInstalled(export, versionPath);
    }

    public async ValueTask<IReadOnlyList<InstalledVersion>> ListAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await ListCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (LifecycleException) { throw; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LifecycleException(LifecycleErrorCodes.IoFailure, "Installed version listing could not read local files.", exception);
        }
    }

    private async ValueTask<IReadOnlyList<InstalledVersion>> ListCoreAsync(CancellationToken cancellationToken)
    {
        var products = FileSafety.ResolveContained(Root, "products");
        var results = new List<InstalledVersion>();
        foreach (var productDirectory in Directory.EnumerateDirectories(products).OrderBy(path => path, StringComparer.Ordinal))
        {
            FileSafety.RejectReparse(new DirectoryInfo(productDirectory));
            var productId = Path.GetFileName(productDirectory);
            FileSafety.SafeId(productId, "product_id");
            var versions = Path.Combine(productDirectory, "versions");
            if (!Directory.Exists(versions)) continue;
            FileSafety.RejectReparse(new DirectoryInfo(versions));
            foreach (var version in Directory.EnumerateDirectories(versions).OrderBy(path => path, StringComparer.Ordinal))
            {
                FileSafety.RejectReparse(new DirectoryInfo(version));
                results.Add(await VerifyInstalledAsync(productId, Path.GetFileName(version), cancellationToken).ConfigureAwait(false));
            }
        }
        return results.OrderBy(item => item.ProductId, StringComparer.Ordinal)
            .ThenBy(item => item.DistributionId, StringComparer.Ordinal).ToArray();
    }

    public string VersionPath(string productId, string distributionId) =>
        FileSafety.ResolveContained(Root, "products", FileSafety.SafeId(productId, "product_id"), "versions", FileSafety.SafeId(distributionId, "distribution_id"));

    private async ValueTask<InstalledVersion> VerifyInstalledCoreAsync(
        string path,
        VerifiedExport expected,
        CancellationToken cancellationToken)
    {
        var actual = await _verifier.VerifyAsync(path, cancellationToken).ConfigureAwait(false);
        if (actual != expected &&
            (!string.Equals(actual.ProductId, expected.ProductId, StringComparison.Ordinal) ||
             !string.Equals(actual.DistributionId, expected.DistributionId, StringComparison.Ordinal) ||
             !string.Equals(actual.CandidateId, expected.CandidateId, StringComparison.Ordinal) ||
             !string.Equals(actual.TreeDigest, expected.TreeDigest, StringComparison.Ordinal)))
            throw FileSafety.Conflict("An existing version directory has different verified bytes.");
        return ToInstalled(actual, path);
    }

    private static InstalledVersion ToInstalled(VerifiedExport export, string path) => new(
        export.ProductId,
        export.ProductVersion,
        export.DistributionId,
        export.CandidateId,
        export.ReleaseKey,
        export.PublicationId,
        export.TreeDigest,
        export.ExecutablePaths,
        path);

    private static string ComputeOperationId(VerifiedExport export)
    {
        var projection = new JsonObject
        {
            ["schema"] = "qivision.install-request/v1",
            ["product_id"] = export.ProductId,
            ["distribution_id"] = export.DistributionId,
            ["source_tree_digest"] = export.TreeDigest
        };
        var digest = SHA256.HashData(CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(projection.ToJsonString())));
        return "install-sha256-" + Convert.ToHexStringLower(digest);
    }

    private static byte[] WriteOperation(InstallOperation operation)
    {
        var node = new JsonObject
        {
            ["schema"] = operation.Schema,
            ["operation_id"] = operation.OperationId,
            ["product_id"] = operation.ProductId,
            ["distribution_id"] = operation.DistributionId,
            ["source_tree_digest"] = operation.SourceTreeDigest,
            ["state"] = operation.State == InstallOperationState.Started ? "started" : "completed",
            ["started_utc"] = operation.StartedUtc.UtcDateTime.ToString("O"),
            ["completed_utc"] = operation.CompletedUtc?.UtcDateTime.ToString("O")
        };
        return CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString()));
    }

    private static async ValueTask<InstallOperation?> ReadOperationOrNullAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path)) return null;
        FileSafety.RejectReparse(new FileInfo(path));
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        var canonical = CanonicalJson.Canonicalize(bytes);
        if (!canonical.AsSpan().SequenceEqual(bytes)) throw FileSafety.Integrity("Install operation is not canonical.");
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        var expected = new HashSet<string>(["schema", "operation_id", "product_id", "distribution_id", "source_tree_digest", "state", "started_utc", "completed_utc"], StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in root.EnumerateObject()) if (!seen.Add(property.Name) || !expected.Contains(property.Name)) throw FileSafety.Integrity("Install operation has unknown or duplicate fields.");
        if (!seen.SetEquals(expected)) throw FileSafety.Integrity("Install operation is missing required fields.");
        var stateText = root.GetProperty("state").GetString();
        var state = stateText switch
        {
            "started" => InstallOperationState.Started,
            "completed" => InstallOperationState.Completed,
            _ => throw FileSafety.Integrity("Install operation state is invalid.")
        };
        var completed = root.GetProperty("completed_utc");
        var operation = new InstallOperation(
            root.GetProperty("schema").GetString() ?? string.Empty,
            root.GetProperty("operation_id").GetString() ?? string.Empty,
            root.GetProperty("product_id").GetString() ?? string.Empty,
            root.GetProperty("distribution_id").GetString() ?? string.Empty,
            root.GetProperty("source_tree_digest").GetString() ?? string.Empty,
            state,
            ParseUtc(root.GetProperty("started_utc").GetString()),
            completed.ValueKind == JsonValueKind.Null ? null : ParseUtc(completed.GetString()));
        if (operation.Schema != OperationSchema ||
            (operation.State == InstallOperationState.Started) != (operation.CompletedUtc is null))
            throw FileSafety.Integrity("Install operation lifecycle fields are inconsistent.");
        return operation;
    }

    private static void ValidateOperationIdentity(InstallOperation operation, string operationId, VerifiedExport export)
    {
        if (operation.OperationId != operationId || operation.ProductId != export.ProductId ||
            operation.DistributionId != export.DistributionId || operation.SourceTreeDigest != export.TreeDigest)
            throw FileSafety.Integrity("Install operation identity was rebound.");
    }

    private async ValueTask FinalizeOperationAsync(string path, InstallOperation started, CancellationToken cancellationToken)
    {
        var completed = started with { State = InstallOperationState.Completed, CompletedUtc = NormalizeUtc(_utcNow()) };
        var temporary = path + ".finalize-" + Guid.NewGuid().ToString("N");
        await WriteNewThroughAsync(temporary, WriteOperation(completed), cancellationToken).ConfigureAwait(false);
        File.Move(temporary, path, true);
        var reread = await ReadOperationOrNullAsync(path, cancellationToken).ConfigureAwait(false);
        if (reread != completed) throw FileSafety.Integrity("Install operation finalization was not durable and exact.");
    }

    private static async ValueTask WriteExactReplayAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        if (File.Exists(path))
        {
            FileSafety.RejectReparse(new FileInfo(path));
            var existing = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            if (!existing.AsSpan().SequenceEqual(bytes.Span)) throw FileSafety.Conflict("Pending install evidence contains different bytes.");
            return;
        }
        await WriteNewThroughAsync(path, bytes, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask WriteNewThroughAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Flush(flushToDisk: true);
    }

    private static async ValueTask<FileStream> AcquireLockAsync(string path, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (File.Exists(path)) FileSafety.RejectReparse(new FileInfo(path));
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.WriteThrough);
            }
            catch (IOException exception) when (IsLockContention(exception))
            {
                await Task.Delay(10, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static bool IsLockContention(IOException exception)
    {
        var nativeCode = exception.HResult & 0xFFFF;
        return nativeCode is 11 or 13 or 32 or 33;
    }

    private void RejectSourceInsideRoot(string sourceDirectory)
    {
        var source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourceDirectory));
        var prefix = Root + Path.DirectorySeparatorChar;
        if (source.Equals(Root, StringComparison.OrdinalIgnoreCase) || source.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw FileSafety.Invalid("Install source must be outside the managed lifecycle root.");
    }

    private static DateTimeOffset ParseUtc(string? value)
    {
        if (!DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var parsed) || parsed.Offset != TimeSpan.Zero)
            throw FileSafety.Integrity("Install operation timestamp is invalid.");
        return parsed;
    }

    private static DateTimeOffset NormalizeUtc(DateTimeOffset value)
    {
        if (value.Offset != TimeSpan.Zero) throw FileSafety.Invalid("Lifecycle clock must return UTC.");
        return value;
    }
}

public sealed class InjectedLifecycleCrashException(string point) : Exception(point);
