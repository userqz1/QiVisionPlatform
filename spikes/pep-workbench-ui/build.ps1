[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    # Runs the ViewModel / state-transition suite.
    [switch]$RunTests,

    # Renders every page off-screen to PNG in both themes. Produces real visual evidence without
    # requiring anybody to watch a screen. See RenderSelfTest.cs for what this does and does not prove.
    [switch]$RunRenderSelfTest,

    [ValidateSet('both', 'dark', 'light')]
    [string]$Theme = 'both',

    # Launches the interactive gallery.
    [switch]$Run
)

$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$solution = Join-Path $PSScriptRoot 'QiVision.Pep.WorkbenchUi.slnx'
$outputRoot = Join-Path $repositoryRoot 'out\pep-workbench-ui-spike'
$galleryExe = Join-Path $PSScriptRoot "src\QiVision.Pep.WorkbenchUi.Gallery\bin\$Configuration\net10.0-windows\QiVision.Pep.WorkbenchUi.Gallery.exe"
$testsExe = Join-Path $PSScriptRoot "tests\QiVision.Pep.WorkbenchUi.Tests\bin\$Configuration\net10.0\QiVision.Pep.WorkbenchUi.Tests.exe"

Write-Host "== build ($Configuration) ==" -ForegroundColor Cyan
dotnet build $solution -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }

$exitCode = 0

if ($RunTests) {
    Write-Host "`n== ViewModel / state-transition tests ==" -ForegroundColor Cyan
    & $testsExe
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Tests FAILED ($LASTEXITCODE)." -ForegroundColor Red
        $exitCode = $LASTEXITCODE
    }
}

if ($RunRenderSelfTest) {
    Write-Host "`n== off-screen render self-test ==" -ForegroundColor Cyan
    $renderDirectory = Join-Path $outputRoot 'render'
    if (Test-Path $renderDirectory) { Remove-Item (Join-Path $renderDirectory '*.png') -Force -ErrorAction SilentlyContinue }
    New-Item -ItemType Directory -Force -Path $renderDirectory | Out-Null

    & $galleryExe --render-selftest $renderDirectory --theme $Theme
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Render self-test FAILED ($LASTEXITCODE)." -ForegroundColor Red
        $exitCode = $LASTEXITCODE
    }
    else {
        Write-Host "PNGs written to $renderDirectory" -ForegroundColor Green
    }
}

if ($Run) {
    Write-Host "`n== launching gallery ==" -ForegroundColor Cyan
    & $galleryExe
}

exit $exitCode
