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
$entry6Line = @($entryStatus -split "`r?`n" | Where-Object { $_ -match '^\| 6 \|' }) | Select-Object -First 1
Assert-True ($null -ne $entry6Line -and $entry6Line -match 'NOT_READY') 'Per-work-item MODULE/Work Item entry must remain NOT_READY until its production Work Item exists.'
Assert-True ($entryStatus -match '\| 2 \|.*\*\*SATISFIED\*\*') 'DM entry #2 must be SATISFIED after approval publication.'
$approvedContractEntries = @('3W', '3J', '3P')
foreach ($entryId in $approvedContractEntries) {
    $entryLine = @($entryStatus -split "`r?`n" | Where-Object { $_ -match ('^\| ' + [regex]::Escape($entryId) + ' \|') }) | Select-Object -First 1
    Assert-True ($null -ne $entryLine -and $entryLine -match 'SATISFIED') "Gate A contract entry $entryId must be SATISFIED after approval publication."
}
$g03Line = @($entryStatus -split "`r?`n" | Where-Object { $_ -match '^\| G-03 ' }) | Select-Object -First 1
Assert-True ($null -ne $g03Line -and $g03Line -match 'NOT_VERIFIED' -and $g03Line -match 'Gate A' -and $g03Line -notmatch 'A-2xx.*BLOCKED') 'Review Eval must remain an explicit Gate A exit condition and must not be restored as a blanket A-2xx blocker.'
Write-Output '[PASS] GATE-001: the entry table preserves per-work-item module/environment/data gates and the G-03 exit condition.'

Write-Output 'PASS: Gate A closure approval publication validation completed.'
