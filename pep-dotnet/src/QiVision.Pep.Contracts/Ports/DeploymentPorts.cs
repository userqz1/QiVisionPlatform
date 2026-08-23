using QiVision.Pep.Contracts.Application;

namespace QiVision.Pep.Contracts.Ports;

/// <summary>
/// Exact, already-published input to the deployment adapter. The adapter may materialize these
/// verified bytes, but it cannot publish, bind, repackage, resign, or mutate the Candidate.
/// </summary>
public sealed record DistributionExportRequest(
    PublicationBinding Binding,
    SealedCandidateContent Candidate,
    string DestinationDirectory);

public interface IDistributionExporter
{
    ValueTask<DistributionExportResult> ExportAsync(
        DistributionExportRequest request,
        CancellationToken cancellationToken);
}
