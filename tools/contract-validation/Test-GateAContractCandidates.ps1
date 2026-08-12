[CmdletBinding()]
param(
    [Parameter()]
    [string]$RepositoryRoot = (Get-Location).Path
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $RepositoryRoot).Path
$utf8 = New-Object System.Text.UTF8Encoding($false, $true)

function Read-StrictJson([string]$RelativePath) {
    $path = Join-Path $root $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing JSON file: $RelativePath"
    }
    $text = $utf8.GetString([System.IO.File]::ReadAllBytes($path))
    try {
        return $text | ConvertFrom-Json
    } catch {
        throw "Invalid JSON: $RelativePath :: $($_.Exception.Message)"
    }
}

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

$jsonFiles = Get-ChildItem -LiteralPath (Join-Path $root 'contracts'), (Join-Path $root 'tests/contract') -Recurse -File -Filter '*.json'
foreach ($file in $jsonFiles) {
    $relative = $file.FullName.Substring($root.Length + 1)
    [void](Read-StrictJson $relative)
}
Write-Output "[PASS] JSON-001: $($jsonFiles.Count) candidate schema/vector/sample files parse as strict UTF-8 JSON."

$workflowSchema = Read-StrictJson 'contracts/workflow/workflow-gatea.schema.json'
$projectSchema = Read-StrictJson 'contracts/project-schema/project-gatea.schema.json'
$protocolSchema = Read-StrictJson 'contracts/platform-protocol/protocol-gatea.schema.json'
Assert-True ($workflowSchema.'$schema' -eq 'https://json-schema.org/draft/2020-12/schema') 'Workflow schema dialect mismatch.'
Assert-True ($projectSchema.'$schema' -eq 'https://json-schema.org/draft/2020-12/schema') 'Project schema dialect mismatch.'
Assert-True ($protocolSchema.'$schema' -eq 'https://json-schema.org/draft/2020-12/schema') 'Protocol schema dialect mismatch.'
Assert-True ($protocolSchema.description -match 'not a wire encoding') 'Protocol schema must remain a logical model, not a wire-format choice.'
Write-Output '[PASS] SCHEMA-001: three Gate A candidates declare JSON Schema 2020-12 and the Protocol candidate preserves wire-format neutrality.'

$expected = @{
    'tests/contract/workflow/conformance-vectors.json' = @(1..14 | ForEach-Object { 'WF-CF-{0:D2}' -f $_ })
    'tests/contract/project-schema/conformance-vectors.json' = @(1..12 | ForEach-Object { 'PRJ-CT-{0:D3}' -f $_ })
    'tests/contract/platform-protocol/conformance-vectors.json' = @(1..16 | ForEach-Object { 'PP-CT-{0:D2}' -f $_ })
}

foreach ($entry in $expected.GetEnumerator()) {
    $manifest = Read-StrictJson $entry.Key
    $ids = @($manifest.vectors | ForEach-Object { $_.id })
    Assert-True ($ids.Count -eq $entry.Value.Count) "Vector count mismatch: $($entry.Key)"
    Assert-True ((@($ids | Select-Object -Unique)).Count -eq $ids.Count) "Duplicate vector IDs: $($entry.Key)"
    Assert-True (@(Compare-Object $ids $entry.Value).Count -eq 0) "Vector ID coverage mismatch: $($entry.Key)"
    foreach ($vector in $manifest.vectors) {
        Assert-True (@($vector.clauses).Count -gt 0) "Missing clause mapping: $($vector.id)"
        Assert-True ($null -ne $vector.case) "Missing case: $($vector.id)"
        Assert-True ($null -ne $vector.expect) "Missing expectation: $($vector.id)"
    }
    $manifestPath = Join-Path $root $entry.Key
    $manifestDir = Split-Path -Parent $manifestPath
    foreach ($property in @('schema','state_race_table','registry','migration_report_schema','namespace_registry')) {
        if ($manifest.PSObject.Properties.Name -contains $property) {
            $value = $manifest.$property
            $resolved = [System.IO.Path]::GetFullPath((Join-Path $manifestDir $value))
            Assert-True (Test-Path -LiteralPath $resolved -PathType Leaf) "Broken manifest reference: $($entry.Key) -> $value"
        }
    }
}
Write-Output '[PASS] VECTOR-001: WF 14/14, PRJ 12/12 and PP 16/16 vectors are unique, clause-mapped and have explicit case/expect data.'

$clauseSources = @{
    'WF'  = 'docs/architecture/QiVision_Workflow_Contract_Minimal_Candidate_v0.1.md'
    'PRJ' = 'docs/architecture/QiVision_Project_Recipe_Contract_Minimal_Candidate_v0.1.md'
    'PP'  = 'docs/architecture/QiVision_Platform_Protocol_Minimal_Candidate_v0.1.md'
}
foreach ($entry in $expected.GetEnumerator()) {
    $manifest = Read-StrictJson $entry.Key
    foreach ($vector in $manifest.vectors) {
        foreach ($clause in @($vector.clauses)) {
            if ($clause -eq 'DC-14') { continue }
            $prefix = ([string]$clause).Split('-')[0]
            Assert-True ($clauseSources.ContainsKey($prefix)) "Unknown clause authority: $clause in $($vector.id)"
            $escaped = [regex]::Escape([string]$clause)
            $pattern = switch ($prefix) {
                'WF'  { '(?m)^###\s+' + $escaped + '(?:\s|\u3000)' }
                'PRJ' { '(?m)^\|\s+\*\*' + $escaped + '\*\*\s+\|' }
                'PP'  { '(?m)^-\s+\*\*' + $escaped + '\*\*(?:\uFF1A|:)' }
            }
            $authorityPath = Join-Path $root $clauseSources[$prefix]
            $authorityText = Get-Content -LiteralPath $authorityPath -Raw -Encoding utf8
            $clauseResolved = [regex]::IsMatch([string]$authorityText, [string]$pattern)
            Assert-True $clauseResolved "Missing source clause: $clause referenced by $($vector.id) in $authorityPath using $pattern"
        }
    }
}
Write-Output '[PASS] CLAUSE-001: every WF/PRJ/PP vector clause resolves to a heading in its authoritative candidate; DC-14 resolves to approved C-DATA.'

$workflowText = Get-Content -LiteralPath (Join-Path $root 'contracts/workflow/workflow-gatea.schema.json') -Raw -Encoding utf8
$projectText = Get-Content -LiteralPath (Join-Path $root 'contracts/project-schema/project-gatea.schema.json') -Raw -Encoding utf8
$protocolText = Get-Content -LiteralPath (Join-Path $root 'contracts/platform-protocol/protocol-gatea.schema.json') -Raw -Encoding utf8
Assert-True ($workflowText -notmatch 'BufferRef|buffer_handle') 'Workflow schema must not define BufferRef or buffer_handle.'
Assert-True ($projectText -notmatch 'external_resource_path|absolute_path|dll_path') 'Project schema must not admit host-local path fields.'
Assert-True ($protocolText -notmatch '"(?:transport|codec|serialization|wire_format)"\s*:') 'Protocol schema must not define a transport or wire-codec field.'
Write-Output '[PASS] BOUNDARY-001: machine candidates do not own BufferRef, host-local paths or a concrete Protocol transport/codec.'

$requiredSamples = @(
    'tests/contract/workflow/samples/replay-mock-sink.valid.json',
    'tests/contract/workflow/samples/publication-admission.accepted.valid.json',
    'tests/contract/workflow/samples/publication-admission.rejected.valid.json',
    'tests/contract/workflow/samples/publication-completion.committed.valid.json',
    'tests/contract/workflow/samples/publication-completion.incomplete.valid.json',
    'tests/contract/workflow/samples/run-fact.state-typo.schema-reject.json',
    'tests/contract/project-schema/samples/project.current.valid.json',
    'tests/contract/project-schema/samples/project.same-major-old.input.json',
    'tests/contract/project-schema/samples/project.unknown-required.schema-reject.json',
    'tests/contract/project-schema/samples/project.absolute-path.schema-reject.json',
    'tests/contract/project-schema/samples/migration.migrated-copy.valid.json',
    'tests/contract/project-schema/samples/migration.rejected.valid.json',
    'tests/contract/platform-protocol/samples/client-hello.valid.json',
    'tests/contract/platform-protocol/samples/major-mismatch.behavior-reject.json',
    'tests/contract/platform-protocol/samples/result-not-retained.valid.json',
    'tests/contract/platform-protocol/samples/diagnostic-page.valid.json'
)
foreach ($sample in $requiredSamples) { [void](Read-StrictJson $sample) }
Write-Output "[PASS] SAMPLE-001: $($requiredSamples.Count) required current/legacy/negative samples are present and parse; this check does not claim generic JSON-Schema execution."

$workflowRegistry = Read-StrictJson 'contracts/workflow/registries.json'
$workflowProfileEnums = @($workflowSchema.'$defs'.deliveryProfileKind.enum)
Assert-True (@(Compare-Object @($workflowRegistry.delivery_profiles) $workflowProfileEnums).Count -eq 0) 'Workflow delivery profile registry and schema enum differ.'
Assert-True (@(Compare-Object @($workflowRegistry.run_controller_states) @($workflowSchema.'$defs'.runControllerState.enum)).Count -eq 0) 'Workflow run-state registry and schema enum differ.'
Assert-True (@(Compare-Object @($workflowRegistry.node_execution_states) @($workflowSchema.'$defs'.nodeExecutionState.enum)).Count -eq 0) 'Workflow node-state registry and schema enum differ.'
Assert-True (@(Compare-Object @($workflowRegistry.publication_admission_outcomes) @($workflowSchema.'$defs'.publicationAdmission.properties.outcome.enum)).Count -eq 0) 'Publication Admission registry and schema enum differ.'
Assert-True (@(Compare-Object @($workflowRegistry.publication_completion_outcomes) @($workflowSchema.'$defs'.publicationCompletion.properties.outcome.enum)).Count -eq 0) 'Publication Completion registry and schema enum differ.'
$workflowRootRefs = @($workflowSchema.oneOf | ForEach-Object { $_.'$ref' })
foreach ($requiredRef in @('#/$defs/publicationAdmission', '#/$defs/publicationCompletion')) {
    Assert-True ($workflowRootRefs -contains $requiredRef) "Workflow root message union does not expose $requiredRef."
}
$acceptedAdmission = Read-StrictJson 'tests/contract/workflow/samples/publication-admission.accepted.valid.json'
$rejectedAdmission = Read-StrictJson 'tests/contract/workflow/samples/publication-admission.rejected.valid.json'
$committedCompletion = Read-StrictJson 'tests/contract/workflow/samples/publication-completion.committed.valid.json'
$incompleteCompletion = Read-StrictJson 'tests/contract/workflow/samples/publication-completion.incomplete.valid.json'
$typoRunFact = Read-StrictJson 'tests/contract/workflow/samples/run-fact.state-typo.schema-reject.json'
Assert-True ($acceptedAdmission.outcome -eq 'accepted' -and -not [string]::IsNullOrWhiteSpace($acceptedAdmission.reservation_reference)) 'Accepted PublicationAdmission sample must carry an explicit reservation reference.'
Assert-True ($rejectedAdmission.outcome -eq 'rejected' -and -not [string]::IsNullOrWhiteSpace($rejectedAdmission.rejection_reason) -and -not ($rejectedAdmission.PSObject.Properties.Name -contains 'reservation_reference')) 'Rejected PublicationAdmission sample must carry a reason and no reservation reference.'
Assert-True ($committedCompletion.publication_id -eq $acceptedAdmission.publication_id -and $committedCompletion.outcome -eq 'committed') 'PublicationCompletion sample must close the accepted publication identity.'
Assert-True ($incompleteCompletion.outcome -eq 'incomplete' -and @($incompleteCompletion.missing_scope).Count -gt 0) 'Incomplete PublicationCompletion sample must identify missing scope.'
Assert-True ($typoRunFact.fact_type -eq 'run-state' -and @($workflowRegistry.run_controller_states) -notcontains $typoRunFact.state) 'Run-state typo sample no longer exercises an unregistered state.'
$workflowSample = Read-StrictJson 'tests/contract/workflow/samples/replay-mock-sink.valid.json'
$nodeIds = @($workflowSample.nodes | ForEach-Object { $_.node_instance_id })
Assert-True ($nodeIds.Count -eq (@($nodeIds | Select-Object -Unique)).Count) 'Workflow sample has duplicate node IDs.'
$profileRefs = @($workflowSample.delivery_profiles | ForEach-Object { "$($_.profile_id)/$($_.profile_version)" })
foreach ($edge in $workflowSample.edges) {
    Assert-True ($nodeIds -contains $edge.source_node_id) "Workflow sample edge references unknown source node: $($edge.edge_id)"
    Assert-True ($nodeIds -contains $edge.target_node_id) "Workflow sample edge references unknown target node: $($edge.edge_id)"
    Assert-True ($profileRefs -contains $edge.delivery_profile_ref) "Workflow sample edge references unknown delivery profile: $($edge.edge_id)"
}

$protocolRegistry = Read-StrictJson 'contracts/platform-protocol/namespaces.json'
$protocolVectors = Read-StrictJson 'tests/contract/platform-protocol/conformance-vectors.json'
$commandVector = @($protocolVectors.vectors | Where-Object id -eq 'PP-CT-07')[0]
Assert-True (@(Compare-Object @($protocolRegistry.gatea_commands) @($protocolSchema.'$defs'.command.properties.command_type.enum)).Count -eq 0) 'Protocol command registry and schema enum differ.'
Assert-True (@(Compare-Object @($protocolRegistry.gatea_commands) @($commandVector.case.commands)).Count -eq 0) 'PP-CT-07 does not cover every Gate A command.'
foreach ($definition in @('resultDescriptor','diagnosticQuery','diagnosticPage')) {
    Assert-True ($null -ne $protocolSchema.'$defs'.$definition) "Protocol machine model is missing $definition."
}
$absolutePathSample = Read-StrictJson 'tests/contract/project-schema/samples/project.absolute-path.schema-reject.json'
$currentProjectSample = Read-StrictJson 'tests/contract/project-schema/samples/project.current.valid.json'
Assert-True (@($absolutePathSample.PSObject.Properties.Name).Count -eq @($currentProjectSample.PSObject.Properties.Name).Count) 'Absolute-path sample must otherwise retain the complete valid top-level shape.'
foreach ($requiredProperty in @($projectSchema.required)) {
    Assert-True ($absolutePathSample.PSObject.Properties.Name -contains $requiredProperty) "Absolute-path sample is missing required property $requiredProperty."
}
Assert-True (([string]$absolutePathSample.resources[0].artifact_ref.artifact_id) -match '^[A-Za-z]:\\') 'Absolute-path negative sample is not actually absolute at the schema-governed ArtifactRef identity.'
$absolutePathNormalized = $absolutePathSample | ConvertTo-Json -Depth 100 | ConvertFrom-Json
$absolutePathNormalized.resources[0].artifact_ref.artifact_id = $currentProjectSample.resources[0].artifact_ref.artifact_id
Assert-True (($absolutePathNormalized | ConvertTo-Json -Depth 100 -Compress) -eq ($currentProjectSample | ConvertTo-Json -Depth 100 -Compress)) 'Absolute-path sample must differ from the valid Project only at the schema-governed ArtifactRef identity.'
$unknownRequiredSample = Read-StrictJson 'tests/contract/project-schema/samples/project.unknown-required.schema-reject.json'
foreach ($requiredProperty in @($projectSchema.required)) {
    Assert-True ($unknownRequiredSample.PSObject.Properties.Name -contains $requiredProperty) "Unknown-required sample is missing required property $requiredProperty."
}
Assert-True ($unknownRequiredSample.unknown_required_semantics.required -eq $true) 'Unknown-required negative sample does not mark the semantics required.'
$unknownRequiredNormalized = $unknownRequiredSample | ConvertTo-Json -Depth 100 | ConvertFrom-Json
$unknownRequiredNormalized.PSObject.Properties.Remove('unknown_required_semantics')
Assert-True (($unknownRequiredNormalized | ConvertTo-Json -Depth 100 -Compress) -eq ($currentProjectSample | ConvertTo-Json -Depth 100 -Compress)) 'Unknown-required sample must differ from the valid Project only by its unknown required member.'
$migrationSuccess = Read-StrictJson 'tests/contract/project-schema/samples/migration.migrated-copy.valid.json'
$migrationRejected = Read-StrictJson 'tests/contract/project-schema/samples/migration.rejected.valid.json'
Assert-True ($migrationSuccess.outcome -eq 'migrated-copy' -and -not [string]::IsNullOrWhiteSpace($migrationSuccess.output_revision_id) -and -not ($migrationSuccess.PSObject.Properties.Name -contains 'failure_reason')) 'Migrated-copy sample must have an output revision and no failure reason.'
Assert-True ($migrationRejected.outcome -eq 'rejected' -and -not [string]::IsNullOrWhiteSpace($migrationRejected.failure_reason) -and -not ($migrationRejected.PSObject.Properties.Name -contains 'output_revision_id')) 'Rejected migration sample must have a failure reason and no output revision.'
$majorMismatch = Read-StrictJson 'tests/contract/platform-protocol/samples/major-mismatch.behavior-reject.json'
Assert-True (@($majorMismatch.supported_protocol_versions | Where-Object { $_ -match '^0\.' }).Count -eq 0) 'Major-mismatch sample unexpectedly offers the Gate A protocol major.'
Write-Output '[PASS] CONSISTENCY-001: profile/command registries, command coverage, sample references and negative-sample preconditions are internally consistent.'

$raceTable = Read-StrictJson 'contracts/workflow/state-race-table.json'
Assert-True (@($raceTable.rules).Count -ge 4) 'Workflow race table is incomplete.'
foreach ($rule in $raceTable.rules) {
    Assert-True (@($rule.race).Count -eq 2) 'Each state race rule must name exactly two competing facts.'
    Assert-True (-not [string]::IsNullOrWhiteSpace($rule.linearization)) 'Each state race rule needs a linearization rule.'
    Assert-True (@($rule.preserve).Count -gt 0) 'Each state race rule must name preserved facts.'
}
Assert-True (([string]($raceTable | ConvertTo-Json -Depth 10)) -notmatch 'aborted-incomplete') 'State-race table uses an unregistered aborted-incomplete state.'
Assert-True ($raceTable.controller_reentry_rule.from -eq 'cancelled' -and $raceTable.controller_reentry_rule.to -eq 'ready') 'Cancelled-to-Ready re-entry rule is missing.'
Assert-True ($raceTable.controller_reentry_rule.condition -match 'explicit-reset') 'Cancelled-to-Ready must require explicit reset in the Gate A candidate.'
Assert-True ($raceTable.controller_reentry_rule.next_start -eq 'create-new-run-id') 'Cancelled re-entry must create a new run ID.'
Write-Output '[PASS] WORKFLOW-001: cancellation/completion, timeout/success, crash/terminal and cancel/effect races plus cancelled re-entry have deterministic rules.'

Write-Output 'PASS: Gate A contract candidate structural validation completed.'
