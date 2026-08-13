[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SourceRoot,

    [string]$ManifestPath,

    [string]$RepeatManifestPath
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($ManifestPath)) {
    $ManifestPath = Join-Path $PSScriptRoot '..\..\docs\gates\algorithm-adapter\abi-inventory.json'
}
if ([string]::IsNullOrWhiteSpace($RepeatManifestPath)) {
    $RepeatManifestPath = Join-Path $PSScriptRoot '..\..\artifacts\algorithm-abi-repeat\abi-inventory.json'
}

function Assert-True {
    param(
        [Parameter(Mandatory = $true)][bool]$Condition,
        [Parameter(Mandatory = $true)][string]$Message
    )

    if (-not $Condition) {
        throw $Message
    }
}

$sourceFull = [System.IO.Path]::GetFullPath($SourceRoot).TrimEnd('\', '/')
$manifestFull = [System.IO.Path]::GetFullPath($ManifestPath)
$repeatFull = [System.IO.Path]::GetFullPath($RepeatManifestPath)
$manifestText = [System.IO.File]::ReadAllText($manifestFull, [System.Text.Encoding]::UTF8)
$manifest = $manifestText | ConvertFrom-Json
$repeatManifest = Get-Content -LiteralPath $repeatFull -Raw -Encoding utf8 | ConvertFrom-Json

Assert-True -Condition ($manifest.schema_version -eq 'qivision.c-abi-inventory/1') -Message 'Unexpected manifest schema version.'
Assert-True -Condition ($manifest.inventory_fingerprint -match '^[0-9a-f]{64}$') -Message 'Inventory fingerprint is not lowercase SHA-256.'
Assert-True -Condition ($manifest.inventory_fingerprint -eq $repeatManifest.inventory_fingerprint) -Message 'Repeat manifest fingerprint differs.'
Assert-True -Condition ($manifest.summary.diagnostic_error_count -eq 0) -Message 'Real inventory contains error diagnostics.'
Assert-True -Condition ($manifest.source_git.scanned_paths_clean -eq $true) -Message 'Scanned source paths are not clean at the recorded revision.'
Assert-True -Condition (-not $manifestText.Contains($sourceFull)) -Message 'Manifest contains the local absolute source root.'
Assert-True -Condition (-not $manifestText.Contains('C:\Users\')) -Message 'Manifest contains a Windows user path.'

$hashMismatches = New-Object System.Collections.Generic.List[string]
foreach ($sourceFile in $manifest.source_files) {
    $relativePath = ([string]$sourceFile.path).Replace('/', [System.IO.Path]::DirectorySeparatorChar)
    Assert-True -Condition (-not [System.IO.Path]::IsPathRooted($relativePath)) -Message "Source file entry is absolute: $($sourceFile.path)"
    $actualPath = [System.IO.Path]::GetFullPath((Join-Path $sourceFull $relativePath))
    Assert-True -Condition ($actualPath.StartsWith($sourceFull + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) -Message "Source file escapes root: $($sourceFile.path)"
    Assert-True -Condition (Test-Path -LiteralPath $actualPath -PathType Leaf) -Message "Source file missing: $($sourceFile.path)"
    $actualHash = (Get-FileHash -LiteralPath $actualPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -ne $sourceFile.sha256) {
        $hashMismatches.Add([string]$sourceFile.path)
    }
}

Assert-True -Condition ($hashMismatches.Count -eq 0) -Message ("Source hash mismatches: " + ($hashMismatches -join ', '))

Write-Output 'PASS Test-AlgorithmCAbiEvidence'
Write-Output "Fingerprint=$($manifest.inventory_fingerprint)"
Write-Output "SourceFiles=$($manifest.source_files.Count) Declarations=$($manifest.summary.declaration_count) Warnings=$($manifest.summary.diagnostic_warning_count)"
