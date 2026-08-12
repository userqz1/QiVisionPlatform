[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Utf8', 'Links', 'Mermaid', 'Admission', 'Scope')]
    [string]$Check
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$baseRef = 'f24d9c747e7b16f187a5ba35598ee2f20419d6f8'
$gateFile = @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'docs\architecture') -File -Filter 'QiVision_Gate_A_*_v0.1.md')
if ($gateFile.Count -ne 1) { throw "Expected one Gate A document, found $($gateFile.Count)" }
$gatePath = $gateFile[0].FullName.Substring($repoRoot.Length + 1) -replace '\\', '/'
$archAgentPath = 'docs/architecture/AGENTS.md'
$statusPath = 'docs/gates/preparation/GATE_A_ENTRY_STATUS.md'
$workItemPath = 'docs/work-items/WI-GATEA-WORKITEM-ADMISSION-001.md'
$targetPaths = @($archAgentPath, $gatePath, $statusPath, $workItemPath)
$results = [System.Collections.Generic.List[string]]::new()

function Add-Pass([string]$message) {
    $results.Add("PASS $message")
}

function Assert-True([bool]$condition, [string]$message) {
    if (-not $condition) { throw "FAIL $message" }
    Add-Pass $message
}

function Read-StrictUtf8([string]$path) {
    $bytes = [System.IO.File]::ReadAllBytes($path)
    $encoding = [System.Text.UTF8Encoding]::new($false, $true)
    return $encoding.GetString($bytes)
}

function Get-RepoMarkdownFiles {
    Get-ChildItem -LiteralPath $repoRoot -Recurse -File -Filter '*.md' | Where-Object {
        $_.FullName -notmatch '[\\/](\.git|artifacts)[\\/]'
    }
}

function Get-TableRow([string]$text, [string]$id) {
    $match = [regex]::Match($text, "(?m)^\| $([regex]::Escape($id)) \|.*$")
    if (-not $match.Success) { throw "FAIL missing table row: $id" }
    return @($match.Value.Trim('|').Split('|') | ForEach-Object { $_.Trim() })
}

function Get-DependencyIds([string]$cell) {
    return @([regex]::Matches($cell, '[AP]-\d{3}') | ForEach-Object { $_.Value })
}

function Test-Applicability([string]$cell, [string]$expected) {
    if ($cell -cne $expected) { return $false }
    $parts = @($cell.Split(';'))
    if ($parts.Count -ne 12) { return $false }
    $keys = @($parts | ForEach-Object { ($_ -split '=', 2)[0] })
    return (@($keys | Sort-Object -Unique).Count -eq 12)
}

Push-Location $repoRoot
try {
    switch ($Check) {
        'Utf8' {
            $files = @(Get-RepoMarkdownFiles)
            foreach ($file in $files) { $null = Read-StrictUtf8 $file.FullName }
            Assert-True ($files.Count -gt 0) "strict UTF-8 decoded $($files.Count) Markdown files"
            foreach ($relativePath in $targetPaths) {
                Assert-True (Test-Path -LiteralPath (Join-Path $repoRoot $relativePath) -PathType Leaf) "target exists: $relativePath"
            }
        }
        'Links' {
            $missing = [System.Collections.Generic.List[string]]::new()
            $linkCount = 0
            foreach ($file in @(Get-RepoMarkdownFiles)) {
                $text = Read-StrictUtf8 $file.FullName
                $matches = [regex]::Matches($text, '\]\((?!https?://|mailto:|#)([^)#]+\.md)(?:#[^)]+)?\)')
                foreach ($match in $matches) {
                    $linkCount++
                    $rawTarget = $match.Groups[1].Value.Trim('<', '>')
                    $decodedTarget = [System.Uri]::UnescapeDataString($rawTarget)
                    $resolved = [System.IO.Path]::GetFullPath((Join-Path $file.DirectoryName $decodedTarget))
                    if (-not (Test-Path -LiteralPath $resolved -PathType Leaf)) {
                        $missing.Add("$($file.FullName) -> $resolved")
                    }
                }
            }
            Assert-True ($missing.Count -eq 0) "all $linkCount local Markdown links resolve"
        }
        'Mermaid' {
            $blockCount = 0
            foreach ($file in @(Get-RepoMarkdownFiles)) {
                $insideMermaid = $false
                foreach ($line in [System.IO.File]::ReadAllLines($file.FullName, [System.Text.Encoding]::UTF8)) {
                    if (-not $insideMermaid -and $line -match '^```mermaid\s*$') {
                        $insideMermaid = $true
                        $blockCount++
                    }
                    elseif ($insideMermaid -and $line -match '^```\s*$') {
                        $insideMermaid = $false
                    }
                }
                Assert-True (-not $insideMermaid) "Mermaid fence paired: $($file.FullName.Substring($repoRoot.Length + 1))"
            }
            Assert-True ($blockCount -gt 0) "$blockCount Mermaid blocks inspected"
        }
        'Admission' {
            $gate = Read-StrictUtf8 (Join-Path $repoRoot $gatePath)
            $archAgent = Read-StrictUtf8 (Join-Path $repoRoot $archAgentPath)
            $status = Read-StrictUtf8 (Join-Path $repoRoot $statusPath)
            $workItem = Read-StrictUtf8 (Join-Path $repoRoot $workItemPath)
            $gateMatrix = [regex]::Match($gate, '(?s)## 7\..*?(?<body>\| A-201 \|.*?)## 8\.').Groups['body'].Value
            $statusMatrix = $status
            $expectedDependencies = @{
                'A-201' = @('P-002')
                'A-202' = @('A-101', 'A-201')
                'A-203' = @('A-102', 'A-201', 'A-202')
                'A-204' = @('A-104', 'A-201')
                'A-205' = @('A-104')
                'A-206' = @('A-203', 'A-204', 'A-208', 'A-209', 'A-210', 'A-211', 'A-212')
                'A-207' = @('P-002', 'A-205', 'A-206')
                'A-208' = @('P-004', 'A-103', 'A-202', 'A-203')
                'A-209' = @('A-203', 'A-210', 'A-212')
                'A-210' = @('A-201', 'A-103')
                'A-211' = @('A-102', 'A-104', 'A-202')
                'A-212' = @('A-102', 'A-202', 'A-210')
            }
            $expectedApplicability = @{
                'A-201' = '#1=NA;#2=NA;#3W=NA;#3J=NA;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA'
                'A-202' = '#1=D;#2=D;#3W=NA;#3J=NA;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA'
                'A-203' = '#1=D;#2=D;#3W=D;#3J=NA;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA'
                'A-204' = '#1=NA;#2=NA;#3W=NA;#3J=NA;#3P=D;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA'
                'A-205' = '#1=NA;#2=NA;#3W=NA;#3J=NA;#3P=D;#5=D;#6=D;#7=D(W);#8=NA;#9=NA;#10=NA;#11=NA'
                'A-206' = '#1=I;#2=I;#3W=I;#3J=I;#3P=I;#5=D;#6=D;#7=D(W+L);#8=I;#9=NA;#10=NA;#11=I'
                'A-207' = '#1=I;#2=I;#3W=I;#3J=I;#3P=D;#5=D;#6=D;#7=D(W);#8=I;#9=NA;#10=NA;#11=I'
                'A-208' = '#1=D;#2=D;#3W=D;#3J=D;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=D;#9=NA;#10=NA;#11=NA'
                'A-209' = '#1=D;#2=D;#3W=D;#3J=D;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA'
                'A-210' = '#1=NA;#2=D;#3W=NA;#3J=D;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA'
                'A-211' = '#1=D;#2=D;#3W=D;#3J=NA;#3P=D;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=D'
                'A-212' = '#1=D;#2=D;#3W=D;#3J=D;#3P=NA;#5=D;#6=D;#7=D(W+L);#8=NA;#9=NA;#10=NA;#11=NA'
            }

            $baseGate = (& git show "$baseRef`:$gatePath") -join "`n"
            Assert-True ($LASTEXITCODE -eq 0) 'read baseline Gate document'
            foreach ($number in 201..212) {
                $id = "A-$number"
                Assert-True ([regex]::Matches($gateMatrix, "(?m)^\| $id \|").Count -eq 1) "Gate matrix has exactly one $id row"
                Assert-True ([regex]::Matches($statusMatrix, "(?m)^\| $id \|").Count -eq 1) "status matrix has exactly one $id row"
                $gateRow = @(Get-TableRow $gateMatrix $id)
                $statusRow = @(Get-TableRow $statusMatrix $id)
                $baseRow = @(Get-TableRow $baseGate $id)
                Assert-True ($gateRow.Count -eq 8) "$id Gate row has eight decidable columns"
                Assert-True ($statusRow.Count -eq 5) "$id status row has five decidable columns"
                foreach ($column in 0..3) {
                    Assert-True ($gateRow[$column] -ceq $baseRow[$column]) "$id baseline column $column is preserved exactly"
                }
                $expectedDependencyText = $expectedDependencies[$id] -join ','
                Assert-True (((Get-DependencyIds $gateRow[4]) -join ',') -ceq $expectedDependencyText) "$id direct dependency set is exact in Gate matrix"
                Assert-True (((Get-DependencyIds $statusRow[1]) -join ',') -ceq $expectedDependencyText) "$id direct dependency set is exact in status matrix"
                Assert-True (Test-Applicability $gateRow[5] $expectedApplicability[$id]) "$id Gate Applicability closure is complete"
                Assert-True (Test-Applicability $statusRow[3] $expectedApplicability[$id]) "$id status Applicability closure is complete"
                Assert-True (($gateRow[5] -notmatch '#9=(D|I)') -and ($gateRow[5] -notmatch '#10=(D|I)')) "$id has no false performance or 3D blocker"
            }
            Assert-True ($gate -match 'A-101 --> A-202.*Data Contract v1\.0 Markdown') 'A-202 hard dependency on A-101 is explicit'
            $a209 = @(Get-TableRow $gateMatrix 'A-209')
            $a212 = @(Get-TableRow $gateMatrix 'A-212')
            Assert-True (($a209[5] -match '(?:^|;)#3J=D(?:;|$)') -and ($a212[5] -match '(?:^|;)#3J=D(?:;|$)')) 'A-209 and A-212 directly consume Project contract J'
            Assert-True (-not (Test-Applicability ($a209[5] -replace '#3J=D', '#3J=NA') $expectedApplicability['A-209'])) 'A-209 Project NA mutation is rejected'
            Assert-True (-not (Test-Applicability ($a212[5] -replace '#3J=D', '#3J=NA') $expectedApplicability['A-212'])) 'A-212 Project NA mutation is rejected'
            Assert-True ($gate -match '(?m)^\| #9 .*A-302.*A-201') '#9 is local to A-302 or explicit performance commitments'
            Assert-True ($gate -match '(?m)^\| #10 .*A-303/D8-B') '#10 is local to A-303/D8-B'
            Assert-True ($gate -match '`READY`.*`BLOCKED`.*`NOT_APPLICABLE`') 'three admission states are decidable'
            Assert-True (($archAgent -match 'G-01.*G-02.*G-03') -and ($archAgent -match '#9.*A-302') -and ($archAgent -match '#10.*A-303/D8-B')) 'architecture AGENTS uses global plus per-work-item gates'
            Assert-True (($archAgent -match 'READY') -and ($archAgent -match 'BLOCKED') -and ($archAgent -match 'NOT_APPLICABLE')) 'architecture AGENTS has decidable admission states'
            Assert-True (-not (($gate + "`n" + $status) -match '(?m)^.*#6.*#10.*#12.*A-2xx.*$')) 'obsolete combined gate phrase is absent'
            Assert-True (-not (($gate + "`n" + $status) -match '(?m)^4\..*A-2xx.*$')) 'obsolete all-green launch instruction is absent'

            $currentExit = [regex]::Match($gate, '(?s)## 10\..*?(?<body>.*?)## 11\.').Groups['body'].Value.Trim()
            $baseExit = [regex]::Match($baseGate, '(?s)## 10\..*?(?<body>.*?)## 11\.').Groups['body'].Value.Trim()
            Assert-True ($currentExit -ceq $baseExit) 'Gate A exit criteria are unchanged'
            $currentDag = [regex]::Match($gate, '(?s)## 4\..*?```mermaid(?<body>.*?)```').Groups['body'].Value.Trim()
            $baseDag = [regex]::Match($baseGate, '(?s)## 4\..*?```mermaid(?<body>.*?)```').Groups['body'].Value.Trim()
            Assert-True ($currentDag -ceq $baseDag) 'A-2xx functional DAG is unchanged'
            $edgeMatches = [regex]::Matches($currentDag, '(?m)^\s*([A-Z][A-Z0-9]*)\s+(?:-->|-\.->)(?:\|[^|]*\|)?\s*([A-Z][A-Z0-9]*)')
            $nodes = @{}
            $indegree = @{}
            $adjacency = @{}
            foreach ($edge in $edgeMatches) {
                $from = $edge.Groups[1].Value
                $to = $edge.Groups[2].Value
                foreach ($node in @($from, $to)) {
                    $nodes[$node] = $true
                    if (-not $indegree.ContainsKey($node)) { $indegree[$node] = 0 }
                    if (-not $adjacency.ContainsKey($node)) { $adjacency[$node] = [System.Collections.Generic.List[string]]::new() }
                }
                $adjacency[$from].Add($to)
                $indegree[$to]++
            }
            Assert-True ($edgeMatches.Count -gt 0) 'functional DAG edges were parsed'
            $queue = [System.Collections.Generic.Queue[string]]::new()
            foreach ($node in $nodes.Keys) { if ($indegree[$node] -eq 0) { $queue.Enqueue($node) } }
            $visited = 0
            while ($queue.Count -gt 0) {
                $node = $queue.Dequeue()
                $visited++
                foreach ($next in $adjacency[$node]) {
                    $indegree[$next]--
                    if ($indegree[$next] -eq 0) { $queue.Enqueue($next) }
                }
            }
            Assert-True ($visited -eq $nodes.Count) 'functional dependency graph is acyclic'
            Assert-True ($workItem -match '(?s)RV-GATEA-P1-01.*RV-GATEA-P1-02.*RV-GATEA-P1-03.*RV-GATEA-P2-01') 'first-round Finding identifiers are preserved'
            Assert-True ($workItem -match 'DC/DM/Workflow/Project/Protocol') 'Work Item protects approved contract semantics'
        }
        'Scope' {
            $allowed = @($archAgentPath, $gatePath, $statusPath, $workItemPath)
            $changed = @(& git -c core.quotepath=false diff --name-only $baseRef --) + @(& git -c core.quotepath=false ls-files --others --exclude-standard)
            Assert-True ($LASTEXITCODE -eq 0) 'enumerated changed files against baseline'
            $changed = @($changed | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | ForEach-Object { $_ -replace '\\', '/' } | Sort-Object -Unique)
            foreach ($path in $changed) {
                Assert-True ($allowed -contains $path) "changed path is authorized: $path"
            }
            foreach ($path in $allowed) {
                Assert-True ($changed -contains $path) "expected changed path is present: $path"
            }
            Assert-True ($changed.Count -eq 4) 'exactly four tracked documentation paths changed'
            $protectedPrefixes = @('contracts/', 'docs/architecture/decisions/', 'docs/modules/', 'runtime-cpp/', 'studio-dotnet/', 'viewer-native/', 'plugins/', 'ci/', 'tools/governance/')
            foreach ($path in $changed) {
                foreach ($prefix in $protectedPrefixes) {
                    Assert-True (-not $path.StartsWith($prefix, [System.StringComparison]::Ordinal)) "protected prefix unchanged for ${path}: $prefix"
                }
            }
        }
    }

    $head = (& git rev-parse HEAD).Trim()
    Assert-True ($LASTEXITCODE -eq 0) 'resolved audited HEAD'
    $logLines = @(
        "check=$Check",
        "head=$head",
        "base=$baseRef",
        "utc=$([DateTime]::UtcNow.ToString('o'))"
    ) + $results
    $logPath = Join-Path $PSScriptRoot ("{0}.log" -f $Check.ToLowerInvariant())
    [System.IO.File]::WriteAllLines($logPath, $logLines, [System.Text.UTF8Encoding]::new($false))
    $logLines | ForEach-Object { Write-Output $_ }
}
finally {
    Pop-Location
}
