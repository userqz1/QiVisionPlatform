[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$AuthoringArchive,

    [Parameter(Mandatory = $true)]
    [string]$LifecycleArchive,

    [string]$OutputRoot = (Join-Path $PSScriptRoot 'out'),

    [string]$ExpectedAuthoringSha256 = 'e889c5e5015140b72e7df25316695745fef6283d7a6d5ceba908705cf0e26c72',

    [string]$ExpectedLifecycleSha256 = 'dd29373b4abf49886e7494a780a8c35506a5ca62de412d275a72d90a92463c66'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-CanonicalPath([string]$Path) {
    return [System.IO.Path]::GetFullPath($Path)
}

function Assert-SafeOutputRoot([string]$Path) {
    $full = Get-CanonicalPath $Path
    $repoRoot = Get-CanonicalPath (Join-Path $PSScriptRoot '..\..')
    $tempRoot = Get-CanonicalPath ([System.IO.Path]::GetTempPath())
    $underRepo = $full.StartsWith($repoRoot + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)
    $underTemp = $full.StartsWith($tempRoot, [System.StringComparison]::OrdinalIgnoreCase)
    if (-not ($underRepo -or $underTemp)) {
        throw "OutputRoot must be below the repository or the operating-system temp directory: $full"
    }
    if ($full -eq $repoRoot -or $full -eq $tempRoot) {
        throw "Refusing to use a broad output root: $full"
    }
    return $full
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

function New-SpikeLogo([string]$Path, [int]$Width, [int]$Height) {
    Add-Type -AssemblyName System.Drawing
    $bitmap = [System.Drawing.Bitmap]::new($Width, $Height)
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.Clear([System.Drawing.Color]::FromArgb(24, 47, 73))
            $brush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(64, 174, 255))
            try {
                $margin = [Math]::Max(1, [Math]::Floor([Math]::Min($Width, $Height) / 6))
                $graphics.FillEllipse($brush, $margin, $margin, $Width - 2 * $margin, $Height - 2 * $margin)
            }
            finally { $brush.Dispose() }
        }
        finally { $graphics.Dispose() }
        $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally { $bitmap.Dispose() }
}

function Invoke-Native([string]$FilePath, [string[]]$Arguments) {
    $rendered = @($FilePath) + $Arguments
    & $FilePath @Arguments | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "Native command failed with exit code ${LASTEXITCODE}: $($rendered -join ' ')"
    }
}

function New-MsixPackage(
    [string]$Name,
    [string]$IdentityName,
    [string]$DisplayName,
    [string]$Executable,
    [string]$PayloadRoot,
    [string]$OutputDirectory,
    [string]$MakeAppx
) {
    $layout = Join-Path $OutputDirectory "$Name-layout"
    $unpacked = Join-Path $OutputDirectory "$Name-unpacked"
    $package = Join-Path $OutputDirectory "$Name.msix"
    New-Item -ItemType Directory -Force -Path $layout, (Join-Path $layout 'Assets') | Out-Null
    Copy-Item -Path (Join-Path $PayloadRoot '*') -Destination $layout -Recurse -Force

    New-SpikeLogo (Join-Path $layout 'Assets\StoreLogo.png') 50 50
    New-SpikeLogo (Join-Path $layout 'Assets\Square150x150Logo.png') 150 150
    New-SpikeLogo (Join-Path $layout 'Assets\Square44x44Logo.png') 44 44

    $manifest = @"
<?xml version="1.0" encoding="utf-8"?>
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
         xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
         xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
         IgnorableNamespaces="uap rescap">
  <Identity Name="$IdentityName" Publisher="CN=QiVision Installer Spike" Version="0.0.0.1" ProcessorArchitecture="x64" />
  <Properties>
    <DisplayName>$DisplayName</DisplayName>
    <PublisherDisplayName>QiVision Installer Spike</PublisherDisplayName>
    <Logo>Assets\StoreLogo.png</Logo>
  </Properties>
  <Resources>
    <Resource Language="en-us" />
  </Resources>
  <Dependencies>
    <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.19041.0" MaxVersionTested="10.0.26100.0" />
  </Dependencies>
  <Applications>
    <Application Id="App" Executable="$Executable" EntryPoint="Windows.FullTrustApplication">
      <uap:VisualElements DisplayName="$DisplayName" Description="$DisplayName installer selection spike"
                          BackgroundColor="transparent" Square150x150Logo="Assets\Square150x150Logo.png"
                          Square44x44Logo="Assets\Square44x44Logo.png" />
    </Application>
  </Applications>
  <Capabilities>
    <rescap:Capability Name="runFullTrust" />
  </Capabilities>
</Package>
"@
    Set-Content -LiteralPath (Join-Path $layout 'AppxManifest.xml') -Value $manifest -Encoding utf8NoBOM
    Invoke-Native $MakeAppx @('pack', '/d', $layout, '/p', $package, '/o')
    Invoke-Native $MakeAppx @('unpack', '/p', $package, '/d', $unpacked, '/o')

    $expected = Get-PayloadInventory $PayloadRoot
    $actual = @(
        Get-PayloadInventory $unpacked |
            Where-Object { $_.path -notin @('AppxManifest.xml', 'AppxBlockMap.xml', 'AppxSignature.p7x', '[Content_Types].xml') -and -not $_.path.StartsWith('Assets/', [System.StringComparison]::Ordinal) }
    )
    if (($expected | ConvertTo-Json -Depth 5 -Compress) -ne ($actual | ConvertTo-Json -Depth 5 -Compress)) {
        throw "$Name MSIX unpacked payload differs from the accepted input package."
    }

    return [pscustomobject]@{
        format = 'msix'
        name = $Name
        package_path = $package
        package_sha256 = Get-Sha256 $package
        package_size = (Get-Item -LiteralPath $package).Length
        payload_file_count = $expected.Count
        unpacked_payload_exact_match = $true
        signed = $false
        install_verified = $false
        upgrade_verified = $false
        rollback_verified = $false
    }
}

function New-MsiPackage(
    [string]$Name,
    [string]$DisplayName,
    [string]$PayloadRoot,
    [string]$OutputDirectory,
    [string]$Wix,
    [string]$UpgradeCode
) {
    $source = Join-Path $OutputDirectory "$Name.wxs"
    $package = Join-Path $OutputDirectory "$Name.msi"
    $decompiled = Join-Path $OutputDirectory "$Name-decompiled.wxs"
    $wxs = @"
<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs">
  <Package Name="$DisplayName" Manufacturer="QiVision Installer Spike" Version="0.0.1" UpgradeCode="$UpgradeCode" Scope="perUser">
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
    Invoke-Native $Wix @('build', '-arch', 'x64', '-b', "Payload=$PayloadRoot", $source, '-o', $package)
    Invoke-Native $Wix @('msi', 'decompile', $package, '-o', $decompiled)
    $expectedFileCount = (Get-PayloadInventory $PayloadRoot).Count
    $decompiledFileCount = (Select-String -LiteralPath $decompiled -Pattern '<File ').Count
    if ($decompiledFileCount -ne $expectedFileCount) {
        throw "$Name MSI decompiled File table count $decompiledFileCount does not match payload count $expectedFileCount."
    }

    $validationText = (& $Wix msi validate $package 2>&1 | Out-String)
    $validationExitCode = $LASTEXITCODE
    $iceState = if ($validationExitCode -eq 0) {
        'passed'
    }
    elseif ($validationText.Contains('WIX0217', [System.StringComparison]::Ordinal) -and
            $validationText.Contains('ICE01', [System.StringComparison]::Ordinal)) {
        'environment-unavailable'
    }
    else {
        'failed'
    }
    return [pscustomobject]@{
        format = 'msi'
        name = $Name
        package_path = $package
        package_sha256 = Get-Sha256 $package
        package_size = (Get-Item -LiteralPath $package).Length
        payload_file_count = $expectedFileCount
        decompiled_file_table_count = $decompiledFileCount
        ice_validation = $iceState
        ice_validation_exit_code = $validationExitCode
        ice_validation_output_sha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($validationText))).ToLowerInvariant()
        signed = $false
        install_verified = $false
        upgrade_verified = $false
        rollback_verified = $false
    }
}

$authoringArchiveFull = Get-CanonicalPath $AuthoringArchive
$lifecycleArchiveFull = Get-CanonicalPath $LifecycleArchive
$outputFull = Assert-SafeOutputRoot $OutputRoot
foreach ($archive in @($authoringArchiveFull, $lifecycleArchiveFull)) {
    if (-not (Test-Path -LiteralPath $archive -PathType Leaf)) { throw "Archive not found: $archive" }
}
if ((Get-Sha256 $authoringArchiveFull) -ne $ExpectedAuthoringSha256) { throw 'Authoring archive SHA-256 does not match the accepted package.' }
if ((Get-Sha256 $lifecycleArchiveFull) -ne $ExpectedLifecycleSha256) { throw 'Lifecycle archive SHA-256 does not match the accepted package.' }

if (Test-Path -LiteralPath $outputFull) { Remove-Item -LiteralPath $outputFull -Recurse -Force }
New-Item -ItemType Directory -Force -Path $outputFull | Out-Null
$inputRoot = Join-Path $outputFull 'input'
$packageRoot = Join-Path $outputFull 'packages'
New-Item -ItemType Directory -Force -Path $inputRoot, $packageRoot | Out-Null
$authoringRoot = Join-Path $inputRoot 'authoring'
$lifecycleRoot = Join-Path $inputRoot 'lifecycle'
Expand-Archive -LiteralPath $authoringArchiveFull -DestinationPath $authoringRoot
Expand-Archive -LiteralPath $lifecycleArchiveFull -DestinationPath $lifecycleRoot

$makeAppx = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\makeappx.exe'
$wix = 'C:\Users\zqfly\.dotnet\tools\wix.exe'
foreach ($tool in @($makeAppx, $wix)) {
    if (-not (Test-Path -LiteralPath $tool -PathType Leaf)) { throw "Required local tool not found: $tool" }
}

$packages = @()
$packages += New-MsixPackage 'qivision-pep-authoring-spike' 'QiVision.PEP.Authoring.Spike' 'QiVision PEP Authoring Spike' 'workbench\QiVision.Pep.Workbench.exe' $authoringRoot $packageRoot $makeAppx
$packages += New-MsixPackage 'qivision-lifecycle-kit-spike' 'QiVision.ProductLifecycle.Spike' 'QiVision Product Lifecycle Kit Spike' 'tools\qivision-productctl.exe' $lifecycleRoot $packageRoot $makeAppx
$packages += New-MsiPackage 'qivision-pep-authoring-spike' 'QiVision PEP Authoring Spike' $authoringRoot $packageRoot $wix '9D0FA1D8-3A87-4A0E-B196-FBE194479A00'
$packages += New-MsiPackage 'qivision-lifecycle-kit-spike' 'QiVision Product Lifecycle Kit Spike' $lifecycleRoot $packageRoot $wix '236385A5-E943-4FC1-8D8F-077E52574DE0'

$icePassed = @($packages | Where-Object { $_.format -eq 'msi' -and $_.ice_validation -eq 'passed' }).Count -eq 2
$verifiedClaims = @('accepted-input-sha256', 'msix-build', 'msix-unpack-payload-equivalence', 'msi-build', 'msi-decompile-file-table-count')
$notVerifiedClaims = @('package-signature', 'certificate-trust', 'os-install', 'upgrade', 'rollback', 'repair', 'uninstall', 'enterprise-deployment', 'final-installer-selection')
if ($icePassed) { $verifiedClaims += 'msi-ice-validation' } else { $notVerifiedClaims += 'msi-ice-validation' }

$result = [ordered]@{
    schema = 'qivision.pep7-installer-selection-spike/v1'
    generated_utc = [DateTimeOffset]::UtcNow.ToString('O')
    scope = 'build-and-static-validation-only'
    accepted_input = [ordered]@{
        source_commit = '478dcc0a627c603cd74b2c5515a51b6d612fbf4d'
        authoring_sha256 = Get-Sha256 $authoringArchiveFull
        authoring_files = (Get-PayloadInventory $authoringRoot).Count
        lifecycle_sha256 = Get-Sha256 $lifecycleArchiveFull
        lifecycle_files = (Get-PayloadInventory $lifecycleRoot).Count
    }
    tools = [ordered]@{
        makeappx = $makeAppx
        wix = $wix
        wix_version = (& $wix --version | Select-Object -First 1)
    }
    packages = $packages
    verified = $verifiedClaims
    not_verified = $notVerifiedClaims
    decision = 'NO_SELECTION_SPIKE_ONLY'
}
$resultPath = Join-Path $outputFull 'result.json'
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $resultPath -Encoding utf8NoBOM
Write-Host "PEP7_INSTALLER_SELECTION_SPIKE_PASS result=$resultPath"
