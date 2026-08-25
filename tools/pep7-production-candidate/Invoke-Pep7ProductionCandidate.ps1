[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$RuntimePackCache,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9a-f]{40}$')]
    [string]$ExpectedCommit,

    [Parameter(Mandatory = $true)]
    [string]$Wix,

    [Parameter(Mandatory = $true)]
    [string]$SignTool
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-Sha256([string]$Path) {
    $stream = [IO.File]::Open(
        $Path,
        [IO.FileMode]::Open,
        [IO.FileAccess]::Read,
        [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
    try {
        $sha = [Security.Cryptography.SHA256]::Create()
        try {
            return [Convert]::ToHexString($sha.ComputeHash($stream)).ToLowerInvariant()
        }
        finally { $sha.Dispose() }
    }
    finally { $stream.Dispose() }
}
function Invoke-Checked([string]$FilePath, [string[]]$Arguments, [string]$Description) {
    & $FilePath @Arguments | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$Description failed with exit code $LASTEXITCODE." }
}
function Clear-VerifiedOutput([string]$Path, [string]$RepositoryRoot) {
    $target = [IO.Path]::GetFullPath($Path)
    $allowed = [IO.Path]::GetFullPath((Join-Path $RepositoryRoot 'out'))
    if (-not $target.StartsWith($allowed + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clear an output outside repository out/: $target"
    }
    if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $target | Out-Null
}

$toolRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $toolRoot '..\..'))
$runtimeCache = [IO.Path]::GetFullPath($RuntimePackCache)
$head = (& git -C $repositoryRoot rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $head -notmatch '^[0-9a-f]{40}$') { throw 'The exact source commit is unavailable.' }
if ($head -ne $ExpectedCommit) { throw "Formal acceptance HEAD $head does not match -ExpectedCommit $ExpectedCommit." }
$status = @(& git -C $repositoryRoot status --porcelain=v1 --untracked-files=all)
if ($LASTEXITCODE -ne 0 -or $status.Count -ne 0) { throw 'Formal PEP7-D acceptance requires a completely clean worktree.' }

$output = Join-Path $repositoryRoot 'out\pep7-d'
Clear-VerifiedOutput $output $repositoryRoot
$temporaryBase = [IO.Path]::GetFullPath($env:TEMP)
$sourceRoot = [IO.Path]::GetFullPath((Join-Path $temporaryBase ("qv-p7d-" + $head.Substring(0, 8))))
if (-not $sourceRoot.StartsWith($temporaryBase + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The short isolated source root escaped the operating-system temporary directory.'
}
if (Test-Path -LiteralPath $sourceRoot) { Remove-Item -LiteralPath $sourceRoot -Recurse -Force }
$evidenceRoot = Join-Path $output 'evidence-pack'
$sourceZip = Join-Path $evidenceRoot ("source-$head.zip")
$sourceBundle = Join-Path $evidenceRoot ("source-$head.bundle")
$logRoot = Join-Path $evidenceRoot 'logs'
New-Item -ItemType Directory -Force -Path $sourceRoot,$evidenceRoot,$logRoot | Out-Null

& git -C $repositoryRoot archive --format=zip --output=$sourceZip $head
if ($LASTEXITCODE -ne 0) { throw 'The immutable source archive could not be produced.' }
& git -C $repositoryRoot bundle create $sourceBundle HEAD
if ($LASTEXITCODE -ne 0) { throw 'The source commit Git bundle could not be produced.' }
& git bundle verify $sourceBundle | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'The source commit Git bundle is not self-contained.' }
Expand-Archive -LiteralPath $sourceZip -DestinationPath $sourceRoot
$sourceArchiveHash = Get-Sha256 $sourceZip

$env:QIVISION_PEP7_SOURCE_ROOT = $sourceRoot
$env:QIVISION_PEP7_SOURCE_COMMIT = $head
$env:QIVISION_PEP7_EVIDENCE_ROOT = $evidenceRoot
$transcript = Join-Path $logRoot 'pep7-d-acceptance.log'
Start-Transcript -LiteralPath $transcript -Force | Out-Null
try {
    Push-Location $sourceRoot
    try {
        Invoke-Checked 'dotnet' @('build','QiVisionPlatform.sln','-c','Release','-v:q','-m:1') 'clean source solution build'
        $discoveredProjects = @(
            Get-ChildItem -LiteralPath (Join-Path $sourceRoot 'pep-dotnet\tests') -Directory |
                ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -Filter '*.csproj' -File }
            Get-ChildItem -LiteralPath (Join-Path $sourceRoot 'product-dotnet') -Directory |
                ForEach-Object {
                    $tests = Join-Path $_.FullName 'tests'
                    if (Test-Path -LiteralPath $tests) {
                        Get-ChildItem -LiteralPath $tests -Directory |
                            ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -Filter '*.csproj' -File }
                    }
                }
        ) | Sort-Object FullName -Unique
        $testManifestPath = Join-Path $sourceRoot 'tools\pep7-production-candidate\test-program-manifest.json'
        $testManifest = Get-Content -LiteralPath $testManifestPath -Raw -Encoding utf8 | ConvertFrom-Json
        if ($testManifest.schema -ne 'qivision.pep7-test-program-manifest/v1') { throw 'The formal test program manifest schema is invalid.' }
        $expectedProjectPaths = @($testManifest.projects | Sort-Object -Unique)
        $actualProjectPaths = @($discoveredProjects | ForEach-Object {
            $_.FullName.Substring($sourceRoot.Length).TrimStart('\').Replace('\','/')
        } | Sort-Object -Unique)
        if (($expectedProjectPaths -join "`n") -ne ($actualProjectPaths -join "`n")) {
            throw 'Discovered test programs differ from the committed closed test-program manifest.'
        }
        $projects = @($expectedProjectPaths | ForEach-Object { Get-Item -LiteralPath (Join-Path $sourceRoot $_) })
        $testProjectEvidence = @($projects | ForEach-Object {
            [ordered]@{
                path=$_.FullName.Substring($sourceRoot.Length).TrimStart('\').Replace('\','/')
                size=$_.Length
                sha256=Get-Sha256 $_.FullName
            }
        })
        $aggregate = 0
        $programs = 0
        foreach ($project in $projects) {
            $text = @(& dotnet run --project $project.FullName -c Release --no-build 2>&1)
            $text | Out-Host
            if ($LASTEXITCODE -ne 0) { throw "Formal test program failed: $($project.FullName)" }
            $total = $text | Select-String -Pattern 'TOTAL=(\d+) PASSED=(\d+) FAILED=0' | Select-Object -Last 1
            if ($null -ne $total) {
                $aggregate += [int]$total.Matches[0].Groups[1].Value
            }
            else {
                $result = $text | Select-String -Pattern '(\d+)/(\d+)\s+PASS' | Select-Object -Last 1
                if ($null -eq $result -or $result.Matches[0].Groups[1].Value -ne $result.Matches[0].Groups[2].Value) {
                    throw "Formal test program did not emit a closed passing total: $($project.FullName)"
                }
                $aggregate += [int]$result.Matches[0].Groups[1].Value
            }
            $programs++
        }

        $deliveryRoot = Join-Path $sourceRoot 'out\pep7-d-delivery'
        $selfContainedRoot = Join-Path $sourceRoot 'out\pep7-d-self-contained'
        & (Join-Path $sourceRoot 'tools\pep7-windows-delivery\Invoke-Pep7SelfContainedBuild.ps1') `
            -RuntimePackCache $runtimeCache -OutputRoot $selfContainedRoot
        if ($LASTEXITCODE -ne 0) { throw 'PEP7-D self-contained build failed.' }
        & (Join-Path $sourceRoot 'tools\pep7-windows-delivery\Invoke-Pep7WindowsDelivery.ps1') `
            -SelfContainedBuildRoot $selfContainedRoot -OutputRoot $deliveryRoot -Wix $Wix -SignTool $SignTool
        if ($LASTEXITCODE -ne 0) { throw 'PEP7-D Windows delivery lifecycle failed.' }

        $packageEvidence = Join-Path $evidenceRoot 'packages'
        New-Item -ItemType Directory -Force -Path $packageEvidence | Out-Null
        $msiFiles = @(Get-ChildItem -LiteralPath (Join-Path $deliveryRoot 'packages') -Filter '*.msi' -File | Sort-Object Name)
        foreach ($msi in $msiFiles) { Copy-Item -LiteralPath $msi.FullName -Destination (Join-Path $packageEvidence $msi.Name) }
        Copy-Item -LiteralPath (Join-Path $selfContainedRoot 'self-contained-build.json') -Destination $evidenceRoot
        Copy-Item -LiteralPath (Join-Path $deliveryRoot 'windows-delivery-evidence.json') -Destination $evidenceRoot
        Copy-Item -LiteralPath (Join-Path $deliveryRoot 'logs') -Destination (Join-Path $evidenceRoot 'installer-logs') -Recurse
        Copy-Item -LiteralPath (Join-Path $deliveryRoot 'smoke\installed-formal-flow') -Destination (Join-Path $evidenceRoot 'installed-formal-flow') -Recurse

        $manifest = [ordered]@{
            schema='qivision.pep7-production-candidate-evidence-pack/v1'
            source_commit=$head
            source_archive_sha256=$sourceArchiveHash
            source_archive_file=(Split-Path -Leaf $sourceZip)
            source_bundle_file=(Split-Path -Leaf $sourceBundle)
            source_bundle_sha256=Get-Sha256 $sourceBundle
            isolated_source_root='git-archive-without-git-metadata'
            build_configuration='Release'
            test_programs=$programs
            test_scenarios=$aggregate
            test_program_manifest_sha256=Get-Sha256 $testManifestPath
            test_projects=$testProjectEvidence
            runtime_pack_cache='external build dependency; every package reverified by frozen provenance before use; the Evidence ZIP proves captured source/result identity but does not claim standalone rebuild without that cache'
            vertical_flow=@('immutable-input-profile','controlled-adapter','build-provenance','2-of-2-acceptance-envelope','explicit-publish','formal-export','target-local-trust','immutable-install','offline-reference-product')
            crash_evidence=@{
                signing='atomic export and signature failure leaves no destination; Deployment and PEP7-D negative paths'
                publishing='CandidatePublisher crash-window Conformance and full regression'
                install='ImmutableProductInstaller before/after visibility crash Conformance'
                upgrade_rollback='ProductActivation old/new pointer crash Conformance plus real MSI upgrade/explicit rollback'
            }
            package_hashes=@($msiFiles | ForEach-Object { [ordered]@{ file=$_.Name; size=$_.Length; sha256=Get-Sha256 $_.FullName } })
            files=@(
                Get-ChildItem -LiteralPath $evidenceRoot -Recurse -File |
                    Where-Object Name -NE 'evidence-pack.json' |
                    ForEach-Object {
                        [ordered]@{
                            path=$_.FullName.Substring($evidenceRoot.Length).TrimStart('\').Replace('\','/')
                            size=$_.Length
                            sha256=Get-Sha256 $_.FullName
                        }
                    } | Sort-Object path
            )
            verified=@('git-bundle-commit-tree-and-source-archive','clean-source-archive','controlled-build','provenance','formal-2-of-2-target-trust','explicit-publish','package-only-install','offline-reference-product','dual-msi-install-repair-upgrade-rollback-uninstall','authenticode-acceptance-signer','full-regression')
            not_verified=@('commercial-certificate-chain','rfc3161-timestamp','all-users-install','automatic-update','system-service','driver','independent-clean-vm')
            role_statement='Codex Builder/Integrator self-verification under DR-PEP-014; not independent Reviewer PASS'
        }
        $manifest | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $evidenceRoot 'evidence-pack.json') -Encoding utf8NoBOM
    }
    finally { Pop-Location }
}
finally {
    Stop-Transcript | Out-Null
    Remove-Item Env:QIVISION_PEP7_SOURCE_ROOT -ErrorAction SilentlyContinue
    Remove-Item Env:QIVISION_PEP7_SOURCE_COMMIT -ErrorAction SilentlyContinue
    Remove-Item Env:QIVISION_PEP7_EVIDENCE_ROOT -ErrorAction SilentlyContinue
}

$manifestPath = Join-Path $evidenceRoot 'evidence-pack.json'
$closedManifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding utf8 | ConvertFrom-Json
$closedManifest.files = @(
    Get-ChildItem -LiteralPath $evidenceRoot -Recurse -File |
        Where-Object Name -NE 'evidence-pack.json' |
        ForEach-Object {
            [ordered]@{
                path=$_.FullName.Substring($evidenceRoot.Length).TrimStart('\').Replace('\','/')
                size=$_.Length
                sha256=Get-Sha256 $_.FullName
            }
        } | Sort-Object path
)
$closedManifest | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $manifestPath -Encoding utf8NoBOM
if (Test-Path -LiteralPath $sourceRoot) { Remove-Item -LiteralPath $sourceRoot -Recurse -Force }

$archivePath = Join-Path $output ("pep7-d-evidence-$head.zip")
Compress-Archive -Path (Join-Path $evidenceRoot '*') -DestinationPath $archivePath -CompressionLevel Optimal
$archiveDigest = Get-Sha256 $archivePath
$archiveReceipt = [ordered]@{
    schema='qivision.pep7-evidence-archive-receipt/v1'
    source_commit=$head
    archive_file=(Split-Path -Leaf $archivePath)
    archive_size=(Get-Item -LiteralPath $archivePath).Length
    archive_sha256=$archiveDigest
}
$archiveReceipt | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath ($archivePath + '.sha256.json') -Encoding utf8NoBOM
& (Join-Path $toolRoot 'Test-Pep7EvidenceArchive.ps1') -ArchivePath $archivePath -ExpectedSha256 $archiveDigest
if ($LASTEXITCODE -ne 0) { throw 'Closed Evidence Archive verification failed.' }

Write-Host "PEP7_D_PRODUCTION_CANDIDATE_PASS commit=$head evidence=$manifestPath archive=$archivePath sha256=$archiveDigest"
