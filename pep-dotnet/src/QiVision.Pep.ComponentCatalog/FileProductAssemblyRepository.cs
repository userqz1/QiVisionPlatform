using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;
using QiVision.Pep.Contracts.Serialization;
using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.ComponentCatalog;

public sealed class FileProductAssemblyRepository : IProductAssemblyRepository
{
    private readonly string _root;

    public FileProductAssemblyRepository(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        _root = Path.GetFullPath(rootPath);
        Directory.CreateDirectory(_root);
    }

    public async ValueTask<OpenedProductAssembly?> OpenAsync(
        ProductAssemblyIdentity identity,
        CancellationToken cancellationToken)
    {
        var path = PathFor(identity);
        if (!File.Exists(path)) return null;
        var bytes = await ReadStableAsync(path, cancellationToken).ConfigureAwait(false);
        return DeserializeAndValidate(bytes, identity);
    }

    public async ValueTask<bool> CreateIfAbsentAsync(
        ProductAssemblyRevisionBundle bundle,
        CancellationToken cancellationToken)
    {
        var opened = ProductAssemblyRevisionIdentity.Open(bundle);
        var identity = IdentityOf(bundle);
        var path = PathFor(identity);
        await using var gate = await AcquireLockAsync(path + ".lock", cancellationToken).ConfigureAwait(false);
        var replacementBytes = Serialize(opened);
        if (File.Exists(path))
        {
            var currentBytes = await ReadStableAsync(path, cancellationToken).ConfigureAwait(false);
            var current = DeserializeAndValidate(currentBytes, identity);
            if (current.AssemblyRevision == opened.AssemblyRevision &&
                !currentBytes.AsSpan().SequenceEqual(replacementBytes))
            {
                throw new InvalidDataException(
                    "Product Assembly revision is already bound to different canonical audit bytes.");
            }
            return false;
        }
        await WriteNewAsync(path, replacementBytes, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<ProductAssemblyConditionalSaveResult> ConditionalSaveAsync(
        ProductAssemblyIdentity identity,
        Sha256Digest expectedAssemblyRevision,
        ProductAssemblyRevisionBundle replacement,
        CancellationToken cancellationToken)
    {
        var path = PathFor(identity);
        await using var gate = await AcquireLockAsync(path + ".lock", cancellationToken).ConfigureAwait(false);
        if (!File.Exists(path))
        {
            return new ProductAssemblyConditionalSaveResult(ProductAssemblySaveOutcome.NotFound, null);
        }
        var currentBytes = await ReadStableAsync(path, cancellationToken).ConfigureAwait(false);
        var current = DeserializeAndValidate(currentBytes, identity);
        if (current.AssemblyRevision != expectedAssemblyRevision)
        {
            return new ProductAssemblyConditionalSaveResult(ProductAssemblySaveOutcome.RevisionConflict, null);
        }
        var replacementIdentity = IdentityOf(replacement);
        if (replacementIdentity.ProductId != identity.ProductId || replacementIdentity.ProductVersion != identity.ProductVersion)
        {
            throw new InvalidDataException("Replacement Product Assembly identity differs from the repository key.");
        }
        var opened = ProductAssemblyRevisionIdentity.Open(replacement);
        var replacementBytes = Serialize(opened);
        if (opened.AssemblyRevision == current.AssemblyRevision)
        {
            if (!currentBytes.AsSpan().SequenceEqual(replacementBytes))
            {
                throw new InvalidDataException(
                    "Product Assembly revision is already bound to different canonical audit bytes.");
            }
            return new ProductAssemblyConditionalSaveResult(
                ProductAssemblySaveOutcome.Saved,
                ProductAssemblySaveResult.From(current));
        }
        await ReplaceAsync(path, replacementBytes, cancellationToken).ConfigureAwait(false);
        return new ProductAssemblyConditionalSaveResult(
            ProductAssemblySaveOutcome.Saved,
            ProductAssemblySaveResult.From(opened));
    }

    private string PathFor(ProductAssemblyIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            identity.ProductId + "\n" + identity.ProductVersion)));
        return Path.Combine(_root, key + ".assembly.json");
    }

    private static ProductAssemblyIdentity IdentityOf(ProductAssemblyRevisionBundle bundle) =>
        new(bundle.Definition.Summary.ProductId, bundle.Definition.Summary.ProductVersion);

    private static byte[] Serialize(OpenedProductAssembly opened) =>
        CanonicalJson.Serialize(opened, PepContractJson.Options);

    private static OpenedProductAssembly DeserializeAndValidate(byte[] bytes, ProductAssemblyIdentity identity)
    {
        var canonical = CanonicalJson.Canonicalize(bytes);
        if (!canonical.AsSpan().SequenceEqual(bytes))
        {
            throw new InvalidDataException("Stored Product Assembly is not canonical JSON.");
        }
        var opened = JsonSerializer.Deserialize<OpenedProductAssembly>(bytes, PepContractJson.Options)
            ?? throw new InvalidDataException("Stored Product Assembly is empty.");
        if (opened.Bundle.Definition.Summary.ProductId != identity.ProductId ||
            opened.Bundle.Definition.Summary.ProductVersion != identity.ProductVersion)
        {
            throw new InvalidDataException("Stored Product Assembly identity does not match its key.");
        }
        return opened;
    }

    private static async ValueTask<byte[]> ReadStableAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory, cancellationToken).ConfigureAwait(false);
        return memory.ToArray();
    }

    private static async ValueTask WriteNewAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".pending-" + Guid.NewGuid().ToString("N");
        try
        {
            await WriteTemporaryAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: false);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static async ValueTask ReplaceAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        var temporary = path + ".pending-" + Guid.NewGuid().ToString("N");
        try
        {
            await WriteTemporaryAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static async ValueTask WriteTemporaryAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Flush(flushToDisk: true);
    }

    private static async ValueTask<FileStream> AcquireLockAsync(string path, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.Asynchronous);
            }
            catch (IOException)
            {
                await Task.Delay(10, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
