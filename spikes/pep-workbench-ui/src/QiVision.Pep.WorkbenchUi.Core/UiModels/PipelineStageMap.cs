using QiVision.Pep.WorkbenchUi.Core.Contracts;

namespace QiVision.Pep.WorkbenchUi.Core.UiModels;

/// <summary>
/// Maps the nine contract derivation stages onto the seven rows the Workbench wireframe shows.
///
/// ARCHITECTURE GAP GAP-UI-02 — UNRESOLVED, REQUIRES APPROVAL.
///   Application Contract §5.2 defines nine stages:
///     initialize → validate → resolve → materialize → build → conformance → package
///     → seal_candidate → finalize_record
///   QiVision_PEP_产品功能与Workbench设计_v0.1 §5 draws seven rows:
///     校验 → 求解 → 组合物生成 → 构建 → Conformance → 打包+Manifest → Record 定稿
///   Two contract stages have no row of their own: <c>initialize</c> and <c>seal_candidate</c>.
///
/// The spike does NOT resolve that by deleting stages. It keeps all nine, applies the grouping
/// below, and makes the grouping inspectable: every displayed row states which contract stages it
/// covers, and <see cref="Verify"/> proves at runtime that the map is total and non-overlapping.
/// Which of the two groupings becomes normative is an approval decision, not a UI decision.
///
/// The grouping chosen here folds <c>initialize</c> into the 校验 row and <c>seal_candidate</c>
/// into the Record 定稿 row, because those are the rows whose failure the operator would already
/// be looking at. That choice is a spike default, not an approved rule.
/// </summary>
public static class PipelineStageMap
{
    /// <summary>The seven display rows, in wireframe order, each naming the contract stages it covers.</summary>
    public static readonly IReadOnlyList<(string DisplayName, DerivationStage[] ContractStages)> DisplayRows =
    [
        ("1 校验", [DerivationStage.Initialize, DerivationStage.Validate]),
        ("2 求解", [DerivationStage.Resolve]),
        ("3 组合物生成", [DerivationStage.Materialize]),
        ("4 构建 (Mock)", [DerivationStage.Build]),
        ("5 Conformance", [DerivationStage.Conformance]),
        ("6 打包 + Manifest", [DerivationStage.Package]),
        ("7 Record 定稿", [DerivationStage.SealCandidate, DerivationStage.FinalizeRecord])
    ];

    /// <summary>Display row index that covers <paramref name="stage"/>.</summary>
    public static int RowIndexOf(DerivationStage stage)
    {
        for (var index = 0; index < DisplayRows.Count; index++)
        {
            if (Array.IndexOf(DisplayRows[index].ContractStages, stage) >= 0)
            {
                return index;
            }
        }

        // Unreachable while Verify() passes; kept so an added contract stage fails loudly
        // instead of silently vanishing from the timeline.
        throw new ArgumentOutOfRangeException(
            nameof(stage),
            stage,
            "Contract stage is not covered by any pipeline display row.");
    }

    /// <summary>
    /// Proves the map is total (every contract stage appears) and injective (no stage appears
    /// twice). Called by the test runner; a failure here means the timeline would misreport
    /// which stage a build actually reached.
    /// </summary>
    public static void Verify()
    {
        var seen = new List<DerivationStage>();
        foreach (var row in DisplayRows)
        {
            foreach (var stage in row.ContractStages)
            {
                if (seen.Contains(stage))
                {
                    throw new InvalidOperationException(
                        $"Contract stage '{stage}' is covered by more than one display row.");
                }

                seen.Add(stage);
            }
        }

        foreach (var stage in Enum.GetValues<DerivationStage>())
        {
            if (!seen.Contains(stage))
            {
                throw new InvalidOperationException(
                    $"Contract stage '{stage}' is not covered by any display row.");
            }
        }
    }
}
