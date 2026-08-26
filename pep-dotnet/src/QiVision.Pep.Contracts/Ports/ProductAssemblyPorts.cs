using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Canonicalization;

namespace QiVision.Pep.Contracts.Ports;

public interface IProductAssemblyRepository
{
    ValueTask<OpenedProductAssembly?> OpenAsync(
        ProductAssemblyIdentity identity,
        CancellationToken cancellationToken);

    ValueTask<bool> CreateIfAbsentAsync(
        ProductAssemblyRevisionBundle bundle,
        CancellationToken cancellationToken);

    ValueTask<ProductAssemblyConditionalSaveResult> ConditionalSaveAsync(
        ProductAssemblyIdentity identity,
        Sha256Digest expectedAssemblyRevision,
        ProductAssemblyRevisionBundle replacement,
        CancellationToken cancellationToken);
}
