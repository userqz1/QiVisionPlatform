<#
.SYNOPSIS
    Read-only Windows environment inventory for QiVision Gate A (WI-P004-001).

.DESCRIPTION
    Collects OS / CPU / GPU / memory / toolchain facts needed by Gate A A-302
    (Platform Overhead Baseline) and A-303 (3D host spike).

    Guarantees, by construction:
      * Read-only. No registry writes, no installs, no service or driver changes.
      * Runs as a normal user. No elevation is requested or required.
      * Never reads the host name, user name, MAC address, serial numbers or keys.
        The machine identity is supplied by the operator via -MachineId, so no
        identifying value is ever read from the system.
      * Every field records status (observed / declared / not_recorded), the exact
        source command, and the UTC collection time.
      * A field that cannot be read stays not_recorded. Nothing is guessed.

    Identity model (REM-009 section 2.1): -MachineId is the stable machine identity
    and -RegistryId is the identity of this one auditable snapshot. -MachineLabel is
    a human display string only; nothing may reference a machine by its label.

.PARAMETER MachineId
    Stable, non-sensitive machine identity assigned by the registration process,
    e.g. "ENV-M-0001". The opaque pattern makes a host name or user name unusable
    as an identity by construction.

.PARAMETER RegistryId
    Identity of this auditable fact snapshot, e.g. "ENV-REG-20260811-0001".
    Performance reports cite this exact value, never a free-text hardware name.

.PARAMETER MachineLabel
    Optional human-readable display label, e.g. "dev-win-01". Display only.
    Must not contain a user name and is never a reference key.

.PARAMETER Role
    One of: windows-dev, linux-builder, target-ipc, studio-workstation,
    runtime-target, viewer3d-target.

.PARAMETER OutFile
    Destination JSON path.

.EXAMPLE
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File collect_windows.ps1 `
        -MachineId ENV-M-0001 -RegistryId ENV-REG-20260811-0001 `
        -MachineLabel dev-win-01 -Role windows-dev -OutFile out.json
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][ValidatePattern('^ENV-M-[0-9]{4}$')][string]$MachineId,
    [Parameter(Mandatory = $true)][ValidatePattern('^ENV-REG-[0-9]{8}-[0-9]{4}$')][string]$RegistryId,
    [Parameter(Mandatory = $true)][ValidateSet('windows-dev', 'linux-builder', 'target-ipc',
        'studio-workstation', 'runtime-target', 'viewer3d-target')][string]$Role,
    [Parameter(Mandatory = $true)][string]$OutFile,
    [ValidatePattern('^[a-z0-9][a-z0-9-]{1,30}$')][string]$MachineLabel = $null
)

$ErrorActionPreference = 'Continue'
$script:CollectedAt = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')

function New-Field {
    param(
        [Parameter(Mandatory = $true)][string]$SourceCommand,
        [scriptblock]$Getter
    )
    $result = [ordered]@{
        value          = $null
        status         = 'not_recorded'
        source_command = $SourceCommand
        collected_at   = $script:CollectedAt
        note           = $null
    }
    if ($null -eq $Getter) {
        $result.note = 'no collector defined for this platform'
        return $result
    }
    try {
        $v = & $Getter
        if ($null -eq $v -or ($v -is [string] -and [string]::IsNullOrWhiteSpace($v))) {
            $result.note = 'command produced no value'
        }
        else {
            $result.value = $v
            $result.status = 'observed'
        }
    }
    catch {
        $result.note = "collector failed: $($_.Exception.GetType().Name)"
    }
    return $result
}

function New-DeclaredField {
    param([Parameter(Mandatory = $true)][string]$SourceCommand, $Value, [string]$Note)
    return [ordered]@{
        value          = $Value
        status         = 'declared'
        source_command = $SourceCommand
        collected_at   = $script:CollectedAt
        note           = $Note
    }
}

function Get-ToolVersion {
    # NOTE: the parameter must NOT be named $Args. $Args is an automatic PowerShell
    # variable; naming a parameter $Args shadows it and the splat silently passes
    # nothing, so the tool prints its usage banner instead of its version.
    param([string]$Exe, [string[]]$ArgList = @())
    $cmd = Get-Command $Exe -ErrorAction SilentlyContinue
    if (-not $cmd) { return $null }
    if ($ArgList.Count -gt 0) {
        $out = & $Exe @ArgList 2>&1 | Select-Object -First 1
    }
    else {
        $out = & $Exe 2>&1 | Select-Object -First 1
    }
    if ($null -eq $out) { return $null }
    return "$out".Trim()
}

# --------------------------------------------------------------------- collect

$os = New-Field 'Get-CimInstance Win32_OperatingSystem | Select Caption,Version,BuildNumber,OSArchitecture' {
    $o = Get-CimInstance Win32_OperatingSystem -ErrorAction Stop
    [ordered]@{
        caption      = $o.Caption
        version      = $o.Version
        build_number = $o.BuildNumber
        architecture = $o.OSArchitecture
    }
}

$cpu = New-Field 'Get-CimInstance Win32_Processor | Select Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed' {
    Get-CimInstance Win32_Processor -ErrorAction Stop | ForEach-Object {
        [ordered]@{
            name                = $_.Name.Trim()
            cores               = $_.NumberOfCores
            logical_processors  = $_.NumberOfLogicalProcessors
            max_clock_mhz       = $_.MaxClockSpeed
        }
    }
}

$memory = New-Field 'Get-CimInstance Win32_ComputerSystem | Select TotalPhysicalMemory' {
    $cs = Get-CimInstance Win32_ComputerSystem -ErrorAction Stop
    [ordered]@{ total_physical_bytes = [int64]$cs.TotalPhysicalMemory }
}

# GPU model and driver are read as system facts only. Performance is never inferred
# from a model name (WI-P004-001 §5).
$gpu = New-Field 'Get-CimInstance Win32_VideoController | Select Name,DriverVersion,DriverDate,AdapterRAM,VideoModeDescription' {
    Get-CimInstance Win32_VideoController -ErrorAction Stop | ForEach-Object {
        [ordered]@{
            name                   = $_.Name
            driver_version         = $_.DriverVersion
            driver_date            = if ($_.DriverDate) { $_.DriverDate.ToUniversalTime().ToString('yyyy-MM-dd') } else { $null }
            adapter_ram_bytes      = $_.AdapterRAM
            video_mode_description = $_.VideoModeDescription
        }
    }
}

$display = New-Field 'Get-CimInstance Win32_VideoController | Select CurrentHorizontalResolution,CurrentVerticalResolution,CurrentRefreshRate' {
    Get-CimInstance Win32_VideoController -ErrorAction Stop | Where-Object { $_.CurrentHorizontalResolution } | ForEach-Object {
        [ordered]@{
            horizontal_resolution = $_.CurrentHorizontalResolution
            vertical_resolution   = $_.CurrentVerticalResolution
            refresh_rate_hz       = $_.CurrentRefreshRate
        }
    }
}

$powershell = New-Field '$PSVersionTable.PSVersion.ToString()' { $PSVersionTable.PSVersion.ToString() }
$dotnetSdk  = New-Field 'dotnet --version'    { Get-ToolVersion 'dotnet' @('--version') }
$dotnetList = New-Field 'dotnet --list-sdks'  { (& dotnet --list-sdks 2>&1) -join '; ' }
$dotnetRt   = New-Field 'dotnet --list-runtimes' { (& dotnet --list-runtimes 2>&1) -join '; ' }
$cmake      = New-Field 'cmake --version'     { Get-ToolVersion 'cmake' @('--version') }
$git        = New-Field 'git --version'       { Get-ToolVersion 'git' @('--version') }
$python     = New-Field 'python --version'    { Get-ToolVersion 'python' @('--version') }
$ninja      = New-Field 'ninja --version'     { Get-ToolVersion 'ninja' @('--version') }
$msvc       = New-Field 'Get-Command cl -ErrorAction SilentlyContinue' {
    $c = Get-Command 'cl' -ErrorAction SilentlyContinue
    if ($c) { 'present on PATH' } else { $null }
}

# Locale / codepage matters: the platform must build under non-ASCII-hostile toolchains.
$locale = New-Field 'Get-Culture; [Console]::OutputEncoding.CodePage' {
    [ordered]@{
        culture       = (Get-Culture).Name
        ui_culture    = (Get-UICulture).Name
        console_code_page = [Console]::OutputEncoding.CodePage
    }
}

# Observation tooling required by A-302/A-303. Presence only; no install attempted.
$observability = New-Field 'Get-Command <tool> -ErrorAction SilentlyContinue' {
    $tools = 'dotnet-counters', 'dotnet-trace', 'PresentMon', 'tracelog', 'wpr', 'perfview'
    $found = [ordered]@{}
    foreach ($t in $tools) {
        $found[$t] = [bool](Get-Command $t -ErrorAction SilentlyContinue)
    }
    $found
}

# --------------------------------------------------------------------- assemble

$manifest = [ordered]@{
    schema_version   = '1.1'
    work_item        = 'WI-P004-001'
    manifest_kind    = 'instance'
    registry_id      = $RegistryId
    machine_id       = $MachineId
    machine_label    = $MachineLabel
    role             = $Role
    collected_at_utc = $script:CollectedAt
    collector        = [ordered]@{
        script       = 'tools/environment-inventory/collect_windows.ps1'
        read_only    = $true
        elevated     = $false
        privacy_note = 'Host name, user name, MAC, serial numbers and keys are never read. machine_id, registry_id and machine_label are operator-supplied.'
    }
    os               = $os
    cpu              = $cpu
    memory           = $memory
    gpu              = $gpu
    display          = $display
    toolchain        = [ordered]@{
        powershell        = $powershell
        dotnet_sdk        = $dotnetSdk
        dotnet_sdks_all   = $dotnetList
        dotnet_runtimes   = $dotnetRt
        cmake             = $cmake
        ninja             = $ninja
        msvc_cl           = $msvc
        git               = $git
        python            = $python
    }
    locale           = $locale
    observability    = $observability
    declared         = [ordered]@{
        pinned_dotnet_sdk = New-DeclaredField 'global.json' '10.0.302' 'Development-time build baseline only. NOT a D10 decision (AGENTS.md P-002 restrictions).'
        cmake_minimum     = New-DeclaredField 'CMakePresets.json' '3.28.0' 'Declared minimum, not the installed version.'
        build_modes       = New-DeclaredField 'CMakePresets.json' @('windows-x64-debug', 'windows-x64-release') 'Preset names as declared in the repository.'
    }
    not_recorded_reasons = @()
}

# Every field left at not_recorded is enumerated so the gap list is machine-readable.
function Add-Gaps {
    param($Node, [string]$Path)
    if ($Node -is [System.Collections.IDictionary]) {
        if ($Node.Contains('status')) {
            if ($Node['status'] -eq 'not_recorded') {
                $manifest.not_recorded_reasons += [ordered]@{
                    field  = $Path
                    reason = if ($Node['note']) { $Node['note'] } else { 'not collected' }
                }
            }
            return
        }
        foreach ($k in $Node.Keys) { Add-Gaps $Node[$k] "$Path.$k" }
    }
}
foreach ($k in @('os', 'cpu', 'memory', 'gpu', 'display', 'toolchain', 'locale', 'observability')) {
    Add-Gaps $manifest[$k] $k
}

$dir = Split-Path -Parent $OutFile
if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
$json = $manifest | ConvertTo-Json -Depth 12
[System.IO.File]::WriteAllText($OutFile, $json, [System.Text.UTF8Encoding]::new($false))

Write-Output "manifest written: $OutFile"
Write-Output "not_recorded fields: $($manifest.not_recorded_reasons.Count)"
