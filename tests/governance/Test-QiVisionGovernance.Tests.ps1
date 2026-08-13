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
    param(
        [string]$Parent,
        [string]$Name,
        [switch]$NormalizeLf,
        [switch]$ComplexArtifact,
        [switch]$OutsideSubjectArtifact,
        [switch]$ManifestFilterAttack,
        [switch]$ManifestV2ToV1Filter,
        [ValidateSet('sha1', 'sha256')][string]$ObjectFormat = 'sha1'
    )

    $root = Join-Path $Parent $Name
    New-Item -ItemType Directory -Path (Join-Path $root 'docs\work-items') -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $root 'tools') -Force | Out-Null
    $workItemId = 'WI-TEST-V2-001'
    $workItemPath = Join-Path $root 'docs\work-items\WI-TEST-V2-001.md'
    '/artifacts/' | Set-Content -LiteralPath (Join-Path $root '.gitignore') -Encoding ASCII
    if ($NormalizeLf) {
        '* text=auto eol=lf' | Set-Content -LiteralPath (Join-Path $root '.gitattributes') -Encoding ASCII
    }
    if ($ManifestFilterAttack) {
        'artifacts/evidence/WI-TEST-V2-001/evidence-manifest.json filter=manifest-attack' |
            Set-Content -LiteralPath (Join-Path $root '.gitattributes') -Encoding ASCII
        @'
import sys
data = sys.stdin.buffer.read()
if sys.argv[1] == "clean":
    data = data.replace(b'qivision.evidence-manifest/2', b'qivision.evidence-manifest/999')
elif sys.argv[1] == "smudge":
    data = data.replace(b'qivision.evidence-manifest/999', b'qivision.evidence-manifest/2')
sys.stdout.buffer.write(data)
'@ | Set-Content -LiteralPath (Join-Path $root 'filter-manifest.py') -Encoding ASCII
    }
    elseif ($ManifestV2ToV1Filter) {
        'artifacts/evidence/WI-TEST-V2-001/evidence-manifest.json filter=manifest-v2-v1' |
            Set-Content -LiteralPath (Join-Path $root '.gitattributes') -Encoding ASCII
        @'
import sys
data = sys.stdin.buffer.read()
if sys.argv[1] == "clean":
    data = data.replace(b'qivision.evidence-manifest/1', b'qivision.evidence-manifest/2')
elif sys.argv[1] == "smudge":
    data = data.replace(b'qivision.evidence-manifest/2', b'qivision.evidence-manifest/1')
sys.stdout.buffer.write(data)
'@ | Set-Content -LiteralPath (Join-Path $root 'filter-manifest.py') -Encoding ASCII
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
    if ($OutsideSubjectArtifact) {
        New-Item -ItemType Directory -Path (Join-Path $root 'shared') -Force | Out-Null
        'subject-side artifact' | Set-Content -LiteralPath (Join-Path $root 'shared\outside.log') -Encoding UTF8
    }

    & git -C $root init --quiet "--object-format=$ObjectFormat"
    if ($LASTEXITCODE -ne 0) { throw 'git init failed in v2 fixture.' }
    Invoke-TestGit -Root $root -Arguments @('config', 'user.name', 'QiVision Governance Test') | Out-Null
    Invoke-TestGit -Root $root -Arguments @('config', 'user.email', 'governance-test@invalid.example') | Out-Null
    Invoke-TestGit -Root $root -Arguments @('config', 'core.autocrlf', 'false') | Out-Null
    if ($ManifestFilterAttack) {
        Invoke-TestGit -Root $root -Arguments @('config', 'filter.manifest-attack.clean', 'python filter-manifest.py clean') | Out-Null
        Invoke-TestGit -Root $root -Arguments @('config', 'filter.manifest-attack.smudge', 'python filter-manifest.py smudge') | Out-Null
        Invoke-TestGit -Root $root -Arguments @('config', 'filter.manifest-attack.required', 'true') | Out-Null
    }
    elseif ($ManifestV2ToV1Filter) {
        Invoke-TestGit -Root $root -Arguments @('config', 'filter.manifest-v2-v1.clean', 'python filter-manifest.py clean') | Out-Null
        Invoke-TestGit -Root $root -Arguments @('config', 'filter.manifest-v2-v1.smudge', 'python filter-manifest.py smudge') | Out-Null
        Invoke-TestGit -Root $root -Arguments @('config', 'filter.manifest-v2-v1.required', 'true') | Out-Null
    }
    $subjectPaths = @('.gitignore', 'docs/work-items/WI-TEST-V2-001.md', 'tools/subject.txt')
    if ($NormalizeLf) { $subjectPaths += '.gitattributes' }
    if ($ManifestFilterAttack -or $ManifestV2ToV1Filter) { $subjectPaths += @('.gitattributes', 'filter-manifest.py') }
    if ($OutsideSubjectArtifact) { $subjectPaths += 'shared/outside.log' }
    Invoke-TestGit -Root $root -Arguments (@('add', '--') + $subjectPaths) | Out-Null
    Invoke-TestGit -Root $root -Arguments @('commit', '--quiet', '-m', 'subject') | Out-Null
    $auditedCommit = [string](Invoke-TestGit -Root $root -Arguments @('rev-parse', 'HEAD') | Select-Object -First 1)

    $evidenceRoot = Join-Path $root "artifacts\evidence\$workItemId"
    New-Item -ItemType Directory -Path $evidenceRoot -Force | Out-Null
    $artifactRelative = if ($ComplexArtifact) {
        "artifacts/evidence/$workItemId/证据 文件.bin"
    }
    else {
        "artifacts/evidence/$workItemId/unit.log"
    }
    $artifactPath = Join-Path $root $artifactRelative.Replace('/', '\')
    if ($ComplexArtifact) {
        $bytes = [byte[]]::new(2MB + 17)
        for ($index = 0; $index -lt $bytes.Length; $index++) {
            $bytes[$index] = [byte]($index % 251)
        }
        $bytes[0] = 0
        $bytes[1024] = 0
        [System.IO.File]::WriteAllBytes($artifactPath, $bytes)
    }
    else {
        'verified v2 output' | Set-Content -LiteralPath $artifactPath -Encoding UTF8
    }
    if ($NormalizeLf -and -not $ComplexArtifact) {
        [System.IO.File]::WriteAllText($artifactPath, "verified v2 output`r`n", [System.Text.UTF8Encoding]::new($false))
    }
    if ($NormalizeLf -and -not $ComplexArtifact) {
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
        schema_version = if ($ManifestV2ToV1Filter) { 'qivision.evidence-manifest/1' } else { 'qivision.evidence-manifest/2' }
        work_item = $workItemId
        audited_commit = $auditedCommit
        artifacts = @(
            [pscustomobject]@{ id = 'unit-log'; path = $artifactRelative; sha256 = $artifactHash }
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
    Invoke-TestGit -Root $root -Arguments @('add', '-f', '--', $artifactRelative, "artifacts/evidence/$workItemId/evidence-manifest.json") | Out-Null
    Invoke-TestGit -Root $root -Arguments @('commit', '--quiet', '-m', 'evidence envelope') | Out-Null
    $head = [string](Invoke-TestGit -Root $root -Arguments @('rev-parse', 'HEAD') | Select-Object -First 1)

    [pscustomobject]@{
        root = $root
        work_item_id = $workItemId
        work_item_path = $workItemPath
        evidence_root = $evidenceRoot
        artifact_path = $artifactPath
        manifest_path = $manifestPath
        artifact_relative = $artifactRelative
        outside_artifact_path = if ($OutsideSubjectArtifact) { 'shared/outside.log' } else { $null }
        audited_commit = $auditedCommit
        head = $head
    }
}

function New-V1RouteFilterFixture {
    param(
        [string]$Parent,
        [string]$Name,
        [ValidateSet('1', '999')][string]$HeadVersion,
        [ValidateSet('1', '2')][string]$CheckoutVersion
    )

    $root = Join-Path $Parent $Name
    New-Item -ItemType Directory -Path (Join-Path $root 'docs\out') -Force | Out-Null
    $workItemPath = Join-Path $root 'WI.md'
    @'
# Filtered V1 Work Item

| Item | Value |
|---|---|
| Work Item | `WI-TEST` |

## 4. Write scope

```yaml
write_set:
  - docs/out/**
read_only:
  - docs/**
protected:
  - contracts/**
```

## 6. Acceptance

1. V1 Manifest is valid.

## 7. Required commands

REQUIRED v1 validation.

## 8. Evidence

Evidence.

## 9. Stop conditions

Stop.

## 10. Done Checklist

- [ ] Reviewed
'@ | Set-Content -LiteralPath $workItemPath -Encoding UTF8

    $artifactPath = Join-Path $root 'docs\out\evidence.log'
    'verified v1 output' | Set-Content -LiteralPath $artifactPath -Encoding UTF8
    $artifactHash = (Get-FileHash -LiteralPath $artifactPath -Algorithm SHA256).Hash
    $manifestPath = Join-Path $root 'evidence.json'
    $manifest = [pscustomobject]@{
        schema_version = "qivision.evidence-manifest/$CheckoutVersion"
        work_item = 'WI-TEST'
        builder_commit = 'abc123'
        artifacts = @(
            [pscustomobject]@{ id = 'v1-log'; path = 'docs/out/evidence.log'; sha256 = $artifactHash }
        )
        required_checks = @(
            [pscustomobject]@{ id = 'REQ-1'; kind = 'command'; command = 'test-command'; exit_code = 0; status = 'PASS'; evidence_ids = @('v1-log') }
        )
        acceptance = @(
            [pscustomobject]@{ id = 'AC-1'; status = 'PASS'; evidence_ids = @('v1-log') }
        )
    }
    Set-TestJson -Path $manifestPath -Value $manifest
    'evidence.json filter=manifest-route' | Set-Content -LiteralPath (Join-Path $root '.gitattributes') -Encoding ASCII
    @'
import sys
data = sys.stdin.buffer.read()
head = ("qivision.evidence-manifest/" + sys.argv[2]).encode("ascii")
checkout = ("qivision.evidence-manifest/" + sys.argv[3]).encode("ascii")
if sys.argv[1] == "clean":
    data = data.replace(checkout, head)
elif sys.argv[1] == "smudge":
    data = data.replace(head, checkout)
sys.stdout.buffer.write(data)
'@ | Set-Content -LiteralPath (Join-Path $root 'filter-route.py') -Encoding ASCII

    & git -C $root init --quiet
    if ($LASTEXITCODE -ne 0) { throw 'git init failed in v1 route fixture.' }
    Invoke-TestGit -Root $root -Arguments @('config', 'user.name', 'QiVision Governance Test') | Out-Null
    Invoke-TestGit -Root $root -Arguments @('config', 'user.email', 'governance-test@invalid.example') | Out-Null
    Invoke-TestGit -Root $root -Arguments @('config', 'core.autocrlf', 'false') | Out-Null
    Invoke-TestGit -Root $root -Arguments @('config', 'filter.manifest-route.clean', "python filter-route.py clean $HeadVersion $CheckoutVersion") | Out-Null
    Invoke-TestGit -Root $root -Arguments @('config', 'filter.manifest-route.smudge', "python filter-route.py smudge $HeadVersion $CheckoutVersion") | Out-Null
    Invoke-TestGit -Root $root -Arguments @('config', 'filter.manifest-route.required', 'true') | Out-Null
    Invoke-TestGit -Root $root -Arguments @('add', '--', '.gitattributes', 'filter-route.py', 'WI.md', 'docs/out/evidence.log', 'evidence.json') | Out-Null
    Invoke-TestGit -Root $root -Arguments @('commit', '--quiet', '-m', 'filtered v1 route fixture') | Out-Null

    [pscustomobject]@{
        root = $root
        work_item_path = $workItemPath
        manifest_path = $manifestPath
        artifact_path = $artifactPath
    }
}

function Get-V2ManifestCheck {
    param($Fixture)
    $head = [string](Invoke-TestGit -Root $Fixture.root -Arguments @('rev-parse', 'HEAD') | Select-Object -First 1)
    Test-QiVisionEvidenceManifest -RepositoryRoot $Fixture.root -WorkItemPath $Fixture.work_item_path -EvidenceManifestPath $Fixture.manifest_path -ExpectedHead $head
}

function Commit-V2FixtureChange {
    param($Fixture, [string]$Message)
    Invoke-TestGit -Root $Fixture.root -Arguments @('add', '-A', '-f') | Out-Null
    Invoke-TestGit -Root $Fixture.root -Arguments @('commit', '--quiet', '-m', $Message) | Out-Null
}

function Assert-V2BlocksWith {
    param($Fixture, [string]$Pattern, [string]$Message)
    $check = Get-V2ManifestCheck -Fixture $Fixture
    Assert-True ($check.status -eq 'BLOCK' -and $check.message -match $Pattern) $Message
}

function Assert-OnlyV2Error {
    param($Fixture, [string]$Pattern, [string]$Message)
    $check = Get-V2ManifestCheck -Fixture $Fixture
    $messages = @([string]$check.message -split '; ')
    Assert-True ($check.status -eq 'BLOCK' -and $messages.Count -eq 1 -and $messages[0] -match $Pattern) ("$Message Actual: $($check.message)")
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

    $v1Root = Join-Path $tempRoot 'v1-regression'
    New-Item -ItemType Directory -Path (Join-Path $v1Root 'docs\out') -Force | Out-Null
    Copy-Item -LiteralPath $workItem -Destination (Join-Path $v1Root 'WI.md')
    $v1WorkItem = Join-Path $v1Root 'WI.md'
    $evidenceFile = Join-Path $v1Root 'docs\out\evidence.log'
    'verified output' | Set-Content -LiteralPath $evidenceFile -Encoding UTF8
    $evidenceHash = (Get-FileHash -LiteralPath $evidenceFile -Algorithm SHA256).Hash
    $manifestPath = Join-Path $v1Root 'evidence.json'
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
    & git -C $v1Root init --quiet
    if ($LASTEXITCODE -ne 0) { throw 'git init failed in legacy untracked v1 fixture.' }
    Invoke-TestGit -Root $v1Root -Arguments @('config', 'user.name', 'QiVision Governance Test') | Out-Null
    Invoke-TestGit -Root $v1Root -Arguments @('config', 'user.email', 'governance-test@invalid.example') | Out-Null
    Invoke-TestGit -Root $v1Root -Arguments @('add', '--', 'WI.md', 'docs/out/evidence.log') | Out-Null
    Invoke-TestGit -Root $v1Root -Arguments @('commit', '--quiet', '-m', 'legacy v1 subject without tracked manifest') | Out-Null
    $manifestCheck = Test-QiVisionEvidenceManifest -RepositoryRoot $v1Root -WorkItemPath $v1WorkItem -EvidenceManifestPath $manifestPath -ExpectedHead 'abc123'
    Assert-True ($manifestCheck.status -eq 'PASS') ("A legacy untracked v1 checkout Manifest absent from HEAD must retain its original PASS behavior: " + $manifestCheck.message)

    $manifest.artifacts[0].sha256 = ('0' * 64)
    $manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    $badManifestCheck = Test-QiVisionEvidenceManifest -RepositoryRoot $v1Root -WorkItemPath $v1WorkItem -EvidenceManifestPath $manifestPath -ExpectedHead 'abc123'
    Assert-True ($badManifestCheck.status -eq 'BLOCK') 'Artifact hash mismatch must BLOCK.'

    [System.IO.File]::WriteAllBytes($manifestPath, [byte[]](123, 34, 115, 99, 104, 101, 109, 97, 34, 58, 34, 255, 34, 125))
    $invalidUntrackedV1 = Test-QiVisionEvidenceManifest -RepositoryRoot $v1Root -WorkItemPath $v1WorkItem -EvidenceManifestPath $manifestPath -ExpectedHead 'abc123'
    Assert-True ($invalidUntrackedV1.id -eq 'EVIDENCE-003' -and $invalidUntrackedV1.status -eq 'BLOCK' -and $invalidUntrackedV1.message -match 'Legacy untracked v1 Evidence Manifest is not strict UTF-8 JSON') 'An untracked v1 Manifest absent from HEAD with invalid UTF-8 bytes must return structured EVIDENCE-003 BLOCK.'

    # P0 route authority: when the Manifest path exists at HEAD, both schema
    # routing and all Manifest fields come from that blob. A checkout filtered
    # into another version cannot choose the validator.
    $unknownHeadV1Checkout = New-V1RouteFilterFixture -Parent $tempRoot -Name 'route-head-999-checkout-v1' -HeadVersion 999 -CheckoutVersion 1
    $unknownStatus = @(Invoke-TestGit -Root $unknownHeadV1Checkout.root -Arguments @('status', '--porcelain'))
    $unknownCheckout = Get-Content -LiteralPath $unknownHeadV1Checkout.manifest_path -Raw -Encoding UTF8
    $unknownHead = (Invoke-TestGit -Root $unknownHeadV1Checkout.root -Arguments @('show', 'HEAD:evidence.json')) -join "`n"
    Assert-True ($unknownStatus.Count -eq 0) 'HEAD /999 to checkout v1 route fixture must be Git-clean.'
    Assert-True ($unknownCheckout -match 'qivision\.evidence-manifest/1') 'Route fixture checkout must present v1.'
    Assert-True ($unknownHead -match 'qivision\.evidence-manifest/999') 'Route fixture HEAD must contain /999.'
    $unknownCheck = Test-QiVisionEvidenceManifest -RepositoryRoot $unknownHeadV1Checkout.root -WorkItemPath $unknownHeadV1Checkout.work_item_path -EvidenceManifestPath $unknownHeadV1Checkout.manifest_path -ExpectedHead 'abc123'
    Assert-True ($unknownCheck.status -eq 'BLOCK' -and $unknownCheck.message -eq 'unsupported schema_version qivision.evidence-manifest/999') ("HEAD /999 with checkout v1 must route only from HEAD. Actual: " + $unknownCheck.message)

    # Target-sensitive control: change only the committed route from /999 to
    # /1 (the checkout and v1 body remain unchanged) and the result must PASS.
    Invoke-TestGit -Root $unknownHeadV1Checkout.root -Arguments @('config', 'filter.manifest-route.clean', 'python filter-route.py clean 1 1') | Out-Null
    Invoke-TestGit -Root $unknownHeadV1Checkout.root -Arguments @('config', 'filter.manifest-route.smudge', 'python filter-route.py smudge 1 1') | Out-Null
    Invoke-TestGit -Root $unknownHeadV1Checkout.root -Arguments @('add', '--renormalize', '--', 'evidence.json') | Out-Null
    Invoke-TestGit -Root $unknownHeadV1Checkout.root -Arguments @('commit', '--quiet', '-m', 'change only HEAD route to v1') | Out-Null
    $unknownControl = Test-QiVisionEvidenceManifest -RepositoryRoot $unknownHeadV1Checkout.root -WorkItemPath $unknownHeadV1Checkout.work_item_path -EvidenceManifestPath $unknownHeadV1Checkout.manifest_path -ExpectedHead 'abc123'
    Assert-True ($unknownControl.status -eq 'PASS') ("Changing only HEAD /999 to v1 must flip the same Manifest to PASS. Actual: " + $unknownControl.message)

    $v1HeadV2Checkout = New-V1RouteFilterFixture -Parent $tempRoot -Name 'route-head-v1-checkout-v2' -HeadVersion 1 -CheckoutVersion 2
    $v1RouteStatus = @(Invoke-TestGit -Root $v1HeadV2Checkout.root -Arguments @('status', '--porcelain'))
    $v1RouteCheckout = Get-Content -LiteralPath $v1HeadV2Checkout.manifest_path -Raw -Encoding UTF8
    $v1RouteHead = (Invoke-TestGit -Root $v1HeadV2Checkout.root -Arguments @('show', 'HEAD:evidence.json')) -join "`n"
    Assert-True ($v1RouteStatus.Count -eq 0) 'HEAD v1 to checkout v2 route fixture must be Git-clean.'
    Assert-True ($v1RouteCheckout -match 'qivision\.evidence-manifest/2') 'Route fixture checkout must present v2.'
    Assert-True ($v1RouteHead -match 'qivision\.evidence-manifest/1') 'Route fixture HEAD must contain v1.'
    $v1RouteCheck = Test-QiVisionEvidenceManifest -RepositoryRoot $v1HeadV2Checkout.root -WorkItemPath $v1HeadV2Checkout.work_item_path -EvidenceManifestPath $v1HeadV2Checkout.manifest_path -ExpectedHead 'abc123'
    Assert-True ($v1RouteCheck.status -eq 'PASS') ("HEAD v1 with checkout v2 must execute the committed v1 Manifest. Actual: " + $v1RouteCheck.message)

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
    $equalRelation = Test-QiVisionV2CommitRelation -RepositoryRoot $equalHead.root -AuditedCommit $equalHead.head -ExpectedHead $equalHead.head
    Assert-True (-not $equalRelation.ok -and $equalRelation.errors.Count -eq 1 -and
        $equalRelation.errors[0] -match 'strict ancestor.*cannot equal HEAD') 'audited_commit equal to HEAD must trigger only the equality rule.'
    $equalControl = Test-QiVisionV2CommitRelation -RepositoryRoot $equalHead.root -AuditedCommit $equalHead.audited_commit -ExpectedHead $equalHead.head
    Assert-True $equalControl.ok 'Changing only audited_commit from HEAD to its valid parent must flip the equality relation to PASS.'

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
    Assert-V2BlocksWith -Fixture $untrackedManifest -Pattern 'untracked Manifest compatibility accepts only qivision\.evidence-manifest/1' -Message 'An untracked v2 Manifest must BLOCK outside the isolated legacy v1 fallback.'

    $untrackedArtifact = New-V2Fixture -Parent $tempRoot -Name 'v2-untracked-artifact'
    Invoke-TestGit -Root $untrackedArtifact.root -Arguments @('rm', '--cached', '--', 'artifacts/evidence/WI-TEST-V2-001/unit.log') | Out-Null
    Invoke-TestGit -Root $untrackedArtifact.root -Arguments @('commit', '--quiet', '-m', 'untrack artifact') | Out-Null
    Assert-OnlyV2Error -Fixture $untrackedArtifact -Pattern 'artifact HEAD blob cannot be read' -Message 'An untracked v2 artifact must trigger only the tracked-blob rule.'
    Invoke-TestGit -Root $untrackedArtifact.root -Arguments @('add', '-f', '--', 'artifacts/evidence/WI-TEST-V2-001/unit.log') | Out-Null
    Invoke-TestGit -Root $untrackedArtifact.root -Arguments @('commit', '--quiet', '-m', 'restore tracked artifact') | Out-Null
    Assert-True ((Get-V2ManifestCheck -Fixture $untrackedArtifact).status -eq 'PASS') 'Restoring only artifact tracking must flip the untracked-artifact case to PASS.'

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

    # P0 regression: Git considers this worktree clean because the malicious
    # clean filter turns the checkout's valid /2 Manifest into the /999 blob
    # committed at HEAD. The validator must parse HEAD, never the checkout.
    $filterAttack = New-V2Fixture -Parent $tempRoot -Name 'v2-filter-attack' -ManifestFilterAttack
    $filterStatus = @(Invoke-TestGit -Root $filterAttack.root -Arguments @('status', '--porcelain'))
    $filterWorktreeText = Get-Content -LiteralPath $filterAttack.manifest_path -Raw -Encoding UTF8
    $filterHeadText = (Invoke-TestGit -Root $filterAttack.root -Arguments @('show', 'HEAD:artifacts/evidence/WI-TEST-V2-001/evidence-manifest.json')) -join "`n"
    Assert-True ($filterStatus.Count -eq 0) 'Malicious clean/smudge fixture must be Git-clean, otherwise it does not exercise the attack.'
    Assert-True ($filterWorktreeText -match 'qivision\.evidence-manifest/2') 'Malicious filter fixture checkout must contain the apparently valid Manifest.'
    Assert-True ($filterHeadText -match 'qivision\.evidence-manifest/999') 'Malicious filter fixture HEAD must contain the invalid Manifest.'
    Assert-V2BlocksWith -Fixture $filterAttack -Pattern 'unsupported schema_version qivision.evidence-manifest/999' -Message 'HEAD-fake/worktree-true Manifest filter attack must BLOCK from HEAD semantics.'

    $v2HeadV1Checkout = New-V2Fixture -Parent $tempRoot -Name 'route-head-v2-checkout-v1' -ManifestV2ToV1Filter
    $v2RouteStatus = @(Invoke-TestGit -Root $v2HeadV1Checkout.root -Arguments @('status', '--porcelain'))
    $v2RouteCheckout = Get-Content -LiteralPath $v2HeadV1Checkout.manifest_path -Raw -Encoding UTF8
    $v2RouteHead = (Invoke-TestGit -Root $v2HeadV1Checkout.root -Arguments @('show', 'HEAD:artifacts/evidence/WI-TEST-V2-001/evidence-manifest.json')) -join "`n"
    Assert-True ($v2RouteStatus.Count -eq 0) 'HEAD v2 to checkout v1 route fixture must be Git-clean.'
    Assert-True ($v2RouteCheckout -match 'qivision\.evidence-manifest/1') 'Route fixture checkout must present v1.'
    Assert-True ($v2RouteHead -match 'qivision\.evidence-manifest/2') 'Route fixture HEAD must contain v2.'
    $v2RouteCheck = Get-V2ManifestCheck -Fixture $v2HeadV1Checkout
    Assert-True ($v2RouteCheck.status -eq 'PASS') ("HEAD v2 with checkout v1 must execute the committed v2 Manifest. Actual: " + $v2RouteCheck.message)

    $complexArtifact = New-V2Fixture -Parent $tempRoot -Name 'v2-complex-artifact' -ComplexArtifact
    $complexCheck = Get-V2ManifestCheck -Fixture $complexArtifact
    Assert-True ($complexCheck.status -eq 'PASS') ("A >2 MiB binary artifact with NUL bytes and a non-ASCII spaced path must PASS: " + $complexCheck.message)

    $invalidUtf8Manifest = New-V2Fixture -Parent $tempRoot -Name 'v2-invalid-utf8-manifest'
    $invalidUtf8Bytes = [byte[]](123, 34, 115, 99, 104, 101, 109, 97, 34, 58, 34, 255, 34, 125)
    [System.IO.File]::WriteAllBytes($invalidUtf8Manifest.manifest_path, $invalidUtf8Bytes)
    Commit-V2FixtureChange -Fixture $invalidUtf8Manifest -Message 'invalid UTF-8 manifest blob'
    Assert-V2BlocksWith -Fixture $invalidUtf8Manifest -Pattern 'HEAD blob is not strict UTF-8 JSON' -Message 'Invalid UTF-8 in the committed Manifest blob must return EVIDENCE-003 BLOCK.'

    $invalidJsonManifest = New-V2Fixture -Parent $tempRoot -Name 'v2-invalid-json-manifest'
    [System.IO.File]::WriteAllText($invalidJsonManifest.manifest_path, '{not-json', [System.Text.UTF8Encoding]::new($false))
    Commit-V2FixtureChange -Fixture $invalidJsonManifest -Message 'invalid JSON manifest blob'
    Assert-V2BlocksWith -Fixture $invalidJsonManifest -Pattern 'HEAD blob is not strict UTF-8 JSON' -Message 'Invalid JSON in the committed Manifest blob must return EVIDENCE-003 BLOCK.'

    $missingRepository = Join-Path $tempRoot 'not-a-repository'
    New-Item -ItemType Directory -Path $missingRepository -Force | Out-Null
    $failedGitCheck = Test-QiVisionEvidenceManifest -RepositoryRoot $missingRepository -WorkItemPath $workItem -EvidenceManifestPath (Join-Path $missingRepository 'evidence.json') -ExpectedHead ('0' * 40)
    Assert-True ($failedGitCheck.id -eq 'EVIDENCE-003' -and $failedGitCheck.status -eq 'BLOCK') 'Git/process failures must be structured as EVIDENCE-003 BLOCK rather than escaping.'

    $sha256Probe = Join-Path $tempRoot 'sha256-probe'
    New-Item -ItemType Directory -Path $sha256Probe -Force | Out-Null
    & git -C $sha256Probe init --quiet --object-format=sha256 2>$null
    $sha256Supported = $LASTEXITCODE -eq 0
    Remove-Item -LiteralPath $sha256Probe -Recurse -Force
    if ($sha256Supported) {
        $sha256Fixture = New-V2Fixture -Parent $tempRoot -Name 'v2-sha256' -ObjectFormat sha256
        Assert-True ($sha256Fixture.audited_commit.Length -eq 64 -and $sha256Fixture.head.Length -eq 64) 'SHA-256 fixture must use complete 64-character object IDs.'
        $sha256Check = Get-V2ManifestCheck -Fixture $sha256Fixture
        Assert-True ($sha256Check.status -eq 'PASS') ("A real SHA-256 repository must pass v2: " + $sha256Check.message)
    }
    else {
        Write-Output 'NOT_VERIFIED: installed Git does not support git init --object-format=sha256; implementation uses detected object format and does not hard-code 40 characters.'
    }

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
    Assert-OnlyV2Error -Fixture $selfArtifact -Pattern 'Manifest cannot list itself as an artifact' -Message 'A self-listed v2 Manifest must trigger only the self-list rule.'
    $selfControl = Get-Content -LiteralPath $selfArtifact.manifest_path -Raw -Encoding UTF8 | ConvertFrom-Json
    $selfControl.artifacts[0].path = 'artifacts/evidence/WI-TEST-V2-001/unit.log'
    $selfControl.artifacts[0].sha256 = (Get-FileHash -LiteralPath $selfArtifact.artifact_path -Algorithm SHA256).Hash
    Set-TestJson -Path $selfArtifact.manifest_path -Value $selfControl
    Commit-V2FixtureChange -Fixture $selfArtifact -Message 'restore non-self artifact'
    Assert-True ((Get-V2ManifestCheck -Fixture $selfArtifact).status -eq 'PASS') 'Changing only the self-listed artifact back to the tracked artifact must flip to PASS.'

    $freeOverride = New-V2Fixture -Parent $tempRoot -Name 'v2-free-override'
    $overrideManifest = Get-Content -LiteralPath $freeOverride.manifest_path -Raw -Encoding UTF8 | ConvertFrom-Json
    $overrideManifest | Add-Member -NotePropertyName 'allowed_paths' -NotePropertyValue @('**')
    Set-TestJson -Path $freeOverride.manifest_path -Value $overrideManifest
    Commit-V2FixtureChange -Fixture $freeOverride -Message 'invalid free path override'
    Assert-V2BlocksWith -Fixture $freeOverride -Pattern 'does not allow additional top-level properties: allowed_paths' -Message 'A free-form v2 path override must BLOCK.'

    $outsideArtifact = New-V2Fixture -Parent $tempRoot -Name 'v2-outside-artifact' -OutsideSubjectArtifact
    $outsideArtifactFile = Join-Path $outsideArtifact.root 'shared\outside.log'
    $outsideArtifactManifest = Get-Content -LiteralPath $outsideArtifact.manifest_path -Raw -Encoding UTF8 | ConvertFrom-Json
    $outsideArtifactManifest.artifacts[0].path = 'shared/outside.log'
    $outsideArtifactManifest.artifacts[0].sha256 = (Get-FileHash -LiteralPath $outsideArtifactFile -Algorithm SHA256).Hash
    Set-TestJson -Path $outsideArtifact.manifest_path -Value $outsideArtifactManifest
    Commit-V2FixtureChange -Fixture $outsideArtifact -Message 'invalid outside artifact'
    Assert-OnlyV2Error -Fixture $outsideArtifact -Pattern 'artifact is outside derived envelope root' -Message 'A v2 artifact outside the derived root must trigger only the root-boundary rule.'
    $outsideControl = Get-Content -LiteralPath $outsideArtifact.manifest_path -Raw -Encoding UTF8 | ConvertFrom-Json
    $outsideControl.artifacts[0].path = $outsideArtifact.artifact_relative
    $outsideControl.artifacts[0].sha256 = (Get-FileHash -LiteralPath $outsideArtifact.artifact_path -Algorithm SHA256).Hash
    Set-TestJson -Path $outsideArtifact.manifest_path -Value $outsideControl
    Commit-V2FixtureChange -Fixture $outsideArtifact -Message 'restore inside-root artifact'
    Assert-True ((Get-V2ManifestCheck -Fixture $outsideArtifact).status -eq 'PASS') 'Changing only the outside-root artifact reference back inside the envelope must flip to PASS.'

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

Write-Output 'PASS: governance unit and negative-path tests (strict UTF-8 v1 fallback; tracked HEAD v1/v2/unknown routing; filter/binary/large-file/SHA-1/SHA-256 coverage; 5 isolated mutation-to-PASS cases).'
