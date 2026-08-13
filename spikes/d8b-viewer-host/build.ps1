[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release', 'RelWithDebInfo')]
    [string]$Configuration = 'Release',
    [switch]$RunSmoke,
    [ValidateSet(1000000, 3000000, 5000000)]
    [int]$SmokePointCount = 1000000,
    [ValidateSet(0, 1, 5, 10, 30)]
    [int]$SmokeDynamicHz = 0,
    [ValidateSet('both', 'hwnd', 'd3dimage')]
    [string]$SmokePath = 'both'
)

$ErrorActionPreference = 'Stop'

# Some automation hosts inject both PATH and Path into the native process
# environment. MSBuild 17.14 treats that as a duplicate key when launching
# cl.exe. Normalize to one process-local entry without changing the user or
# machine environment.
$normalizedPath = $env:PATH
[Environment]::SetEnvironmentVariable('PATH', $null, [EnvironmentVariableTarget]::Process)
[Environment]::SetEnvironmentVariable('Path', $null, [EnvironmentVariableTarget]::Process)
[Environment]::SetEnvironmentVariable('Path', $normalizedPath, [EnvironmentVariableTarget]::Process)

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$outputRoot = Join-Path $repositoryRoot 'out\d8b-viewer-spike'
$nativeBuild = Join-Path $outputRoot 'native'
$managedOutput = Join-Path $outputRoot 'managed'
$managedProject = Join-Path $PSScriptRoot 'managed\QiVision.D8B.ViewerSpike.csproj'

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path -LiteralPath $vswhere)) {
    throw 'Visual Studio vswhere.exe was not found.'
}
$visualStudio = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if ([string]::IsNullOrWhiteSpace($visualStudio)) {
    throw 'Visual Studio C++ x64 build tools were not found.'
}

New-Item -ItemType Directory -Path $nativeBuild -Force | Out-Null
New-Item -ItemType Directory -Path $managedOutput -Force | Out-Null

& cmake --fresh -S $PSScriptRoot -B $nativeBuild -G 'Visual Studio 17 2022' -A x64
if ($LASTEXITCODE -ne 0) { throw "CMake configure failed with exit code $LASTEXITCODE" }

& cmake --build $nativeBuild --config $Configuration --target qivision_d8b_native
if ($LASTEXITCODE -ne 0) { throw "Native build failed with exit code $LASTEXITCODE" }

& dotnet build $managedProject -c $Configuration -p:Platform=x64 -o $managedOutput
if ($LASTEXITCODE -ne 0) { throw "Managed build failed with exit code $LASTEXITCODE" }

$nativeDll = Join-Path $nativeBuild 'bin\qivision_d8b_native.dll'
if (-not (Test-Path -LiteralPath $nativeDll)) {
    throw "Native DLL not found at $nativeDll"
}
Copy-Item -LiteralPath $nativeDll -Destination $managedOutput -Force

if ($RunSmoke) {
    $smokeReport = Join-Path $outputRoot "smoke-$SmokePath-$SmokePointCount-$SmokeDynamicHz.json"
    $process = Start-Process -FilePath (Join-Path $managedOutput 'QiVision.D8B.ViewerSpike.exe') `
        -ArgumentList @('--smoke', $smokeReport, '--points', $SmokePointCount, '--hz', $SmokeDynamicHz, '--path', $SmokePath) -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) {
        $detail = if (Test-Path -LiteralPath $smokeReport) { Get-Content -LiteralPath $smokeReport -Raw } else { 'no smoke report' }
        throw "Runtime smoke failed with exit code $($process.ExitCode): $detail"
    }
}

$environmentLines = @(
    "Generated UTC: $([DateTime]::UtcNow.ToString('O'))"
    "Visual Studio: $visualStudio"
    "Configuration: $Configuration"
    "Synthetic data: deterministic native grid/hash point cloud"
    "Timing scope: CPU generation/upload submission and render submission; no GPU timestamp queries"
    ""
    (& dotnet --version)
    (& cmake --version | Select-Object -First 1)
)
[System.IO.File]::WriteAllLines((Join-Path $outputRoot 'environment.txt'), $environmentLines, [System.Text.UTF8Encoding]::new($false))

Write-Output "[PASS] Native DLL: $nativeDll"
Write-Output "[PASS] Managed harness: $(Join-Path $managedOutput 'QiVision.D8B.ViewerSpike.exe')"
if ($RunSmoke) { Write-Output "[PASS] Runtime smoke: $(Join-Path $outputRoot "smoke-$SmokePath-$SmokePointCount-$SmokeDynamicHz.json")" }
Write-Output "[INFO] Evidence is synthetic and not a target-hardware Gate result."
