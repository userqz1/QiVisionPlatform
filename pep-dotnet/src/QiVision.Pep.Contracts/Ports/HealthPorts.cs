using QiVision.Pep.Contracts.Application;

namespace QiVision.Pep.Contracts.Ports;

public interface IStorageHealthProbe
{
    ValueTask<IReadOnlyList<StorageHealthCheck>> ProbeAsync(CancellationToken cancellationToken);
}
