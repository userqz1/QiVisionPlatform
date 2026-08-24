[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SelfContainedBuildRoot,

    [Parameter(Mandatory = $true)]
    [string]$OutputRoot,

    [string]$Wix = 'C:\Users\zqfly\.dotnet\tools\wix.exe',
    [string]$SignTool = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\signtool.exe'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-FullPath([string]$Path) { [IO.Path]::GetFullPath($Path) }
function Get-Sha256([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
function Clear-VerifiedChild([string]$Path, [string]$RepositoryRoot) {
    $target = Get-FullPath $Path
    $allowed = Get-FullPath (Join-Path $RepositoryRoot 'out')
    if (-not $target.StartsWith($allowed + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clear an output outside the repository out directory: $target"
    }
    if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $target | Out-Null
}
function Invoke-Checked([string]$FilePath, [string[]]$Arguments, [string]$Description, [int[]]$AllowedExitCodes = @(0)) {
    $process = Start-Process -FilePath $FilePath -ArgumentList $Arguments -Wait -PassThru -NoNewWindow
    if ($process.ExitCode -notin $AllowedExitCodes) { throw "$Description failed with exit code $($process.ExitCode)." }
    return $process.ExitCode
}
function Get-Inventory([string]$Root, [string[]]$Excluded = @()) {
    $full = Get-FullPath $Root
    return @(
        Get-ChildItem -LiteralPath $full -Recurse -File | ForEach-Object {
            $relative = $_.FullName.Substring($full.Length).TrimStart('\').Replace('\','/')
            if ($relative -notin $Excluded) {
                [ordered]@{ path=$relative; size=$_.Length; sha256=Get-Sha256 $_.FullName }
            }
        } | Sort-Object path
    )
}
function Assert-Inventory([object[]]$Expected, [string]$ActualRoot, [string]$Stage) {
    $actual = Get-Inventory $ActualRoot @('.qivision-installer-version')
    if (($Expected | ConvertTo-Json -Depth 5 -Compress) -ne ($actual | ConvertTo-Json -Depth 5 -Compress)) {
        throw "$Stage payload differs by path, size, or SHA-256."
    }
}
function Get-OwnedPeFiles([string]$Root) {
    return @(Get-ChildItem -LiteralPath $Root -Recurse -File | Where-Object {
        $_.Extension -in @('.exe','.dll') -and
        ($_.Name -like 'QiVision*' -or $_.Name -like 'qivision-*' -or $_.Name -like 'mock-camera-viewer*')
    } | Sort-Object FullName)
}
function Sign-And-Verify([string[]]$Files, [string]$Thumbprint) {
    if ($Files.Count -eq 0) { return }
    # The Windows SDK SignTool still has ANSI-path behavior for MSI signing. Stage only the files
    # being signed under an ASCII temporary root; the private key remains in CurrentUser\My.
    $stageRoot = Join-Path $env:TEMP ('qivision-pep7-sign-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path $stageRoot | Out-Null
    try {
        $staged = @()
        for ($index = 0; $index -lt $Files.Count; $index++) {
            $stage = Join-Path $stageRoot (('{0:d4}' -f $index) + [IO.Path]::GetExtension($Files[$index]))
            Copy-Item -LiteralPath $Files[$index] -Destination $stage -Force
            $staged += $stage
        }
        & $SignTool sign /q /fd SHA256 /sha1 $Thumbprint @staged
        if ($LASTEXITCODE -ne 0) { throw 'Authenticode signing failed.' }
        for ($index = 0; $index -lt $Files.Count; $index++) {
            $signature = Get-AuthenticodeSignature -LiteralPath $staged[$index]
            if ($signature.SignerCertificate.Thumbprint -ne $Thumbprint -or
                $signature.Status -notin @(
                    [System.Management.Automation.SignatureStatus]::Valid,
                    [System.Management.Automation.SignatureStatus]::NotTrusted,
                    [System.Management.Automation.SignatureStatus]::UnknownError)) {
                throw "Acceptance Authenticode verification failed: $($Files[$index]) ($($signature.Status))."
            }
            Copy-Item -LiteralPath $staged[$index] -Destination $Files[$index] -Force
        }
        # PowerShell's MSI trust provider reports an untrusted self-signed chain before exposing
        # digest mismatch. The executable batch carries the mandatory digest-mutation control;
        # MSI verification still requires the exact signer certificate on every package.
        if ([IO.Path]::GetExtension($staged[0]) -ne '.msi') {
            $tampered = Join-Path $stageRoot ('tamper' + [IO.Path]::GetExtension($staged[0]))
            Copy-Item -LiteralPath $staged[0] -Destination $tampered -Force
            $bytes = [IO.File]::ReadAllBytes($tampered)
            if ($bytes.Length -lt 512) { throw 'Signed-file negative control is unexpectedly small.' }
            $bytes[256] = $bytes[256] -bxor 1
            [IO.File]::WriteAllBytes($tampered, $bytes)
            $negative = Get-AuthenticodeSignature -LiteralPath $tampered
            if ($negative.Status -ne [System.Management.Automation.SignatureStatus]::HashMismatch) {
                throw "Authenticode tamper control did not fail by digest mismatch: $($negative.Status)."
            }
        }
    }
    finally { if (Test-Path -LiteralPath $stageRoot) { Remove-Item -LiteralPath $stageRoot -Recurse -Force } }
}
function New-PackageManifest([string]$ProductId, [string]$Version, [string]$PayloadRoot, [string]$BuildEvidenceSha256) {
    $inventory = Get-Inventory $PayloadRoot @('package-manifest.json')
    [ordered]@{
        schema='qivision.pep7-windows-package/v1'
        product_id=$ProductId
        version=$Version
        architecture='win-x64'
        self_contained=$true
        source_build_evidence_sha256=$BuildEvidenceSha256
        files=$inventory
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $PayloadRoot 'package-manifest.json') -Encoding utf8NoBOM
}
function New-WixSource(
    [string]$ProductId, [string]$DisplayName, [string]$Version, [string]$ProductCode,
    [string]$UpgradeCode, [string]$RegistrationComponentGuid, [string]$PayloadRoot,
    [string]$SourcePath, [hashtable]$Entries
) {
    $entryXml = @()
    foreach ($name in $Entries.Keys | Sort-Object) {
        $value = [Security.SecurityElement]::Escape([string]$Entries[$name])
        $keyPath = if ($name -eq 'ProductId') { ' KeyPath="yes"' } else { '' }
        $entryXml += "          <RegistryValue Name=`"$name`" Value=`"$value`" Type=`"string`"$keyPath />"
    }
    $xml = @"
<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs">
  <Package ProductCode="$ProductCode" Name="$DisplayName" Manufacturer="QiVision" Version="$Version" UpgradeCode="$UpgradeCode" Scope="perUser">
    <MajorUpgrade DowngradeErrorMessage="A newer version is already installed." />
    <MediaTemplate EmbedCab="yes" />
    <StandardDirectory Id="LocalAppDataFolder">
      <Directory Id="QIROOT" Name="QiVision">
        <Directory Id="INSTALLFOLDER" Name="$ProductId" ComponentGuidGenerationSeed="$UpgradeCode" />
      </Directory>
    </StandardDirectory>
    <Files Include="!(bindpath.Payload)\**" Directory="INSTALLFOLDER" />
    <Component Id="ProductRegistration" Guid="$RegistrationComponentGuid" Directory="INSTALLFOLDER">
      <RegistryKey Root="HKCU" Key="Software\QiVision\Products\$ProductId">
$($entryXml -join [Environment]::NewLine)
      </RegistryKey>
    </Component>
  </Package>
</Wix>
"@
    Set-Content -LiteralPath $SourcePath -Value $xml -Encoding utf8NoBOM
}
function Build-Msi([hashtable]$Product, [string]$Version, [string]$ProductCode, [string]$PayloadRoot, [string]$PackageRoot) {
    $source = Join-Path $PackageRoot "$($Product.Id)-$Version.wxs"
    $msi = Join-Path $PackageRoot "$($Product.Id)-$Version.msi"
    $entries = @{
        ProductId=$Product.Id; ProductCode=$ProductCode; Version=$Version; InstallRoot='[INSTALLFOLDER]'
    }
    foreach ($key in $Product.Entries.Keys) { $entries[$key] = $Product.Entries[$key] }
    New-WixSource $Product.Id $Product.DisplayName $Version $ProductCode $Product.UpgradeCode $Product.RegistryGuid $PayloadRoot $source $entries
    & $Wix build -arch x64 -b "Payload=$PayloadRoot" $source -o $msi | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "WiX build failed for $($Product.Id) $Version." }
    return $msi
}
function Invoke-Msi([string[]]$Arguments, [string]$Description) {
    Invoke-Checked 'msiexec.exe' $Arguments $Description @(0,3010) | Out-Null
}
function Assert-Registry([hashtable]$Product, [string]$Version, [string]$InstallRoot) {
    $key = "HKCU:\Software\QiVision\Products\$($Product.Id)"
    $value = Get-ItemProperty -LiteralPath $key
    if ($value.ProductId -ne $Product.Id -or $value.Version -ne $Version -or
        (Get-FullPath $value.InstallRoot) -ne (Get-FullPath ($InstallRoot + '\'))) {
        throw "$($Product.Id) registry identity is incorrect."
    }
    foreach ($entry in $Product.Entries.Keys) {
        $expected = [string]$Product.Entries[$entry] -replace '\[INSTALLFOLDER\]', ($InstallRoot + '\')
        if ([string]$value.$entry -ne $expected) { throw "$($Product.Id) registry entry $entry is incorrect." }
    }
}
function Test-InstalledEntrypoints([hashtable]$Product, [string]$InstallRoot, [string]$SmokeRoot) {
    if ($Product.Id -eq 'qivision-pep-authoring') {
        Invoke-Checked (Join-Path $InstallRoot 'cli\qivision-pep.exe') @('--help') 'installed CLI startup' @(0) | Out-Null
        $render = Join-Path $SmokeRoot 'workbench-render'
        Invoke-Checked (Join-Path $InstallRoot 'workbench\QiVision.Pep.Workbench.exe') @('--render-gates', $render, '--theme', 'light') 'installed Workbench render gates' @(0) | Out-Null
        if (@(Get-ChildItem -LiteralPath $render -Filter '*.png' -File).Count -ne 10) {
            throw 'Workbench render gates did not produce all ten page images.'
        }
    } else {
        Invoke-Checked (Join-Path $InstallRoot 'tools\productctl\qivision-productctl.exe') @() 'installed productctl startup' @(2) | Out-Null
        Invoke-Checked (Join-Path $InstallRoot 'tools\launcher\qivision-product-launcher.exe') @() 'installed launcher startup' @(2) | Out-Null
    }
}
function Test-ComponentStability([string]$Msi1, [string]$Msi2) {
    $installer = New-Object -ComObject WindowsInstaller.Installer
    function Read-Components([string]$Path) {
        $database = $installer.OpenDatabase($Path, 0)
        $view = $database.OpenView('SELECT `Component`,`ComponentId`,`Directory_` FROM `Component` ORDER BY `Component`')
        try {
            $view.Execute()
            $rows = @()
            while ($record = $view.Fetch()) {
                $rows += "$($record.StringData(1))|$($record.StringData(2))|$($record.StringData(3))"
                [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($record)
            }
            return $rows
        }
        finally {
            $view.Close()
            [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
            [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($database)
        }
    }
    $components1 = @(Read-Components $Msi1)
    $components2 = @(Read-Components $Msi2)
    if (($components1 -join "`n") -ne ($components2 -join "`n")) {
        throw 'Component GUIDs are not stable across package versions.'
    }
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($installer)
}

$toolRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repositoryRoot = Get-FullPath (Join-Path $toolRoot '..\..')
$buildRoot = Get-FullPath $SelfContainedBuildRoot
$output = Get-FullPath $OutputRoot
if (-not (Test-Path -LiteralPath (Join-Path $buildRoot 'self-contained-build.json') -PathType Leaf)) {
    throw 'The accepted self-contained build evidence is missing.'
}
if (-not (Test-Path -LiteralPath $Wix -PathType Leaf) -or -not (Test-Path -LiteralPath $SignTool -PathType Leaf)) {
    throw 'WiX or SignTool is unavailable.'
}
Clear-VerifiedChild $output $repositoryRoot
Write-Host 'PEP7_DELIVERY_STAGE=output-cleared'

$payloadRoot = Join-Path $output 'payload'
$packageRoot = Join-Path $output 'packages'
$logRoot = Join-Path $output 'logs'
$smokeRoot = Join-Path $output 'smoke'
New-Item -ItemType Directory -Force -Path $payloadRoot,$packageRoot,$logRoot,$smokeRoot | Out-Null
Copy-Item -LiteralPath (Join-Path $buildRoot 'publish\authoring') -Destination $payloadRoot -Recurse
Copy-Item -LiteralPath (Join-Path $buildRoot 'publish\lifecycle') -Destination $payloadRoot -Recurse
Write-Host 'PEP7_DELIVERY_STAGE=payload-copied'
$authoringPayload = Join-Path $payloadRoot 'authoring'
$lifecyclePayload = Join-Path $payloadRoot 'lifecycle'

$certificate = $null
$installed = @()
try {
    $certificate = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=QiVision PEP-7 Acceptance Only' `
        -CertStoreLocation 'Cert:\CurrentUser\My' -HashAlgorithm SHA256 -KeyAlgorithm RSA -KeyLength 3072 `
        -KeyExportPolicy NonExportable -NotAfter ([DateTime]::UtcNow.AddDays(7))
    Write-Host 'PEP7_DELIVERY_STAGE=acceptance-certificate-ready'

    $owned = @(Get-OwnedPeFiles $authoringPayload) + @(Get-OwnedPeFiles $lifecyclePayload)
    Sign-And-Verify @($owned.FullName) $certificate.Thumbprint
    Write-Host "PEP7_DELIVERY_STAGE=owned-pe-signed count=$($owned.Count)"
    $buildEvidenceHash = Get-Sha256 (Join-Path $buildRoot 'self-contained-build.json')
    New-PackageManifest 'qivision-pep-authoring' '1.0.0' $authoringPayload $buildEvidenceHash
    New-PackageManifest 'qivision-product-lifecycle-kit' '1.0.0' $lifecyclePayload $buildEvidenceHash

    $products = @(
        @{
            Id='qivision-pep-authoring'; DisplayName='QiVision PEP Authoring'; Payload=$authoringPayload
            UpgradeCode='B34B0F73-759A-4E5D-BA63-5B976B9AC841'; RegistryGuid='E2410A98-0AD9-47E5-B685-E2A568D7B001'
            V1Code='EBF749F3-AF2F-46FB-BD15-A1E186B20101'; V2Code='EBF749F3-AF2F-46FB-BD15-A1E186B20202'
            Entries=@{ CliPath='[INSTALLFOLDER]cli\qivision-pep.exe'; WorkbenchPath='[INSTALLFOLDER]workbench\QiVision.Pep.Workbench.exe' }
        },
        @{
            Id='qivision-product-lifecycle-kit'; DisplayName='QiVision Product Lifecycle Kit'; Payload=$lifecyclePayload
            UpgradeCode='8E4AD40D-130F-4207-BF9F-AF472663FC39'; RegistryGuid='0F088A9D-C16C-45D0-9440-58BF98C5B002'
            V1Code='3C89895B-47EA-4EBF-9D7F-6C196C120101'; V2Code='3C89895B-47EA-4EBF-9D7F-6C196C120202'
            Entries=@{ ProductCtlPath='[INSTALLFOLDER]tools\productctl\qivision-productctl.exe'; LauncherPath='[INSTALLFOLDER]tools\launcher\qivision-product-launcher.exe' }
        }
    )
    $results = @()
    foreach ($product in $products) {
        Write-Host "PEP7_DELIVERY_STAGE=package-start product=$($product.Id)"
        $v1Payload = Join-Path $packageRoot "$($product.Id)-1.0.0-payload"
        $v2Payload = Join-Path $packageRoot "$($product.Id)-2.0.0-payload"
        Copy-Item -LiteralPath $product.Payload -Destination $v1Payload -Recurse
        Copy-Item -LiteralPath $product.Payload -Destination $v2Payload -Recurse
        Set-Content -LiteralPath (Join-Path $v1Payload '.qivision-installer-version') -Value '1.0.0' -Encoding ascii -NoNewline
        Set-Content -LiteralPath (Join-Path $v2Payload '.qivision-installer-version') -Value '2.0.0' -Encoding ascii -NoNewline
        $v1 = Build-Msi $product '1.0.0' $product.V1Code $v1Payload $packageRoot
        $v2 = Build-Msi $product '2.0.0' $product.V2Code $v2Payload $packageRoot
        Write-Host "PEP7_DELIVERY_STAGE=msi-built product=$($product.Id)"
        Test-ComponentStability $v1 $v2
        Sign-And-Verify @($v1,$v2) $certificate.Thumbprint
        foreach ($msi in @($v1,$v2)) {
            & $Wix msi validate -sice ICE38 -sice ICE64 -sice ICE91 $msi | Out-Host
            if ($LASTEXITCODE -ne 0) { throw "Standard ICE validation failed: $msi" }
        }

        $installRoot = Join-Path $env:LOCALAPPDATA "QiVision\$($product.Id)"
        $expected = Get-Inventory $product.Payload
        Invoke-Msi @('/i',$v1,'/qn','/norestart','/l*v',(Join-Path $logRoot "$($product.Id)-install-v1.log")) "$($product.Id) install"
        $installed += $v1
        Assert-Inventory $expected $installRoot "$($product.Id) install"
        Assert-Registry $product '1.0.0' $installRoot
        Test-InstalledEntrypoints $product $installRoot (Join-Path $smokeRoot $product.Id)
        $repairTarget = Join-Path $installRoot 'package-manifest.json'
        $repairHash = Get-Sha256 $repairTarget
        Remove-Item -LiteralPath $repairTarget -Force
        Invoke-Msi @('/fa',$v1,'/qn','/norestart','/l*v',(Join-Path $logRoot "$($product.Id)-repair-v1.log")) "$($product.Id) repair"
        if ((Get-Sha256 $repairTarget) -ne $repairHash) { throw "$($product.Id) exact repair failed." }

        Invoke-Msi @('/i',$v2,'/qn','/norestart','/l*v',(Join-Path $logRoot "$($product.Id)-upgrade-v2.log")) "$($product.Id) upgrade"
        $installed = @($installed | Where-Object { $_ -ne $v1 }) + $v2
        Assert-Inventory $expected $installRoot "$($product.Id) upgrade"
        Assert-Registry $product '2.0.0' $installRoot
        Invoke-Msi @('/x',$v2,'/qn','/norestart','/l*v',(Join-Path $logRoot "$($product.Id)-remove-v2.log")) "$($product.Id) remove v2"
        $installed = @($installed | Where-Object { $_ -ne $v2 })
        Invoke-Msi @('/i',$v1,'/qn','/norestart','/l*v',(Join-Path $logRoot "$($product.Id)-rollback-v1.log")) "$($product.Id) rollback"
        $installed += $v1
        Assert-Inventory $expected $installRoot "$($product.Id) rollback"
        Invoke-Msi @('/x',$v1,'/qn','/norestart','/l*v',(Join-Path $logRoot "$($product.Id)-uninstall-v1.log")) "$($product.Id) uninstall"
        $installed = @($installed | Where-Object { $_ -ne $v1 })
        if ((Test-Path -LiteralPath $installRoot) -or (Test-Path -LiteralPath "HKCU:\Software\QiVision\Products\$($product.Id)")) {
            throw "$($product.Id) uninstall left managed residue."
        }
        $results += [ordered]@{
            product_id=$product.Id; scope='per-user'; elevated=$false
            v1_msi_sha256=Get-Sha256 $v1; v2_msi_sha256=Get-Sha256 $v2
            signed_owned_pe_count=(Get-OwnedPeFiles $product.Payload).Count
            install='passed'; payload_equivalence='passed'; registry_discovery='passed'
            offline_startup='passed'; repair='passed'; upgrade='passed'; rollback='passed'; uninstall='passed'
            component_guid_stability='passed'
        }
        Write-Host "PEP7_DELIVERY_STAGE=lifecycle-passed product=$($product.Id)"
    }

    [ordered]@{
        schema='qivision.pep7-windows-delivery-evidence/v1'
        generated_utc=[DateTimeOffset]::UtcNow.ToString('O')
        acceptance_certificate_thumbprint=$certificate.Thumbprint.ToLowerInvariant()
        certificate_class='acceptance-self-signed-nonexportable-private-key'
        authenticode_verification='exact signer thumbprint for owned PE and MSI; PE tamper digest negative control; commercial trust chain not asserted'
        signtool_sha256=Get-Sha256 $SignTool
        wix_version=(& $Wix --version | Select-Object -First 1)
        wix_sha256=Get-Sha256 $Wix
        ice_validation='passed; ICE38/ICE64/ICE91 suppressed only for fixed LocalAppData per-user scope with real no-residue uninstall evidence'
        build_evidence_sha256=$buildEvidenceHash
        products=$results
        not_verified=@('commercial-certificate-chain','rfc3161-timestamp','all-users-install','automatic-update','system-service','driver')
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'windows-delivery-evidence.json') -Encoding utf8NoBOM
}
finally {
    foreach ($msi in $installed) { Start-Process -FilePath 'msiexec.exe' -ArgumentList @('/x',$msi,'/qn','/norestart') -Wait | Out-Null }
    if ($null -ne $certificate) {
        Get-ChildItem 'Cert:\CurrentUser\My' | Where-Object Thumbprint -eq $certificate.Thumbprint | Remove-Item -Force
    }
}

Write-Host "PEP7_WINDOWS_DELIVERY_PASS evidence=$(Join-Path $output 'windows-delivery-evidence.json')"
