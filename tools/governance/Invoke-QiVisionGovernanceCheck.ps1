[CmdletBinding()]
param(
    [string]$RepositoryRoot = ([System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))),
    [string]$BaseRef,
    [string]$WorkItemPath,
    [string]$EvidenceManifestPath,
    [string]$ReportDirectory,
    [switch]$EnforceBootstrapIsolation,
    [switch]$RunBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Import-Module (Join-Path $PSScriptRoot 'QiVision.Governance.psm1') -Force

$parameters = @{
    RepositoryRoot           = $RepositoryRoot
    EnforceBootstrapIsolation = $EnforceBootstrapIsolation
    RunBuild                 = $RunBuild
}
if (-not [string]::IsNullOrWhiteSpace($BaseRef)) {
    $parameters.BaseRef = $BaseRef
}
if (-not [string]::IsNullOrWhiteSpace($WorkItemPath)) {
    $parameters.WorkItemPath = $WorkItemPath
}
if (-not [string]::IsNullOrWhiteSpace($EvidenceManifestPath)) {
    $parameters.EvidenceManifestPath = $EvidenceManifestPath
}

$report = Invoke-QiVisionGovernanceCheck @parameters

if (-not [string]::IsNullOrWhiteSpace($ReportDirectory)) {
    $directory = if ([System.IO.Path]::IsPathRooted($ReportDirectory)) {
        [System.IO.Path]::GetFullPath($ReportDirectory)
    }
    else {
        [System.IO.Path]::GetFullPath((Join-Path $RepositoryRoot $ReportDirectory))
    }
    New-Item -ItemType Directory -Path $directory -Force | Out-Null

    $jsonPath = Join-Path $directory 'integrator-review.json'
    $markdownPath = Join-Path $directory 'integrator-review.md'
    $report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $jsonPath -Encoding UTF8

    $lines = [System.Collections.Generic.List[string]]::new()
    $lines.Add('# QiVision Integrator Review')
    $lines.Add('')
    $lines.Add("- Overall: **$($report.overall)**")
    $lines.Add(('- Generated UTC: `{0}`' -f $report.generated_utc))
    $lines.Add(('- Branch: `{0}`' -f $report.branch))
    $lines.Add(('- HEAD: `{0}`' -f $report.head))
    $lines.Add(('- Base ref: `{0}`' -f $report.base_ref))
    $lines.Add(('- Work Item: `{0}`' -f $report.work_item))
    $lines.Add('')
    $lines.Add('| Check | Status | Evidence |')
    $lines.Add('|---|---|---|')
    foreach ($check in $report.checks) {
        $message = ([string]$check.message).Replace('|', '\|').Replace("`r", ' ').Replace("`n", ' ')
        $lines.Add(('| `{0}` | **{1}** | {2} |' -f $check.id, $check.status, $message))
    }
    $lines.Add('')
    $lines.Add('## Changed files')
    $lines.Add('')
    if ($report.changed_files.Count -eq 0) {
        $lines.Add('- None detected.')
    }
    else {
        foreach ($file in $report.changed_files) {
            $lines.Add(('- `{0}`' -f $file))
        }
    }
    $lines.Add('')
    $lines.Add('## Human review still required')
    $lines.Add('')
    $lines.Add('- Compare produced evidence with Work Item sections 6-8.')
    $lines.Add('- Confirm semantic correctness; automation only proves mechanical boundaries and executed checks.')
    $lines.Add('- Reviewer PASS cannot be converted into Human APPROVED by this report.')
    [System.IO.File]::WriteAllLines($markdownPath, $lines, [System.Text.UTF8Encoding]::new($false))

    if ($null -ne $report.build -and $null -ne $report.build.output) {
        [System.IO.File]::WriteAllLines(
            (Join-Path $directory 'bootstrap-build.log'),
            [string[]]$report.build.output,
            [System.Text.UTF8Encoding]::new($false))
    }
}

foreach ($check in $report.checks) {
    Write-Output ("[{0}] {1}: {2}" -f $check.status, $check.id, $check.message)
}
Write-Output "Overall: $($report.overall)"

if ($report.overall -eq 'BLOCK') {
    exit 1
}
exit 0
