using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Contracts.Ports;

namespace QiVision.Pep.Storage;

public sealed class FileStorageHealthProbe : IStorageHealthProbe
{
    private readonly IReadOnlyList<(string CheckId, string Directory)> _checks;

    public FileStorageHealthProbe(IEnumerable<KeyValuePair<string, string>> checks)
    {
        ArgumentNullException.ThrowIfNull(checks);
        _checks = checks
            .Select(item =>
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(item.Key);
                ArgumentException.ThrowIfNullOrWhiteSpace(item.Value);
                return (item.Key, Path.GetFullPath(item.Value));
            })
            .OrderBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => (item.Key, item.Item2))
            .ToArray();
        if (_checks.Count == 0 || _checks.Select(item => item.CheckId).Distinct(StringComparer.Ordinal).Count() != _checks.Count)
        {
            throw new ArgumentException("Storage health checks must have unique stable identities.", nameof(checks));
        }
    }

    public ValueTask<IReadOnlyList<StorageHealthCheck>> ProbeAsync(CancellationToken cancellationToken)
    {
        var results = new List<StorageHealthCheck>(_checks.Count);
        foreach (var check in _checks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var directory = new DirectoryInfo(check.Directory);
                if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    results.Add(new StorageHealthCheck(check.CheckId, StorageHealthStatus.Unavailable));
                    continue;
                }
                _ = directory.EnumerateFileSystemInfos().Take(1).Count();
                results.Add(new StorageHealthCheck(check.CheckId, StorageHealthStatus.Healthy));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                results.Add(new StorageHealthCheck(check.CheckId, StorageHealthStatus.Unavailable));
            }
        }
        return ValueTask.FromResult<IReadOnlyList<StorageHealthCheck>>(results);
    }
}
