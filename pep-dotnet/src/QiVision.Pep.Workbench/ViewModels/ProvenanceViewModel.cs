using System.Collections.ObjectModel;
using QiVision.Pep.Contracts.Application;
using QiVision.Pep.Workbench.Gateway;
using QiVision.Pep.Workbench.Mvvm;
using QiVision.Pep.Workbench.Presentation;

namespace QiVision.Pep.Workbench.ViewModels;

/// <summary>One label/value line of the provenance trace panel.</summary>
public sealed record ProvenanceLine(string Label, string Value);

/// <summary>
/// Build Record / Provenance Lookup — resolves one of the five first-phase field locators
/// (build_record_id, pep://build-records/…, candidate_id, distribution_id, publication_id)
/// through the authoritative reverse-lookup query and renders the typed BuildRecordView.
///
/// Unknown, ambiguous or corrupted locators fail decidably with their stable code; the page does
/// no fuzzy search and never parses a Record envelope itself.
/// </summary>
public sealed class ProvenanceViewModel : PageViewModel
{
    private string _locator = string.Empty;
    private ProvenanceLookupResult? _result;

    public ProvenanceViewModel(IWorkbenchGateway gateway, IUiDispatcher dispatcher)
        : base(gateway, dispatcher)
    {
        LookupCommand = new AsyncRelayCommand(dispatcher, LookupAsync, () => !string.IsNullOrWhiteSpace(_locator));
    }

    public override string Title => "Record 与溯源";

    public override string NavigationGlyph => "⌕";

    public override string Subtitle => "五类现场定位符反查 · 未知/歧义/损坏可判定失败 · 不做模糊搜索";

    public AsyncRelayCommand LookupCommand { get; }

    public ObservableCollection<ProvenanceLine> Trace { get; } = [];

    public ObservableCollection<BuildRecordStageView> Stages { get; } = [];

    public ObservableCollection<BuildRecordOutputView> Outputs { get; } = [];

    public string Locator
    {
        get => _locator;
        set
        {
            if (SetProperty(ref _locator, value))
            {
                LookupCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public ProvenanceLookupResult? Result => _result;

    public BuildRecordView? Record => _result?.Record;

    protected override Task<SurfaceStatus> LoadCoreAsync(CancellationToken cancellationToken)
    {
        if (_result is null)
        {
            return Task.FromResult(new SurfaceStatus(
                WorkbenchSurfaceState.Empty,
                headline: "输入现场定位符以反查",
                detail: "支持 br-…、pep://build-records/…、candidate-sha256-…、distribution-sha256-…、publication-sha256-…"));
        }

        return Task.FromResult(SurfaceStatus.Ready);
    }

    private async Task LookupAsync(CancellationToken cancellationToken)
    {
        var lookup = await Gateway.LookupProvenanceAsync(_locator.Trim(), cancellationToken).ConfigureAwait(false);
        if (!lookup.IsCompleted || lookup.Value is null)
        {
            Publish(() =>
            {
                _result = null;
                Trace.Clear();
                Stages.Clear();
                Outputs.Clear();
                RaisePropertyChanged(nameof(Result));
                RaisePropertyChanged(nameof(Record));
            });
            Status = StatusFor(lookup);
            return;
        }

        Publish(() =>
        {
            _result = lookup.Value;
            Trace.Clear();
            Trace.Add(new ProvenanceLine("locator_kind", lookup.Value.LocatorKind));
            Trace.Add(new ProvenanceLine("build_record_id", lookup.Value.BuildRecordId.Value));
            if (lookup.Value.CandidateId is { } candidate)
            {
                Trace.Add(new ProvenanceLine("candidate_id", candidate.Value));
            }

            if (lookup.Value.DistributionId is { } distribution)
            {
                Trace.Add(new ProvenanceLine("distribution_id", distribution.Value));
            }

            if (lookup.Value.PublicationId is { } publication)
            {
                Trace.Add(new ProvenanceLine("publication_id", publication.Value));
            }

            var record = lookup.Value.Record;
            Trace.Add(new ProvenanceLine("record_state", record.State.ToString()));
            if (record.Outcome is { } outcome)
            {
                Trace.Add(new ProvenanceLine("outcome", outcome));
            }

            if (record.RecordHash is { } hash)
            {
                Trace.Add(new ProvenanceLine("record_hash", hash.Tagged));
            }

            if (record.Derivation is { } derivation)
            {
                Trace.Add(new ProvenanceLine("product", $"{derivation.ProductId}@{derivation.ProductVersion}"));
                Trace.Add(new ProvenanceLine("definition_semantic_digest", derivation.DefinitionSemanticDigest.Tagged));
                Trace.Add(new ProvenanceLine("definition_source_revision", derivation.DefinitionSourceRevision.Tagged));
                Trace.Add(new ProvenanceLine("target", derivation.Target));
            }

            if (record.Plan is { } plan)
            {
                Trace.Add(new ProvenanceLine("plan_digest", plan.PlanDigest.Tagged));
                Trace.Add(new ProvenanceLine("variant_id", plan.VariantId));
            }

            if (record.Candidate is { } candidateView)
            {
                Trace.Add(new ProvenanceLine("unsigned_manifest_digest", candidateView.UnsignedManifestDigest.Tagged));
                Trace.Add(new ProvenanceLine("payload_manifest_digest", candidateView.PayloadManifestDigest.Tagged));
            }

            if (record.Failure is { } failure)
            {
                Trace.Add(new ProvenanceLine("failure", $"{failure.Code} @ {failure.Stage}"));
            }

            if (record.Cancellation is { } cancellation)
            {
                Trace.Add(new ProvenanceLine("cancellation", $"{cancellation.Code} @ {cancellation.Stage}"));
            }

            Stages.Clear();
            foreach (var stage in record.Stages)
            {
                Stages.Add(stage);
            }

            Outputs.Clear();
            foreach (var output in record.Outputs)
            {
                Outputs.Add(output);
            }

            RaisePropertyChanged(nameof(Result));
            RaisePropertyChanged(nameof(Record));
            Status = SurfaceStatus.Ready;
        });
    }
}
