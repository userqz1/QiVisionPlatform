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

function Invoke-TestGit {
    param([string]$Root, [string[]]$Arguments)
    $output = @(& git -c 'core.excludesfile=' -c 'core.quotepath=false' -c 'core.safecrlf=false' -C $Root @Arguments 2>&1)
    if ($LASTEXITCODE -ne 0) {
        throw "git $($Arguments -join ' ') failed in test fixture.`n$($output -join [Environment]::NewLine)"
    }
    return @($output | ForEach-Object { [string]$_ })
}

function Set-TestJson {
    param([string]$Path, $Value)
    $Value | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $Path -Encoding UTF8
}

function New-V2Fixture {
    param([string]$Parent, [string]$Name, [switch]$NormalizeLf)

    $root = Join-Path $Parent $Name
    New-Item -ItemType Directory -Path (Join-Path $root 'docs\work-items') -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $root 'tools') -Force | Out-Null
    $workItemId = 'WI-TEST-V2-001'
    $workItemPath = Join-Path $root 'docs\work-items\WI-TEST-V2-001.md'
    if ($NormalizeLf) {
        '* text=auto eol=lf' | Set-Content -LiteralPath (Join-Path $root '.gitattributes') -Encoding ASCII
    }
    @"
# V2 Test Work Item

| Item | Value |
|---|---|
| Work Item | ``$workItemId`` |

## 4. Write scope

``````yaml
write_set:
  - tools/**
  - artifacts/evidence/$workItemId/**
read_only:
  - docs/**
protected:
  - contracts/**
``````

## 6. Acceptance

1. V2 envelope is valid.

## 7. Required commands

REQUIRED v2 validation.

## 8. Evidence

Evidence.

## 9. Stop conditions

Stop.

## 10. Done Checklist

- [ ] Reviewed
"@ | Set-Content -LiteralPath $workItemPath -Encoding UTF8
    'subject implementation' | Set-Content -LiteralPath (Join-Path $root 'tools\subject.txt') -Encoding UTF8

    & git -C $root init --quiet
    if ($LASTEXITCODE -ne 0) { throw 'git init failed in v2 fixture.' }
    Invoke-TestGit -Root $root -Arguments @('config', 'user.name', 'QiVision Governance Test') | Out-Null
    Invoke-TestGit -Root $root -Arguments @('config', 'user.email', 'governance-test@invalid.example') | Out-Null
    Invoke-TestGit -Root $root -Arguments @('config', 'core.autocrlf', 'false') | Out-Null
    $subjectPaths = @('docs/work-items/WI-TEST-V2-001.md', 'tools/subject.txt')
    if ($NormalizeLf) { $subjectPaths += '.gitattributes' }
    Invoke-TestGit -Root $root -Arguments (@('add', '--') + $subjectPaths) | Out-Null
    Invoke-TestGit -Root $root -Arguments @('commit', '--quiet', '-m', 'subject') | Out-Null
    $auditedCommit = [string](Invoke-TestGit -Root $root -Arguments @('rev-parse', 'HEAD') | Select-Object -First 1)

    $evidenceRoot = Join-Path $root "artifacts\evidence\$workItemId"
    New-Item -ItemType Directory -Path $evidenceRoot -Force | Out-Null
    $artifactPath = Join-Path $evidenceRoot 'unit.log'
    'verified v2 output' | Set-Content -LiteralPath $artifactPath -Encoding UTF8
    if ($NormalizeLf) {
        [System.IO.File]::WriteAllText($artifactPath, "verified v2 output`r`n", [System.Text.UTF8Encoding]::new($false))
    }
    if ($NormalizeLf) {
        $hashAlgorithm = [System.Security.Cryptography.SHA256]::Create()
        try {
            $artifactHash = ([System.BitConverter]::ToString($hashAlgorithm.ComputeHash([System.Text.UTF8Encoding]::new($false).GetBytes("verified v2 output`n")))).Replace('-', '')
        }
        finally {
            $hashAlgorithm.Dispose()
        }
    }
    else {
        $artifactHash = (Get-FileHash -LiteralPath $artifactPath -Algorithm SHA256).Hash
    }
    $manifestPath = Join-Path $evidenceRoot 'evidence-manifest.json'
    $manifest = [pscustomobject]@{
        schema_version = 'qivision.evidence-manifest/2'
        work_item = $workItemId
        audited_commit = $auditedCommit
        artifacts = @(
            [pscustomobject]@{ id = 'unit-log'; path = "artifacts/evidence/$workItemId/unit.log"; sha256 = $artifactHash }
        )
        required_checks = @(
            [pscustomobject]@{ id = 'REQ-1'; kind = 'command'; command = 'test-command'; exit_code = 0; status = 'PASS'; evidence_ids = @('unit-log') }
        )
        acceptance = @(
            [pscustomobject]@{ id = 'AC-1'; status = 'PASS'; evidence_ids = @('unit-log') }
        )
    }
    Set-TestJson -Path $manifestPath -Value $manifest
    if ($NormalizeLf) {
        $manifestText = ($manifest | ConvertTo-Json -Depth 10) -replace "`r?`n", "`r`n"
        [System.IO.File]::WriteAllText($manifestPath, $manifestText + "`r`n", [System.Text.UTF8Encoding]::new($false))
    }
    Invoke-TestGit -Root $root -Arguments @('add', '--', "artifacts/evidence/$workItemId/unit.log", "artifacts/evidence/$workItemId/evidence-manifest.json") | Out-Null
    Invoke-TestGit -Root $root -Arguments @('commit', '--quiet', '-m', 'evidence envelope') | Out-Null
    $head = [string](Invoke-TestGit -Root $root -Arguments @('rev-parse', 'HEAD') | Select-Object -First 1)

    [pscustomobject]@{
        root = $root
        work_item_id = $workItemId
        work_item_path = $workItemPath
        evidence_root = $evidenceRoot
        artifact_path = $artifactPath
        manifest_path = $manifestPath
        audited_commit = $auditedCommit
        head = $head
    }
}

function Get-V2ManifestCheck {
    param($Fixture)
    $head = [string](Invoke-TestGit -Root $Fixture.root -Arguments @('rev-parse', 'HEAD') | Select-Object -First 1)
    Test-QiVisionEvidenceManifest -RepositoryRoot $Fixture.root -WorkItemPath $Fixture.work_item_path -EvidenceManifestPath $Fixture.manifest_path -ExpectedHead $head
}

function Commit-V2FixtureChange {
    param($Fixture, [string]$Message)
    Invoke-TestGit -Root $Fixture.root -Arguments @('add', '-A') | Out-Null
    Invoke-TestGit -Root $Fixture.root -Arguments @('commit', '--quiet', '-m', $Message) | Out-Null
}

function Assert-V2BlocksWith {
    param($Fixture, [string]$Pattern, [string]$Message)
    $check = Get-V2ManifestCheck -Fixture $Fixture
    Assert-True ($check.status -eq 'BLOCK' -and $check.message -match $Pattern) $Message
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

    # Evidence Manifest v2: a valid subject commit followed by a path-confined,
    # tracked evidence envelope must pass without referring to the envelope HEAD.
    $validV2 = New-V2Fixture -Parent $tempRoot -Name 'v2-valid'
    $validV2Check = Get-V2ManifestCheck -Fixture $validV2
    Assert-True ($validV2Check.status -eq 'PASS') ("Valid v2 evidence envelope must pass: " + $validV2Check.message)

    $missingCommit = New-V2Fixture -Parent $tempRoot -Name 'v2-missing-commit'
    $missingManifest = Get-Content -LiteralPath $missingCommit.manifest_path -Raw -Encoding UTF8 | ConvertFrom-Json
    $missingManifest.audited_commit = ('f' * 40)
    Set-TestJson -Path $missingCommit.manifest_path -Value $missingManifest
    Commit-V2FixtureChange -Fixture $missingCommit -Message 'invalid missing audited commit'
    Assert-V2BlocksWith -Fixture $missingCommit -Pattern 'does not exist as a commit' -Message 'A missing audited_commit must BLOCK.'

    $nonAncestor = New-V2Fixture -Parent $tempRoot -Name 'v2-non-ancestor'
    Invoke-TestGit -Root $nonAncestor.root -Arguments @('branch', 'side', $nonAncestor.audited_commit) | Out-Null
    Invoke-TestGit -Root $nonAncestor.root -Arguments @('checkout', '--quiet', 'side') | Out-Null
    'side history' | Set-Content -LiteralPath (Join-Path $nonAncestor.root 'tools\side.txt') -Encoding UTF8
    Invoke-TestGit -Root $nonAncestor.root -Arguments @('add', '--', 'tools/side.txt') | Out-Null
    Invoke-TestGit -Root $nonAncestor.root -Arguments @('commit', '--quiet', '-m', 'side commit') | Out-Null
    $sideCommit = [string](Invoke-TestGit -Root $nonAncestor.root -Arguments @('rev-parse', 'HEAD') | Select-Object -First 1)
    Invoke-TestGit -Root $nonAncestor.root -Arguments @('checkout', '--quiet', 'master') | Out-Null
    $nonAncestorManifest = Get-Content -LiteralPath $nonAncestor.manifest_path -Raw -Encoding UTF8 | ConvertFrom-Json
    $nonAncestorManifest.audited_commit = $sideCommit
    Set-TestJson -Path $nonAncestor.manifest_path -Value $nonAncestorManifest
    Commit-V2FixtureChange -Fixture $nonAncestor -Message 'invalid non-ancestor audited commit'
    Assert-V2BlocksWith -Fixture $nonAncestor -Pattern 'is not an ancestor of HEAD' -Message 'A non-ancestor audited_commit must BLOCK.'

    $equalHead = New-V2Fixture -Parent $tempRoot -Name 'v2-equal-head'
    $equalManifest = Get-Content -LiteralPath $equalHead.manifest_path -Raw -Encoding UTF8 | ConvertFrom-Json
    $equalManifest.audited_commit = $equalHead.head
    Set-TestJson -Path $equalHead.manifest_path -Value $equalManifest
    Assert-V2BlocksWith -Fixture $equalHead -Pattern 'strict ancestor.*cannot equal HEAD' -Message 'audited_commit equal to HEAD must BLOCK.'

    $outsideChange = New-V2Fixture -Parent $tempRoot -Name 'v2-outside-change'
    'forbidden envelope source change' | Set-Content -LiteralPath (Join-Path $outsideChange.root 'tools\after-audit.txt') -Encoding UTF8
    Commit-V2FixtureChange -Fixture $outsideChange -Message 'invalid source change in envelope'
    Assert-V2BlocksWith -Fixture $outsideChange -Pattern 'history touches paths outside artifacts/evidence/WI-TEST-V2-001/' -Message 'An evidence-envelope source change must BLOCK.'

    $touchAndRestore = New-V2Fixture -Parent $tempRoot -Name 'v2-touch-and-restore'
    'temporarily changed outside evidence' | Set-Content -LiteralPath (Join-Path $touchAndRestore.root 'tools\temporary.txt') -Encoding UTF8
    Commit-V2FixtureChange -Fixture $touchAndRestore -Message 'invalid temporary source change'
    Invoke-TestGit -Root $touchAndRestore.root -Arguments @('rm', '--', 'tools/temporary.txt') | Out-Null
    Invoke-TestGit -Root $touchAndRestore.root -Arguments @('commit', '--quiet', '-m', 'restore final tree') | Out-Null
    Assert-V2BlocksWith -Fixture $touchAndRestore -Pattern 'history touches paths outside artifacts/evidence/WI-TEST-V2-001/' -Message 'A source change later restored in the envelope history must still BLOCK.'

    $mergeEnvelope = New-V2Fixture -Parent $tempRoot -Name 'v2-merge-envelope'
    Invoke-TestGit -Root $mergeEnvelope.root -Arguments @('branch', 'evidence-side') | Out-Null
    Invoke-TestGit -Root $mergeEnvelope.root -Arguments @('checkout', '--quiet', 'evidence-side') | Out-Null
    'side evidence' | Set-Content -LiteralPath (Join-Path $mergeEnvelope.evidence_root 'side.log') -Encoding UTF8
    Commit-V2FixtureChange -Fixture $mergeEnvelope -Message 'side evidence'
    Invoke-TestGit -Root $mergeEnvelope.root -Arguments @('checkout', '--quiet', 'master') | Out-Null
    'main evidence' | Set-Content -LiteralPath (Join-Path $mergeEnvelope.evidence_root 'main.log') -Encoding UTF8
    Commit-V2FixtureChange -Fixture $mergeEnvelope -Message 'main evidence'
    Invoke-TestGit -Root $mergeEnvelope.root -Arguments @('merge', '--quiet', '--no-ff', 'evidence-side', '-m', 'invalid evidence merge') | Out-Null
    Assert-V2BlocksWith -Fixture $mergeEnvelope -Pattern 'evidence envelope commit must have exactly one parent' -Message 'A merge commit in the evidence envelope must BLOCK.'

    $untrackedManifest = New-V2Fixture -Parent $tempRoot -Name 'v2-untracked-manifest'
    Invoke-TestGit -Root $untrackedManifest.root -Arguments @('rm', '--cached', '--', 'artifacts/evidence/WI-TEST-V2-001/evidence-manifest.json') | Out-Null
    Invoke-TestGit -Root $untrackedManifest.root -Arguments @('commit', '--quiet', '-m', 'untrack manifest') | Out-Null
    Assert-V2BlocksWith -Fixture $untrackedManifest -Pattern 'Manifest is not a regular tracked file in HEAD' -Message 'An untracked v2 Manifest must BLOCK.'

    $untrackedArtifact = New-V2Fixture -Parent $tempRoot -Name 'v2-untracked-artifact'
    Invoke-TestGit -Root $untrackedArtifact.root -Arguments @('rm', '--cached', '--', 'artifacts/evidence/WI-TEST-V2-001/unit.log') | Out-Null
    Invoke-TestGit -Root $untrackedArtifact.root -Arguments @('commit', '--quiet', '-m', 'untrack artifact') | Out-Null
    Assert-V2BlocksWith -Fixture $untrackedArtifact -Pattern 'artifact is not a regular tracked file in HEAD' -Message 'An untracked v2 artifact must BLOCK.'

    $hashDrift = New-V2Fixture -Parent $tempRoot -Name 'v2-hash-drift'
    'changed after claimed hash' | Set-Content -LiteralPath $hashDrift.artifact_path -Encoding UTF8
    Commit-V2FixtureChange -Fixture $hashDrift -Message 'invalid artifact hash drift'
    Assert-V2BlocksWith -Fixture $hashDrift -Pattern 'artifact hash mismatch' -Message 'A v2 artifact hash mismatch must BLOCK.'

    $manifestWorktreeDrift = New-V2Fixture -Parent $tempRoot -Name 'v2-manifest-worktree-drift'
    $driftedManifest = Get-Content -LiteralPath $manifestWorktreeDrift.manifest_path -Raw -Encoding UTF8 | ConvertFrom-Json
    $driftedManifest.acceptance[0].status = 'NOT_VERIFIED'
    $driftedManifest.acceptance[0] | Add-Member -NotePropertyName 'reason' -NotePropertyValue 'drift probe'
    Set-TestJson -Path $manifestWorktreeDrift.manifest_path -Value $driftedManifest
    Assert-V2BlocksWith -Fixture $manifestWorktreeDrift -Pattern 'Manifest does not match HEAD after Git attribute filtering' -Message 'A v2 Manifest worktree drift must BLOCK.'

    $artifactWorktreeDrift = New-V2Fixture -Parent $tempRoot -Name 'v2-artifact-worktree-drift'
    'uncommitted artifact bytes' | Set-Content -LiteralPath $artifactWorktreeDrift.artifact_path -Encoding UTF8
    Assert-V2BlocksWith -Fixture $artifactWorktreeDrift -Pattern 'artifact does not match HEAD after Git attribute filtering' -Message 'A v2 artifact worktree drift must BLOCK.'

    $normalizedButRawDrift = New-V2Fixture -Parent $tempRoot -Name 'v2-normalized-raw-drift' -NormalizeLf
    $normalizedStatus = @(Invoke-TestGit -Root $normalizedButRawDrift.root -Arguments @('status', '--porcelain'))
    Assert-True ($normalizedStatus.Count -eq 0) 'The normalized-byte fixture must be Git-clean before raw-blob validation.'
    $normalizedCheck = Get-V2ManifestCheck -Fixture $normalizedButRawDrift
    Assert-True ($normalizedCheck.status -eq 'PASS') ("A Git-clean CRLF checkout over canonical LF blobs must pass v2: " + $normalizedCheck.message)

    $dirtyTree = New-V2Fixture -Parent $tempRoot -Name 'v2-dirty-tree'
    'untracked dirty file' | Set-Content -LiteralPath (Join-Path $dirtyTree.root 'dirty.txt') -Encoding UTF8
    Assert-V2BlocksWith -Fixture $dirtyTree -Pattern 'requires a clean worktree' -Message 'A dirty v2 worktree must BLOCK.'

    $wrongManifestPath = New-V2Fixture -Parent $tempRoot -Name 'v2-wrong-manifest-path'
    $alternateManifest = Join-Path $wrongManifestPath.evidence_root 'alternate.json'
    Copy-Item -LiteralPath $wrongManifestPath.manifest_path -Destination $alternateManifest
    Commit-V2FixtureChange -Fixture $wrongManifestPath -Message 'track noncanonical manifest copy'
    $wrongManifestPath.manifest_path = $alternateManifest
    Assert-V2BlocksWith -Fixture $wrongManifestPath -Pattern 'Manifest must use canonical path' -Message 'A non-canonical v2 Manifest path must BLOCK.'

    $selfArtifact = New-V2Fixture -Parent $tempRoot -Name 'v2-self-artifact'
    $selfManifest = Get-Content -LiteralPath $selfArtifact.manifest_path -Raw -Encoding UTF8 | ConvertFrom-Json
    $selfManifest.artifacts[0].path = 'artifacts/evidence/WI-TEST-V2-001/evidence-manifest.json'
    $selfManifest.artifacts[0].sha256 = ('A' * 64)
    Set-TestJson -Path $selfArtifact.manifest_path -Value $selfManifest
    Commit-V2FixtureChange -Fixture $selfArtifact -Message 'invalid self-listed manifest'
    Assert-V2BlocksWith -Fixture $selfArtifact -Pattern 'Manifest cannot list itself as an artifact' -Message 'A self-listed v2 Manifest must BLOCK.'

    $freeOverride = New-V2Fixture -Parent $tempRoot -Name 'v2-free-override'
    $overrideManifest = Get-Content -LiteralPath $freeOverride.manifest_path -Raw -Encoding UTF8 | ConvertFrom-Json
    $overrideManifest | Add-Member -NotePropertyName 'allowed_paths' -NotePropertyValue @('**')
    Set-TestJson -Path $freeOverride.manifest_path -Value $overrideManifest
    Commit-V2FixtureChange -Fixture $freeOverride -Message 'invalid free path override'
    Assert-V2BlocksWith -Fixture $freeOverride -Pattern 'does not allow additional top-level properties: allowed_paths' -Message 'A free-form v2 path override must BLOCK.'

    $outsideArtifact = New-V2Fixture -Parent $tempRoot -Name 'v2-outside-artifact'
    New-Item -ItemType Directory -Path (Join-Path $outsideArtifact.root 'artifacts\evidence\OTHER') -Force | Out-Null
    $outsideArtifactFile = Join-Path $outsideArtifact.root 'artifacts\evidence\OTHER\unit.log'
    'outside artifact' | Set-Content -LiteralPath $outsideArtifactFile -Encoding UTF8
    $outsideArtifactManifest = Get-Content -LiteralPath $outsideArtifact.manifest_path -Raw -Encoding UTF8 | ConvertFrom-Json
    $outsideArtifactManifest.artifacts[0].path = 'artifacts/evidence/OTHER/unit.log'
    $outsideArtifactManifest.artifacts[0].sha256 = (Get-FileHash -LiteralPath $outsideArtifactFile -Algorithm SHA256).Hash
    Set-TestJson -Path $outsideArtifact.manifest_path -Value $outsideArtifactManifest
    Commit-V2FixtureChange -Fixture $outsideArtifact -Message 'invalid outside artifact'
    Assert-V2BlocksWith -Fixture $outsideArtifact -Pattern 'artifact is outside derived envelope root' -Message 'A v2 artifact outside the derived root must BLOCK.'

    $duplicateArtifact = New-V2Fixture -Parent $tempRoot -Name 'v2-duplicate-artifact'
    $duplicateManifest = Get-Content -LiteralPath $duplicateArtifact.manifest_path -Raw -Encoding UTF8 | ConvertFrom-Json
    $duplicateManifest.artifacts = @($duplicateManifest.artifacts[0], [pscustomobject]@{
        id = 'second-id'
        path = $duplicateManifest.artifacts[0].path
        sha256 = $duplicateManifest.artifacts[0].sha256
    })
    Set-TestJson -Path $duplicateArtifact.manifest_path -Value $duplicateManifest
    Commit-V2FixtureChange -Fixture $duplicateArtifact -Message 'invalid duplicate artifact path'
    Assert-V2BlocksWith -Fixture $duplicateArtifact -Pattern 'duplicate artifact path' -Message 'A duplicate v2 artifact path must BLOCK.'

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

Write-Output 'PASS: governance unit and negative-path tests (v1 regression; v2 two positive plus 17 negative cases).'
