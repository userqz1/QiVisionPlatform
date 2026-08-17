using System.Collections.ObjectModel;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Domain.Identity;
using QiVision.Pep.Workbench.Mvvm;

namespace QiVision.Pep.Workbench.UiModels;

/// <summary>One Operation this session knows about, and how it came to know it.</summary>
public sealed record KnownOperation(
    OperationId OperationId,
    BuildRecordId BuildRecordId,
    string Source,
    DateTimeOffset ObservedUtc);

/// <summary>
/// Session-scoped shared context: the definition currently open in the Designer and the ledger of
/// Operations this session knows.
///
/// Operation history enumeration is an approved deferred item (DR-PEP-009 §3): the Workbench must
/// NOT build a history by scanning the Store or a directory. This ledger therefore contains only
/// (a) operations started by this session and (b) operation ids the user typed in explicitly.
/// It lives in memory and dies with the process on purpose.
/// </summary>
public sealed class WorkbenchSession : ObservableObject
{
    private OpenedDefinition? _currentDefinition;
    private ResolutionResult? _lastResolution;
    private string? _lastResolutionCatalogSnapshotId;

    /// <summary>Definition the Designer currently has open; null before the first open.</summary>
    public OpenedDefinition? CurrentDefinition
    {
        get => _currentDefinition;
        set => SetProperty(ref _currentDefinition, value);
    }

    /// <summary>
    /// The most recent ResolutionResult, shared so the Dependency/Conflict Viewer can render what
    /// the Designer's resolve produced. Staleness is always re-derived by digest comparison at
    /// render time, never cached.
    /// </summary>
    public ResolutionResult? LastResolution
    {
        get => _lastResolution;
        set => SetProperty(ref _lastResolution, value);
    }

    /// <summary>Catalog Snapshot the last resolve was bound to (for display only).</summary>
    public string? LastResolutionCatalogSnapshotId
    {
        get => _lastResolutionCatalogSnapshotId;
        set => SetProperty(ref _lastResolutionCatalogSnapshotId, value);
    }

    /// <summary>Operations known to this session — started here or explicitly supplied by the user.</summary>
    public ObservableCollection<KnownOperation> KnownOperations { get; } = [];

    public void RememberOperation(OperationId operationId, BuildRecordId buildRecordId, string source, DateTimeOffset observedUtc)
    {
        foreach (var existing in KnownOperations)
        {
            if (existing.OperationId == operationId)
            {
                return;
            }
        }

        KnownOperations.Insert(0, new KnownOperation(operationId, buildRecordId, source, observedUtc));
    }
}
