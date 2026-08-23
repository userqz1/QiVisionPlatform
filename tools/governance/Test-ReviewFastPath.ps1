[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ReviewedBase,

    [Parameter(Mandatory = $true)]
    [string]$CandidateHead,

    [string]$RepositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path,
    [switch]$BaseHasReviewPass,
    [switch]$DeclaredNoSemanticChange,
    [string[]]$FindingId = @(),
    [switch]$AsJson
)

$ErrorActionPreference = 'Stop'

function Invoke-Git {
    param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Arguments)
    $output = & git -C $RepositoryRoot @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "git $($Arguments -join ' ') failed: $($output -join [Environment]::NewLine)"
    }
    return @($output)
}

$null = Invoke-Git rev-parse --verify "$ReviewedBase^{commit}"
$null = Invoke-Git rev-parse --verify "$CandidateHead^{commit}"

$nameStatus = @(Invoke-Git diff --name-status --find-renames $ReviewedBase $CandidateHead)
$changes = @($nameStatus | ForEach-Object {
    $parts = $_ -split "`t"
    [pscustomobject]@{
        status = $parts[0]
        path = if ($parts.Count -gt 2) { $parts[-1] } else { $parts[1] }
    }
})

if ($changes.Count -eq 0) {
    $result = [ordered]@{
        classification = 'NO_CHANGE'
        reviewed_base = $ReviewedBase
        candidate_head = $CandidateHead
        changed_files = 0
        reasons = @('Trees have no changed paths.')
        finding_ids = @($FindingId)
    }
    if ($AsJson) { $result | ConvertTo-Json -Depth 5 } else { Write-Host 'FAST_REVIEW_NO_CHANGE' }
    exit 0
}

$paths = @($changes.path)
$reasons = [System.Collections.Generic.List[string]]::new()

$f3Patterns = @(
    '(^|/)decisions/',
    '(^|/)contracts/',
    '(^|/)(schema|vectors|error-registry|projection-registry)\.(json|ya?ml)$',
    '(ForgeApi|Ports|OperationStates|CanonicalJson|PepIdentityProjection)\.(cs|h|hpp)$',
    '(Identity|Canonicalization|Protocol|ABI|Lease|Outbox|Signing|License|Security|Publish|ReleaseBinding)',
    '(^|/)AGENTS\.md$'
)

$f3 = @($paths | Where-Object {
    $path = $_
    $f3Patterns | Where-Object { $path -match $_ } | Select-Object -First 1
})

$production = @($paths | Where-Object { $_ -match '(^|/)(src|include|modules?)/' })
$rootBuild = @($paths | Where-Object { $_ -match '(^|/)(CMakeLists\.txt|Directory\.Build\.(props|targets)|[^/]+\.slnx?|global\.json)$' })
$authoritativeDocs = @($paths | Where-Object {
    $_ -match '(^|/)docs/(architecture|pep|modules)/' -and
    $_ -notmatch '(^|/)docs/(work-items|reviews)/'
})
$onlyEvidence = @($paths | Where-Object {
    $_ -notmatch '(^|/)(evidence|out|screenshots?|reviews)/'
}).Count -eq 0

$classification = 'F2_MODULE_FULL'

if ($f3.Count -gt 0) {
    $classification = 'F3_CONTRACT_SYSTEM'
    $reasons.Add("High-risk/public paths matched: $($f3 -join ', ')")
} elseif ($authoritativeDocs.Count -gt 0 -and -not $DeclaredNoSemanticChange) {
    $classification = 'F3_CONTRACT_SYSTEM'
    $reasons.Add('Authoritative architecture/PEP/module documentation changed without a no-semantic-change declaration.')
} elseif ($onlyEvidence) {
    $classification = 'F0_AUTOMATED'
    $reasons.Add('Only evidence/output/review artifacts changed.')
} elseif ($BaseHasReviewPass -and $FindingId.Count -gt 0 -and $rootBuild.Count -eq 0) {
    $classification = 'F1_LIMITED_DIFF'
    $reasons.Add('Exact reviewed base and finding IDs were supplied; no automatic F3 trigger matched.')
} elseif ($DeclaredNoSemanticChange -and $production.Count -eq 0 -and $rootBuild.Count -eq 0) {
    $classification = 'F1_LIMITED_DIFF'
    $reasons.Add('Non-production diff declares semantic conservation; Reviewer must verify the conservation evidence.')
} elseif ($production.Count -gt 0 -or $rootBuild.Count -gt 0) {
    $classification = 'F2_MODULE_FULL'
    $reasons.Add('Production source or root build graph changed without limited-review eligibility.')
} else {
    $classification = 'F1_LIMITED_DIFF'
    $reasons.Add('Change is outside production/public-risk paths; limited review remains subject to Reviewer confirmation.')
}

$result = [ordered]@{
    classification = $classification
    reviewed_base = $ReviewedBase
    candidate_head = $CandidateHead
    changed_files = $changes.Count
    finding_ids = @($FindingId)
    declared_no_semantic_change = [bool]$DeclaredNoSemanticChange
    base_has_review_pass = [bool]$BaseHasReviewPass
    reasons = @($reasons)
    changes = @($changes)
    disclaimer = 'This classifier never produces Reviewer PASS or Human Approval; actual semantics may only raise the tier.'
}

if ($AsJson) {
    $result | ConvertTo-Json -Depth 6
} else {
    Write-Host "FAST_REVIEW_CLASSIFICATION=$classification files=$($changes.Count)"
    $reasons | ForEach-Object { Write-Host "REASON=$_" }
    $changes | ForEach-Object { Write-Host "CHANGE=$($_.status)`t$($_.path)" }
}
