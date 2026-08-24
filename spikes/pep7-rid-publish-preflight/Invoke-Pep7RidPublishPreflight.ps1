[CmdletBinding()]
param(
    [string]$OutputPath = (Join-Path $PSScriptRoot 'out\result.json'),
    [string]$RuntimePackVersion = '10.0.10',
    [string]$PackageRoot
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$requiredPackages = @(
    'Microsoft.NETCore.App.Runtime.win-x64',
    'Microsoft.WindowsDesktop.App.Runtime.win-x64',
    'Microsoft.AspNetCore.App.Runtime.win-x64'
)
$packageRoot = if (-not [string]::IsNullOrWhiteSpace($PackageRoot)) {
    [System.IO.Path]::GetFullPath($PackageRoot)
}
elseif ([string]::IsNullOrWhiteSpace($env:NUGET_PACKAGES)) {
    Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget\packages'
}
else {
    [System.IO.Path]::GetFullPath($env:NUGET_PACKAGES)
}

$packages = foreach ($package in $requiredPackages) {
    $path = Join-Path (Join-Path $packageRoot $package.ToLowerInvariant()) $RuntimePackVersion
    [ordered]@{
        id = $package
        version = $RuntimePackVersion
        cache_path = $path
        available = Test-Path -LiteralPath $path -PathType Container
    }
}
$sdkVersion = (& dotnet --version).Trim()
$sources = @(& dotnet nuget list source --format short | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$ready = @($packages | Where-Object { -not $_.available }).Count -eq 0

$result = [ordered]@{
    schema = 'qivision.pep7-rid-publish-preflight/v1'
    generated_utc = [DateTimeOffset]::UtcNow.ToString('O')
    runtime_identifier = 'win-x64'
    sdk_version = $sdkVersion
    runtime_pack_version = $RuntimePackVersion
    nuget_package_root = $packageRoot
    required_packages = $packages
    configured_sources = $sources
    self_contained_publish_ready_without_restore = $ready
    restore_policy = if ($ready) { 'cache-ready' } else { 'controlled-acquisition-required' }
    not_verified = @('package-source-authenticity', 'package-sha256-lock', 'offline-restore', 'self-contained-publish', 'clean-machine-launch')
}

$outputFull = [System.IO.Path]::GetFullPath($OutputPath)
$outputDirectory = Split-Path -Parent $outputFull
New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $outputFull -Encoding utf8NoBOM

if ($ready) {
    Write-Host "PEP7_RID_PREFLIGHT_READY result=$outputFull"
    exit 0
}
Write-Host "PEP7_RID_PREFLIGHT_CONTROLLED_ACQUISITION_REQUIRED result=$outputFull"
exit 2
