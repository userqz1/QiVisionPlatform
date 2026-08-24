[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [string]$OutputRoot,

    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repositoryRoot = Split-Path -Parent $scriptRoot

if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $OutputRoot = Join-Path $repositoryRoot 'out\pep-product-acceptance'
}

$OutputRoot = [System.IO.Path]::GetFullPath($OutputRoot)
$packageRoot = Join-Path $OutputRoot 'package'
$cliOutput = Join-Path $packageRoot 'cli'
$workbenchOutput = Join-Path $packageRoot 'workbench'
$renderOutput = Join-Path $OutputRoot ('workbench-render-light-' + [Guid]::NewGuid().ToString('N'))
$firstRunRoot = Join-Path $OutputRoot ('workbench-first-run-' + [Guid]::NewGuid().ToString('N'))

function Invoke-Checked {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Label,

        [Parameter(Mandatory = $true)]
        [scriptblock]$Action
    )

    Write-Host "`n=== $Label ==="
    & $Action
    if ($LASTEXITCODE -ne 0) {
        throw "$Label failed with exit code $LASTEXITCODE."
    }
}

Push-Location $repositoryRoot
try {
    New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null

    if (-not $SkipBuild) {
        Invoke-Checked 'Root solution build' {
            dotnet build .\QiVisionPlatform.sln --configuration $Configuration --disable-build-servers -m:1
        }
    }

    $journeys = @(
        @{ Name = 'Host and Application'; Project = '.\pep-dotnet\tests\QiVision.Pep.Application.Conformance\QiVision.Pep.Application.Conformance.csproj' },
        @{ Name = 'CLI user journey'; Project = '.\pep-dotnet\tests\QiVision.Pep.Cli.Conformance\QiVision.Pep.Cli.Conformance.csproj' },
        @{ Name = 'Workbench user journey'; Project = '.\pep-dotnet\tests\QiVision.Pep.Workbench.Conformance\QiVision.Pep.Workbench.Conformance.csproj' },
        @{ Name = 'PEP-6 offline pilot'; Project = '.\pep-dotnet\tests\QiVision.Pep.Pep6.Integration\QiVision.Pep.Pep6.Integration.csproj' },
        @{ Name = 'Product lifecycle'; Project = '.\pep-dotnet\tests\QiVision.ProductLifecycle.Conformance\QiVision.ProductLifecycle.Conformance.csproj' },
        @{ Name = 'Product run contracts'; Project = '.\pep-dotnet\tests\QiVision.Pep.ProductRun.Conformance\QiVision.Pep.ProductRun.Conformance.csproj' }
    )

    foreach ($journey in $journeys) {
        Invoke-Checked $journey.Name {
            dotnet run --project $journey.Project --configuration $Configuration --no-build
        }
    }

    Invoke-Checked 'Publish CLI' {
        dotnet publish .\pep-dotnet\src\QiVision.Pep.Cli\QiVision.Pep.Cli.csproj `
            --configuration $Configuration --no-build --no-restore --output $cliOutput
    }
    Invoke-Checked 'Publish Workbench' {
        dotnet publish .\pep-dotnet\src\QiVision.Pep.Workbench\QiVision.Pep.Workbench.csproj `
            --configuration $Configuration --no-build --no-restore --output $workbenchOutput
    }

    $cliExecutable = Join-Path $cliOutput 'qivision-pep.exe'
    $workbenchExecutable = Join-Path $workbenchOutput 'QiVision.Pep.Workbench.exe'
    if (-not (Test-Path -LiteralPath $cliExecutable)) {
        throw "Published CLI executable is missing: $cliExecutable"
    }
    if (-not (Test-Path -LiteralPath $workbenchExecutable)) {
        throw "Published Workbench executable is missing: $workbenchExecutable"
    }

    Invoke-Checked 'Published CLI smoke' {
        & $cliExecutable --help
    }

    New-Item -ItemType Directory -Force -Path $renderOutput | Out-Null
    Write-Host "`n=== Published Workbench smoke ==="
    $workbenchStdout = Join-Path $OutputRoot 'workbench-smoke.stdout.log'
    $workbenchStderr = Join-Path $OutputRoot 'workbench-smoke.stderr.log'
    $process = Start-Process -FilePath $workbenchExecutable `
        -ArgumentList @('--render-gates', $renderOutput, '--theme', 'light', '--root', $firstRunRoot) `
        -NoNewWindow -Wait -PassThru `
        -RedirectStandardOutput $workbenchStdout -RedirectStandardError $workbenchStderr
    $workbenchOutputText = Get-Content -LiteralPath $workbenchStdout -Raw -Encoding utf8
    $workbenchErrorText = Get-Content -LiteralPath $workbenchStderr -Raw -Encoding utf8
    Write-Host $workbenchOutputText
    if ($process.ExitCode -ne 0) {
        throw "Published Workbench smoke failed with exit code $($process.ExitCode). stderr=$workbenchErrorText"
    }
    $renderCount = @(Get-ChildItem -LiteralPath $renderOutput -Filter 'light-*.png' -File).Count
    if ($renderCount -ne 10) {
        throw "Published Workbench smoke produced $renderCount pages; expected 10."
    }

    $commit = (& git rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0) {
        throw 'Unable to resolve the Git commit for the package manifest.'
    }

    $manifest = [ordered]@{
        schema = 'qivision.pep-product-acceptance/v1'
        commit = $commit
        configuration = $Configuration
        runtime = 'framework-dependent; .NET 10 Desktop Runtime required'
        workbench = 'workbench/QiVision.Pep.Workbench.exe'
        cli = 'cli/qivision-pep.exe'
        user_journey_suites = $journeys.Name
        workbench_render_pages = $renderCount
        trust = 'internal-pilot; mock signer; non-production'
    }
    $manifestPath = Join-Path $packageRoot 'pep-package.json'
    $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding utf8

    $readme = @"
QiVision PEP internal pilot package

Workbench: workbench\QiVision.Pep.Workbench.exe
CLI:       cli\qivision-pep.exe --help

Requires the .NET 10 Desktop Runtime on Windows x64.
This package uses the Mock build/signing/product fixture and is not a commercial release.
"@
    Set-Content -LiteralPath (Join-Path $packageRoot 'README.txt') -Value $readme -Encoding utf8

    $zipPath = Join-Path $OutputRoot 'QiVision-PEP-internal-pilot.zip'
    Compress-Archive -Path (Join-Path $packageRoot '*') -DestinationPath $zipPath -Force

    Write-Host "`nPEP product acceptance PASS"
    Write-Host "Package: $packageRoot"
    Write-Host "Archive: $zipPath"
    Write-Host "Manifest: $manifestPath"
}
finally {
    Pop-Location
}
