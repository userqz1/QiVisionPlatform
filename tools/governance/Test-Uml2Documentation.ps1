[CmdletBinding()]
param(
    [string]$RepositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path,
    [string]$PlantUmlJar
)

$ErrorActionPreference = 'Stop'
$errors = [System.Collections.Generic.List[string]]::new()
$diagramFiles = [System.Collections.Generic.List[string]]::new()
$diagramCount = 0

Get-ChildItem -LiteralPath (Join-Path $RepositoryRoot 'docs') -Recurse -File |
    Where-Object { $_.Extension -in @('.md', '.puml') } |
    ForEach-Object {
        $text = Get-Content -LiteralPath $_.FullName -Raw -Encoding utf8
        if ($text -match '(?m)^```mermaid\s*$') {
            $errors.Add("Mermaid diagram remains: $($_.FullName)")
        }

        $starts = ([regex]::Matches($text, '(?m)^@startuml(?:\s+\S+)?\s*$')).Count
        $ends = ([regex]::Matches($text, '(?m)^@enduml\s*$')).Count
        if ($starts -ne $ends) {
            $errors.Add("Unpaired PlantUML start/end: $($_.FullName) ($starts/$ends)")
        }

        if ($_.Extension -eq '.md') {
            $fences = ([regex]::Matches($text, '(?m)^```plantuml\s*$')).Count
            if ($fences -ne $starts) {
                $errors.Add("PlantUML fence/start mismatch: $($_.FullName) ($fences/$starts)")
            }
        }

        if ($starts -gt 0) {
            $diagramFiles.Add($_.FullName)
            $diagramCount += $starts
            if ($text -match "(?m)^' UML 2\.0 activity view\s*$" -or
                $text -match '(?m)^component .+ <<activity>>\s*$') {
                $errors.Add("Component masquerades as Activity: $($_.FullName)")
            }
        }
    }

if ($PlantUmlJar) {
    if (-not (Test-Path -LiteralPath $PlantUmlJar)) {
        $errors.Add("PlantUML jar not found: $PlantUmlJar")
    } else {
        $java = (Get-Command java -ErrorAction Stop).Source
        & $java -jar $PlantUmlJar -charset UTF-8 -checkonly @($diagramFiles)
        if ($LASTEXITCODE -ne 0) {
            $errors.Add("PlantUML parser failed with exit code $LASTEXITCODE")
        }
    }
}

if ($errors.Count -gt 0) {
    $errors | ForEach-Object { Write-Error $_ }
    exit 1
}

Write-Host "UML2_DOCUMENTATION_PASS diagrams=$diagramCount files=$($diagramFiles.Count) parser=$([bool]$PlantUmlJar)"
