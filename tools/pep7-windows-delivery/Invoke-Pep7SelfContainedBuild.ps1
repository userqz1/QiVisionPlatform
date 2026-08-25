[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$RuntimePackCache,

    [Parameter(Mandatory = $true)]
    [string]$OutputRoot
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-FullPath([string]$Path) { [System.IO.Path]::GetFullPath($Path) }
function Get-Sha256([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
function Invoke-DotNet([string[]]$Arguments, [string]$Description) {
    & dotnet @Arguments | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$Description failed with exit code $LASTEXITCODE." }
}
function Clear-VerifiedChild([string]$Path, [string]$RepositoryRoot) {
    $target = Get-FullPath $Path
    $allowed = Get-FullPath (Join-Path $RepositoryRoot 'out')
    if (-not $target.StartsWith($allowed + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clear an output outside the repository out directory: $target"
    }
    if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $target | Out-Null
}

$toolRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repositoryRoot = Get-FullPath (Join-Path $toolRoot '..\..')
$cache = Get-FullPath $RuntimePackCache
$output = Get-FullPath $OutputRoot
$provenancePath = Join-Path $toolRoot 'runtime-pack-provenance.json'
$provenance = Get-Content -LiteralPath $provenancePath -Raw -Encoding utf8 | ConvertFrom-Json

if ((& dotnet --version) -ne $provenance.dotnet_sdk) {
    throw "The controlled build requires .NET SDK $($provenance.dotnet_sdk)."
}
if (-not (Test-Path -LiteralPath $cache -PathType Container)) { throw "Runtime pack cache not found: $cache" }
foreach ($package in $provenance.packages) {
    $path = Join-Path $cache $package.file
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Runtime pack is missing: $($package.file)" }
    $item = Get-Item -LiteralPath $path
    if ($item.Length -ne [long]$package.size -or (Get-Sha256 $path) -ne $package.sha256) {
        throw "Runtime pack provenance mismatch: $($package.file)"
    }
    $signatureOutput = @(& dotnet nuget verify --all $path 2>&1)
    $signatureOutput | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "NuGet signature verification failed: $($package.file)" }
    $signatureText = ($signatureOutput | ForEach-Object { $_.ToString() }) -join "`n"
    if (-not $signatureText.Contains($provenance.nuget_signatures.author_certificate_sha256, [StringComparison]::OrdinalIgnoreCase) -or
        -not $signatureText.Contains($provenance.nuget_signatures.repository_certificate_sha256, [StringComparison]::OrdinalIgnoreCase)) {
        throw "NuGet signature certificates do not match the frozen provenance: $($package.file)"
    }
}

Clear-VerifiedChild $output $repositoryRoot
$packages = Join-Path $output 'packages'
$publish = Join-Path $output 'publish'
New-Item -ItemType Directory -Force -Path $packages,$publish | Out-Null

$projects = @(
    [ordered]@{ project='pep-dotnet/src/QiVision.Pep.Cli/QiVision.Pep.Cli.csproj'; output='authoring/cli'; productionCandidate=$true },
    [ordered]@{ project='pep-dotnet/src/QiVision.Pep.Workbench/QiVision.Pep.Workbench.csproj'; output='authoring/workbench'; productionCandidate=$true },
    [ordered]@{ project='product-dotnet/lifecycle/src/qivision-productctl/qivision-productctl.csproj'; output='lifecycle/tools/productctl'; productionCandidate=$false },
    [ordered]@{ project='product-dotnet/lifecycle/src/qivision-product-launcher/qivision-product-launcher.csproj'; output='lifecycle/tools/launcher'; productionCandidate=$false }
)

Push-Location $repositoryRoot
try {
    foreach ($entry in $projects) {
        $property = if ($entry.productionCandidate) { '-p:QiVisionProductionCandidate=true' } else { '-p:QiVisionProductionCandidate=false' }
        Invoke-DotNet @('restore', $entry.project, '-r', $provenance.runtime_identifier, $property,
            '--packages', $packages, '--source', $cache, '--ignore-failed-sources', '--force', '--no-cache', '-v:q') "offline restore $($entry.project)"
    }
    foreach ($entry in $projects) {
        $property = if ($entry.productionCandidate) { '-p:QiVisionProductionCandidate=true' } else { '-p:QiVisionProductionCandidate=false' }
        Invoke-DotNet @('build', $entry.project, '-c', 'Release', '-r', $provenance.runtime_identifier,
            '--self-contained', 'true', '--no-restore', $property, '-v:q') "RID build $($entry.project)"
        Invoke-DotNet @('publish', $entry.project, '-c', 'Release', '-r', $provenance.runtime_identifier,
            '--self-contained', 'true', '--no-restore', '--no-build', '-p:BuildProjectReferences=false', $property,
            '-o', (Join-Path $publish $entry.output), '-v:q') "self-contained publish $($entry.project)"
    }
}
finally { Pop-Location }

$required = @(
    'authoring/cli/qivision-pep.exe',
    'authoring/cli/QiVision.Pep.MockBuildRunner.exe',
    'authoring/workbench/QiVision.Pep.Workbench.exe',
    'authoring/workbench/QiVision.Pep.MockBuildRunner.exe',
    'lifecycle/tools/productctl/qivision-productctl.exe',
    'lifecycle/tools/launcher/qivision-product-launcher.exe'
)
foreach ($relative in $required) {
    if (-not (Test-Path -LiteralPath (Join-Path $publish $relative) -PathType Leaf)) {
        throw "Self-contained output is incomplete: $relative"
    }
}

# Installed Authoring executables are production-candidate entry points.  They fail closed without
# a signed Host Profile and cannot be switched to fixtures with --internal-pilot.
[ordered]@{
    schema = 'qivision.production-host-launch-policy/v1'
    require_signed_host_profile = $true
    allow_internal_pilot = $false
} | ConvertTo-Json -Compress | Set-Content -LiteralPath (Join-Path $publish 'authoring/production-launch-policy.json') -Encoding utf8NoBOM

$inventory = @(
    Get-ChildItem -LiteralPath $publish -Recurse -File | ForEach-Object {
        [ordered]@{
            path = $_.FullName.Substring($publish.Length).TrimStart('\').Replace('\','/')
            size = $_.Length
            sha256 = Get-Sha256 $_.FullName
        }
    } | Sort-Object path
)
$result = [ordered]@{
    schema = 'qivision.pep7-self-contained-build/v1'
    generated_utc = [DateTimeOffset]::UtcNow.ToString('O')
    dotnet_sdk = $provenance.dotnet_sdk
    runtime_identifier = $provenance.runtime_identifier
    self_contained = $true
    restore_sources = @('controlled-local-runtime-pack-cache')
    runtime_pack_provenance_sha256 = Get-Sha256 $provenancePath
    files = $inventory
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'self-contained-build.json') -Encoding utf8NoBOM
Write-Host "PEP7_SELF_CONTAINED_BUILD_PASS files=$($inventory.Count) output=$output"
