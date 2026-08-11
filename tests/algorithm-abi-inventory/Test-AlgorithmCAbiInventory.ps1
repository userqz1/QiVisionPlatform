[CmdletBinding()]
param()

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

function Assert-Equal {
    param(
        [Parameter(Mandatory = $true)]$Expected,
        [Parameter(Mandatory = $true)]$Actual,
        [Parameter(Mandatory = $true)][string]$Message
    )

    if ($Expected -ne $Actual) {
        throw "$Message Expected=[$Expected] Actual=[$Actual]"
    }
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

function Write-TestFile {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$Text
    )

    $parent = Split-Path -Parent $Path
    [System.IO.Directory]::CreateDirectory($parent) | Out-Null
    $encoding = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($Path, $Text, $encoding)
}

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$toolPath = Join-Path $repositoryRoot 'tools\algorithm-abi-inventory\Invoke-QiVisionCAbiInventory.ps1'
$tempBase = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath()).TrimEnd('\', '/')
$testRoot = Join-Path $tempBase ('qivision-abi-inventory-' + [Guid]::NewGuid().ToString('N'))
$testRootFull = [System.IO.Path]::GetFullPath($testRoot)

if (-not $testRootFull.StartsWith($tempBase + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to use a test directory outside the system temp root: $testRootFull"
}

try {
    $sourceRoot = Join-Path $testRootFull 'source'
    $capiRoot = Join-Path $sourceRoot 'include\QiVision\CAPI'
    $mapPath = Join-Path $sourceRoot 'cmake\qivision_c_exports.map'
    $outputOne = Join-Path $testRootFull 'output-one'
    $outputTwo = Join-Path $testRootFull 'output-two'

    Write-TestFile -Path (Join-Path $capiRoot 'Export.h') -Text @'
#pragma once
#define QV_CAPI
#define QIVISION_CALL
'@

    Write-TestFile -Path (Join-Path $capiRoot 'QiVisionC.h') -Text @'
#pragma once
// QIVISION-STABLE-SUBSET: Base + Image
#include <QiVision/CAPI/Base.h>
'@

    Write-TestFile -Path (Join-Path $capiRoot 'Base.h') -Text @'
#pragma once
typedef enum QV_Mode { QV_MODE_A = 0 } QV_Mode;
typedef struct QV_Value { int value; } QV_Value;
typedef struct QV_Handle_ QV_Handle;

QV_CAPI QV_Status QIVISION_CALL QV_Good(void);
QV_CAPI
QV_Status
QIVISION_CALL
QV_Multiline(
    int value
);
QV_CAPI QV_Status QV_NoCall(void);
QV_CAPI QV_Status QIVISION_CALL Other_Bad(void);
QV_CAPI QV_Status QIVISION_CALL QV_Duplicate(void);
'@

    Write-TestFile -Path (Join-Path $capiRoot 'Extra.h') -Text @'
#pragma once
QV_CAPI QV_Status QIVISION_CALL QV_Duplicate(void);
'@

    Write-TestFile -Path $mapPath -Text @'
# Expected 2 QV_* symbols.
QIVISION_C {
  global:
    QV_*;
  local:
    *;
};
'@

    $firstResult = & $toolPath -SourceRoot $sourceRoot -OutputDirectory $outputOne
    $secondResult = & $toolPath -SourceRoot $sourceRoot -OutputDirectory $outputTwo
    $firstManifestText = [System.IO.File]::ReadAllText((Join-Path $outputOne 'abi-inventory.json'), [System.Text.Encoding]::UTF8)
    $firstManifest = $firstManifestText | ConvertFrom-Json
    $secondManifest = Get-Content -LiteralPath (Join-Path $outputTwo 'abi-inventory.json') -Raw -Encoding utf8 | ConvertFrom-Json

    Assert-Equal -Expected 4 -Actual $firstManifest.summary.header_count -Message 'Header count mismatch.'
    Assert-Equal -Expected 6 -Actual $firstManifest.summary.declaration_count -Message 'Declaration count mismatch.'
    Assert-Equal -Expected 5 -Actual $firstManifest.summary.unique_symbol_count -Message 'Unique symbol count mismatch.'
    Assert-Equal -Expected 1 -Actual $firstManifest.summary.opaque_handle_count -Message 'Opaque handle count mismatch.'
    Assert-Equal -Expected 3 -Actual $firstManifest.summary.diagnostic_error_count -Message 'Error diagnostic count mismatch.'
    Assert-Equal -Expected 2 -Actual $firstManifest.summary.diagnostic_warning_count -Message 'Warning diagnostic count mismatch.'
    Assert-Equal -Expected $firstManifest.inventory_fingerprint -Actual $secondManifest.inventory_fingerprint -Message 'Fingerprint changed for identical input.'
    Assert-Equal -Expected $firstResult.Fingerprint -Actual $secondResult.Fingerprint -Message 'Command result fingerprint mismatch.'

    $diagnosticIds = @($firstManifest.diagnostics | ForEach-Object { $_.id })
    Assert-True -Condition ($diagnosticIds -contains 'ABI-DUPLICATE-SYMBOL') -Message 'Duplicate symbol diagnostic missing.'
    Assert-True -Condition ($diagnosticIds -contains 'ABI-MISSING-CALLING-CONVENTION') -Message 'Missing calling convention diagnostic missing.'
    Assert-True -Condition ($diagnosticIds -contains 'ABI-NON-QV-EXPORT') -Message 'Non-QV export diagnostic missing.'
    Assert-True -Condition ($diagnosticIds -contains 'ABI-UMBRELLA-OMISSION') -Message 'Umbrella omission diagnostic missing.'
    Assert-True -Condition ($diagnosticIds -contains 'ABI-EXPORT-MAP-COMMENT-COUNT-MISMATCH') -Message 'Export map count diagnostic missing.'
    Assert-True -Condition (-not $firstManifestText.Contains($testRootFull)) -Message 'Manifest leaks the local absolute source path.'

    $parsedSymbols = @($firstManifest.declarations | ForEach-Object { $_.symbol })
    Assert-True -Condition ($parsedSymbols -contains 'QV_Multiline') -Message 'Multiline declaration was not parsed.'

    Write-Output 'PASS Test-AlgorithmCAbiInventory'
    Write-Output "Fingerprint=$($firstManifest.inventory_fingerprint)"
    Write-Output "Declarations=$($firstManifest.summary.declaration_count) Errors=$($firstManifest.summary.diagnostic_error_count) Warnings=$($firstManifest.summary.diagnostic_warning_count)"
}
finally {
    if (Test-Path -LiteralPath $testRootFull) {
        $resolvedTestRoot = [System.IO.Path]::GetFullPath($testRootFull)
        if (-not $resolvedTestRoot.StartsWith($tempBase + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to remove a directory outside the system temp root: $resolvedTestRoot"
        }
        Remove-Item -LiteralPath $resolvedTestRoot -Recurse -Force
    }
}
