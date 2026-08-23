using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace QiVision.ProductLifecycle;

public sealed class ProductActivationManager
{
    private const string StatusSchema = "qivision.product-activation-status/v1";
    private const string PointerSchema = "qivision.product-activation/v1";
    private const string OperationSchema = "qivision.activation-operation/v1";
    private const long MaxSafeGeneration = 9_007_199_254_740_991;
    private readonly ImmutableProductInstaller _installer;
    private readonly Func<DateTimeOffset> _utcNow;

    private ProductActivationManager(ImmutableProductInstaller installer, Func<DateTimeOffset> utcNow)
    {
        _installer = installer;
        _utcNow = utcNow;
    }

    public string Root => _installer.Root;

    public static async ValueTask<ProductActivationManager> OpenAsync(
        string root,
        CancellationToken cancellationToken = default,
        Func<DateTimeOffset>? utcNow = null) =>
        new(await ImmutableProductInstaller.OpenAsync(root, cancellationToken, utcNow).ConfigureAwait(false),
            utcNow ?? (() => DateTimeOffset.UtcNow));

    public ValueTask<ActivationResult> ActivateAsync(
        string productId,
        string distributionId,
        CancellationToken cancellationToken = default,
        ActivationCrashPoint crashPoint = ActivationCrashPoint.None) =>
        SwitchAsync("activate", productId, distributionId, requireCurrent: false, cancellationToken, crashPoint);

    public ValueTask<ActivationResult> RollbackAsync(
        string productId,
        string distributionId,
        CancellationToken cancellationToken = default,
        ActivationCrashPoint crashPoint = ActivationCrashPoint.None) =>
        SwitchAsync("rollback", productId, distributionId, requireCurrent: true, cancellationToken, crashPoint);

    public async ValueTask<ProductActivationStatus> GetStatusAsync(
        string productId,
        CancellationToken cancellationToken = default)
    {
        productId = FileSafety.SafeId(productId, "product_id");
        try
        {
            var pointer = await ReadPointerOrNullAsync(productId, cancellationToken).ConfigureAwait(false);
            if (pointer is null)
            {
                return new ProductActivationStatus(StatusSchema, productId, ActivationState.Inactive, null, null);
            }
            var active = await VerifyPointerAsync(pointer, cancellationToken).ConfigureAwait(false);
            return new ProductActivationStatus(StatusSchema, productId, ActivationState.Active, active, null);
        }
        catch (LifecycleException exception) when (exception.Code is LifecycleErrorCodes.IntegrityFailure or LifecycleErrorCodes.NotFound)
        {
            return new ProductActivationStatus(StatusSchema, productId, ActivationState.Degraded, null, "active_version_invalid");
        }
    }

    public async ValueTask<ActiveProductVersion> GetRequiredActiveAsync(
        string productId,
        CancellationToken cancellationToken = default)
    {
        productId = FileSafety.SafeId(productId, "product_id");
        var pointer = await ReadPointerOrNullAsync(productId, cancellationToken).ConfigureAwait(false)
            ?? throw FileSafety.NotFound("The product has no active version.");
        return await VerifyPointerAsync(pointer, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<ActivationResult> SwitchAsync(
        string action,
        string productId,
        string distributionId,
        bool requireCurrent,
        CancellationToken cancellationToken,
        ActivationCrashPoint crashPoint)
    {
        try
        {
            productId = FileSafety.SafeId(productId, "product_id");
            distributionId = FileSafety.SafeId(distributionId, "distribution_id");
            var target = await _installer.VerifyInstalledAsync(productId, distributionId, cancellationToken).ConfigureAwait(false);
            var productRoot = FileSafety.ResolveContained(Root, "products", productId);
            FileSafety.EnsureSafeDirectoryChain(Root, productRoot);
            var lockPath = FileSafety.ResolveContained(productRoot, "activation.lock");
            await using var writeLock = await AcquireLockAsync(lockPath, cancellationToken).ConfigureAwait(false);

            var current = await ReadPointerOrNullAsync(productId, cancellationToken).ConfigureAwait(false);
            if (current is not null)
            {
                _ = await VerifyPointerAsync(current, cancellationToken).ConfigureAwait(false);
                if (string.Equals(current.DistributionId, distributionId, StringComparison.Ordinal))
                {
                    await CompletePointerOperationAsync(current, cancellationToken).ConfigureAwait(false);
                    return new ActivationResult(current.OperationId,
                        await VerifyPointerAsync(current, cancellationToken).ConfigureAwait(false), true);
                }
            }
            else if (requireCurrent)
            {
                throw FileSafety.Invalid("Rollback requires an existing active version.");
            }

            var previousGeneration = current?.Generation ?? 0;
            if (previousGeneration >= MaxSafeGeneration)
                throw FileSafety.Integrity("Activation generation is exhausted and cannot be reused.");
            var generation = checked(previousGeneration + 1);
            var operationId = ComputeOperationId(action, productId, current?.DistributionId, previousGeneration, target);
            var operationPath = OperationPath(operationId);
            var operation = await ReadOperationOrNullAsync(operationPath, cancellationToken).ConfigureAwait(false)
                ?? new ActivationOperation(
                    OperationSchema, operationId, action, productId, current?.DistributionId, previousGeneration,
                    target.DistributionId, target.TreeDigest, generation, false, NormalizeUtc(_utcNow()), null);
            ValidateOperation(operation, action, productId, current, target, generation);
            if (!File.Exists(operationPath))
                await WriteNewThroughAsync(operationPath, WriteOperation(operation), cancellationToken).ConfigureAwait(false);

            if (crashPoint == ActivationCrashPoint.BeforePointerVisible)
                throw new InjectedLifecycleCrashException(nameof(ActivationCrashPoint.BeforePointerVisible));

            var pointer = new ActivationPointer(
                PointerSchema, productId, target.DistributionId, target.CandidateId, target.TreeDigest,
                generation, operationId, operation.StartedUtc);
            await ReplacePointerAsync(PointerPath(productId), pointer, cancellationToken).ConfigureAwait(false);
            var visible = await ReadPointerOrNullAsync(productId, cancellationToken).ConfigureAwait(false)
                ?? throw FileSafety.Integrity("The activation pointer was not visible after replacement.");
            var active = await VerifyPointerAsync(visible, cancellationToken).ConfigureAwait(false);
            if (crashPoint == ActivationCrashPoint.AfterPointerVisible)
                throw new InjectedLifecycleCrashException(nameof(ActivationCrashPoint.AfterPointerVisible));
            await FinalizeOperationAsync(operationPath, operation, cancellationToken).ConfigureAwait(false);
            return new ActivationResult(operationId, active, false);
        }
        catch (LifecycleException) { throw; }
        catch (InjectedLifecycleCrashException) { throw; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LifecycleException(LifecycleErrorCodes.IoFailure, "The activation file operation failed.", exception);
        }
    }

    private async ValueTask CompletePointerOperationAsync(ActivationPointer pointer, CancellationToken cancellationToken)
    {
        var path = OperationPath(pointer.OperationId);
        var operation = await ReadOperationOrNullAsync(path, cancellationToken).ConfigureAwait(false)
            ?? throw FileSafety.Integrity("The active pointer has no matching activation operation.");
        var target = await _installer.VerifyInstalledAsync(
            pointer.ProductId, pointer.DistributionId, cancellationToken).ConfigureAwait(false);
        ValidatePointerOperation(pointer, operation, target);
        if (!operation.Completed)
            await FinalizeOperationAsync(path, operation, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<ActiveProductVersion> VerifyPointerAsync(
        ActivationPointer pointer,
        CancellationToken cancellationToken)
    {
        if (pointer.Schema != PointerSchema || pointer.Generation < 1 || pointer.Generation > MaxSafeGeneration ||
            pointer.ActivatedUtc.Offset != TimeSpan.Zero)
            throw FileSafety.Integrity("The active pointer fields are invalid.");
        var version = await _installer.VerifyInstalledAsync(
            pointer.ProductId, pointer.DistributionId, cancellationToken).ConfigureAwait(false);
        if (version.CandidateId != pointer.CandidateId || version.TreeDigest != pointer.TreeDigest)
            throw FileSafety.Integrity("The active pointer does not bind the verified installed version.");
        var operation = await ReadOperationOrNullAsync(OperationPath(pointer.OperationId), cancellationToken).ConfigureAwait(false)
            ?? throw FileSafety.Integrity("The active pointer has no matching activation operation.");
        ValidatePointerOperation(pointer, operation, version);
        return new ActiveProductVersion(
            pointer.ProductId, pointer.DistributionId, pointer.CandidateId, pointer.TreeDigest,
            pointer.Generation, pointer.OperationId, pointer.ActivatedUtc, version);
    }

    private static void ValidatePointerOperation(
        ActivationPointer pointer,
        ActivationOperation operation,
        InstalledVersion target)
    {
        if (operation.Action is not ("activate" or "rollback") ||
            operation.OperationId != pointer.OperationId || operation.ProductId != pointer.ProductId ||
            operation.TargetDistributionId != pointer.DistributionId || operation.TargetTreeDigest != pointer.TreeDigest ||
            operation.Generation != pointer.Generation || operation.PreviousGeneration != pointer.Generation - 1 ||
            operation.OperationId != ComputeOperationId(
                operation.Action, operation.ProductId, operation.PreviousDistributionId,
                operation.PreviousGeneration, target))
            throw FileSafety.Integrity("The active pointer and activation operation disagree.");
    }

    private async ValueTask<ActivationPointer?> ReadPointerOrNullAsync(
        string productId,
        CancellationToken cancellationToken)
    {
        var path = PointerPath(productId);
        if (!File.Exists(path)) return null;
        FileSafety.RejectReparse(new FileInfo(path));
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        var node = ReadCanonicalObject(bytes, [
            "schema", "product_id", "distribution_id", "candidate_id", "tree_digest",
            "generation", "operation_id", "activated_utc"]);
        var pointer = new ActivationPointer(
            String(node, "schema"), String(node, "product_id"), String(node, "distribution_id"),
            String(node, "candidate_id"), String(node, "tree_digest"), node["generation"]!.GetValue<long>(),
            String(node, "operation_id"), ParseUtc(String(node, "activated_utc")));
        if (pointer.ProductId != productId || !pointer.OperationId.StartsWith("activation-sha256-", StringComparison.Ordinal))
            throw FileSafety.Integrity("The active pointer identity is invalid.");
        return pointer;
    }

    private static async ValueTask ReplacePointerAsync(
        string path,
        ActivationPointer pointer,
        CancellationToken cancellationToken)
    {
        var temporary = path + ".replace-" + Guid.NewGuid().ToString("N");
        await WriteNewThroughAsync(temporary, WritePointer(pointer), cancellationToken).ConfigureAwait(false);
        File.Move(temporary, path, overwrite: true);
    }

    private static async ValueTask<ActivationOperation?> ReadOperationOrNullAsync(
        string path,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(path)) return null;
        FileSafety.RejectReparse(new FileInfo(path));
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        var node = ReadCanonicalObject(bytes, [
            "schema", "operation_id", "action", "product_id", "previous_distribution_id",
            "previous_generation", "target_distribution_id", "target_tree_digest", "generation",
            "state", "started_utc", "completed_utc"]);
        var completedNode = node["completed_utc"];
        var operation = new ActivationOperation(
            String(node, "schema"), String(node, "operation_id"), String(node, "action"),
            String(node, "product_id"), NullableString(node, "previous_distribution_id"),
            node["previous_generation"]!.GetValue<long>(), String(node, "target_distribution_id"),
            String(node, "target_tree_digest"), node["generation"]!.GetValue<long>(),
            String(node, "state") switch { "started" => false, "completed" => true, _ => throw FileSafety.Integrity("Activation operation state is invalid.") },
            ParseUtc(String(node, "started_utc")),
            completedNode is null ? null : ParseUtc(completedNode.GetValue<string>()));
        if (operation.Schema != OperationSchema || operation.Completed != (operation.CompletedUtc is not null))
            throw FileSafety.Integrity("Activation operation lifecycle fields are inconsistent.");
        return operation;
    }

    private static void ValidateOperation(
        ActivationOperation operation,
        string action,
        string productId,
        ActivationPointer? previous,
        InstalledVersion target,
        long generation)
    {
        if (operation.OperationId != ComputeOperationId(action, productId, previous?.DistributionId,
                previous?.Generation ?? 0, target) ||
            operation.Action != action || operation.ProductId != productId ||
            operation.PreviousDistributionId != previous?.DistributionId ||
            operation.PreviousGeneration != (previous?.Generation ?? 0) ||
            operation.TargetDistributionId != target.DistributionId ||
            operation.TargetTreeDigest != target.TreeDigest || operation.Generation != generation)
            throw FileSafety.Integrity("Activation operation identity was rebound.");
    }

    private async ValueTask FinalizeOperationAsync(
        string path,
        ActivationOperation operation,
        CancellationToken cancellationToken)
    {
        if (operation.Completed) return;
        var completed = operation with { Completed = true, CompletedUtc = NormalizeUtc(_utcNow()) };
        var temporary = path + ".finalize-" + Guid.NewGuid().ToString("N");
        await WriteNewThroughAsync(temporary, WriteOperation(completed), cancellationToken).ConfigureAwait(false);
        File.Move(temporary, path, overwrite: true);
    }

    private static string ComputeOperationId(
        string action,
        string productId,
        string? previousDistributionId,
        long previousGeneration,
        InstalledVersion target)
    {
        var node = new JsonObject
        {
            ["schema"] = "qivision.activation-request/v1",
            ["action"] = action,
            ["product_id"] = productId,
            ["previous_distribution_id"] = previousDistributionId,
            ["previous_generation"] = previousGeneration,
            ["target_distribution_id"] = target.DistributionId,
            ["target_tree_digest"] = target.TreeDigest
        };
        return "activation-sha256-" + Convert.ToHexStringLower(
            SHA256.HashData(CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString()))));
    }

    private string PointerPath(string productId) =>
        FileSafety.ResolveContained(Root, "products", productId, "activation.json");

    private string OperationPath(string operationId) =>
        FileSafety.ResolveContained(Root, "operations", FileSafety.SafeId(operationId, "operation_id") + ".json");

    private static byte[] WritePointer(ActivationPointer value) => Canonical(new JsonObject
    {
        ["schema"] = value.Schema,
        ["product_id"] = value.ProductId,
        ["distribution_id"] = value.DistributionId,
        ["candidate_id"] = value.CandidateId,
        ["tree_digest"] = value.TreeDigest,
        ["generation"] = value.Generation,
        ["operation_id"] = value.OperationId,
        ["activated_utc"] = value.ActivatedUtc.UtcDateTime.ToString("O")
    });

    private static byte[] WriteOperation(ActivationOperation value) => Canonical(new JsonObject
    {
        ["schema"] = value.Schema,
        ["operation_id"] = value.OperationId,
        ["action"] = value.Action,
        ["product_id"] = value.ProductId,
        ["previous_distribution_id"] = value.PreviousDistributionId,
        ["previous_generation"] = value.PreviousGeneration,
        ["target_distribution_id"] = value.TargetDistributionId,
        ["target_tree_digest"] = value.TargetTreeDigest,
        ["generation"] = value.Generation,
        ["state"] = value.Completed ? "completed" : "started",
        ["started_utc"] = value.StartedUtc.UtcDateTime.ToString("O"),
        ["completed_utc"] = value.CompletedUtc?.UtcDateTime.ToString("O")
    });

    private static JsonObject ReadCanonicalObject(byte[] bytes, IReadOnlyCollection<string> expected)
    {
        try
        {
            var canonical = CanonicalJson.Canonicalize(bytes);
            if (!canonical.AsSpan().SequenceEqual(bytes)) throw FileSafety.Integrity("Lifecycle state is not canonical.");
            var node = JsonNode.Parse(bytes)?.AsObject() ?? throw FileSafety.Integrity("Lifecycle state is empty.");
            if (node.Count != expected.Count || node.Any(item => !expected.Contains(item.Key, StringComparer.Ordinal)))
                throw FileSafety.Integrity("Lifecycle state has missing or unknown fields.");
            return node;
        }
        catch (LifecycleException) { throw; }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException or OverflowException)
        {
            throw new LifecycleException(LifecycleErrorCodes.IntegrityFailure, "Lifecycle state is malformed.", exception);
        }
    }

    private static string String(JsonObject node, string name) =>
        node[name]?.GetValue<string>() ?? throw FileSafety.Integrity(name + " is missing.");

    private static string? NullableString(JsonObject node, string name) => node[name] is null ? null : node[name]!.GetValue<string>();

    private static byte[] Canonical(JsonObject node) =>
        CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString()));

    private static DateTimeOffset ParseUtc(string value)
    {
        if (!DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind, out var parsed) || parsed.Offset != TimeSpan.Zero)
            throw FileSafety.Integrity("Activation timestamp is invalid.");
        return parsed;
    }

    private static DateTimeOffset NormalizeUtc(DateTimeOffset value)
    {
        if (value.Offset != TimeSpan.Zero) throw FileSafety.Invalid("Lifecycle clock must return UTC.");
        return value;
    }

    private static async ValueTask WriteNewThroughAsync(
        string path,
        ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken)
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
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1,
                    FileOptions.WriteThrough);
            }
            catch (IOException exception) when ((exception.HResult & 0xFFFF) is 11 or 13 or 32 or 33)
            {
                await Task.Delay(10, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private sealed record ActivationPointer(
        string Schema,
        string ProductId,
        string DistributionId,
        string CandidateId,
        string TreeDigest,
        long Generation,
        string OperationId,
        DateTimeOffset ActivatedUtc);

    private sealed record ActivationOperation(
        string Schema,
        string OperationId,
        string Action,
        string ProductId,
        string? PreviousDistributionId,
        long PreviousGeneration,
        string TargetDistributionId,
        string TargetTreeDigest,
        long Generation,
        bool Completed,
        DateTimeOffset StartedUtc,
        DateTimeOffset? CompletedUtc);
}
