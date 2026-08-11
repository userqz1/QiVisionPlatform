[CmdletBinding()]
param(
    [string]$BaseRef,
    [string]$WorkItemPath,
    [string]$EvidenceManifestPath,
    [string]$ReportDirectory,
    [switch]$EnforceBootstrapIsolation,
    [switch]$RunBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$script = Join-Path $repositoryRoot 'tools\governance\Invoke-QiVisionGovernanceCheck.ps1'
$arguments = @(
    '-NoProfile',
    '-ExecutionPolicy', 'Bypass',
    '-File', $script,
    '-RepositoryRoot', $repositoryRoot
)
if ($EnforceBootstrapIsolation) {
    $arguments += '-EnforceBootstrapIsolation'
}
if (-not [string]::IsNullOrWhiteSpace($BaseRef)) {
    $arguments += @('-BaseRef', $BaseRef)
}
if (-not [string]::IsNullOrWhiteSpace($WorkItemPath)) {
    $arguments += @('-WorkItemPath', $WorkItemPath)
}
if (-not [string]::IsNullOrWhiteSpace($EvidenceManifestPath)) {
    $arguments += @('-EvidenceManifestPath', $EvidenceManifestPath)
}
if (-not [string]::IsNullOrWhiteSpace($ReportDirectory)) {
    $arguments += @('-ReportDirectory', $ReportDirectory)
}
if ($RunBuild) {
    $arguments += '-RunBuild'
}

& powershell.exe @arguments
exit $LASTEXITCODE
