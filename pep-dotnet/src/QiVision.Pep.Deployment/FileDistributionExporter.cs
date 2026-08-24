using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Domain.Canonicalization;
using QiVision.Pep.Package;
using System.Text;
using System.Text.Json.Nodes;

namespace QiVision.Pep.Deployment;

/// <summary>
/// File-system adapter for the first-phase explicit export use case. It consumes an exact public
/// binding plus sealed Candidate bytes, verifies the frozen package identity chain, materializes
/// into a sibling temporary directory, flushes and rereads every file, and exposes the directory
/// with one same-volume rename. It never publishes, repackages, resigns, overwrites, merges, or
/// recursively deletes a destination.
/// </summary>
public sealed class FileDistributionExporter : IDistributionExporter
{
    private const string ManifestPath = "distribution-manifest.json";
    private const string PublicationSidecarPath = "publication-binding.json";
    private const string SignatureEnvelopePath = "signature-envelope.json";
    private readonly IDistributionSignatureEnvelopeProvider? _signatureEnvelopeProvider;

    public FileDistributionExporter(IDistributionSignatureEnvelopeProvider? signatureEnvelopeProvider = null) =>
        _signatureEnvelopeProvider = signatureEnvelopeProvider;

    public async ValueTask<DistributionExportResult> ExportAsync(
        DistributionExportRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Binding);
        ArgumentNullException.ThrowIfNull(request.Candidate);

        try
        {
            var destination = NormalizeDestination(request.DestinationDirectory);
            ValidateBinding(request.Binding, request.Candidate);
            var verified = ReadAndCrossCheck(request.Binding, request.Candidate);
            var expected = await BuildExpectedFilesAsync(request.Binding, verified, cancellationToken).ConfigureAwait(false);

            if (File.Exists(destination))
            {
                throw Conflict("The export destination is an existing file.");
            }
            if (Directory.Exists(destination))
            {
                await VerifyExistingAsync(destination, expected, cancellationToken).ConfigureAwait(false);
                return Result(request.Binding, verified, destination);
            }

            var parent = Directory.GetParent(destination)
                ?? throw Invalid("The export destination must have a parent directory.");
            if (!parent.Exists)
            {
                throw Invalid("The export destination parent directory does not exist.");
            }
            RejectReparseAncestors(parent);

            var leaf = Path.GetFileName(destination);
            if (string.IsNullOrWhiteSpace(leaf))
            {
                throw Invalid("The export destination cannot be a volume root.");
            }
            var temporary = Path.Combine(
                parent.FullName,
                "." + leaf + ".qivision-export-" + Guid.NewGuid().ToString("N") + ".pending");
            Directory.CreateDirectory(temporary);
            RejectReparse(new DirectoryInfo(temporary));

            foreach (var item in expected.OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                await WriteVerifiedAsync(temporary, item.Key, item.Value, cancellationToken).ConfigureAwait(false);
            }
            await VerifyExistingAsync(temporary, expected, cancellationToken).ConfigureAwait(false);

            try
            {
                Directory.Move(temporary, destination);
            }
            catch (IOException) when (Directory.Exists(destination))
            {
                // A concurrent exact replay may have won the atomic visibility race. The loser
                // accepts only byte-identical output; its own pending directory remains evidence.
                await VerifyExistingAsync(destination, expected, cancellationToken).ConfigureAwait(false);
            }

            await VerifyExistingAsync(destination, expected, cancellationToken).ConfigureAwait(false);
            return Result(request.Binding, verified, destination);
        }
        catch (DistributionExportException)
        {
            throw;
        }
        catch (PackageException exception)
        {
            throw new DistributionExportException(
                DistributionExportErrorCodes.IntegrityFailure,
                "The sealed Candidate failed package verification: " + exception.Message);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            throw new DistributionExportException(
                DistributionExportErrorCodes.IoFailure,
                "The export file operation failed: " + exception.Message);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new DistributionExportException(
                DistributionExportErrorCodes.InvalidRequest,
                "The export destination is invalid: " + exception.Message);
        }
    }

    private static string NormalizeDestination(string destination)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        if (!Path.IsPathFullyQualified(destination))
        {
            throw Invalid("The export destination must be an absolute local path.");
        }
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        var root = Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full) ?? string.Empty);
        if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid("The export destination cannot be a volume root.");
        }
        return full;
    }

    private static void ValidateBinding(PublicationBinding binding, SealedCandidateContent candidate)
    {
        if (string.IsNullOrWhiteSpace(binding.ReleaseKey) ||
            binding.CandidateId != candidate.Snapshot.CandidateId ||
            binding.DistributionId != candidate.Snapshot.DistributionId)
        {
            throw Integrity("The public binding and sealed Candidate identities do not match.");
        }
    }

    private static VerifiedPackagedDistribution ReadAndCrossCheck(
        PublicationBinding binding,
        SealedCandidateContent candidate)
    {
        var verified = PackagedDistributionCodec.ReadVerified(candidate.DistributionBytes.Span);
        if (verified.CandidateId != candidate.Snapshot.CandidateId ||
            verified.CandidateId != binding.CandidateId ||
            verified.DistributionId != candidate.Snapshot.DistributionId ||
            verified.DistributionId != binding.DistributionId ||
            verified.UnsignedManifestDigest != candidate.Snapshot.UnsignedManifestDigest ||
            verified.PayloadManifest.Digest != candidate.Snapshot.PayloadManifestDigest)
        {
            throw Integrity("The packaged Distribution does not confirm its Candidate and binding identities.");
        }
        return verified;
    }

    private async ValueTask<IReadOnlyDictionary<string, ReadOnlyMemory<byte>>> BuildExpectedFilesAsync(
        PublicationBinding binding,
        VerifiedPackagedDistribution verified,
        CancellationToken cancellationToken)
    {
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var expected = new Dictionary<string, ReadOnlyMemory<byte>>(comparer)
        {
            [ManifestPath] = verified.DistributionManifest.CanonicalBytes,
            [PublicationSidecarPath] = WritePublicationSidecar(binding, verified.DistributionManifest.Digest)
        };
        if (_signatureEnvelopeProvider is not null)
        {
            var envelope = await _signatureEnvelopeProvider.CreateAsync(
                verified.DistributionManifest.CanonicalBytes,
                cancellationToken).ConfigureAwait(false);
            if (!string.Equals(envelope.Projection, "qivision.signature-envelope/v1", StringComparison.Ordinal))
                throw Integrity("The signature provider returned an unsupported envelope projection.");
            expected[SignatureEnvelopePath] = envelope.CanonicalBytes;
        }
        foreach (var payload in verified.Payloads)
        {
            var path = payload.RelativePath.Value;
            if (!expected.TryAdd(path, payload.Bytes))
            {
                throw Integrity("The Distribution contains a colliding export path: " + path);
            }
        }
        return expected;
    }

    private static byte[] WritePublicationSidecar(PublicationBinding binding, Sha256Digest manifestDigest)
    {
        var node = new JsonObject
        {
            ["schema"] = "qivision.publication-binding/v1",
            ["release_key"] = binding.ReleaseKey,
            ["candidate_id"] = binding.CandidateId.Value,
            ["distribution_id"] = binding.DistributionId.Value,
            ["publication_id"] = binding.PublicationId.Value,
            ["published_utc"] = binding.PublishedUtc.UtcDateTime.ToString("O"),
            ["binding_version"] = binding.BindingVersion,
            ["distribution_manifest_digest"] = manifestDigest.Tagged
        };
        return CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(node.ToJsonString()));
    }

    private static async ValueTask WriteVerifiedAsync(
        string root,
        string relativePath,
        ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken)
    {
        var canonical = new CanonicalRelativePath(relativePath);
        var target = ResolveContained(root, canonical.Value);
        var parent = Directory.GetParent(target)
            ?? throw Invalid("An export payload has no parent directory.");
        EnsureSafeDirectoryChain(root, parent.FullName);

        await using (var stream = new FileStream(
            target,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            65536,
            FileOptions.Asynchronous | FileOptions.WriteThrough))
        {
            await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            stream.Flush(flushToDisk: true);
        }

        var actual = await File.ReadAllBytesAsync(target, cancellationToken).ConfigureAwait(false);
        if (!actual.AsSpan().SequenceEqual(bytes.Span))
        {
            throw Integrity("An exported file changed before atomic visibility: " + relativePath);
        }
    }

    private static async ValueTask VerifyExistingAsync(
        string root,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> expected,
        CancellationToken cancellationToken)
    {
        var rootInfo = new DirectoryInfo(root);
        if (!rootInfo.Exists)
        {
            throw Conflict("The export destination disappeared during verification.");
        }
        RejectReparse(rootInfo);

        var actualFiles = new Dictionary<string, string>(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var actualDirectories = new HashSet<string>(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var pending = new Stack<DirectoryInfo>();
        pending.Push(rootInfo);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            RejectReparse(directory);
            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                RejectReparse(entry);
                var relative = Path.GetRelativePath(root, entry.FullName).Replace('\\', '/');
                _ = new CanonicalRelativePath(relative);
                if (entry is DirectoryInfo child)
                {
                    actualDirectories.Add(relative);
                    pending.Push(child);
                }
                else if (!actualFiles.TryAdd(relative, entry.FullName))
                {
                    throw Conflict("The export destination contains colliding file paths.");
                }
            }
        }

        var expectedDirectories = ExpectedDirectories(expected.Keys);
        if (actualFiles.Count != expected.Count ||
            actualDirectories.Count != expectedDirectories.Count ||
            actualDirectories.Except(expectedDirectories, actualDirectories.Comparer).Any())
        {
            throw Conflict("The export destination contains missing, extra, or unexpected content.");
        }

        foreach (var item in expected)
        {
            if (!actualFiles.TryGetValue(item.Key, out var path))
            {
                throw Conflict("The export destination is missing a required file: " + item.Key);
            }
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            if (!bytes.AsSpan().SequenceEqual(item.Value.Span))
            {
                throw Conflict("The export destination file differs from the verified Distribution: " + item.Key);
            }
        }
    }

    private static HashSet<string> ExpectedDirectories(IEnumerable<string> paths)
    {
        var result = new HashSet<string>(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var path in paths)
        {
            var slash = path.LastIndexOf('/');
            while (slash > 0)
            {
                result.Add(path[..slash]);
                slash = path.LastIndexOf('/', slash - 1);
            }
        }
        return result;
    }

    private static void EnsureSafeDirectoryChain(string root, string targetParent)
    {
        var relative = Path.GetRelativePath(root, targetParent);
        if (relative == ".")
        {
            RejectReparse(new DirectoryInfo(root));
            return;
        }
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathFullyQualified(relative))
        {
            throw Invalid("An export payload escapes the temporary root.");
        }

        var current = root;
        RejectReparse(new DirectoryInfo(current));
        foreach (var segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            Directory.CreateDirectory(current);
            RejectReparse(new DirectoryInfo(current));
        }
    }

    private static string ResolveContained(string root, string relativePath)
    {
        var target = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        if (!target.StartsWith(prefix, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal))
        {
            throw Invalid("An export payload escapes the temporary root.");
        }
        return target;
    }

    private static void RejectReparseAncestors(DirectoryInfo directory)
    {
        for (DirectoryInfo? current = directory; current is not null; current = current.Parent)
        {
            RejectReparse(current);
        }
    }

    private static void RejectReparse(FileSystemInfo entry)
    {
        entry.Refresh();
        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw Invalid("Export paths must not contain reparse points: " + entry.FullName);
        }
    }

    private static DistributionExportResult Result(
        PublicationBinding binding,
        VerifiedPackagedDistribution verified,
        string destination) =>
        new(
            binding.ReleaseKey,
            binding.CandidateId,
            binding.DistributionId,
            binding.PublicationId,
            destination,
            verified.DistributionManifest.Digest,
            verified.Payloads.Count);

    private static DistributionExportException Invalid(string message) =>
        new(DistributionExportErrorCodes.InvalidRequest, message);

    private static DistributionExportException Conflict(string message) =>
        new(DistributionExportErrorCodes.DestinationConflict, message);

    private static DistributionExportException Integrity(string message) =>
        new(DistributionExportErrorCodes.IntegrityFailure, message);
}
