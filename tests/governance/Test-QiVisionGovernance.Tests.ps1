[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
Import-Module (Join-Path $repositoryRoot 'tools\governance\QiVision.Governance.psm1') -Force

$failures = [System.Collections.Generic.List[string]]::new()

function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) {
        $script:failures.Add($Message)
    }
}

Assert-True (Test-QiVisionPathMatch -RepositoryPath 'docs/gates/review-eval/report.md' -ScopePattern 'docs/gates/review-eval/**') 'Recursive write_set must accept a descendant.'
Assert-True (-not (Test-QiVisionPathMatch -RepositoryPath 'docs/gates/other/report.md' -ScopePattern 'docs/gates/review-eval/**')) 'Recursive write_set must reject a sibling.'
Assert-True (Test-QiVisionPathMatch -RepositoryPath 'CMakeLists.txt' -ScopePattern 'CMakeLists.txt') 'Literal root file must match.'
Assert-True (Test-QiVisionPathMatch -RepositoryPath 'tests/data-manifests/a.json' -ScopePattern 'tests/*-manifests/**') 'Wildcard path must match.'

$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("QiVisionGovernanceTests-" + [Guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $tempRoot 'docs\out') -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $tempRoot 'docs\protected') -Force | Out-Null
    $workItem = Join-Path $tempRoot 'WI.md'
    @'
# Test Work Item

## 4. Write scope

```yaml
write_set:
  - docs/out/**
read_only:
  - docs/**
protected:
  - docs/protected/**
```

## 6. Acceptance

1. One.

## 7. Required commands

REQUIRED

## 8. Evidence

Evidence.

## 9. Stop conditions

Stop.

## 10. Done Checklist

- [ ] Done
'@ | Set-Content -LiteralPath $workItem -Encoding UTF8

    $scope = Get-QiVisionWorkItemScope -WorkItemPath $workItem
    Assert-True ($scope.write_set.Count -eq 1) 'Parser must return one write_set entry.'
    Assert-True ($scope.protected.Count -eq 1) 'Parser must return one protected entry.'

    $allowed = @(Test-QiVisionWorkItemChanges -ChangedFiles @('docs/out/report.md') -Scope $scope)
    Assert-True (@($allowed | Where-Object { $_.status -eq 'BLOCK' }).Count -eq 0) 'Allowed file must not BLOCK.'

    $outside = @(Test-QiVisionWorkItemChanges -ChangedFiles @('README.md') -Scope $scope)
    Assert-True (@($outside | Where-Object { $_.id -eq 'SCOPE-003' -and $_.status -eq 'BLOCK' }).Count -eq 1) 'Outside file must BLOCK.'

    $protected = @(Test-QiVisionWorkItemChanges -ChangedFiles @('docs/protected/source.md') -Scope $scope)
    Assert-True (@($protected | Where-Object { $_.id -eq 'SCOPE-002' -and $_.status -eq 'BLOCK' }).Count -eq 1) 'Protected file must BLOCK.'

    $shape = @(Test-QiVisionWorkItemEvidenceShape -WorkItemPath $workItem)
    Assert-True (@($shape | Where-Object { $_.id -eq 'EVIDENCE-001' -and $_.status -eq 'PASS' }).Count -eq 1) 'Evidence shape must pass.'
    Assert-True (@($shape | Where-Object { $_.id -eq 'EVIDENCE-002' -and $_.status -eq 'NOT_VERIFIED' }).Count -eq 1) 'Semantic evidence must remain NOT_VERIFIED.'

    $evidenceFile = Join-Path $tempRoot 'docs\out\evidence.log'
    'verified output' | Set-Content -LiteralPath $evidenceFile -Encoding UTF8
    $evidenceHash = (Get-FileHash -LiteralPath $evidenceFile -Algorithm SHA256).Hash
    $manifestPath = Join-Path $tempRoot 'evidence.json'
    $manifest = [pscustomobject]@{
        schema_version = 'qivision.evidence-manifest/1'
        work_item = 'WI-TEST'
        builder_commit = 'abc123'
        artifacts = @(
            [pscustomobject]@{ id = 'log-1'; path = 'docs/out/evidence.log'; sha256 = $evidenceHash }
        )
        required_checks = @(
            [pscustomobject]@{ id = 'REQ-1'; kind = 'command'; command = 'test-command'; exit_code = 0; status = 'PASS'; evidence_ids = @('log-1') }
        )
        acceptance = @(
            [pscustomobject]@{ id = 'AC-1'; status = 'PASS'; evidence_ids = @('log-1') }
        )
    }
    $manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    $manifestCheck = Test-QiVisionEvidenceManifest -RepositoryRoot $tempRoot -WorkItemPath $workItem -EvidenceManifestPath $manifestPath -ExpectedHead 'abc123'
    Assert-True ($manifestCheck.status -eq 'PASS') ("Valid hash-bound Evidence Manifest must pass: " + $manifestCheck.message)

    $manifest.artifacts[0].sha256 = ('0' * 64)
    $manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    $badManifestCheck = Test-QiVisionEvidenceManifest -RepositoryRoot $tempRoot -WorkItemPath $workItem -EvidenceManifestPath $manifestPath -ExpectedHead 'abc123'
    Assert-True ($badManifestCheck.status -eq 'BLOCK') 'Artifact hash mismatch must BLOCK.'

    # Regression: Git defaults to octal-quoting non-ASCII paths. Build the
    # path from code points so this Windows PowerShell 5.1 script stays ASCII,
    # then prove the real Git diff result still matches a protected rule.
    $nonAsciiName = -join @(
        [char]0x6A21, [char]0x5757, [char]0x8FB9, [char]0x754C,
        [char]0x4E0E, [char]0x4F9D, [char]0x8D56, [char]0x89C4,
        [char]0x5219)
    $gitRoot = Join-Path $tempRoot 'git-nonascii'
    $protectedDirectory = Join-Path $gitRoot 'docs\architecture'
    New-Item -ItemType Directory -Path $protectedDirectory -Force | Out-Null
    $protectedRelative = "docs/architecture/$nonAsciiName.md"
    $protectedFile = Join-Path $protectedDirectory "$nonAsciiName.md"
    'baseline' | Set-Content -LiteralPath $protectedFile -Encoding UTF8

    & git -C $gitRoot init --quiet
    if ($LASTEXITCODE -ne 0) { throw 'git init failed in non-ASCII path regression test.' }
    & git -C $gitRoot config core.quotepath true
    & git -C $gitRoot config user.name 'QiVision Governance Test'
    & git -C $gitRoot config user.email 'governance-test@invalid.example'
    & git -C $gitRoot add -- $protectedRelative
    & git -C $gitRoot commit --quiet -m 'baseline'
    if ($LASTEXITCODE -ne 0) { throw 'baseline commit failed in non-ASCII path regression test.' }
    'protected change' | Add-Content -LiteralPath $protectedFile -Encoding UTF8
    & git -C $gitRoot add -- $protectedRelative
    & git -C $gitRoot commit --quiet -m 'modify protected non-ASCII path'
    if ($LASTEXITCODE -ne 0) { throw 'change commit failed in non-ASCII path regression test.' }

    $changedFiles = @(Get-QiVisionChangedFiles -RepositoryRoot $gitRoot -BaseRef 'HEAD~1')
    Assert-True ($changedFiles -contains $protectedRelative) 'Changed-file discovery must return the UTF-8 repository path, not a quoted octal path.'
    $nonAsciiScope = [pscustomobject]@{
        write_set = @('docs/out/**')
        read_only = @('docs/**')
        protected = @($protectedRelative)
    }
    $nonAsciiChecks = @(Test-QiVisionWorkItemChanges -ChangedFiles $changedFiles -Scope $nonAsciiScope)
    Assert-True (@($nonAsciiChecks | Where-Object { $_.id -eq 'SCOPE-002' -and $_.status -eq 'BLOCK' }).Count -eq 1) 'A changed protected non-ASCII path must BLOCK SCOPE-002.'

    # Regression: Windows PowerShell 5.1 must pass a char array to TrimStart.
    # A two-character string such as '\\' cannot bind to System.Char and used
    # to crash Bootstrap isolation as soon as any build file was enumerated.
    $bootstrapRoot = Join-Path $tempRoot 'bootstrap-isolation'
    $bootstrapModule = Join-Path $bootstrapRoot $nonAsciiName
    New-Item -ItemType Directory -Path $bootstrapModule -Force | Out-Null
    $bootstrapCMake = Join-Path $bootstrapModule 'CMakeLists.txt'
    "add_library(test_target INTERFACE)" | Set-Content -LiteralPath $bootstrapCMake -Encoding UTF8
    $bootstrapPass = Test-QiVisionBootstrapIsolation -RepositoryRoot $bootstrapRoot
    Assert-True ($bootstrapPass.status -eq 'PASS') 'Bootstrap isolation must run under Windows PowerShell 5.1 and accept an isolated target in a non-ASCII path.'

    "target_link_libraries(test_target INTERFACE forbidden_target)" | Add-Content -LiteralPath $bootstrapCMake -Encoding UTF8
    $bootstrapBlock = Test-QiVisionBootstrapIsolation -RepositoryRoot $bootstrapRoot
    Assert-True ($bootstrapBlock.status -eq 'BLOCK') 'Bootstrap isolation must report a dependency declaration after path normalization.'
}
finally {
    $resolvedTemp = [System.IO.Path]::GetFullPath($tempRoot)
    $systemTemp = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath())
    if ($resolvedTemp.StartsWith($systemTemp, [System.StringComparison]::OrdinalIgnoreCase) -and
        $resolvedTemp -match '[\\/]QiVisionGovernanceTests-[0-9a-f]{32}$' -and
        (Test-Path -LiteralPath $resolvedTemp)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Error $_ }
    exit 1
}

Write-Output 'PASS: governance unit and negative-path tests.'
