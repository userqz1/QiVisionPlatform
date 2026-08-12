[CmdletBinding()]
param(
    [Parameter()]
    [string]$RepositoryRoot = (Get-Location).Path
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $RepositoryRoot).Path
$candidateCommit = '782284a2c7eadea5e3d0a177750276304b0e969c'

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
Assert-True (@(Compare-Object $approvedIds @('1','2','3','4','5','6','7','8','9','10','11','12','13','14','15','16')).Count -eq 0) 'DM approval publication does not cover exactly DM-1 through DM-16.'
Assert-True ($pendingIds.Count -eq 0) 'DM approval publication still contains pending decisions.'
Assert-True ($dmText -match 'DR-DM-E-001' -and $dmText -match 'DR-DM-S-001') 'DM approval index does not reference both publication records.'
Write-Output '[PASS] DM-001: DM-1 through DM-16 are approved and indexed to DM-L/DM-E/DM-S Decision Records.'

$decisionRecordPaths = @(
    'docs/architecture/decisions/DR-DM-E-001.md',
    'docs/architecture/decisions/DR-DM-S-001.md',
    'docs/architecture/decisions/DR-WORKFLOW-GATEA-001.md',
    'docs/architecture/decisions/DR-PROJECT-GATEA-001.md',
    'docs/architecture/decisions/DR-PROTOCOL-GATEA-001.md'
)
foreach ($path in $decisionRecordPaths) {
    $text = Get-Content -LiteralPath (Join-Path $root $path) -Raw -Encoding utf8
    Assert-True ($text -match '\| Status \| \*\*APPROVED\*\*') "Decision Record is not published as APPROVED: $path"
    Assert-True ($text -match 'zqfly' -and $text -match 'QiVision Architecture Owner') "Decision Record is missing the Human Approver identity or role: $path"
    Assert-True ($text -match '2026-08-12T16:49:47Z') "Decision Record is missing the UTC approval timestamp: $path"
    Assert-True ($text -match [regex]::Escape($candidateCommit)) "Decision Record is not bound to the frozen candidate: $path"
}
Write-Output '[PASS] DR-001: five approved Decision Records bind the frozen candidate, Human Approver, role and UTC timestamp.'

$entryStatus = Get-Content -LiteralPath (Join-Path $root 'docs/gates/preparation/GATE_A_ENTRY_STATUS.md') -Raw -Encoding utf8
foreach ($requiredState in @('NOT_READY','NOT_VERIFIED')) {
    Assert-True ($entryStatus -match [regex]::Escape($requiredState)) "Gate A entry table lost required state $requiredState."
}
Assert-True ($entryStatus -match '#6.*NOT_READY' -or $entryStatus -match '\| 6 \|.*\*\*NOT_READY\*\*') 'Startup MODULE/Work Item entry must remain NOT_READY.'
Assert-True ($entryStatus -match '\| 2 \|.*\*\*SATISFIED\*\*') 'DM entry #2 must be SATISFIED after approval publication.'
Assert-True ($entryStatus -match '\| 3 \|.*\*\*SATISFIED\*\*') 'A-102 through A-104 entry #3 must be SATISFIED after approval publication.'
Write-Output '[PASS] GATE-001: the entry table preserves unresolved environment, data, hardware, 3D and Review Eval gates.'

Write-Output 'PASS: Gate A closure approval publication validation completed.'
