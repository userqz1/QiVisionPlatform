[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SourceRoot,

    [Parameter(Mandatory = $true)]
    [string]$OutputDirectory
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

function ConvertTo-ForwardSlashPath {
    param(
        [Parameter(Mandatory = $true)][string]$BasePath,
        [Parameter(Mandatory = $true)][string]$Path
    )

    $baseFull = [System.IO.Path]::GetFullPath($BasePath).TrimEnd('\', '/')
    $pathFull = [System.IO.Path]::GetFullPath($Path)
    if (-not $pathFull.StartsWith($baseFull, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Path is outside source root: $Path"
    }

    return $pathFull.Substring($baseFull.Length).TrimStart('\', '/').Replace('\', '/')
}

function Get-FileSha256Lower {
    param([Parameter(Mandatory = $true)][string]$Path)

    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-TextSha256Lower {
    param([Parameter(Mandatory = $true)][string]$Text)

    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($Text)
        $hash = $sha.ComputeHash($bytes)
        return ([System.BitConverter]::ToString($hash)).Replace('-', '').ToLowerInvariant()
    }
    finally {
        $sha.Dispose()
    }
}

function Remove-CComments {
    param([Parameter(Mandatory = $true)][string]$Text)

    $withoutBlocks = [System.Text.RegularExpressions.Regex]::Replace(
        $Text,
        '/\*.*?\*/',
        ' ',
        [System.Text.RegularExpressions.RegexOptions]::Singleline
    )
    return [System.Text.RegularExpressions.Regex]::Replace(
        $withoutBlocks,
        '//.*$',
        '',
        [System.Text.RegularExpressions.RegexOptions]::Multiline
    )
}

function Normalize-CDeclaration {
    param([Parameter(Mandatory = $true)][string]$Text)

    return ([System.Text.RegularExpressions.Regex]::Replace($Text, '\s+', ' ')).Trim()
}

function Get-GitObservation {
    param([Parameter(Mandatory = $true)][string]$RepositoryRoot)

    $gitCommand = Get-Command git -ErrorAction SilentlyContinue
    if ($null -eq $gitCommand) {
        return [pscustomobject][ordered]@{
            available = $false
            revision = $null
            dirty = $null
            dirty_entry_count = $null
            scanned_paths_clean = $null
            scanned_untracked_count = $null
        }
    }

    $previousErrorActionPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $revisionOutput = @(& git -C $RepositoryRoot rev-parse HEAD 2>$null)
        $revisionExitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousErrorActionPreference
    }
    if ($revisionExitCode -ne 0 -or $revisionOutput.Count -eq 0) {
        return [pscustomobject][ordered]@{
            available = $false
            revision = $null
            dirty = $null
            dirty_entry_count = $null
            scanned_paths_clean = $null
            scanned_untracked_count = $null
        }
    }

    $ErrorActionPreference = 'Continue'
    try {
        $statusOutput = @(& git -C $RepositoryRoot status --porcelain 2>$null)
        $statusExitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousErrorActionPreference
    }
    if ($statusExitCode -ne 0) {
        throw 'git status failed while observing the source repository.'
    }

    $ErrorActionPreference = 'Continue'
    try {
        & git -C $RepositoryRoot diff --quiet HEAD -- include/QiVision/CAPI cmake/qivision_c_exports.map 2>$null
        $scannedDiffExitCode = $LASTEXITCODE
        $scannedUntracked = @(& git -C $RepositoryRoot ls-files --others --exclude-standard -- include/QiVision/CAPI cmake/qivision_c_exports.map 2>$null)
        $scannedUntrackedExitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousErrorActionPreference
    }
    if ($scannedDiffExitCode -gt 1 -or $scannedUntrackedExitCode -ne 0) {
        throw 'git scoped-cleanliness check failed while observing the source repository.'
    }

    return [pscustomobject][ordered]@{
        available = $true
        revision = ([string]$revisionOutput[0]).Trim()
        dirty = ($statusOutput.Count -gt 0)
        dirty_entry_count = $statusOutput.Count
        scanned_paths_clean = ($scannedDiffExitCode -eq 0 -and $scannedUntracked.Count -eq 0)
        scanned_untracked_count = $scannedUntracked.Count
    }
}

function Get-CAbiHeaderObservation {
    param(
        [Parameter(Mandatory = $true)][string]$SourceRootPath,
        [Parameter(Mandatory = $true)][System.IO.FileInfo]$Header
    )

    $raw = [System.IO.File]::ReadAllText($Header.FullName, [System.Text.Encoding]::UTF8)
    $clean = Remove-CComments -Text $raw
    $relativePath = ConvertTo-ForwardSlashPath -BasePath $SourceRootPath -Path $Header.FullName
    $declarations = @()
    $diagnostics = @()

    $matches = [System.Text.RegularExpressions.Regex]::Matches(
        $clean,
        '\bQV_CAPI\b.*?;',
        [System.Text.RegularExpressions.RegexOptions]::Singleline
    )

    foreach ($match in $matches) {
        $declaration = Normalize-CDeclaration -Text $match.Value
        $symbolMatch = [System.Text.RegularExpressions.Regex]::Match(
            $declaration,
            '\b(?<symbol>[A-Za-z_][A-Za-z0-9_]*)\s*\('
        )
        if (-not $symbolMatch.Success) {
            continue
        }

        $symbol = $symbolMatch.Groups['symbol'].Value
        $hasCallingConvention = [System.Text.RegularExpressions.Regex]::IsMatch(
            $declaration,
            '\bQIVISION_CALL\b'
        )
        $returnTypeMatch = [System.Text.RegularExpressions.Regex]::Match(
            $declaration,
            '^QV_CAPI\s+(?<return>.*?)\s+(?:QIVISION_CALL\s+)?' + [System.Text.RegularExpressions.Regex]::Escape($symbol) + '\s*\('
        )
        $returnType = $null
        if ($returnTypeMatch.Success) {
            $returnType = $returnTypeMatch.Groups['return'].Value.Trim()
        }

        $declarations += [pscustomobject][ordered]@{
            symbol = $symbol
            header = $relativePath
            return_type = $returnType
            has_qivision_call = $hasCallingConvention
            declaration = $declaration
        }

        if (-not $symbol.StartsWith('QV_', [System.StringComparison]::Ordinal)) {
            $diagnostics += [pscustomobject][ordered]@{
                id = 'ABI-NON-QV-EXPORT'
                severity = 'error'
                symbol = $symbol
                header = $relativePath
                message = 'QV_CAPI declaration does not use the QV_ symbol prefix.'
            }
        }
        if (-not $hasCallingConvention) {
            $diagnostics += [pscustomobject][ordered]@{
                id = 'ABI-MISSING-CALLING-CONVENTION'
                severity = 'error'
                symbol = $symbol
                header = $relativePath
                message = 'QV_CAPI declaration does not include QIVISION_CALL.'
            }
        }
    }

    $opaqueHandles = @()
    $opaqueMatches = [System.Text.RegularExpressions.Regex]::Matches(
        $clean,
        'typedef\s+struct\s+(?<tag>QV_[A-Za-z0-9_]+_)\s+(?<name>QV_[A-Za-z0-9_]+)\s*;'
    )
    foreach ($opaqueMatch in $opaqueMatches) {
        $opaqueHandles += [pscustomobject][ordered]@{
            name = $opaqueMatch.Groups['name'].Value
            tag = $opaqueMatch.Groups['tag'].Value
            header = $relativePath
        }
    }

    $enumNames = @()
    $enumMatches = [System.Text.RegularExpressions.Regex]::Matches(
        $clean,
        'typedef\s+enum\s+(?<name>QV_[A-Za-z0-9_]+)\s*\{'
    )
    foreach ($enumMatch in $enumMatches) {
        $enumNames += $enumMatch.Groups['name'].Value
    }

    $structNames = @()
    $structMatches = [System.Text.RegularExpressions.Regex]::Matches(
        $clean,
        'typedef\s+struct\s+(?<name>QV_[A-Za-z0-9_]+)\s*\{'
    )
    foreach ($structMatch in $structMatches) {
        $structNames += $structMatch.Groups['name'].Value
    }

    return [pscustomobject][ordered]@{
        file = [pscustomobject][ordered]@{
            path = $relativePath
            bytes = $Header.Length
            sha256 = Get-FileSha256Lower -Path $Header.FullName
        }
        declarations = @($declarations)
        opaque_handles = @($opaqueHandles)
        enum_names = @($enumNames | Sort-Object -Unique)
        struct_names = @($structNames | Sort-Object -Unique)
        diagnostics = @($diagnostics)
    }
}

function Write-Utf8NoBom {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$Text
    )

    $encoding = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($Path, $Text, $encoding)
}

$sourceFull = [System.IO.Path]::GetFullPath($SourceRoot)
$capiDirectory = Join-Path $sourceFull 'include\QiVision\CAPI'
$umbrellaPath = Join-Path $capiDirectory 'QiVisionC.h'
$exportMapPath = Join-Path $sourceFull 'cmake\qivision_c_exports.map'

if (-not (Test-Path -LiteralPath $capiDirectory -PathType Container)) {
    throw "CAPI header directory not found: $capiDirectory"
}
if (-not (Test-Path -LiteralPath $umbrellaPath -PathType Leaf)) {
    throw "Umbrella header not found: $umbrellaPath"
}
if (-not (Test-Path -LiteralPath $exportMapPath -PathType Leaf)) {
    throw "ELF export map not found: $exportMapPath"
}

$headers = @(Get-ChildItem -LiteralPath $capiDirectory -Filter '*.h' -File | Sort-Object Name)
if ($headers.Count -eq 0) {
    throw 'No CAPI headers were found.'
}

$headerObservations = @()
$allDeclarations = @()
$allOpaqueHandles = @()
$allDiagnostics = @()
$enumCount = 0
$structCount = 0

foreach ($header in $headers) {
    $observation = Get-CAbiHeaderObservation -SourceRootPath $sourceFull -Header $header
    $headerObservations += $observation.file
    $allDeclarations += @($observation.declarations)
    $allOpaqueHandles += @($observation.opaque_handles)
    $allDiagnostics += @($observation.diagnostics)
    $enumCount += @($observation.enum_names).Count
    $structCount += @($observation.struct_names).Count
}

$duplicateGroups = @($allDeclarations | Group-Object symbol | Where-Object { $_.Count -gt 1 })
foreach ($group in $duplicateGroups) {
    $allDiagnostics += [pscustomobject][ordered]@{
        id = 'ABI-DUPLICATE-SYMBOL'
        severity = 'error'
        symbol = $group.Name
        header = $null
        message = "Symbol is declared $($group.Count) times."
    }
}

$umbrellaText = [System.IO.File]::ReadAllText($umbrellaPath, [System.Text.Encoding]::UTF8)
$umbrellaIncludes = @()
$includeMatches = [System.Text.RegularExpressions.Regex]::Matches(
    $umbrellaText,
    '#include\s+<QiVision/CAPI/(?<name>[^>]+\.h)>'
)
foreach ($includeMatch in $includeMatches) {
    $umbrellaIncludes += $includeMatch.Groups['name'].Value
}
$umbrellaIncludes = @($umbrellaIncludes | Sort-Object -Unique)

$headerNames = @($headers | ForEach-Object { $_.Name })
$umbrellaExclusions = @('Export.h', 'QiVisionC.h')
$umbrellaMissing = @(
    $headerNames |
        Where-Object { $umbrellaExclusions -notcontains $_ -and $umbrellaIncludes -notcontains $_ } |
        Sort-Object
)
foreach ($missingHeader in $umbrellaMissing) {
    $allDiagnostics += [pscustomobject][ordered]@{
        id = 'ABI-UMBRELLA-OMISSION'
        severity = 'warning'
        symbol = $null
        header = "include/QiVision/CAPI/$missingHeader"
        message = 'Public CAPI header is not included by QiVisionC.h; intent requires confirmation.'
    }
}

$exportMapText = [System.IO.File]::ReadAllText($exportMapPath, [System.Text.Encoding]::UTF8)
$commentCount = $null
$commentCountMatch = [System.Text.RegularExpressions.Regex]::Match(
    $exportMapText,
    '(?<count>\d+)\s+QV_\*'
)
if ($commentCountMatch.Success) {
    $commentCount = [int]$commentCountMatch.Groups['count'].Value
    if ($commentCount -ne $allDeclarations.Count) {
        $allDiagnostics += [pscustomobject][ordered]@{
            id = 'ABI-EXPORT-MAP-COMMENT-COUNT-MISMATCH'
            severity = 'warning'
            symbol = $null
            header = 'cmake/qivision_c_exports.map'
            message = "Export-map comment states $commentCount QV_* symbols; headers declare $($allDeclarations.Count)."
        }
    }
}

$exportPattern = $null
$exportPatternMatch = [System.Text.RegularExpressions.Regex]::Match($exportMapText, '(?m)^\s*(QV_\*)\s*;')
if ($exportPatternMatch.Success) {
    $exportPattern = $exportPatternMatch.Groups[1].Value
}

$stableSubset = @()
$stableMatch = [System.Text.RegularExpressions.Regex]::Match(
    $umbrellaText,
    '(?m)^//\s*QIVISION-STABLE-SUBSET:\s*(?<value>.+?)\s*$'
)
if ($stableMatch.Success) {
    $stableSubset = @(
        $stableMatch.Groups['value'].Value.Split('+') |
            ForEach-Object { $_.Trim() } |
            Where-Object { $_ -ne '' }
    )
}

$gitObservation = Get-GitObservation -RepositoryRoot $sourceFull
$sourceFiles = @($headerObservations)
$sourceFiles += [pscustomobject][ordered]@{
    path = ConvertTo-ForwardSlashPath -BasePath $sourceFull -Path $exportMapPath
    bytes = (Get-Item -LiteralPath $exportMapPath).Length
    sha256 = Get-FileSha256Lower -Path $exportMapPath
}
$sourceFiles = @($sourceFiles | Sort-Object path)
$allDeclarations = @($allDeclarations | Sort-Object symbol, header)
$allOpaqueHandles = @($allOpaqueHandles | Sort-Object name, header)
$allDiagnostics = @($allDiagnostics | Sort-Object id, symbol, header)

$fingerprintPayload = [ordered]@{
    schema_version = 'qivision.c-abi-inventory/1'
    source_revision = $gitObservation.revision
    source_files = $sourceFiles
    declarations = $allDeclarations
    opaque_handles = $allOpaqueHandles
    umbrella = [ordered]@{
        includes = $umbrellaIncludes
        missing_public_headers = $umbrellaMissing
    }
    elf_export = [ordered]@{
        pattern = $exportPattern
        comment_symbol_count = $commentCount
    }
}
$fingerprintJson = $fingerprintPayload | ConvertTo-Json -Depth 20 -Compress
$inventoryFingerprint = Get-TextSha256Lower -Text $fingerprintJson

$manifest = [ordered]@{
    schema_version = 'qivision.c-abi-inventory/1'
    generated_utc = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
    observation_scope = 'existing QiVision public C ABI; not a QiVision Platform contract'
    source_repository = 'QiVision'
    source_git = $gitObservation
    inventory_fingerprint = $inventoryFingerprint
    summary = [ordered]@{
        header_count = $headers.Count
        declaration_count = $allDeclarations.Count
        unique_symbol_count = @($allDeclarations | Select-Object -ExpandProperty symbol -Unique).Count
        opaque_handle_count = @($allOpaqueHandles | Select-Object -ExpandProperty name -Unique).Count
        enum_count = $enumCount
        struct_count = $structCount
        diagnostic_error_count = @($allDiagnostics | Where-Object { $_.severity -eq 'error' }).Count
        diagnostic_warning_count = @($allDiagnostics | Where-Object { $_.severity -eq 'warning' }).Count
    }
    source_files = $sourceFiles
    declarations = $allDeclarations
    opaque_handles = $allOpaqueHandles
    umbrella = $fingerprintPayload.umbrella
    elf_export = $fingerprintPayload.elf_export
    declared_stable_subset = $stableSubset
    diagnostics = $allDiagnostics
    not_verified = @(
        'ABI binary export surface on Windows and Linux'
        'Thread safety and reentrancy'
        'Handle and returned-buffer ownership/lifetime'
        'Allocator compatibility across module boundaries'
        'Error state scope and concurrency behavior'
        'Platform Data Contract conversion semantics'
        'Cross-platform structure layout and compiler ABI equivalence'
    )
}

[System.IO.Directory]::CreateDirectory([System.IO.Path]::GetFullPath($OutputDirectory)) | Out-Null
$manifestPath = Join-Path $OutputDirectory 'abi-inventory.json'
$reportPath = Join-Path $OutputDirectory 'analysis.md'
$manifestJson = $manifest | ConvertTo-Json -Depth 20
Write-Utf8NoBom -Path $manifestPath -Text ($manifestJson + [Environment]::NewLine)

$reportLines = New-Object System.Collections.Generic.List[string]
$reportLines.Add('# Existing QiVision C ABI Inventory')
$reportLines.Add('')
$reportLines.Add('| Field | Observed value |')
$reportLines.Add('|---|---|')
$reportLines.Add("| Source revision | ``$($gitObservation.revision)`` |")
$reportLines.Add("| Source dirty | ``$($gitObservation.dirty)`` ($($gitObservation.dirty_entry_count) entries; paths intentionally omitted) |")
$reportLines.Add("| Scanned paths clean at revision | ``$($gitObservation.scanned_paths_clean)`` |")
$reportLines.Add("| Inventory fingerprint | ``$inventoryFingerprint`` |")
$reportLines.Add("| Public CAPI headers | $($headers.Count) |")
$reportLines.Add("| `QV_CAPI` declarations | $($allDeclarations.Count) |")
$reportLines.Add("| Unique function symbols | $(@($allDeclarations | Select-Object -ExpandProperty symbol -Unique).Count) |")
$reportLines.Add("| Opaque handles | $(@($allOpaqueHandles | Select-Object -ExpandProperty name -Unique).Count) |")
$reportLines.Add("| Named enums / value structs | $enumCount / $structCount |")
$reportLines.Add('')
$reportLines.Add('## Scope boundary')
$reportLines.Add('')
$reportLines.Add('This report observes the existing algorithm library public C ABI. It is not a QiVision Platform contract, Plugin ABI, Platform Protocol, SDK definition, or approval of an Algorithm Adapter design.')
$reportLines.Add('')
$reportLines.Add('## Diagnostics')
$reportLines.Add('')
if ($allDiagnostics.Count -eq 0) {
    $reportLines.Add('No mechanical diagnostics were produced.')
}
else {
    $reportLines.Add('| Severity | ID | Location / symbol | Observation |')
    $reportLines.Add('|---|---|---|---|')
    foreach ($diagnostic in $allDiagnostics) {
        $location = $diagnostic.symbol
        if ([string]::IsNullOrEmpty($location)) {
            $location = $diagnostic.header
        }
        $reportLines.Add("| $($diagnostic.severity) | ``$($diagnostic.id)`` | ``$location`` | $($diagnostic.message) |")
    }
}
$reportLines.Add('')
$reportLines.Add('Warnings are observed differences or documentation drift. They are not automatically ABI defects.')
$reportLines.Add('')
$reportLines.Add('## Declared stable subset')
$reportLines.Add('')
if ($stableSubset.Count -eq 0) {
    $reportLines.Add('`NOT_RECORDED`: the umbrella header did not declare a stable subset.')
}
else {
    foreach ($module in $stableSubset) {
        $reportLines.Add("- ``$module``")
    }
}
$reportLines.Add('')
$reportLines.Add('The declaration is recorded as source metadata only; this inventory does not independently prove compatibility.')
$reportLines.Add('')
$reportLines.Add('## Algorithm Adapter risks requiring later evidence')
$reportLines.Add('')
foreach ($item in $manifest.not_verified) {
    $reportLines.Add("- `NOT_VERIFIED`: $item")
}
$reportLines.Add('')
$reportLines.Add('## Source integrity')
$reportLines.Add('')
$reportLines.Add('Every scanned header and the ELF export map have a SHA-256 entry in `abi-inventory.json`. The fingerprint excludes collection time and local absolute paths.')

Write-Utf8NoBom -Path $reportPath -Text (($reportLines -join [Environment]::NewLine) + [Environment]::NewLine)

[pscustomobject]@{
    ManifestPath = [System.IO.Path]::GetFullPath($manifestPath)
    ReportPath = [System.IO.Path]::GetFullPath($reportPath)
    Fingerprint = $inventoryFingerprint
    HeaderCount = $headers.Count
    DeclarationCount = $allDeclarations.Count
    ErrorCount = @($allDiagnostics | Where-Object { $_.severity -eq 'error' }).Count
    WarningCount = @($allDiagnostics | Where-Object { $_.severity -eq 'warning' }).Count
}
