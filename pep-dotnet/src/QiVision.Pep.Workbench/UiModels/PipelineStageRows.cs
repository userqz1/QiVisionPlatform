using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Workbench.Mvvm;

namespace QiVision.Pep.Workbench.UiModels;

/// <summary>Presentation outcome of one contract stage row on the Pipeline timeline.</summary>
public enum StageRowOutcome
{
    NotRun,
    Running,
    Passed,
    Failed,
    Canceled
}

/// <summary>
/// One row of the Pipeline timeline. The production Workbench shows the NINE contract Derivation
/// Stages verbatim, one row per stage, in contract order (DR-PEP-009 outcome #2). The Spike's
/// seven-row grouping is rejected here on purpose: it must not become a second stage vocabulary.
/// </summary>
public sealed class PipelineStageRow : ObservableObject
{
    private StageRowOutcome _outcome = StageRowOutcome.NotRun;
    private string _detail = string.Empty;

    public PipelineStageRow(DerivationStage stage, int ordinal)
    {
        Stage = stage;
        Ordinal = ordinal;
    }

    public DerivationStage Stage { get; }

    /// <summary>1-based position, printed on the row so nine-ness is visible at a glance.</summary>
    public int Ordinal { get; }

    public string DisplayName => $"{Ordinal} {Stage}";

    public StageRowOutcome Outcome
    {
        get => _outcome;
        set
        {
            if (SetProperty(ref _outcome, value))
            {
                RaisePropertyChanged(nameof(OutcomeText));
            }
        }
    }

    public string OutcomeText => Outcome.ToString();

    public string Detail
    {
        get => _detail;
        set => SetProperty(ref _detail, value);
    }
}

public static class PipelineStageRows
{
    /// <summary>All nine contract stages, one row each, in enum (contract) order.</summary>
    public static IReadOnlyList<PipelineStageRow> Create()
    {
        var stages = Enum.GetValues<DerivationStage>();
        var rows = new PipelineStageRow[stages.Length];
        for (var index = 0; index < stages.Length; index++)
        {
            rows[index] = new PipelineStageRow(stages[index], index + 1);
        }

        return rows;
    }

    /// <summary>
    /// Projects the authoritative operation position (state + stage from the Operation snapshot /
    /// event stream) onto the nine rows. Mechanical: rows strictly before the current stage are
    /// Passed, the current row carries the state, later rows are NotRun. A terminal Succeeded marks
    /// every row Passed; Failed/Canceled mark the terminal stage row and leave later rows NotRun.
    /// </summary>
    public static void Apply(
        IReadOnlyList<PipelineStageRow> rows,
        DerivationState state,
        DerivationStage stage)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var currentIndex = IndexOf(rows, stage);

        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (state == DerivationState.Succeeded)
            {
                row.Outcome = StageRowOutcome.Passed;
                continue;
            }

            if (index < currentIndex)
            {
                row.Outcome = StageRowOutcome.Passed;
            }
            else if (index == currentIndex)
            {
                row.Outcome = state switch
                {
                    DerivationState.Failed => StageRowOutcome.Failed,
                    DerivationState.Canceled => StageRowOutcome.Canceled,
                    DerivationState.Initializing or DerivationState.Queued => StageRowOutcome.NotRun,
                    _ => StageRowOutcome.Running
                };
            }
            else
            {
                row.Outcome = StageRowOutcome.NotRun;
            }
        }
    }

    private static int IndexOf(IReadOnlyList<PipelineStageRow> rows, DerivationStage stage)
    {
        for (var index = 0; index < rows.Count; index++)
        {
            if (rows[index].Stage == stage)
            {
                return index;
            }
        }

        throw new ArgumentOutOfRangeException(
            nameof(stage),
            stage,
            "Contract stage is missing from the nine-row timeline; the row set no longer matches the contract.");
    }
}
