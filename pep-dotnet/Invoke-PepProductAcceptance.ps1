[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [string]$OutputRoot,
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9a-fA-F]{40}$')]
    [string]$ExpectedCommit
)

$ErrorActionPreference = 'Stop'
$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repositoryRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $scriptRoot))
if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $OutputRoot = Join-Path $repositoryRoot 'out\pep-product-acceptance'
}
$OutputRoot = [System.IO.Path]::GetFullPath($OutputRoot)

function Invoke-GitText {
    param([Parameter(Mandatory = $true)] [string[]]$Arguments)
    # A machine acceptance must not inherit an unreadable per-user excludes file. Repository
    # .gitignore remains active; only the optional global excludes path is neutralized.
    $text = (& git -c core.excludesFile= @Arguments 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { throw "git $($Arguments -join ' ') failed: $text" }
    return $text
}

function Assert-SafeOutputRoot {
    $normalizedOutput = [System.IO.Path]::TrimEndingDirectorySeparator($OutputRoot)
    $normalizedRepository = [System.IO.Path]::TrimEndingDirectorySeparator($repositoryRoot)
    $driveRoot = [System.IO.Path]::TrimEndingDirectorySeparator([System.IO.Path]::GetPathRoot($OutputRoot))
    if ([string]::Equals($normalizedOutput, $driveRoot, [StringComparison]::OrdinalIgnoreCase) -or
        [string]::Equals($normalizedOutput, $normalizedRepository, [StringComparison]::OrdinalIgnoreCase) -or
        $normalizedRepository.StartsWith(
            $normalizedOutput + [System.IO.Path]::DirectorySeparatorChar,
            [StringComparison]::OrdinalIgnoreCase)) {
        throw "Unsafe OutputRoot for recursive replacement: $OutputRoot"
    }
}

function Invoke-LoggedExternal {
    param(
        [Parameter(Mandatory = $true)] [string]$Label,
        [Parameter(Mandatory = $true)] [string]$LogPath,
        [Parameter(Mandatory = $true)] [scriptblock]$Action
    )
    Write-Host "`n=== $Label ==="
    $output = @(& $Action 2>&1)
    $exitCode = $LASTEXITCODE
    $text = ($output | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
    Set-Content -LiteralPath $LogPath -Value $text -Encoding utf8
    Write-Host $text
    if ($exitCode -ne 0) { throw "$Label failed with exit code $exitCode." }
    return $text
}

function Get-FileEvidence {
    param(
        [Parameter(Mandatory = $true)] [string]$Root,
        [string[]]$Exclude = @()
    )
    return @(
        Get-ChildItem -LiteralPath $Root -File -Recurse |
            Where-Object { $Exclude -notcontains [System.IO.Path]::GetRelativePath($Root, $_.FullName).Replace('\', '/') } |
            Sort-Object FullName |
            ForEach-Object {
                [ordered]@{
                    path = [System.IO.Path]::GetRelativePath($Root, $_.FullName).Replace('\', '/')
                    length = [long]$_.Length
                    sha256 = 'sha256:' + (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
                }
            }
    )
}

function Write-PackageManifest {
    param(
        [Parameter(Mandatory = $true)] [string]$PackageRoot,
        [Parameter(Mandatory = $true)] [string]$PackageType,
        [Parameter(Mandatory = $true)] [string]$Commit,
        [Parameter(Mandatory = $true)] [string]$Tree
    )
    $manifest = [ordered]@{
        schema = 'qivision.internal-pilot-package/v1'
        package_type = $PackageType
        source_commit = $Commit
        source_tree = $Tree
        configuration = $Configuration
        rid = 'win-x64'
        trust = 'internal-pilot; mock signer; non-production'
        files = Get-FileEvidence $PackageRoot @('package-manifest.json')
        manifest_self_excluded_from_files = $true
    }
    $manifest | ConvertTo-Json -Depth 8 |
        Set-Content -LiteralPath (Join-Path $PackageRoot 'package-manifest.json') -Encoding utf8
}

Push-Location $repositoryRoot
try {
    $commit = Invoke-GitText @('rev-parse', 'HEAD')
    if (-not [string]::Equals($commit, $ExpectedCommit, [StringComparison]::OrdinalIgnoreCase)) {
        throw "ExpectedCommit is $ExpectedCommit but HEAD is $commit."
    }
    $tree = Invoke-GitText @('rev-parse', 'HEAD^{tree}')
    $dirty = Invoke-GitText @('status', '--porcelain=v1', '--untracked-files=all')
    if (-not [string]::IsNullOrWhiteSpace($dirty)) {
        throw "Formal product acceptance requires a clean Git worktree. Dirty entries:`n$dirty"
    }

    Assert-SafeOutputRoot
    if (Test-Path -LiteralPath $OutputRoot) {
        Remove-Item -LiteralPath $OutputRoot -Recurse -Force
    }
    New-Item -ItemType Directory -Path $OutputRoot | Out-Null
    $logsRoot = Join-Path $OutputRoot 'logs'
    $packagesRoot = Join-Path $OutputRoot 'packages'
    $authoringRoot = Join-Path $packagesRoot 'qivision-pep-authoring-pilot'
    $lifecycleRoot = Join-Path $packagesRoot 'qivision-product-lifecycle-kit-pilot'
    $cliOutput = Join-Path $authoringRoot 'cli'
    $workbenchOutput = Join-Path $authoringRoot 'workbench'
    $lifecycleTools = Join-Path $lifecycleRoot 'tools'
    $exportEvidenceRoot = Join-Path $OutputRoot 'pep6-export-evidence'
    New-Item -ItemType Directory -Path $logsRoot | Out-Null
    New-Item -ItemType Directory -Path $packagesRoot | Out-Null

    $null = Invoke-LoggedExternal 'dotnet info' (Join-Path $logsRoot 'dotnet-info.log') { dotnet --info }
    $null = Invoke-LoggedExternal 'Root solution clean' (Join-Path $logsRoot 'root-clean.log') {
        dotnet clean .\QiVisionPlatform.sln --configuration $Configuration --disable-build-servers -m:1
    }
    $null = Invoke-LoggedExternal 'Root solution clean build' (Join-Path $logsRoot 'root-build.log') {
        dotnet build .\QiVisionPlatform.sln --configuration $Configuration --disable-build-servers -m:1 `
            --no-incremental -p:ContinuousIntegrationBuild=true
    }

    $journeys = @(
        @{ Name = 'Host and Application'; Slug = 'application'; Project = '.\pep-dotnet\tests\QiVision.Pep.Application.Conformance\QiVision.Pep.Application.Conformance.csproj' },
        @{ Name = 'CLI user journey'; Slug = 'cli'; Project = '.\pep-dotnet\tests\QiVision.Pep.Cli.Conformance\QiVision.Pep.Cli.Conformance.csproj' },
        @{ Name = 'Workbench user journey'; Slug = 'workbench'; Project = '.\pep-dotnet\tests\QiVision.Pep.Workbench.Conformance\QiVision.Pep.Workbench.Conformance.csproj' },
        @{ Name = 'PEP-6 offline pilot'; Slug = 'pep6'; Project = '.\pep-dotnet\tests\QiVision.Pep.Pep6.Integration\QiVision.Pep.Pep6.Integration.csproj'; PreserveExports = $true },
        @{ Name = 'Product lifecycle'; Slug = 'lifecycle'; Project = '.\pep-dotnet\tests\QiVision.ProductLifecycle.Conformance\QiVision.ProductLifecycle.Conformance.csproj' },
        @{ Name = 'Product run contracts'; Slug = 'product-run'; Project = '.\pep-dotnet\tests\QiVision.Pep.ProductRun.Conformance\QiVision.Pep.ProductRun.Conformance.csproj' }
    )
    $journeyEvidence = @()
    foreach ($journey in $journeys) {
        $previousEvidenceRoot = $env:QIVISION_PEP6_EXPORT_EVIDENCE_ROOT
        try {
            if ($journey.PreserveExports) {
                $env:QIVISION_PEP6_EXPORT_EVIDENCE_ROOT = $exportEvidenceRoot
            }
            $logPath = Join-Path $logsRoot ('journey-' + $journey.Slug + '.log')
            $text = Invoke-LoggedExternal $journey.Name $logPath {
                dotnet run --project $journey.Project --configuration $Configuration --no-build
            }
            $match = [regex]::Match($text, 'TOTAL=(\d+)\s+PASSED=(\d+)\s+FAILED=(\d+)')
            if ($match.Success) {
                $total = [int]$match.Groups[1].Value
                $passed = [int]$match.Groups[2].Value
                $failed = [int]$match.Groups[3].Value
            }
            else {
                $match = [regex]::Match($text, 'RESULT\s+(\d+)/(\d+)\s+PASS')
                if (-not $match.Success) {
                    throw "$($journey.Name) did not emit a recognized complete test summary."
                }
                $passed = [int]$match.Groups[1].Value
                $total = [int]$match.Groups[2].Value
                $failed = $total - $passed
            }
            if ($total -ne $passed -or $failed -ne 0) {
                throw "$($journey.Name) emitted a non-passing test summary."
            }
            $journeyEvidence += [ordered]@{
                name = $journey.Name
                total = $total
                passed = $passed
                failed = $failed
                log = [System.IO.Path]::GetRelativePath($OutputRoot, $logPath).Replace('\', '/')
            }
        }
        finally {
            $env:QIVISION_PEP6_EXPORT_EVIDENCE_ROOT = $previousEvidenceRoot
        }
    }
    if (-not (Test-Path -LiteralPath (Join-Path $exportEvidenceRoot 'export-v1\distribution-manifest.json')) -or
        -not (Test-Path -LiteralPath (Join-Path $exportEvidenceRoot 'export-v2\distribution-manifest.json'))) {
        throw 'PEP-6 did not retain the two verified exports required for package-only acceptance.'
    }

    $null = Invoke-LoggedExternal 'Publish Authoring CLI' (Join-Path $logsRoot 'publish-cli.log') {
        dotnet publish .\pep-dotnet\src\QiVision.Pep.Cli\QiVision.Pep.Cli.csproj `
            --configuration $Configuration --no-build --no-restore --output $cliOutput
    }
    $null = Invoke-LoggedExternal 'Publish Authoring Workbench' (Join-Path $logsRoot 'publish-workbench.log') {
        dotnet publish .\pep-dotnet\src\QiVision.Pep.Workbench\QiVision.Pep.Workbench.csproj `
            --configuration $Configuration --no-build --no-restore --output $workbenchOutput
    }
    $null = Invoke-LoggedExternal 'Publish Product Lifecycle control tool' (Join-Path $logsRoot 'publish-productctl.log') {
        dotnet publish .\product-dotnet\lifecycle\src\qivision-productctl\qivision-productctl.csproj `
            --configuration $Configuration --no-build --no-restore --output $lifecycleTools
    }
    $null = Invoke-LoggedExternal 'Publish Product Lifecycle launcher' (Join-Path $logsRoot 'publish-launcher.log') {
        dotnet publish .\product-dotnet\lifecycle\src\qivision-product-launcher\qivision-product-launcher.csproj `
            --configuration $Configuration --no-build --no-restore --output $lifecycleTools
    }

    Set-Content -LiteralPath (Join-Path $authoringRoot 'README.txt') -Encoding utf8 -Value @"
QiVision PEP Authoring internal pilot

Workbench: workbench\QiVision.Pep.Workbench.exe
CLI:       cli\qivision-pep.exe --help

Requires the .NET 10 Desktop Runtime on Windows x64.
This package manages the product-engineering lifecycle through Publish and Export.
Target installation, activation, rollback and offline launch are provided by the separate
QiVision Product Lifecycle Kit package.
This pilot uses Mock build/signing/product fixtures and is not a commercial release.
"@
    Set-Content -LiteralPath (Join-Path $lifecycleRoot 'README.txt') -Encoding utf8 -Value @"
QiVision Product Lifecycle Kit internal pilot

Tools:
  tools\qivision-productctl.exe
  tools\qivision-product-launcher.exe

Every operation accepts --root <managed-product-root>, so the extracted tools do not need to be
copied into that root. Use only verified Export directories produced by the matching PEP pilot.
This kit accepts the current Mock trust profile only and is not a production trust implementation.
"@

    Write-PackageManifest $authoringRoot 'pep-authoring' $commit $tree
    Write-PackageManifest $lifecycleRoot 'product-lifecycle-kit' $commit $tree
    $authoringZip = Join-Path $OutputRoot 'qivision-pep-authoring-pilot.zip'
    $lifecycleZip = Join-Path $OutputRoot 'qivision-product-lifecycle-kit-pilot.zip'
    Compress-Archive -Path (Join-Path $authoringRoot '*') -DestinationPath $authoringZip
    Compress-Archive -Path (Join-Path $lifecycleRoot '*') -DestinationPath $lifecycleZip

    $packageOnlyRoot = Join-Path $OutputRoot 'package-only-acceptance'
    & (Join-Path $scriptRoot 'Invoke-PepPackageOnlyAcceptance.ps1') `
        -AuthoringArchive $authoringZip `
        -LifecycleArchive $lifecycleZip `
        -ExportEvidenceRoot $exportEvidenceRoot `
        -OutputRoot $packageOnlyRoot
    if (-not (Test-Path -LiteralPath (Join-Path $packageOnlyRoot 'package-only-result.json'))) {
        throw 'Package-only acceptance did not produce its machine result.'
    }

    $postStatus = Invoke-GitText @('status', '--porcelain=v1', '--untracked-files=all')
    if (-not [string]::IsNullOrWhiteSpace($postStatus)) {
        throw "Tracked or untracked repository content changed during acceptance:`n$postStatus"
    }
    # Entries are ordered dictionaries so their JSON field order stays stable.  Windows
    # PowerShell does not expose dictionary keys as properties to Measure-Object, which
    # previously made an all-green run report a misleading aggregate of zero.
    $totalJourneyTests = ($journeyEvidence | ForEach-Object { [int]$_['total'] } | Measure-Object -Sum).Sum
    $totalPassedJourneyTests = ($journeyEvidence | ForEach-Object { [int]$_['passed'] } | Measure-Object -Sum).Sum
    if ($journeyEvidence.Count -ne $journeys.Count -or
        $totalJourneyTests -le 0 -or
        $totalPassedJourneyTests -ne $totalJourneyTests) {
        throw 'User-journey evidence aggregation is incomplete or internally inconsistent.'
    }
    $acceptanceManifest = [ordered]@{
        schema = 'qivision.pep-product-acceptance/v2'
        source = [ordered]@{
            expected_commit = $ExpectedCommit.ToLowerInvariant()
            actual_commit = $commit.ToLowerInvariant()
            tree = $tree.ToLowerInvariant()
            clean_before = $true
            clean_after = $true
        }
        build = [ordered]@{
            configuration = $Configuration
            clean_build = $true
            incremental_build_reuse = $false
            continuous_integration_build = $true
            dotnet_info_log = 'logs/dotnet-info.log'
            root_build_log = 'logs/root-build.log'
            rid = 'win-x64'
            runtime = 'framework-dependent; .NET 10 Desktop Runtime required'
        }
        user_journeys = $journeyEvidence
        user_journey_total = [int]$totalJourneyTests
        package_only_acceptance = 'package-only-acceptance/package-only-result.json'
        packages = @(
            [ordered]@{
                type = 'pep-authoring'
                archive = [System.IO.Path]::GetFileName($authoringZip)
                length = [long](Get-Item -LiteralPath $authoringZip).Length
                sha256 = 'sha256:' + (Get-FileHash -LiteralPath $authoringZip -Algorithm SHA256).Hash.ToLowerInvariant()
                files = Get-FileEvidence $authoringRoot
            },
            [ordered]@{
                type = 'product-lifecycle-kit'
                archive = [System.IO.Path]::GetFileName($lifecycleZip)
                length = [long](Get-Item -LiteralPath $lifecycleZip).Length
                sha256 = 'sha256:' + (Get-FileHash -LiteralPath $lifecycleZip -Algorithm SHA256).Hash.ToLowerInvariant()
                files = Get-FileEvidence $lifecycleRoot
            }
        )
        trust = 'internal-pilot; mock signer; non-production'
    }
    $manifestPath = Join-Path $OutputRoot 'pep-acceptance-manifest.json'
    $acceptanceManifest | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $manifestPath -Encoding utf8

    Write-Host "`nPEP product acceptance PASS"
    Write-Host "Authoring package: $authoringZip"
    Write-Host "Lifecycle package: $lifecycleZip"
    Write-Host "Manifest: $manifestPath"
    Write-Host "Source: $commit tree $tree"
}
finally {
    Pop-Location
}
