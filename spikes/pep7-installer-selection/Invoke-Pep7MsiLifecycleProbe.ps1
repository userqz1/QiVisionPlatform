[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SelectionOutputRoot,

    [string]$Wix = 'C:\Users\zqfly\.dotnet\tools\wix.exe'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-CanonicalPath([string]$Path) {
    return [System.IO.Path]::GetFullPath($Path)
}

function Get-Sha256([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-PayloadInventory([string]$Root) {
    $rootFull = Get-CanonicalPath $Root
    return @(
        Get-ChildItem -LiteralPath $rootFull -Recurse -File |
            ForEach-Object {
                [pscustomobject]@{
                    path = $_.FullName.Substring($rootFull.Length).TrimStart('\').Replace('\', '/')
                    size = $_.Length
                    sha256 = Get-Sha256 $_.FullName
                }
            } |
            Sort-Object path
    )
}

function Invoke-Msi([string[]]$Arguments, [string]$Operation) {
    $process = Start-Process -FilePath 'msiexec.exe' -ArgumentList $Arguments -Wait -PassThru
    if ($process.ExitCode -notin @(0, 3010)) {
        throw "$Operation failed with Windows Installer exit code $($process.ExitCode)."
    }
    return $process.ExitCode
}

function New-ProbeMsi(
    [string]$Name,
    [string]$DisplayName,
    [string]$Version,
    [string]$PayloadRoot,
    [string]$OutputRoot,
    [string]$UpgradeCode
) {
    $source = Join-Path $OutputRoot "$Name-$Version.wxs"
    $package = Join-Path $OutputRoot "$Name-$Version.msi"
    $versionedPayload = Join-Path $OutputRoot "$Name-$Version-payload"
    New-Item -ItemType Directory -Force -Path $versionedPayload | Out-Null
    Copy-Item -Path (Join-Path $PayloadRoot '*') -Destination $versionedPayload -Recurse -Force
    Set-Content -LiteralPath (Join-Path $versionedPayload '.qivision-installer-version') -Value $Version -Encoding ascii -NoNewline
    $wxs = @"
<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs">
  <Package Name="$DisplayName" Manufacturer="QiVision Installer Spike" Version="$Version" UpgradeCode="$UpgradeCode" Scope="perUser">
    <MajorUpgrade DowngradeErrorMessage="A newer version is already installed." />
    <MediaTemplate EmbedCab="yes" />
    <StandardDirectory Id="LocalAppDataFolder">
      <Directory Id="INSTALLFOLDER" Name="$DisplayName" />
    </StandardDirectory>
    <Files Include="!(bindpath.Payload)\**" Directory="INSTALLFOLDER" />
  </Package>
</Wix>
"@
    Set-Content -LiteralPath $source -Value $wxs -Encoding utf8NoBOM
    & $Wix build -arch x64 -b "Payload=$versionedPayload" $source -o $package | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "WiX build failed for $Name $Version with exit code $LASTEXITCODE." }
    return $package
}

function Assert-Inventory([object[]]$Expected, [string]$ActualRoot, [string]$Stage) {
    $actual = @(Get-PayloadInventory $ActualRoot | Where-Object { $_.path -ne '.qivision-installer-version' })
    $expectedJson = $Expected | ConvertTo-Json -Depth 5 -Compress
    $actualJson = $actual | ConvertTo-Json -Depth 5 -Compress
    if ($expectedJson -ne $actualJson) { throw "$Stage installed payload differs from the accepted input." }
}

function Invoke-ProductLifecycle(
    [string]$Name,
    [string]$DisplayName,
    [string]$PayloadRoot,
    [string]$OutputRoot,
    [string]$UpgradeCode,
    [string[]]$RequiredRelativePaths
) {
    $installRoot = Join-Path $env:LOCALAPPDATA $DisplayName
    $v1 = New-ProbeMsi $Name $DisplayName '1.0.0' $PayloadRoot $OutputRoot $UpgradeCode
    $v2 = New-ProbeMsi $Name $DisplayName '2.0.0' $PayloadRoot $OutputRoot $UpgradeCode
    $expected = Get-PayloadInventory $PayloadRoot
    $logs = Join-Path $OutputRoot 'logs'
    New-Item -ItemType Directory -Force -Path $logs | Out-Null
    $installedPackage = $null

    try {
        Invoke-Msi @('/i', $v1, '/qn', '/norestart', '/l*v', (Join-Path $logs "$Name-install-v1.log")) "$Name install v1" | Out-Null
        $installedPackage = $v1
        Assert-Inventory $expected $installRoot "$Name install v1"
        foreach ($relativePath in $RequiredRelativePaths) {
            if (-not (Test-Path -LiteralPath (Join-Path $installRoot $relativePath) -PathType Leaf)) {
                throw "$Name required executable is not discoverable at $relativePath."
            }
        }
        if ((Get-Content -LiteralPath (Join-Path $installRoot '.qivision-installer-version') -Raw) -ne '1.0.0') {
            throw "$Name v1 installer marker is incorrect."
        }

        $repairTarget = Join-Path $installRoot 'package-manifest.json'
        $repairDigest = Get-Sha256 $repairTarget
        Remove-Item -LiteralPath $repairTarget -Force
        Invoke-Msi @('/fa', $v1, '/qn', '/norestart', '/l*v', (Join-Path $logs "$Name-repair-v1.log")) "$Name repair v1" | Out-Null
        if (-not (Test-Path -LiteralPath $repairTarget) -or (Get-Sha256 $repairTarget) -ne $repairDigest) {
            throw "$Name repair did not restore the exact managed file."
        }

        Invoke-Msi @('/i', $v2, '/qn', '/norestart', '/l*v', (Join-Path $logs "$Name-upgrade-v2.log")) "$Name upgrade v2" | Out-Null
        $installedPackage = $v2
        Assert-Inventory $expected $installRoot "$Name upgrade v2"
        if ((Get-Content -LiteralPath (Join-Path $installRoot '.qivision-installer-version') -Raw) -ne '2.0.0') {
            throw "$Name upgrade did not replace the v1 installer marker with v2."
        }

        Invoke-Msi @('/x', $v2, '/qn', '/norestart', '/l*v', (Join-Path $logs "$Name-remove-v2-for-rollback.log")) "$Name remove v2 for rollback" | Out-Null
        $installedPackage = $null
        Invoke-Msi @('/i', $v1, '/qn', '/norestart', '/l*v', (Join-Path $logs "$Name-rollback-v1.log")) "$Name rollback to v1" | Out-Null
        $installedPackage = $v1
        Assert-Inventory $expected $installRoot "$Name rollback v1"
        if ((Get-Content -LiteralPath (Join-Path $installRoot '.qivision-installer-version') -Raw) -ne '1.0.0') {
            throw "$Name rollback did not restore the v1 installer marker."
        }

        Invoke-Msi @('/x', $v1, '/qn', '/norestart', '/l*v', (Join-Path $logs "$Name-uninstall-v1.log")) "$Name uninstall v1" | Out-Null
        $installedPackage = $null
        if (Test-Path -LiteralPath $installRoot) { throw "$Name install root remains after uninstall." }

        return [ordered]@{
            product = $Name
            scope = 'per-user'
            process_elevated = $false
            v1_sha256 = Get-Sha256 $v1
            v2_sha256 = Get-Sha256 $v2
            accepted_payload_files = $expected.Count
            install = 'passed'
            payload_equivalence = 'passed'
            cli_discovery = 'passed-by-stable-install-root'
            repair = 'passed-exact-file-restore'
            upgrade = 'passed-1.0.0-to-2.0.0'
            rollback = 'passed-explicit-remove-then-install-1.0.0'
            uninstall = 'passed-no-install-root-residue'
            logs = 'retained-in-probe-output'
        }
    }
    finally {
        if ($null -ne $installedPackage) {
            Start-Process -FilePath 'msiexec.exe' -ArgumentList @('/x', $installedPackage, '/qn', '/norestart') -Wait | Out-Null
        }
    }
}

$selectionRoot = Get-CanonicalPath $SelectionOutputRoot
if (-not (Test-Path -LiteralPath (Join-Path $selectionRoot 'result.json') -PathType Leaf)) {
    throw "Selection output is missing result.json: $selectionRoot"
}
if (-not (Test-Path -LiteralPath $Wix -PathType Leaf)) { throw "WiX executable not found: $Wix" }

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'The MSI no-admin probe must run from a non-elevated process.'
}

$outputRoot = Join-Path $selectionRoot 'msi-lifecycle'
if (Test-Path -LiteralPath $outputRoot) { Remove-Item -LiteralPath $outputRoot -Recurse -Force }
New-Item -ItemType Directory -Force -Path $outputRoot | Out-Null

$results = @()
$results += Invoke-ProductLifecycle 'authoring' 'QiVision PEP Authoring C0 Probe' (Join-Path $selectionRoot 'input\authoring') $outputRoot 'E7D71C3A-A356-4D92-916F-F8F0DA88AA01' @('cli\qivision-pep.exe', 'workbench\QiVision.Pep.Workbench.exe')
$results += Invoke-ProductLifecycle 'lifecycle-kit' 'QiVision Product Lifecycle Kit C0 Probe' (Join-Path $selectionRoot 'input\lifecycle') $outputRoot '10539A08-DB48-4CA7-B169-C73CCAE19691' @('tools\qivision-productctl.exe', 'tools\qivision-product-launcher.exe')

$result = [ordered]@{
    schema = 'qivision.pep7-msi-lifecycle-probe/v1'
    generated_utc = [DateTimeOffset]::UtcNow.ToString('O')
    source_selection_result_sha256 = Get-Sha256 (Join-Path $selectionRoot 'result.json')
    process_elevated = $false
    windows_installer_version = (Get-Item (Get-Command 'msiexec.exe').Source).VersionInfo.FileVersion
    wix_version = (& $Wix --version | Select-Object -First 1)
    products = $results
    not_verified = @('authenticode', 'commercial-certificate-chain', 'all-users-install', 'failed-transaction-rollback', 'clean-vm')
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $outputRoot 'result.json') -Encoding utf8NoBOM
Write-Host "PEP7_MSI_LIFECYCLE_PROBE_PASS result=$(Join-Path $outputRoot 'result.json')"
