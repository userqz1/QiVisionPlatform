[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SelfContainedBuildRoot,

    [Parameter(Mandatory = $true)]
    [string]$OutputRoot,

    [Parameter(Mandatory = $true)]
    [string]$Wix,

    [Parameter(Mandatory = $true)]
    [string]$SignTool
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
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $FilePath
    $info.UseShellExecute = $false
    foreach ($argument in $Arguments) { [void]$info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($info)
    if (-not $process.WaitForExit(300000)) {
        try { $process.Kill($true) } catch { }
        throw "$Description exceeded the five-minute acceptance bound."
    }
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
    $actual = Get-Inventory $ActualRoot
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
function Invoke-CapturedJson([string]$FilePath, [string[]]$Arguments, [string]$Description, [string]$EvidencePath) {
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $FilePath
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    foreach ($argument in $Arguments) { [void]$info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($info)
    $stdout = $process.StandardOutput.ReadToEnd()
    $stderr = $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    [ordered]@{ command=$Description; exit_code=$process.ExitCode; stdout=$stdout; stderr=$stderr } |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $EvidencePath -Encoding utf8NoBOM
    if ($process.ExitCode -ne 0) { throw "$Description failed with exit code $($process.ExitCode): $stderr" }
    try { return $stdout | ConvertFrom-Json -Depth 50 }
    catch { throw "$Description did not emit one JSON response: $stdout" }
}
function Invoke-Captured([string]$FilePath, [string[]]$Arguments, [string]$Description, [string]$EvidencePath) {
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $FilePath
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    foreach ($argument in $Arguments) { [void]$info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($info)
    $stdout = $process.StandardOutput.ReadToEnd()
    $stderr = $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    [ordered]@{ command=$Description; exit_code=$process.ExitCode; stdout=$stdout; stderr=$stderr } |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $EvidencePath -Encoding utf8NoBOM
    if ($process.ExitCode -ne 0) { throw "$Description failed with exit code $($process.ExitCode): $stderr" }
    return $stdout
}
function Remove-AcceptanceCertificateAndKey([string]$Thumbprint) {
    $store = [Security.Cryptography.X509Certificates.X509Store]::new(
        [Security.Cryptography.X509Certificates.StoreName]::My,
        [Security.Cryptography.X509Certificates.StoreLocation]::CurrentUser)
    $keys = @()
    try {
        $store.Open([Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
        $matches = @($store.Certificates.Find(
            [Security.Cryptography.X509Certificates.X509FindType]::FindByThumbprint,
            $Thumbprint,
            $false))
        foreach ($match in $matches) {
            $rsa = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($match)
            try {
                if ($rsa -is [Security.Cryptography.RSACng]) {
                    $keys += [ordered]@{ name=$rsa.Key.KeyName; provider=$rsa.Key.Provider.Provider }
                }
            }
            finally { if ($null -ne $rsa) { $rsa.Dispose() } }
            $store.Remove($match)
            $match.Dispose()
        }
    }
    finally { $store.Dispose() }
    foreach ($identity in @($keys | Sort-Object name,provider -Unique)) {
        $provider = [Security.Cryptography.CngProvider]::new([string]$identity.provider)
        $key = [Security.Cryptography.CngKey]::Open([string]$identity.name, $provider)
        try { $key.Delete() }
        finally { $key.Dispose() }
    }
    if (Get-ChildItem 'Cert:\CurrentUser\My' | Where-Object Thumbprint -eq $Thumbprint) {
        throw 'The acceptance certificate remained after explicit store removal.'
    }
}
function New-PackageManifest([string]$ProductId, [string]$Version, [string]$PayloadVersion, [string]$PayloadRoot, [string]$BuildEvidenceSha256) {
    $inventory = Get-Inventory $PayloadRoot @('package-manifest.json')
    [ordered]@{
        schema='qivision.pep7-windows-package/v1'
        product_id=$ProductId
        version=$Version
        payload_version=$PayloadVersion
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
    <MajorUpgrade Schedule="afterInstallExecute" DowngradeErrorMessage="A newer version is already installed." />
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
    <CustomAction Id="InjectedRollbackFailure" Error="QiVision injected pre-commit rollback failure." />
    <InstallExecuteSequence>
      <Custom Action="InjectedRollbackFailure" Before="InstallFinalize" Condition="QIVISION_INJECT_FAILURE = 1" />
    </InstallExecuteSequence>
  </Package>
</Wix>
"@
    Set-Content -LiteralPath $SourcePath -Value $xml -Encoding utf8NoBOM
}
function Build-Msi([hashtable]$Product, [string]$Version, [string]$ProductCode, [string]$PayloadRoot, [string]$PackageRoot, [string]$PackageLabel = $Version) {
    $source = Join-Path $PackageRoot "$($Product.Id)-$PackageLabel.wxs"
    $msi = Join-Path $PackageRoot "$($Product.Id)-$PackageLabel.msi"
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
function Test-InstalledEntrypoints(
    [hashtable]$Product,
    [string]$InstallRoot,
    [string]$SmokeRoot,
    [string]$ExpectedPayloadVersion,
    [string]$BehaviorEvidencePath,
    [switch]$FullSmoke
) {
    $behaviorFile = Join-Path $InstallRoot 'runtime-behavior.json'
    if ($Product.Id -eq 'qivision-pep-authoring') {
        $observation = Invoke-CapturedJson (Join-Path $InstallRoot 'cli\qivision-pep.exe') @(
            'package-behavior','--file',$behaviorFile,'--expected-version',$ExpectedPayloadVersion
        ) 'installed Authoring runtime behavior' $BehaviorEvidencePath
        if ($observation.payload_version -ne $ExpectedPayloadVersion) { throw 'Authoring runtime behavior version mismatch.' }
        if ($FullSmoke) {
            Invoke-Checked (Join-Path $InstallRoot 'cli\qivision-pep.exe') @('--help') 'installed CLI startup' @(0) | Out-Null
            $denyRoot = Join-Path $SmokeRoot 'unsigned-host-denial'
            Invoke-Checked (Join-Path $InstallRoot 'cli\qivision-pep.exe') @('--root',$denyRoot,'--json','catalog','snapshot') 'installed CLI rejects missing signed Host Profile' @(1) | Out-Null
            Invoke-Checked (Join-Path $InstallRoot 'cli\qivision-pep.exe') @('--root',$denyRoot,'--internal-pilot','--json','catalog','snapshot') 'installed CLI rejects internal-pilot mode' @(1) | Out-Null
            Invoke-Checked (Join-Path $InstallRoot 'workbench\QiVision.Pep.Workbench.exe') @('--root',$denyRoot,'--host-smoke') 'installed Workbench rejects missing signed Host Profile' @(1) | Out-Null
            Invoke-Checked (Join-Path $InstallRoot 'workbench\QiVision.Pep.Workbench.exe') @('--root',$denyRoot,'--internal-pilot','--host-smoke') 'installed Workbench rejects internal-pilot mode' @(1) | Out-Null
            $render = Join-Path $SmokeRoot 'workbench-render'
            Invoke-Checked (Join-Path $InstallRoot 'workbench\QiVision.Pep.Workbench.exe') @('--render-gates', $render, '--theme', 'light') 'installed Workbench render gates' @(0) | Out-Null
            if (@(Get-ChildItem -LiteralPath $render -Filter '*.png' -File).Count -ne 10) {
                throw 'Workbench render gates did not produce all ten page images.'
            }
        }
    } else {
        $observation = Invoke-CapturedJson (Join-Path $InstallRoot 'tools\productctl\qivision-productctl.exe') @(
            'package-behavior','--file',$behaviorFile,'--expected-version',$ExpectedPayloadVersion
        ) 'installed Lifecycle runtime behavior' $BehaviorEvidencePath
        if ($observation.payload_version -ne $ExpectedPayloadVersion) { throw 'Lifecycle runtime behavior version mismatch.' }
        if ($FullSmoke) {
            Invoke-Checked (Join-Path $InstallRoot 'tools\productctl\qivision-productctl.exe') @() 'installed productctl startup' @(2) | Out-Null
            Invoke-Checked (Join-Path $InstallRoot 'tools\launcher\qivision-product-launcher.exe') @() 'installed launcher startup' @(2) | Out-Null
        }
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
$toolAuthorizationPath = Join-Path $toolRoot 'windows-tool-authorization.json'
$toolAuthorization = Get-Content -LiteralPath $toolAuthorizationPath -Raw -Encoding utf8 | ConvertFrom-Json
if ($toolAuthorization.schema -ne 'qivision.windows-delivery-tool-authorization/v1' -or
    (Get-Sha256 $Wix) -ne [string]$toolAuthorization.wix_sha256 -or
    (Get-Sha256 $SignTool) -ne [string]$toolAuthorization.signtool_sha256) {
    throw 'WiX or SignTool failed authorization before first execution.'
}
# Version is queried only after the WiX executable bytes match the independently committed pin.
$authorizedWixVersion = (& $Wix --version | Select-Object -First 1)
if ($LASTEXITCODE -ne 0 -or $authorizedWixVersion -ne [string]$toolAuthorization.wix_version) {
    throw 'Authorized WiX version differs from the launch policy.'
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
$pendingEvidence = $null
$finalPackages = @{}
$acceptanceWorkspace = $null
$acceptanceLifecycleRoot = $null
$certificateInventoryBefore = @(Get-ChildItem 'Cert:\CurrentUser\My' | ForEach-Object Thumbprint | Sort-Object)
$keyInventoryBefore = @(& certutil.exe -user -key 2>&1)
$certificateInventoryBefore | Set-Content -LiteralPath (Join-Path $logRoot 'certificate-store-before.txt') -Encoding utf8NoBOM
$keyInventoryBefore | Set-Content -LiteralPath (Join-Path $logRoot 'private-key-containers-before.txt') -Encoding utf8NoBOM
try {
    $certificate = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=QiVision PEP-7 Acceptance Only' `
        -CertStoreLocation 'Cert:\CurrentUser\My' -HashAlgorithm SHA256 -KeyAlgorithm RSA -KeyLength 3072 `
        -KeyExportPolicy NonExportable -NotAfter ([DateTime]::UtcNow.AddDays(7))
    Write-Host 'PEP7_DELIVERY_STAGE=acceptance-certificate-ready'

    $owned = @(Get-OwnedPeFiles $authoringPayload) + @(Get-OwnedPeFiles $lifecyclePayload)
    Sign-And-Verify @($owned.FullName) $certificate.Thumbprint
    # The signed Host Profile authorizes one exact Adapter byte sequence.  Make the CLI and
    # Workbench load that same signed assembly, rather than two separately signed PE copies whose
    # Authenticode envelopes could differ despite identical IL.
    $authorizedAdapter = Join-Path $authoringPayload 'workbench\QiVision.Pep.ControlledBuild.dll'
    $cliAdapter = Join-Path $authoringPayload 'cli\QiVision.Pep.ControlledBuild.dll'
    Copy-Item -LiteralPath $authorizedAdapter -Destination $cliAdapter -Force
    if ((Get-Sha256 $authorizedAdapter) -ne (Get-Sha256 $cliAdapter)) { throw 'Authoring entry points do not share one authorized Adapter assembly.' }
    Write-Host "PEP7_DELIVERY_STAGE=owned-pe-signed count=$($owned.Count)"
    $buildEvidenceHash = Get-Sha256 (Join-Path $buildRoot 'self-contained-build.json')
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
        $v3Payload = Join-Path $packageRoot "$($product.Id)-3.0.0-rollback-payload"
        Copy-Item -LiteralPath $product.Payload -Destination $v1Payload -Recurse
        Copy-Item -LiteralPath $product.Payload -Destination $v2Payload -Recurse
        Copy-Item -LiteralPath $product.Payload -Destination $v3Payload -Recurse
        Set-Content -LiteralPath (Join-Path $v1Payload '.qivision-installer-version') -Value '1.0.0' -Encoding ascii -NoNewline
        Set-Content -LiteralPath (Join-Path $v2Payload '.qivision-installer-version') -Value '2.0.0' -Encoding ascii -NoNewline
        Set-Content -LiteralPath (Join-Path $v3Payload '.qivision-installer-version') -Value '2.0.0' -Encoding ascii -NoNewline
        [ordered]@{ schema='qivision.installed-release/v1'; installer_version='1.0.0'; payload_version='1.0.0' } | ConvertTo-Json -Compress | Set-Content -LiteralPath (Join-Path $v1Payload 'installed-release.json') -Encoding utf8NoBOM
        [ordered]@{ schema='qivision.installed-release/v1'; installer_version='2.0.0'; payload_version='2.0.0' } | ConvertTo-Json -Compress | Set-Content -LiteralPath (Join-Path $v2Payload 'installed-release.json') -Encoding utf8NoBOM
        [ordered]@{ schema='qivision.installed-release/v1'; installer_version='2.0.0'; payload_version='1.0.0'; lifecycle_operation='rollback' } | ConvertTo-Json -Compress | Set-Content -LiteralPath (Join-Path $v3Payload 'installed-release.json') -Encoding utf8NoBOM
        [ordered]@{ schema='qivision.package-runtime-behavior/v1'; product_id=$product.Id; payload_version='1.0.0'; behavior='stable-v1' } | ConvertTo-Json -Compress | Set-Content -LiteralPath (Join-Path $v1Payload 'runtime-behavior.json') -Encoding utf8NoBOM
        [ordered]@{ schema='qivision.package-runtime-behavior/v1'; product_id=$product.Id; payload_version='2.0.0'; behavior='upgraded-v2' } | ConvertTo-Json -Compress | Set-Content -LiteralPath (Join-Path $v2Payload 'runtime-behavior.json') -Encoding utf8NoBOM
        [ordered]@{ schema='qivision.package-runtime-behavior/v1'; product_id=$product.Id; payload_version='1.0.0'; behavior='stable-v1' } | ConvertTo-Json -Compress | Set-Content -LiteralPath (Join-Path $v3Payload 'runtime-behavior.json') -Encoding utf8NoBOM
        New-PackageManifest $product.Id '1.0.0' '1.0.0' $v1Payload $buildEvidenceHash
        New-PackageManifest $product.Id '2.0.0' '2.0.0' $v2Payload $buildEvidenceHash
        New-PackageManifest $product.Id '2.0.0' '1.0.0' $v3Payload $buildEvidenceHash
        Copy-Item -LiteralPath (Join-Path $v1Payload 'package-manifest.json') -Destination (Join-Path $logRoot "$($product.Id)-1.0.0-package-manifest.json")
        Copy-Item -LiteralPath (Join-Path $v2Payload 'package-manifest.json') -Destination (Join-Path $logRoot "$($product.Id)-2.0.0-package-manifest.json")
        Copy-Item -LiteralPath (Join-Path $v3Payload 'package-manifest.json') -Destination (Join-Path $logRoot "$($product.Id)-2.0.0-rollback-package-manifest.json")
        $v1 = Build-Msi $product '1.0.0' $product.V1Code $v1Payload $packageRoot
        $v2 = Build-Msi $product '2.0.0' $product.V2Code $v2Payload $packageRoot
        # Rollback is a same-ProductCode small update: Windows Installer replaces the v2 payload
        # and can restore it within the same transaction if any deferred action fails.
        $v3 = Build-Msi $product '2.0.0' $product.V2Code $v3Payload $packageRoot '2.0.0-rollback'
        $finalPackages[$product.Id] = $v3
        Write-Host "PEP7_DELIVERY_STAGE=msi-built product=$($product.Id)"
        Test-ComponentStability $v1 $v2
        Test-ComponentStability $v2 $v3
        Sign-And-Verify @($v1,$v2,$v3) $certificate.Thumbprint
        foreach ($msi in @($v1,$v2,$v3)) {
            & $Wix msi validate -sice ICE38 -sice ICE64 -sice ICE91 $msi | Out-Host
            if ($LASTEXITCODE -ne 0) { throw "Standard ICE validation failed: $msi" }
        }

        $installRoot = Join-Path $env:LOCALAPPDATA "QiVision\$($product.Id)"
        $expectedV1 = Get-Inventory $v1Payload
        $expectedV2 = Get-Inventory $v2Payload
        $expectedV3 = Get-Inventory $v3Payload
        Invoke-Msi @('/i',$v1,'/qn','/norestart','/l*v',(Join-Path $logRoot "$($product.Id)-install-v1.log")) "$($product.Id) install"
        $installed += $v1
        Assert-Inventory $expectedV1 $installRoot "$($product.Id) install"
        Assert-Registry $product '1.0.0' $installRoot
        Test-InstalledEntrypoints $product $installRoot (Join-Path $smokeRoot $product.Id) '1.0.0' (Join-Path $logRoot "$($product.Id)-behavior-v1.json") -FullSmoke
        $repairTarget = Join-Path $installRoot 'package-manifest.json'
        $repairHash = Get-Sha256 $repairTarget
        Remove-Item -LiteralPath $repairTarget -Force
        Invoke-Msi @('/fa',$v1,'/qn','/norestart','/l*v',(Join-Path $logRoot "$($product.Id)-repair-v1.log")) "$($product.Id) repair"
        if ((Get-Sha256 $repairTarget) -ne $repairHash) { throw "$($product.Id) exact repair failed." }

        Invoke-Msi @('/i',$v2,'/qn','/norestart','/l*v',(Join-Path $logRoot "$($product.Id)-upgrade-v2.log")) "$($product.Id) upgrade"
        $installed = @($installed | Where-Object { $_ -ne $v1 }) + $v2
        Assert-Inventory $expectedV2 $installRoot "$($product.Id) upgrade"
        Assert-Registry $product '2.0.0' $installRoot
        Test-InstalledEntrypoints $product $installRoot (Join-Path $smokeRoot $product.Id) '2.0.0' (Join-Path $logRoot "$($product.Id)-behavior-v2.json")
        Invoke-Checked 'msiexec.exe' @('/fvamus',$v3,'QIVISION_INJECT_FAILURE=1','/qn','/norestart','/l*v',(Join-Path $logRoot "$($product.Id)-rollback-injected-failure.log")) "$($product.Id) injected rollback failure" @(1603) | Out-Null
        Assert-Inventory $expectedV2 $installRoot "$($product.Id) failed rollback retained v2"
        Assert-Registry $product '2.0.0' $installRoot
        Test-InstalledEntrypoints $product $installRoot (Join-Path $smokeRoot $product.Id) '2.0.0' (Join-Path $logRoot "$($product.Id)-behavior-failed-rollback.json")
        Invoke-Msi @('/fvamus',$v3,'/qn','/norestart','/l*v',(Join-Path $logRoot "$($product.Id)-rollback-v3.log")) "$($product.Id) transactional rollback"
        $installed = @($installed | Where-Object { $_ -ne $v2 }) + $v3
        Assert-Inventory $expectedV3 $installRoot "$($product.Id) rollback"
        Assert-Registry $product '2.0.0' $installRoot
        Test-InstalledEntrypoints $product $installRoot (Join-Path $smokeRoot $product.Id) '1.0.0' (Join-Path $logRoot "$($product.Id)-behavior-successful-rollback.json")
        Invoke-Msi @('/x',$v3,'/qn','/norestart','/l*v',(Join-Path $logRoot "$($product.Id)-uninstall-v3.log")) "$($product.Id) uninstall"
        $installed = @($installed | Where-Object { $_ -ne $v3 })
        if ((Test-Path -LiteralPath $installRoot) -or (Test-Path -LiteralPath "HKCU:\Software\QiVision\Products\$($product.Id)")) {
            throw "$($product.Id) uninstall left managed residue."
        }
        $results += [ordered]@{
            product_id=$product.Id; scope='per-user'; elevated=$false
            v1_msi_sha256=Get-Sha256 $v1; v2_msi_sha256=Get-Sha256 $v2
            rollback_msi_sha256=Get-Sha256 $v3
            signed_owned_pe_count=(Get-OwnedPeFiles $product.Payload).Count
            install='passed'; payload_equivalence='passed'; registry_discovery='passed'
            offline_startup='passed'; repair='passed'; upgrade='passed'; rollback='single-transaction-passed'; rollback_precommit_failure='old-version-complete'; uninstall='passed'
            component_guid_stability='passed'
        }
        Write-Host "PEP7_DELIVERY_STAGE=lifecycle-passed product=$($product.Id)"
    }

    # Package-only vertical acceptance. Both MSIs are installed again at their rolled-back
    # payload, then every Product operation is performed through executables from those installed
    # packages. Repository code only prepares signed immutable input material and checks evidence.
    Write-Host 'PEP7_DELIVERY_STAGE=installed-formal-flow-start'
    $authoringMsi = [string]$finalPackages['qivision-pep-authoring']
    $lifecycleMsi = [string]$finalPackages['qivision-product-lifecycle-kit']
    Invoke-Msi @('/i',$authoringMsi,'/qn','/norestart','/l*v',(Join-Path $logRoot 'formal-authoring-install.log')) 'formal Authoring install'
    Invoke-Msi @('/i',$lifecycleMsi,'/qn','/norestart','/l*v',(Join-Path $logRoot 'formal-lifecycle-install.log')) 'formal Lifecycle Kit install'
    $installed += $authoringMsi,$lifecycleMsi
    $authoringRoot = Join-Path $env:LOCALAPPDATA 'QiVision\qivision-pep-authoring'
    $lifecycleInstallRoot = Join-Path $env:LOCALAPPDATA 'QiVision\qivision-product-lifecycle-kit'
    $flowRoot = Join-Path $smokeRoot 'installed-formal-flow'
    New-Item -ItemType Directory -Force -Path $flowRoot | Out-Null
    $flowInputs = Join-Path $flowRoot 'inputs'
    $acceptanceWorkspace = Join-Path $env:TEMP ('qvp7-ws-' + [Guid]::NewGuid().ToString('N'))
    $dotnetPath = (Get-Command dotnet).Source
    $sourceRevision = if ($env:QIVISION_PEP7_SOURCE_COMMIT -match '^[0-9a-f]{40}$') {
        $env:QIVISION_PEP7_SOURCE_COMMIT
    }
    elseif (Test-Path -LiteralPath (Join-Path $repositoryRoot '.git')) {
        (& git -C $repositoryRoot rev-parse HEAD).Trim()
    }
    else {
        throw 'The immutable source revision was not supplied to the package-only acceptance flow.'
    }
    $profileTool = Join-Path $repositoryRoot 'tools\pep7-production-candidate\QiVision.Pep7.AcceptanceProfileTool\QiVision.Pep7.AcceptanceProfileTool.csproj'
    $profileOutput = Invoke-CapturedJson $dotnetPath @(
        'run','--project',$profileTool,'-c','Release','--no-build','--',
        '--source',(Join-Path $repositoryRoot 'pep-dotnet\reference-products\QiVision.ReferenceProduct'),
        '--source-revision',$sourceRevision,'--output',$flowInputs,'--workspace-root',$acceptanceWorkspace,
        '--certificate-thumbprint',$certificate.Thumbprint,'--dotnet',$dotnetPath,
        '--sdk-version','10.0.302',
        '--adapter-assembly',(Join-Path $authoringRoot 'workbench\QiVision.Pep.ControlledBuild.dll')
    ) 'prepare signed installed-flow inputs' (Join-Path $flowRoot 'input-tool.json')
    $profilePath = [string]$profileOutput.host_profile
    $trustRootPath = [string]$profileOutput.trust_root
    $definitionPath = [string]$profileOutput.definition
    [ordered]@{
        schema='qivision.production-host-profile-signer-pin/v1'
        certificate_thumbprint=$certificate.Thumbprint.ToLowerInvariant()
        require_signed_host_profile=$true
        allow_internal_pilot=$false
    } | ConvertTo-Json -Compress | Set-Content -LiteralPath (Join-Path $flowInputs 'profile-signer-pin.json') -Encoding utf8NoBOM
    $forgeRoot = Join-Path $flowRoot 'forge'
    $cli = Join-Path $authoringRoot 'cli\qivision-pep.exe'
    $workbench = Join-Path $authoringRoot 'workbench\QiVision.Pep.Workbench.exe'
    $productctl = Join-Path $lifecycleInstallRoot 'tools\productctl\qivision-productctl.exe'
    $launcher = Join-Path $lifecycleInstallRoot 'tools\launcher\qivision-product-launcher.exe'
    $hostArguments = @('--root',$forgeRoot,'--host-profile',$profilePath,'--host-profile-signer',$certificate.Thumbprint)
    Invoke-Checked $workbench @($hostArguments + @('--host-smoke','--install-bundled-sample')) 'installed Workbench signed Host smoke' @(0) | Out-Null
    $cliPrefix = @($hostArguments + @('--json'))
    $created = Invoke-CapturedJson $cli @($cliPrefix + @('definition','create',$definitionPath,'--actor','pep7-installed-acceptance','--idempotency','installed-create-v1')) 'installed CLI create' (Join-Path $flowRoot 'cli-create.json')
    $opened = Invoke-CapturedJson $cli @($cliPrefix + @('definition','open','qivision.reference-product','0.1.0')) 'installed CLI open' (Join-Path $flowRoot 'cli-open.json')
    $sourceRevisionDigest = [string]$opened.value.summary.source_revision
    if ([string]::IsNullOrWhiteSpace($sourceRevisionDigest)) { throw 'Installed CLI did not return the Definition source revision.' }
    $derived = Invoke-CapturedJson $cli @($cliPrefix + @(
        'derive','start','qivision.reference-product','0.1.0','--expected',$sourceRevisionDigest,
        '--target','windows-x64','--actor','pep7-installed-acceptance','--idempotency','installed-derive-v1'
    )) 'installed CLI derive' (Join-Path $flowRoot 'cli-derive.json')
    $recordId = [string]$derived.value.build_record_id
    $record = Invoke-CapturedJson $cli @($cliPrefix + @('record','get',$recordId)) 'installed CLI record' (Join-Path $flowRoot 'cli-record.json')
    $candidateId = [string]$record.value.candidate.candidate_id
    if ([string]::IsNullOrWhiteSpace($candidateId)) { throw 'Installed derivation did not produce a Candidate.' }
    $releaseKey = 'reference-stable'
    $published = Invoke-CapturedJson $cli @($cliPrefix + @(
        'publish','start',$candidateId,$releaseKey,'--actor','pep7-installed-acceptance','--idempotency','installed-publish-v1'
    )) 'installed CLI publish' (Join-Path $flowRoot 'cli-publish.json')
    $exportRoot = Join-Path $flowRoot 'verified-export'
    $exported = Invoke-CapturedJson $cli @($cliPrefix + @(
        'distribution','export',$releaseKey,'--candidate',$candidateId,'--destination',$exportRoot,
        '--actor','pep7-installed-acceptance','--idempotency','installed-export-v1'
    )) 'installed CLI export' (Join-Path $flowRoot 'cli-export.json')
    $distributionId = [string]$exported.value.distribution_id
    if ([string]::IsNullOrWhiteSpace($distributionId)) { throw 'Installed export did not return a Distribution identity.' }

    $acceptanceLifecycleRoot = Join-Path $env:TEMP ('qvp7-life-' + [Guid]::NewGuid().ToString('N'))
    $lifecycleRoot = $acceptanceLifecycleRoot
    $trust = Invoke-CapturedJson $productctl @('trust-bootstrap','--root',$lifecycleRoot,'--trust-root',$trustRootPath) 'installed productctl trust bootstrap' (Join-Path $flowRoot 'trust-bootstrap.json')
    $trustStatus = Invoke-CapturedJson $productctl @('trust-status','--root',$lifecycleRoot) 'installed productctl trust status' (Join-Path $flowRoot 'trust-status.json')
    $installedProduct = Invoke-CapturedJson $productctl @('install','--source',$exportRoot,'--root',$lifecycleRoot) 'installed productctl product install' (Join-Path $flowRoot 'product-install.json')
    if ([string]$installedProduct.Version.DistributionId -ne $distributionId) { throw 'Lifecycle install identity differs from the Authoring export.' }
    $activated = Invoke-CapturedJson $productctl @('activate','--product','qivision.reference-product','--distribution',$distributionId,'--root',$lifecycleRoot) 'installed productctl activation' (Join-Path $flowRoot 'product-activate.json')

    # Preserve the exact package-only export and installed immutable version as evidence before
    # the live export is deliberately removed for the offline-launch proof.
    $exportEvidence = Join-Path $flowRoot 'verified-export-evidence'
    $installedVersionEvidence = Join-Path $flowRoot 'installed-version-evidence'
    Copy-Item -LiteralPath $exportRoot -Destination $exportEvidence -Recurse
    Copy-Item -LiteralPath ([string]$installedProduct.Version.VersionDirectory) -Destination $installedVersionEvidence -Recurse
    $formalInputsEvidence = Join-Path $flowRoot 'formal-inputs-evidence'
    Copy-Item -LiteralPath $flowInputs -Destination $formalInputsEvidence -Recurse
    Copy-Item -LiteralPath (Join-Path $authoringRoot 'production-launch-policy.json') -Destination (Join-Path $formalInputsEvidence 'installed-production-launch-policy.json')

    # No signer, Forge state, profile, Build Input, or export is available from this point onward.
    # The installed Lifecycle root is the sole authority used by the launcher.
    $acceptanceThumbprint = $certificate.Thumbprint
    Remove-AcceptanceCertificateAndKey $acceptanceThumbprint
    $certificate.Dispose()
    $certificate = $null
    Remove-Item -LiteralPath $forgeRoot -Recurse -Force
    Remove-Item -LiteralPath $flowInputs -Recurse -Force
    Remove-Item -LiteralPath $exportRoot -Recurse -Force
    if (Test-Path -LiteralPath $acceptanceWorkspace) { Remove-Item -LiteralPath $acceptanceWorkspace -Recurse -Force }
    $acceptanceWorkspace = $null
    $launchOutput = Invoke-Captured $launcher @('--root',$lifecycleRoot,'--product','qivision.reference-product','--self-test') 'installed offline Reference Product launch' (Join-Path $flowRoot 'launcher.json')
    if ($launchOutput -notmatch 'qivision\.product-ready/v1' -or $launchOutput -notmatch [regex]::Escape($distributionId)) {
        throw 'Offline launcher output did not bind readiness to the installed Distribution.'
    }
    $installedTree = Get-Inventory $lifecycleRoot
    $installedTree | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $flowRoot 'installed-lifecycle-inventory.json') -Encoding utf8NoBOM
    $installedFlowEvidence = [ordered]@{
        schema='qivision.pep7-installed-formal-flow/v1'; package_only_executables=$true
        product_id='qivision.reference-product'; distribution_id=$distributionId; candidate_id=$candidateId
        build_record_id=$recordId; release_key=$releaseKey
        build_input_digest=[string]$profileOutput.build_input_digest; build_profile_digest=[string]$profileOutput.build_profile_digest
        host_profile_signer=$acceptanceThumbprint.ToLowerInvariant(); signer_removed_before_launch=$true
        forge_profile_and_export_removed_before_launch=$true; ready_protocol='qivision.product-ready/v1'
    }
    $installedFlowEvidence | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $flowRoot 'installed-formal-flow.json') -Encoding utf8NoBOM
    Remove-Item -LiteralPath $lifecycleRoot -Recurse -Force
    $acceptanceLifecycleRoot = $null
    Write-Host 'PEP7_DELIVERY_STAGE=installed-formal-flow-passed'

    $pendingEvidence = [ordered]@{
        schema='qivision.pep7-windows-delivery-evidence/v1'
        generated_utc=[DateTimeOffset]::UtcNow.ToString('O')
        acceptance_certificate_thumbprint=$acceptanceThumbprint.ToLowerInvariant()
        certificate_class='acceptance-self-signed-nonexportable-private-key'
        authenticode_verification='exact signer thumbprint for owned PE and MSI; PE tamper digest negative control; commercial trust chain not asserted'
        windows_tool_authorization_sha256=Get-Sha256 $toolAuthorizationPath
        signtool_sha256=[string]$toolAuthorization.signtool_sha256
        wix_version=$authorizedWixVersion
        wix_sha256=[string]$toolAuthorization.wix_sha256
        ice_validation='passed; ICE38/ICE64/ICE91 suppressed only for fixed LocalAppData per-user scope with real no-residue uninstall evidence'
        build_evidence_sha256=$buildEvidenceHash
        products=$results
        installed_formal_flow=$installedFlowEvidence
        not_verified=@('commercial-certificate-chain','rfc3161-timestamp','all-users-install','automatic-update','system-service','driver')
    }
}
finally {
    foreach ($msi in $installed) { Start-Process -FilePath 'msiexec.exe' -ArgumentList @('/x',$msi,'/qn','/norestart') -Wait | Out-Null }
    if ($null -ne $acceptanceWorkspace -and (Test-Path -LiteralPath $acceptanceWorkspace)) {
        Remove-Item -LiteralPath $acceptanceWorkspace -Recurse -Force
    }
    if ($null -ne $acceptanceLifecycleRoot -and (Test-Path -LiteralPath $acceptanceLifecycleRoot)) {
        Remove-Item -LiteralPath $acceptanceLifecycleRoot -Recurse -Force
    }
    if ($null -ne $certificate) {
        Remove-AcceptanceCertificateAndKey $certificate.Thumbprint
    }
}

$certificateInventoryAfter = @(Get-ChildItem 'Cert:\CurrentUser\My' | ForEach-Object Thumbprint | Sort-Object)
$keyInventoryAfter = @(& certutil.exe -user -key 2>&1)
$certificateInventoryAfter | Set-Content -LiteralPath (Join-Path $logRoot 'certificate-store-after.txt') -Encoding utf8NoBOM
$keyInventoryAfter | Set-Content -LiteralPath (Join-Path $logRoot 'private-key-containers-after.txt') -Encoding utf8NoBOM
if (($certificateInventoryBefore -join "`n") -ne ($certificateInventoryAfter -join "`n")) {
    throw 'The acceptance certificate store did not return to its exact pre-run state.'
}
if (($keyInventoryBefore -join "`n") -ne ($keyInventoryAfter -join "`n")) {
    throw 'The CurrentUser private-key container inventory did not return to its exact pre-run state.'
}
if ($null -eq $pendingEvidence) { throw 'Windows delivery did not produce an evidence object.' }
$pendingEvidence['certificate_store_delta'] = 'zero-after-delete-key'
$pendingEvidence['private_key_container_delta'] = 'zero-after-delete-key'
$pendingEvidence | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'windows-delivery-evidence.json') -Encoding utf8NoBOM

Write-Host "PEP7_WINDOWS_DELIVERY_PASS evidence=$(Join-Path $output 'windows-delivery-evidence.json')"
