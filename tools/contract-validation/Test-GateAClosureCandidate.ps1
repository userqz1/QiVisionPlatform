[CmdletBinding()]
param(
    [Parameter()]
    [string]$RepositoryRoot = (Get-Location).Path
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $RepositoryRoot).Path
$candidateCommit = '85cf3d6d7b7ed4795be8d74ebb767387a42dc2af'

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

& (Join-Path $root 'tools/contract-validation/Test-GateAContractCandidates.ps1') -RepositoryRoot $root

$resolvedCommit = (& git -C $root rev-parse "$candidateCommit^{commit}").Trim()
Assert-True ($LASTEXITCODE -eq 0 -and $resolvedCommit -eq $candidateCommit) 'Frozen candidate commit is not recoverable.'

& node (Join-Path $root 'tools/contract-validation/verify-candidate-hashes.js') $root
Assert-True ($LASTEXITCODE -eq 0) 'Frozen candidate hash validation failed.'

$dmFile = Get-ChildItem -LiteralPath (Join-Path $root 'docs/architecture') -File -Filter '*v0.1.md' |
    Where-Object { @([regex]::Matches((Get-Content -LiteralPath $_.FullName -Raw -Encoding utf8), '(?m)^\| DM-[0-9]+ \|')).Count -eq 16 } |
    Select-Object -First 1
Assert-True ($null -ne $dmFile) 'Cannot locate the Data Management candidate by its DM-16 decision row.'

$dmText = Get-Content -LiteralPath $dmFile.FullName -Raw -Encoding utf8
$approvedMark = [string][char]0x2611
$pendingMark = [string][char]0x2610
$decisionRows = @($dmText -split "`r?`n" | Where-Object { $_ -match '^\| DM-[0-9]+ \|' })
$approvedIds = @($decisionRows | Where-Object { $_.Contains($approvedMark) } | ForEach-Object { [regex]::Match($_, 'DM-([0-9]+)').Groups[1].Value })
$pendingIds = @($decisionRows | Where-Object { $_.Contains($pendingMark) } | ForEach-Object { [regex]::Match($_, 'DM-([0-9]+)').Groups[1].Value })
Assert-True (@(Compare-Object $approvedIds @('1','2','3','4','5','14','16')).Count -eq 0) 'DM approved-index boundary changed before Human approval.'
Assert-True (@(Compare-Object $pendingIds @('6','7','8','9','10','11','12','13','15')).Count -eq 0) 'DM pending-index boundary changed before Human approval.'
Write-Output '[PASS] DM-001: DM-L remains 7 approved and DM-E/DM-S remain exactly 9 pending decisions.'

$decisionRecordPaths = @(
    'docs/architecture/decisions/DR-DM-E-001.md',
    'docs/architecture/decisions/DR-DM-S-001.md',
    'docs/architecture/decisions/DR-WORKFLOW-GATEA-001.md',
    'docs/architecture/decisions/DR-PROJECT-GATEA-001.md',
    'docs/architecture/decisions/DR-PROTOCOL-GATEA-001.md'
)
foreach ($path in $decisionRecordPaths) {
    $text = Get-Content -LiteralPath (Join-Path $root $path) -Raw -Encoding utf8
    Assert-True ($text -match 'DRAFT' -and $text -match 'NOT APPROVED') "Decision Record is not safely draft: $path"
    Assert-True ($text -notmatch '\| Status \| \*\*APPROVED\*\*') "Decision Record was prematurely approved: $path"
    Assert-True ($text -match [regex]::Escape($candidateCommit)) "Decision Record is not bound to the frozen candidate: $path"
}
Write-Output '[PASS] DR-001: five Decision Records remain unapproved drafts and bind the frozen candidate commit.'

$entryStatus = Get-Content -LiteralPath (Join-Path $root 'docs/gates/preparation/GATE_A_ENTRY_STATUS.md') -Raw -Encoding utf8
foreach ($requiredState in @('NOT_READY','NOT_VERIFIED')) {
    Assert-True ($entryStatus -match [regex]::Escape($requiredState)) "Gate A entry table lost required state $requiredState."
}
Assert-True ($entryStatus -match '#6.*NOT_READY' -or $entryStatus -match '\| 6 \|.*\*\*NOT_READY\*\*') 'Startup MODULE/Work Item entry must remain NOT_READY.'
Write-Output '[PASS] GATE-001: the entry table preserves unresolved environment, data, hardware, 3D and Review Eval gates.'

Write-Output 'PASS: Gate A closure candidate validation completed.'
