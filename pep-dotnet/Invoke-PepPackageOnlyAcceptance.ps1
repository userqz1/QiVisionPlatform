[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$AuthoringArchive,

    [Parameter(Mandatory = $true)]
    [string]$LifecycleArchive,

    [Parameter(Mandatory = $true)]
    [string]$ExportEvidenceRoot,

    [Parameter(Mandatory = $true)]
    [string]$OutputRoot
)

$ErrorActionPreference = 'Stop'
$AuthoringArchive = [System.IO.Path]::GetFullPath($AuthoringArchive)
$LifecycleArchive = [System.IO.Path]::GetFullPath($LifecycleArchive)
$ExportEvidenceRoot = [System.IO.Path]::GetFullPath($ExportEvidenceRoot)
$OutputRoot = [System.IO.Path]::GetFullPath($OutputRoot)

foreach ($archive in @($AuthoringArchive, $LifecycleArchive)) {
    if (-not (Test-Path -LiteralPath $archive -PathType Leaf)) {
        throw "Package archive is missing: $archive"
    }
}
foreach ($version in @('export-v1', 'export-v2')) {
    if (-not (Test-Path -LiteralPath (Join-Path $ExportEvidenceRoot $version) -PathType Container)) {
        throw "Verified export evidence is missing: $version"
    }
}

$outputDriveRoot = [System.IO.Path]::GetPathRoot($OutputRoot)
if ([string]::Equals(
        [System.IO.Path]::TrimEndingDirectorySeparator($OutputRoot),
        [System.IO.Path]::TrimEndingDirectorySeparator($outputDriveRoot),
        [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutputRoot must not be a drive root.'
}
foreach ($inputPath in @($AuthoringArchive, $LifecycleArchive, $ExportEvidenceRoot)) {
    $inputFull = [System.IO.Path]::GetFullPath($inputPath)
    $outputPrefix = [System.IO.Path]::TrimEndingDirectorySeparator($OutputRoot) + [System.IO.Path]::DirectorySeparatorChar
    if ($inputFull.StartsWith($outputPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "OutputRoot must not contain an input that would be deleted: $inputFull"
    }
}

if (Test-Path -LiteralPath $OutputRoot) {
    Remove-Item -LiteralPath $OutputRoot -Recurse -Force
}
New-Item -ItemType Directory -Path $OutputRoot | Out-Null
$logsRoot = Join-Path $OutputRoot 'logs'
$authoringRoot = Join-Path $OutputRoot 'authoring'
$lifecycleRoot = Join-Path $OutputRoot 'lifecycle-kit'
$managedRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('qv-pilot-' + [Guid]::NewGuid().ToString('N'))
$sourceExports = Join-Path $OutputRoot 'source-exports'
New-Item -ItemType Directory -Path $logsRoot | Out-Null

Expand-Archive -LiteralPath $AuthoringArchive -DestinationPath $authoringRoot
Expand-Archive -LiteralPath $LifecycleArchive -DestinationPath $lifecycleRoot
Copy-Item -LiteralPath $ExportEvidenceRoot -Destination $sourceExports -Recurse

function Invoke-PackageProcess {
    param(
        [Parameter(Mandatory = $true)] [string]$Label,
        [Parameter(Mandatory = $true)] [string]$Executable,
        [Parameter(Mandatory = $true)] [string[]]$Arguments
    )
    if (-not (Test-Path -LiteralPath $Executable -PathType Leaf)) {
        throw "$Label executable is missing: $Executable"
    }
    $output = (& $Executable @Arguments 2>&1 | Out-String)
    $exitCode = $LASTEXITCODE
    $safeLabel = $Label -replace '[^A-Za-z0-9_.-]', '-'
    Set-Content -LiteralPath (Join-Path $logsRoot ($safeLabel + '.log')) -Value $output -Encoding utf8
    Write-Host "`n=== $Label ==="
    Write-Host $output
    if ($exitCode -ne 0) {
        throw "$Label failed with exit code $exitCode."
    }
    return $output
}

$pepCli = Join-Path $authoringRoot 'cli\qivision-pep.exe'
$workbench = Join-Path $authoringRoot 'workbench\QiVision.Pep.Workbench.exe'
$productCtl = Join-Path $lifecycleRoot 'tools\qivision-productctl.exe'
$launcher = Join-Path $lifecycleRoot 'tools\qivision-product-launcher.exe'
$null = Invoke-PackageProcess 'authoring-cli-help' $pepCli @('--help')

$renderRoot = Join-Path $OutputRoot 'workbench-render'
$workbenchDataRoot = Join-Path $OutputRoot 'workbench-data'
$workbenchStdout = Join-Path $logsRoot 'authoring-workbench.stdout.log'
$workbenchStderr = Join-Path $logsRoot 'authoring-workbench.stderr.log'
$process = Start-Process -FilePath $workbench `
    -ArgumentList @('--render-gates', $renderRoot, '--theme', 'light', '--root', $workbenchDataRoot) `
    -NoNewWindow -Wait -PassThru -RedirectStandardOutput $workbenchStdout -RedirectStandardError $workbenchStderr
if ($process.ExitCode -ne 0) {
    throw "Extracted Workbench failed with exit code $($process.ExitCode)."
}
$renderCount = @(Get-ChildItem -LiteralPath $renderRoot -Filter 'light-*.png' -File).Count
if ($renderCount -ne 10) {
    throw "Extracted Workbench rendered $renderCount pages; expected 10."
}

$v1Root = Join-Path $sourceExports 'export-v1'
$v2Root = Join-Path $sourceExports 'export-v2'
$v1Manifest = Get-Content -LiteralPath (Join-Path $v1Root 'distribution-manifest.json') -Raw -Encoding utf8 | ConvertFrom-Json
$v2Manifest = Get-Content -LiteralPath (Join-Path $v2Root 'distribution-manifest.json') -Raw -Encoding utf8 | ConvertFrom-Json
if ($v1Manifest.product_id -ne $v2Manifest.product_id -or $v1Manifest.distribution_id -eq $v2Manifest.distribution_id) {
    throw 'The retained PEP-6 exports do not represent two distinct versions of one product.'
}
$productId = [string]$v1Manifest.product_id
$v1Distribution = [string]$v1Manifest.distribution_id
$v2Distribution = [string]$v2Manifest.distribution_id

$null = Invoke-PackageProcess 'lifecycle-install-v1' $productCtl @(
    'install', '--source', $v1Root, '--root', $managedRoot)
$null = Invoke-PackageProcess 'lifecycle-activate-v1' $productCtl @(
    'activate', '--product', $productId, '--distribution', $v1Distribution, '--root', $managedRoot)
$null = Invoke-PackageProcess 'lifecycle-launch-v1' $launcher @(
    '--self-test', '--product', $productId, '--root', $managedRoot)
$null = Invoke-PackageProcess 'lifecycle-install-v2' $productCtl @(
    'install', '--source', $v2Root, '--root', $managedRoot)

# The target lifecycle must now succeed with its source exports unavailable. The tools continue
# to execute from the independently extracted Lifecycle Kit, outside the managed product root.
$offlineExports = $sourceExports + '.offline'
Move-Item -LiteralPath $sourceExports -Destination $offlineExports
$null = Invoke-PackageProcess 'lifecycle-activate-v2-offline' $productCtl @(
    'activate', '--product', $productId, '--distribution', $v2Distribution, '--root', $managedRoot)
$null = Invoke-PackageProcess 'lifecycle-launch-v2-offline' $launcher @(
    '--self-test', '--product', $productId, '--root', $managedRoot)
$null = Invoke-PackageProcess 'lifecycle-rollback-v1-offline' $productCtl @(
    'rollback', '--product', $productId, '--distribution', $v1Distribution, '--root', $managedRoot)
$rollbackLaunch = Invoke-PackageProcess 'lifecycle-launch-rollback-v1-offline' $launcher @(
    '--self-test', '--product', $productId, '--root', $managedRoot)
$statusOutput = Invoke-PackageProcess 'lifecycle-status-offline' $productCtl @(
    'status', '--product', $productId, '--root', $managedRoot)
$status = $statusOutput | ConvertFrom-Json
if ($null -eq $status.Active -or $status.Active.DistributionId -ne $v1Distribution -or $status.Active.Generation -ne 3) {
    throw 'Package-only rollback did not converge to v1 at activation generation 3.'
}
if (-not $rollbackLaunch.Contains('started_and_verified', [StringComparison]::Ordinal)) {
    throw 'The offline launcher did not verify the rolled-back product.'
}
if (Get-ChildItem -LiteralPath $managedRoot -Filter 'QiVision.Pep*.dll' -File -Recurse) {
    throw 'A PEP assembly leaked into the package-only managed product root.'
}

$result = [ordered]@{
    schema = 'qivision.pep-package-only-acceptance/v1'
    authoring_cli = 'PASS'
    authoring_workbench_render_pages = $renderCount
    lifecycle = 'PASS'
    product_id = $productId
    v1_distribution_id = $v1Distribution
    v2_distribution_id = $v2Distribution
    rollback_generation = [long]$status.Active.Generation
    exports_unavailable_during_v2_activate_and_rollback = $true
    pep_assemblies_in_managed_root = 0
}
$resultPath = Join-Path $OutputRoot 'package-only-result.json'
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $resultPath -Encoding utf8
if (Test-Path -LiteralPath $managedRoot) {
    $tempPrefix = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath())
    if (-not $managedRoot.StartsWith($tempPrefix, [StringComparison]::OrdinalIgnoreCase) -or
        -not ([System.IO.Path]::GetFileName($managedRoot)).StartsWith('qv-pilot-', [StringComparison]::Ordinal)) {
        throw "Refusing to clean an unexpected package-only managed root: $managedRoot"
    }
    Remove-Item -LiteralPath $managedRoot -Recurse -Force
}
Write-Host "`nPackage-only acceptance PASS"
Write-Host "Result: $resultPath"
