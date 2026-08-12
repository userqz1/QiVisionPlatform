Set-StrictMode -Version Latest

function Normalize-QiVisionRepositoryPath {
    param([Parameter(Mandatory = $true)][string]$Path)

    $normalized = $Path.Trim().Trim('`').Trim('"').Trim("'").Replace('\\', '/')
    while ($normalized.StartsWith('./')) {
        $normalized = $normalized.Substring(2)
    }
    return $normalized.TrimStart('/')
}

function New-QiVisionCheck {
    param(
        [Parameter(Mandatory = $true)][string]$Id,
        [Parameter(Mandatory = $true)][ValidateSet('PASS', 'BLOCK', 'NOT_VERIFIED')][string]$Status,
        [Parameter(Mandatory = $true)][string]$Message
    )

    [pscustomobject]@{
        id      = $Id
        status  = $Status
        message = $Message
    }
}

function Invoke-QiVisionGit {
    param(
        [Parameter(Mandatory = $true)][string]$RepositoryRoot,
        [Parameter(Mandatory = $true)][string[]]$GitArguments
    )

    $safePath = ([System.IO.Path]::GetFullPath($RepositoryRoot)).Replace('\\', '/')
    # Git quotes non-ASCII paths as octal escapes by default. Scope rules are
    # parsed as UTF-8 text, so quoted output can both reject an allowed path
    # and hide a protected-path match. Normalize Git at the process boundary
    # instead of requiring every caller to remember this option.
    $savedErrorActionPreference = $ErrorActionPreference
    try {
        # PowerShell 5.1 can promote native stderr warnings (for example a
        # core.autocrlf notice) to terminating ErrorRecord objects when the
        # caller uses Stop. Git's process exit code remains the authority.
        $ErrorActionPreference = 'Continue'
        $output = @(& git -c "safe.directory=$safePath" -c 'core.excludesfile=' -c 'core.quotepath=false' -c 'core.safecrlf=false' -C $RepositoryRoot @GitArguments 2>&1)
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $savedErrorActionPreference
    }
    if ($exitCode -ne 0) {
        throw "git $($GitArguments -join ' ') failed with exit code $exitCode.`n$($output -join [Environment]::NewLine)"
    }
    return $output
}

function Invoke-QiVisionGitProbe {
    param(
        [Parameter(Mandatory = $true)][string]$RepositoryRoot,
        [Parameter(Mandatory = $true)][string[]]$GitArguments
    )

    $safePath = ([System.IO.Path]::GetFullPath($RepositoryRoot)).Replace('\\', '/')
    $savedErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $output = @(& git -c "safe.directory=$safePath" -c 'core.excludesfile=' -c 'core.quotepath=false' -c 'core.safecrlf=false' -C $RepositoryRoot @GitArguments 2>&1)
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $savedErrorActionPreference
    }
    [pscustomobject]@{
        exit_code = $exitCode
        output    = @($output | ForEach-Object { [string]$_ })
    }
}

function Get-QiVisionGitObjectFormat {
    param([Parameter(Mandatory = $true)][string]$RepositoryRoot)

    $probe = Invoke-QiVisionGitProbe -RepositoryRoot $RepositoryRoot -GitArguments @('rev-parse', '--show-object-format=storage')
    if ($probe.exit_code -ne 0 -or $probe.output.Count -ne 1) {
        return [pscustomobject]@{ ok = $false; format = $null; oid_length = 0; error = 'cannot determine the Git object format' }
    }
    $format = ([string]$probe.output[0]).Trim()
    switch ($format) {
        'sha1' { return [pscustomobject]@{ ok = $true; format = $format; oid_length = 40; error = $null } }
        'sha256' { return [pscustomobject]@{ ok = $true; format = $format; oid_length = 64; error = $null } }
        default { return [pscustomobject]@{ ok = $false; format = $format; oid_length = 0; error = "unsupported Git object format '$format'" } }
    }
}

function Get-QiVisionTrackedFileAtHead {
    param(
        [Parameter(Mandatory = $true)][string]$RepositoryRoot,
        [Parameter(Mandatory = $true)][string]$RepositoryPath
    )

    $literalPathspec = ":(literal)$RepositoryPath"
    $tree = Invoke-QiVisionGitProbe -RepositoryRoot $RepositoryRoot -GitArguments @(
        'ls-tree', '--format=%(objectmode) %(objecttype) %(objectname)', 'HEAD', '--', $literalPathspec)
    if ($tree.exit_code -ne 0 -or $tree.output.Count -ne 1) {
        return [pscustomobject]@{ ok = $false; oid = $null; error = "path is not uniquely tracked in HEAD: $RepositoryPath" }
    }
    $match = [regex]::Match(([string]$tree.output[0]).Trim(), '^100(644|755) blob ([0-9a-f]+)$')
    if (-not $match.Success) {
        return [pscustomobject]@{ ok = $false; oid = $null; error = "path is not a regular blob in HEAD: $RepositoryPath" }
    }
    [pscustomobject]@{ ok = $true; oid = $match.Groups[2].Value; error = $null }
}

function Get-QiVisionHeadBlob {
    param(
        [Parameter(Mandatory = $true)][string]$RepositoryRoot,
        [Parameter(Mandatory = $true)][string]$RepositoryPath,
        [switch]$IncludeBytes
    )

    $process = $null
    $content = $null
    try {
        if ($RepositoryPath.IndexOfAny([char[]]@([char]0, [char]10, [char]13)) -ge 0) {
            throw 'repository path contains NUL, CR, or LF and cannot use the cat-file batch protocol'
        }
        $tracked = Get-QiVisionTrackedFileAtHead -RepositoryRoot $RepositoryRoot -RepositoryPath $RepositoryPath
        if (-not $tracked.ok) {
            throw $tracked.error
        }
        $objectFormat = Get-QiVisionGitObjectFormat -RepositoryRoot $RepositoryRoot
        if (-not $objectFormat.ok) {
            throw $objectFormat.error
        }
        if ([string]$tracked.oid -cnotmatch "^[0-9a-f]{$($objectFormat.oid_length)}$") {
            throw "HEAD blob OID does not match repository object format $($objectFormat.format)"
        }

        $startInfo = [System.Diagnostics.ProcessStartInfo]::new()
        $startInfo.FileName = 'git'
        $startInfo.Arguments = '-c core.excludesfile= -c core.quotepath=false cat-file --batch'
        $startInfo.WorkingDirectory = [System.IO.Path]::GetFullPath($RepositoryRoot)
        $startInfo.UseShellExecute = $false
        $startInfo.RedirectStandardInput = $true
        $startInfo.RedirectStandardOutput = $true
        $startInfo.RedirectStandardError = $true
        $startInfo.CreateNoWindow = $true

        $process = [System.Diagnostics.Process]::new()
        $process.StartInfo = $startInfo
        if (-not $process.Start()) {
            throw 'unable to start git cat-file --batch'
        }
        $stderrTask = $process.StandardError.ReadToEndAsync()
        $process.StandardInput.NewLine = "`n"
        $process.StandardInput.WriteLine($tracked.oid)
        $process.StandardInput.Close()

        $stream = $process.StandardOutput.BaseStream
        $headerBytes = [System.Collections.Generic.List[byte]]::new()
        while ($true) {
            $value = $stream.ReadByte()
            if ($value -lt 0) {
                throw 'git cat-file ended before returning a batch header.'
            }
            if ($value -eq 10) {
                break
            }
            $headerBytes.Add([byte]$value)
            if ($headerBytes.Count -gt 4096) {
                throw 'git cat-file returned an oversized batch header.'
            }
        }
        $header = [System.Text.Encoding]::UTF8.GetString($headerBytes.ToArray())
        $headerMatch = [regex]::Match($header, "^([0-9a-f]{$($objectFormat.oid_length)}) blob ([0-9]+)$")
        if (-not $headerMatch.Success) {
            throw "git cat-file did not return a valid $($objectFormat.format) blob header ($header)"
        }
        if ($headerMatch.Groups[1].Value -cne [string]$tracked.oid) {
            throw 'git cat-file returned a different object than ls-tree'
        }
        $remaining = [int64]$headerMatch.Groups[2].Value
        $sha256 = [System.Security.Cryptography.SHA256]::Create()
        if ($IncludeBytes) {
            $content = [System.IO.MemoryStream]::new()
        }
        try {
            $buffer = [byte[]]::new(81920)
            while ($remaining -gt 0) {
                $requested = [int][Math]::Min([int64]$buffer.Length, $remaining)
                $read = $stream.Read($buffer, 0, $requested)
                if ($read -le 0) {
                    throw 'git cat-file ended before the complete blob was read.'
                }
                [void]$sha256.TransformBlock($buffer, 0, $read, $buffer, 0)
                if ($IncludeBytes) {
                    $content.Write($buffer, 0, $read)
                }
                $remaining -= $read
            }
            [void]$sha256.TransformFinalBlock([byte[]]::new(0), 0, 0)
            $hash = ([System.BitConverter]::ToString($sha256.Hash)).Replace('-', '')
        }
        finally {
            $sha256.Dispose()
        }

        if ($stream.ReadByte() -ne 10) {
            throw 'git cat-file blob was not followed by the batch record separator.'
        }
        $process.WaitForExit()
        $standardError = $stderrTask.GetAwaiter().GetResult()
        if ($process.ExitCode -ne 0) {
            throw "git cat-file failed with exit code $($process.ExitCode): $standardError"
        }
        return [pscustomobject]@{
            ok = $true
            oid = [string]$tracked.oid
            size = [int64]$headerMatch.Groups[2].Value
            sha256 = $hash
            bytes = if ($IncludeBytes) { $content.ToArray() } else { $null }
            error = $null
        }
    }
    catch {
        return [pscustomobject]@{
            ok = $false
            oid = $null
            size = 0
            sha256 = $null
            bytes = $null
            error = $_.Exception.Message
        }
    }
    finally {
        if ($null -ne $content) {
            $content.Dispose()
        }
        if ($null -ne $process) {
            try {
                if (-not $process.HasExited) {
                    $process.Kill()
                    $process.WaitForExit()
                }
            }
            catch {
                # Cleanup failures must not replace the structured primary result.
            }
            $process.Dispose()
        }
    }
}

function Test-QiVisionV2CommitRelation {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$RepositoryRoot,
        [Parameter(Mandatory = $true)][string]$AuditedCommit,
        [Parameter(Mandatory = $true)][string]$ExpectedHead
    )

    $errors = [System.Collections.Generic.List[string]]::new()
    $actualHead = $null
    $headProbe = Invoke-QiVisionGitProbe -RepositoryRoot $RepositoryRoot -GitArguments @('rev-parse', '--verify', 'HEAD')
    if ($headProbe.exit_code -ne 0 -or $headProbe.output.Count -ne 1) {
        $errors.Add('cannot resolve repository HEAD')
    }
    else {
        $actualHead = ([string]$headProbe.output[0]).Trim()
        if ($actualHead -cne $ExpectedHead) {
            $errors.Add("expected HEAD $ExpectedHead does not match repository HEAD $actualHead")
        }
    }

    $objectFormat = Get-QiVisionGitObjectFormat -RepositoryRoot $RepositoryRoot
    if (-not $objectFormat.ok) {
        $errors.Add("cannot validate audited_commit: $($objectFormat.error)")
    }
    elseif ($AuditedCommit -cnotmatch "^[0-9a-f]{$($objectFormat.oid_length)}$") {
        $errors.Add("audited_commit must be a full lowercase $($objectFormat.format) $($objectFormat.oid_length)-character Git object ID: $AuditedCommit")
    }
    elseif ($null -ne $actualHead -and $AuditedCommit -ceq $actualHead) {
        $errors.Add('audited_commit must be a strict ancestor of HEAD and cannot equal HEAD')
    }
    else {
        $commitProbe = Invoke-QiVisionGitProbe -RepositoryRoot $RepositoryRoot -GitArguments @('cat-file', '-e', "$AuditedCommit^{commit}")
        if ($commitProbe.exit_code -ne 0) {
            $errors.Add("audited_commit does not exist as a commit: $AuditedCommit")
        }
        elseif ($null -ne $actualHead) {
            $ancestorProbe = Invoke-QiVisionGitProbe -RepositoryRoot $RepositoryRoot -GitArguments @('merge-base', '--is-ancestor', $AuditedCommit, $actualHead)
            if ($ancestorProbe.exit_code -eq 1) {
                $errors.Add("audited_commit is not an ancestor of HEAD: $AuditedCommit")
            }
            elseif ($ancestorProbe.exit_code -ne 0) {
                $errors.Add("cannot evaluate audited_commit ancestry: git exited $($ancestorProbe.exit_code)")
            }
        }
    }

    [pscustomobject]@{
        ok = $errors.Count -eq 0
        errors = @($errors)
        actual_head = $actualHead
        object_format = if ($objectFormat.ok) { $objectFormat.format } else { $null }
    }
}

function Get-QiVisionWorkItemScope {
    [CmdletBinding()]
    param([Parameter(Mandatory = $true)][string]$WorkItemPath)

    if (-not (Test-Path -LiteralPath $WorkItemPath -PathType Leaf)) {
        throw "Work Item not found: $WorkItemPath"
    }

    $lines = [System.IO.File]::ReadAllLines(
        [System.IO.Path]::GetFullPath($WorkItemPath),
        [System.Text.Encoding]::UTF8)
    $inWriteSection = $false
    $inYaml = $false
    $current = $null
    $sets = @{
        write_set = [System.Collections.Generic.List[string]]::new()
        read_only = [System.Collections.Generic.List[string]]::new()
        protected = [System.Collections.Generic.List[string]]::new()
    }

    foreach ($line in $lines) {
        if ($line -match '^##\s+4\.\s+') {
            $inWriteSection = $true
            continue
        }
        if ($inWriteSection -and $line -match '^##\s+') {
            break
        }
        if (-not $inWriteSection) {
            continue
        }
        if ($line -match '^```yaml\s*$') {
            $inYaml = $true
            continue
        }
        if ($inYaml -and $line -match '^```\s*$') {
            break
        }
        if (-not $inYaml) {
            continue
        }
        if ($line -match '^\s*(write_set|read_only|protected):\s*$') {
            $current = $Matches[1]
            continue
        }
        if ($null -ne $current -and $line -match '^\s*-\s+(.+?)\s*$') {
            $value = Normalize-QiVisionRepositoryPath -Path $Matches[1]
            if (-not [string]::IsNullOrWhiteSpace($value)) {
                $sets[$current].Add($value)
            }
        }
    }

    if ($sets.write_set.Count -eq 0) {
        throw "Work Item has no parseable write_set in section 4: $WorkItemPath"
    }

    [pscustomobject]@{
        write_set = @($sets.write_set)
        read_only = @($sets.read_only)
        protected = @($sets.protected)
    }
}

function Test-QiVisionPathMatch {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$RepositoryPath,
        [Parameter(Mandatory = $true)][string]$ScopePattern
    )

    $path = Normalize-QiVisionRepositoryPath -Path $RepositoryPath
    $pattern = Normalize-QiVisionRepositoryPath -Path $ScopePattern

    if ($pattern.Contains('*') -or $pattern.Contains('?')) {
        $expression = [regex]::Escape($pattern)
        $expression = $expression.Replace('\*\*', '.*')
        $expression = $expression.Replace('\*', '[^/]*')
        $expression = $expression.Replace('\?', '[^/]')
        return [regex]::IsMatch(
            $path,
            '^' + $expression + '$',
            [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
    }

    return $path.Equals($pattern, [System.StringComparison]::OrdinalIgnoreCase)
}

function Get-QiVisionChangedFiles {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$RepositoryRoot,
        [Parameter(Mandatory = $true)][string]$BaseRef
    )

    $files = [System.Collections.Generic.HashSet[string]]::new(
        [System.StringComparer]::OrdinalIgnoreCase)

    $sources = @(
        @('diff', '--name-only', '--diff-filter=ACMRTUXB', "$BaseRef...HEAD"),
        @('diff', '--name-only', '--diff-filter=ACMRTUXB'),
        @('diff', '--cached', '--name-only', '--diff-filter=ACMRTUXB'),
        @('ls-files', '--others', '--exclude-standard')
    )

    foreach ($arguments in $sources) {
        foreach ($line in (Invoke-QiVisionGit -RepositoryRoot $RepositoryRoot -GitArguments $arguments)) {
            $value = Normalize-QiVisionRepositoryPath -Path ([string]$line)
            if (-not [string]::IsNullOrWhiteSpace($value)) {
                [void]$files.Add($value)
            }
        }
    }

    return @($files | Sort-Object)
}

function Test-QiVisionWorkItemChanges {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string[]]$ChangedFiles,
        [Parameter(Mandatory = $true)]$Scope
    )

    $checks = [System.Collections.Generic.List[object]]::new()
    if ($ChangedFiles.Count -eq 0) {
        $checks.Add((New-QiVisionCheck -Id 'SCOPE-001' -Status 'NOT_VERIFIED' -Message 'No changed files were found relative to the selected base reference.'))
        return @($checks)
    }

    $protectedHits = [System.Collections.Generic.List[string]]::new()
    $outsideHits = [System.Collections.Generic.List[string]]::new()

    foreach ($file in $ChangedFiles) {
        $isProtected = $false
        foreach ($pattern in $Scope.protected) {
            if (Test-QiVisionPathMatch -RepositoryPath $file -ScopePattern $pattern) {
                $isProtected = $true
                $protectedHits.Add($file)
                break
            }
        }
        if ($isProtected) {
            continue
        }

        $isAllowed = $false
        foreach ($pattern in $Scope.write_set) {
            if (Test-QiVisionPathMatch -RepositoryPath $file -ScopePattern $pattern) {
                $isAllowed = $true
                break
            }
        }
        if (-not $isAllowed) {
            $outsideHits.Add($file)
        }
    }

    if ($protectedHits.Count -gt 0) {
        $checks.Add((New-QiVisionCheck -Id 'SCOPE-002' -Status 'BLOCK' -Message ("Protected files changed: " + ($protectedHits -join ', '))))
    }
    else {
        $checks.Add((New-QiVisionCheck -Id 'SCOPE-002' -Status 'PASS' -Message 'No protected path was changed.'))
    }

    if ($outsideHits.Count -gt 0) {
        $checks.Add((New-QiVisionCheck -Id 'SCOPE-003' -Status 'BLOCK' -Message ("Files outside write_set changed: " + ($outsideHits -join ', '))))
    }
    else {
        $checks.Add((New-QiVisionCheck -Id 'SCOPE-003' -Status 'PASS' -Message 'Every changed file is inside write_set.'))
    }

    return @($checks)
}

function Test-QiVisionMarkdown {
    [CmdletBinding()]
    param([Parameter(Mandatory = $true)][string]$RepositoryRoot)

    $errors = [System.Collections.Generic.List[string]]::new()
    $files = @(Get-ChildItem -LiteralPath $RepositoryRoot -Recurse -File -Filter '*.md' | Where-Object {
        $_.FullName -notmatch '[\\/](\.git|out|artifacts)[\\/]'
    })

    foreach ($file in $files) {
        $text = [System.IO.File]::ReadAllText($file.FullName, [System.Text.Encoding]::UTF8)
        $fenceCount = [regex]::Matches($text, '^\s*```', [System.Text.RegularExpressions.RegexOptions]::Multiline).Count
        if (($fenceCount % 2) -ne 0) {
            $errors.Add("Unpaired code fence: $($file.FullName)")
        }

        foreach ($match in [regex]::Matches($text, '\[[^\]]+\]\(([^)]+)\)')) {
            $target = $match.Groups[1].Value.Trim()
            if ($target -match '^(https?://|mailto:|#)') {
                continue
            }
            if ($target.StartsWith('<') -and $target.EndsWith('>')) {
                $target = $target.Substring(1, $target.Length - 2)
            }
            $target = ($target -split '#', 2)[0]
            if ([string]::IsNullOrWhiteSpace($target)) {
                continue
            }
            $decoded = [System.Uri]::UnescapeDataString($target)
            $resolved = [System.IO.Path]::GetFullPath((Join-Path $file.DirectoryName $decoded))
            if (-not (Test-Path -LiteralPath $resolved)) {
                $errors.Add("Broken local link: $($file.FullName) -> $target")
            }
        }
    }

    if ($errors.Count -gt 0) {
        return New-QiVisionCheck -Id 'DOC-001' -Status 'BLOCK' -Message ($errors -join '; ')
    }
    return New-QiVisionCheck -Id 'DOC-001' -Status 'PASS' -Message "$($files.Count) Markdown files have paired fences and resolvable local links."
}

function Test-QiVisionBootstrapIsolation {
    [CmdletBinding()]
    param([Parameter(Mandatory = $true)][string]$RepositoryRoot)

    $violations = [System.Collections.Generic.List[string]]::new()
    $files = @(Get-ChildItem -LiteralPath $RepositoryRoot -Recurse -File | Where-Object {
        $_.FullName -notmatch '[\\/](\.git|out|artifacts|bin|obj)[\\/]' -and
        ($_.Name -eq 'CMakeLists.txt' -or $_.Extension -in @('.cmake', '.csproj', '.props', '.targets'))
    })

    foreach ($file in $files) {
        $text = [System.IO.File]::ReadAllText($file.FullName, [System.Text.Encoding]::UTF8)
        if ($text -match '(?im)^\s*(target_link_libraries|add_dependencies)\s*\(' -or $text -match '(?i)<ProjectReference\b') {
            $relative = $file.FullName.Substring(([System.IO.Path]::GetFullPath($RepositoryRoot)).Length).TrimStart('\\', '/').Replace('\\', '/')
            $violations.Add($relative)
        }
    }

    if ($violations.Count -gt 0) {
        return New-QiVisionCheck -Id 'BOOT-001' -Status 'BLOCK' -Message ("P-002 dependency declarations found in: " + ($violations -join ', '))
    }
    return New-QiVisionCheck -Id 'BOOT-001' -Status 'PASS' -Message "No target_link_libraries, add_dependencies, or ProjectReference declarations were found in $($files.Count) build files."
}

function Test-QiVisionRepositoryLayout {
    [CmdletBinding()]
    param([Parameter(Mandatory = $true)][string]$RepositoryRoot)

    $required = @(
        'contracts/data', 'contracts/platform-protocol', 'contracts/workflow', 'contracts/project-schema', 'contracts/plugin',
        'runtime-cpp/base', 'runtime-cpp/buffer', 'runtime-cpp/workflow-engine', 'runtime-cpp/protocol-server',
        'runtime-cpp/preview-service', 'runtime-cpp/plugin-host', 'runtime-cpp/adapters', 'runtime-cpp/host',
        'studio-dotnet/platform-client', 'studio-dotnet/domain', 'studio-dotnet/shell', 'studio-dotnet/workflow-editor',
        'studio-dotnet/property-editor', 'studio-dotnet/viewer2d', 'studio-dotnet/viewer3d-host',
        'viewer-native/core', 'viewer-native/transport', 'viewer-native/backends',
        'data-services-cpp/artifact-store', 'data-services-cpp/run-store', 'data-services-cpp/recording',
        'data-services-cpp/catalog', 'data-services-cpp/retention',
        'operator/gateway', 'operator/web', 'sdk/cpp', 'sdk/dotnet', 'sdk/c', 'sdk/python',
        'plugins/replay-source', 'plugins/mock-process', 'plugins/result-sink', 'plugins/qivision-algorithm-adapter',
        'tools/qivision-devicectl', 'tests/contract', 'tests/conformance', 'tests/integration',
        'tests/compatibility', 'tests/fault-injection', 'tests/performance', 'packaging'
    )
    $missing = @($required | Where-Object { -not (Test-Path -LiteralPath (Join-Path $RepositoryRoot $_)) })
    if ($missing.Count -gt 0) {
        return New-QiVisionCheck -Id 'LAYOUT-001' -Status 'BLOCK' -Message ("Required repository paths missing: " + ($missing -join ', '))
    }
    return New-QiVisionCheck -Id 'LAYOUT-001' -Status 'PASS' -Message "$($required.Count) required long-term paths are present."
}

function Test-QiVisionWorkItemEvidenceShape {
    [CmdletBinding()]
    param([Parameter(Mandatory = $true)][string]$WorkItemPath)

    $text = [System.IO.File]::ReadAllText($WorkItemPath, [System.Text.Encoding]::UTF8)
    $requiredHeadings = @(
        @{ name = 'section 6 acceptance'; pattern = '(?m)^##\s+6\.' },
        @{ name = 'section 7 required commands'; pattern = '(?m)^##\s+7\.' },
        @{ name = 'section 8 evidence'; pattern = '(?m)^##\s+8\.' },
        @{ name = 'section 9 stop conditions'; pattern = '(?m)^##\s+9\.' },
        @{ name = 'section 10 done checklist'; pattern = '(?m)^##\s+10\.' }
    )
    $missing = @($requiredHeadings | Where-Object { $text -notmatch $_.pattern } | ForEach-Object { $_.name })
    if ($missing.Count -gt 0) {
        return @(
            (New-QiVisionCheck -Id 'EVIDENCE-001' -Status 'BLOCK' -Message ("Work Item evidence sections missing: " + ($missing -join ', '))),
            (New-QiVisionCheck -Id 'EVIDENCE-002' -Status 'NOT_VERIFIED' -Message 'Evidence content requires independent review after the structural defect is fixed.')
        )
    }

    $checks = [System.Collections.Generic.List[object]]::new()
    $checks.Add((New-QiVisionCheck -Id 'EVIDENCE-001' -Status 'PASS' -Message 'Work Item contains acceptance, required-command, evidence, stop-condition, and Done sections.'))
    if ($text -notmatch '(?i)REQUIRED') {
        $checks.Add((New-QiVisionCheck -Id 'EVIDENCE-002' -Status 'BLOCK' -Message 'Work Item does not identify any REQUIRED verification.'))
    }
    else {
        $checks.Add((New-QiVisionCheck -Id 'EVIDENCE-002' -Status 'NOT_VERIFIED' -Message 'Automation verified the evidence contract shape only; an independent Reviewer must compare produced evidence with sections 6-8.'))
    }
    return @($checks)
}

function Invoke-QiVisionEvidenceManifestValidation {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$RepositoryRoot,
        [Parameter(Mandatory = $true)][string]$WorkItemPath,
        [Parameter(Mandatory = $true)][string]$EvidenceManifestPath,
        [Parameter(Mandatory = $true)][string]$ExpectedHead
    )

    $errors = [System.Collections.Generic.List[string]]::new()
    $root = [System.IO.Path]::GetFullPath($RepositoryRoot)
    $manifestFullPath = [System.IO.Path]::GetFullPath($EvidenceManifestPath)
    if (-not $manifestFullPath.StartsWith($root + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) {
        return New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'BLOCK' -Message "Evidence Manifest escapes repository root: $EvidenceManifestPath"
    }
    $manifestRepositoryPath = $manifestFullPath.Substring($root.Length).TrimStart([char]'\', [char]'/').Replace('\', '/')

    # v1 keeps its original checkout-based semantics. For v2, the committed
    # blob is the sole semantic authority. Parse both candidates only to route
    # the unchanged v1 protocol without allowing a committed v2 Manifest to be
    # downgraded by a clean/smudge-filtered checkout.
    $manifestBlob = Get-QiVisionHeadBlob -RepositoryRoot $root -RepositoryPath $manifestRepositoryPath -IncludeBytes
    $headManifest = $null
    $headManifestError = $null
    if ($manifestBlob.ok) {
        try {
            $strictUtf8 = [System.Text.UTF8Encoding]::new($false, $true)
            $headManifestText = $strictUtf8.GetString([byte[]]$manifestBlob.bytes)
            if ($headManifestText.Length -gt 0 -and $headManifestText[0] -eq [char]0xFEFF) {
                $headManifestText = $headManifestText.Substring(1)
            }
            $headManifest = $headManifestText | ConvertFrom-Json
        }
        catch {
            $headManifestError = $_.Exception.Message
        }
    }

    $checkoutManifest = $null
    $checkoutManifestError = $null
    try {
        if (-not (Test-Path -LiteralPath $EvidenceManifestPath -PathType Leaf)) {
            throw "Evidence Manifest not found: $EvidenceManifestPath"
        }
        $checkoutManifest = [System.IO.File]::ReadAllText($EvidenceManifestPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
    }
    catch {
        $checkoutManifestError = $_.Exception.Message
    }

    $headSchemaVersion = if ($null -ne $headManifest -and @($headManifest.PSObject.Properties.Name) -contains 'schema_version') {
        [string]$headManifest.schema_version
    }
    else { $null }
    $checkoutSchemaVersion = if ($null -ne $checkoutManifest -and @($checkoutManifest.PSObject.Properties.Name) -contains 'schema_version') {
        [string]$checkoutManifest.schema_version
    }
    else { $null }

    if ($headSchemaVersion -eq 'qivision.evidence-manifest/2') {
        if (-not $manifestBlob.ok) {
            return New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'BLOCK' -Message "Evidence Manifest HEAD blob cannot be read: $($manifestBlob.error)"
        }
        if ($null -ne $headManifestError) {
            return New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'BLOCK' -Message "Evidence Manifest HEAD blob is not strict UTF-8 JSON: $headManifestError"
        }
        $manifest = $headManifest
    }
    elseif ($checkoutSchemaVersion -eq 'qivision.evidence-manifest/1') {
        $manifest = $checkoutManifest
    }
    elseif ($headSchemaVersion -eq 'qivision.evidence-manifest/1') {
        if ($null -ne $checkoutManifestError) {
            return New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'BLOCK' -Message "Evidence Manifest is not valid JSON: $checkoutManifestError"
        }
        $manifest = $checkoutManifest
    }
    else {
        if (-not $manifestBlob.ok) {
            return New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'BLOCK' -Message "Evidence Manifest HEAD blob cannot be read: $($manifestBlob.error)"
        }
        if ($null -ne $headManifestError) {
            return New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'BLOCK' -Message "Evidence Manifest HEAD blob is not strict UTF-8 JSON: $headManifestError"
        }
        $manifest = $headManifest
    }

    $propertyNames = @($manifest.PSObject.Properties.Name)
    if ($propertyNames -notcontains 'schema_version') {
        return New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'BLOCK' -Message 'missing property schema_version'
    }

    $schemaVersion = [string]$manifest.schema_version
    $isV1 = $schemaVersion -eq 'qivision.evidence-manifest/1'
    $isV2 = $schemaVersion -eq 'qivision.evidence-manifest/2'
    if (-not $isV1 -and -not $isV2) {
        return New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'BLOCK' -Message "unsupported schema_version $schemaVersion"
    }

    $requiredProperties = if ($isV1) {
        @('schema_version', 'work_item', 'builder_commit', 'artifacts', 'required_checks', 'acceptance')
    }
    else {
        @('schema_version', 'work_item', 'audited_commit', 'artifacts', 'required_checks', 'acceptance')
    }
    foreach ($name in $requiredProperties) {
        if ($propertyNames -notcontains $name) {
            $errors.Add("missing property $name")
        }
    }
    if ($isV2) {
        $unexpectedProperties = @($propertyNames | Where-Object { $requiredProperties -cnotcontains $_ })
        if ($unexpectedProperties.Count -gt 0) {
            $errors.Add("v2 does not allow additional top-level properties: $($unexpectedProperties -join ', ')")
        }
    }
    if ($errors.Count -gt 0) {
        return New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'BLOCK' -Message ($errors -join '; ')
    }

    if ($isV1 -and [string]$manifest.builder_commit -ne $ExpectedHead) {
        $errors.Add("builder_commit does not match audited HEAD $ExpectedHead")
    }

    $workItemText = [System.IO.File]::ReadAllText($WorkItemPath, [System.Text.Encoding]::UTF8)
    $workItemIdMatch = [regex]::Match($workItemText, '(?m)^\|\s*Work Item\s*\|\s*`([^`]+)`\s*\|')
    if ($workItemIdMatch.Success -and [string]$manifest.work_item -ne $workItemIdMatch.Groups[1].Value) {
        $errors.Add("manifest work_item does not match $($workItemIdMatch.Groups[1].Value)")
    }
    elseif ($isV2 -and -not $workItemIdMatch.Success) {
        $errors.Add('v2 Work Item table does not contain a parseable Work Item ID')
    }

    $envelopeRoot = $null
    $canonicalManifestPath = $null
    if ($isV2) {
        $workItemId = [string]$manifest.work_item
        if ($workItemId -cnotmatch '^WI(?:-[A-Z0-9]+)+$') {
            $errors.Add("v2 work_item is not a canonical uppercase identifier: $workItemId")
        }
        else {
            $envelopeRoot = "artifacts/evidence/$workItemId"
            $canonicalManifestPath = "$envelopeRoot/evidence-manifest.json"
        }

        $auditedCommit = [string]$manifest.audited_commit
        $relation = Test-QiVisionV2CommitRelation -RepositoryRoot $root -AuditedCommit $auditedCommit -ExpectedHead $ExpectedHead
        foreach ($relationError in $relation.errors) {
            $errors.Add([string]$relationError)
        }
        $actualHead = $relation.actual_head
        if ($relation.ok -and $null -ne $envelopeRoot) {
                    $rangeCommits = @(Invoke-QiVisionGit -RepositoryRoot $root -GitArguments @('rev-list', '--reverse', "$auditedCommit..$actualHead"))
                    $envelopeChanges = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
                    foreach ($rangeCommit in $rangeCommits) {
                        $parentLine = [string](Invoke-QiVisionGit -RepositoryRoot $root -GitArguments @('rev-list', '--parents', '-n', '1', ([string]$rangeCommit)) | Select-Object -First 1)
                        if (($parentLine -split '\s+').Count -ne 2) {
                            $errors.Add("evidence envelope commit must have exactly one parent: $rangeCommit")
                            continue
                        }
                        foreach ($changedLine in (Invoke-QiVisionGit -RepositoryRoot $root -GitArguments @('diff-tree', '--no-commit-id', '--name-only', '-r', '--no-renames', ([string]$rangeCommit), '--'))) {
                            $changedPath = Normalize-QiVisionRepositoryPath -Path ([string]$changedLine)
                            if (-not [string]::IsNullOrWhiteSpace($changedPath)) {
                                [void]$envelopeChanges.Add($changedPath)
                            }
                        }
                    }
                    $outsideEnvelope = @($envelopeChanges | Where-Object {
                        $changedPath = Normalize-QiVisionRepositoryPath -Path ([string]$_)
                        -not $changedPath.StartsWith($envelopeRoot + '/', [System.StringComparison]::Ordinal)
                    })
                    if ($outsideEnvelope.Count -gt 0) {
                        $errors.Add("audited_commit..HEAD history touches paths outside $envelopeRoot/: $($outsideEnvelope -join ', ')")
                    }
                    if (-not $envelopeChanges.Contains($canonicalManifestPath)) {
                        $errors.Add("audited_commit..HEAD does not add or change the canonical Manifest $canonicalManifestPath")
                    }
        }

        if ($null -ne $canonicalManifestPath -and $manifestRepositoryPath -cne $canonicalManifestPath) {
            $errors.Add("v2 Manifest must use canonical path $canonicalManifestPath")
        }
        $manifestDiff = Invoke-QiVisionGitProbe -RepositoryRoot $root -GitArguments @('diff', '--quiet', 'HEAD', '--', ":(literal)$manifestRepositoryPath")
        if ($manifestDiff.exit_code -ne 0) {
            $errors.Add("v2 Manifest does not match HEAD after Git attribute filtering: $manifestRepositoryPath")
        }

        $statusLines = @(Invoke-QiVisionGit -RepositoryRoot $root -GitArguments @('status', '--porcelain', '--untracked-files=all'))
        if ($statusLines.Count -gt 0) {
            $errors.Add("v2 requires a clean worktree: $($statusLines -join '; ')")
        }
    }

    $artifactIds = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
    $artifactPaths = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
    $artifacts = @($manifest.artifacts)
    if ($artifacts.Count -eq 0) {
        $errors.Add('artifacts must not be empty')
    }
    foreach ($artifact in $artifacts) {
        $names = @($artifact.PSObject.Properties.Name)
        if ($names -notcontains 'id' -or $names -notcontains 'path' -or $names -notcontains 'sha256') {
            $errors.Add('each artifact requires id, path, and sha256')
            continue
        }
        $id = [string]$artifact.id
        if ([string]::IsNullOrWhiteSpace($id) -or -not $artifactIds.Add($id)) {
            $errors.Add("duplicate or empty artifact id $id")
        }
        $path = [string]$artifact.path
        if ([System.IO.Path]::IsPathRooted($path)) {
            $errors.Add("artifact path must be repository-relative: $path")
            continue
        }
        if ($isV2) {
            $normalizedArtifactPath = Normalize-QiVisionRepositoryPath -Path $path
            if ($path -cne $normalizedArtifactPath) {
                $errors.Add("v2 artifact path must use canonical repository syntax: $path")
                continue
            }
            if ($null -ne $envelopeRoot -and -not $path.StartsWith($envelopeRoot + '/', [System.StringComparison]::Ordinal)) {
                $errors.Add("v2 artifact is outside derived envelope root $envelopeRoot/: $path")
            }
            if ($null -ne $canonicalManifestPath -and $path -ceq $canonicalManifestPath) {
                $errors.Add("v2 Manifest cannot list itself as an artifact: $path")
                continue
            }
            if (-not $artifactPaths.Add($path)) {
                $errors.Add("duplicate artifact path $path")
            }
            if ([string]$artifact.sha256 -cnotmatch '^[0-9A-F]{64}$') {
                $errors.Add("v2 artifact sha256 must be 64 uppercase hexadecimal characters: $path")
            }
        }
        $resolved = [System.IO.Path]::GetFullPath((Join-Path $root $path))
        if (-not $resolved.StartsWith($root + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) {
            $errors.Add("artifact escapes repository root: $path")
            continue
        }
        if ($isV2) {
            $artifactBlob = Get-QiVisionHeadBlob -RepositoryRoot $root -RepositoryPath $path
            if (-not $artifactBlob.ok) {
                $errors.Add("v2 artifact HEAD blob cannot be read: $path ($($artifactBlob.error))")
                continue
            }
            $artifactDiff = Invoke-QiVisionGitProbe -RepositoryRoot $root -GitArguments @('diff', '--quiet', 'HEAD', '--', ":(literal)$path")
            if ($artifactDiff.exit_code -ne 0) {
                $errors.Add("v2 artifact does not match HEAD after Git attribute filtering: $path")
            }
        }
        $actualHash = if ($isV2) {
            [string]$artifactBlob.sha256
        }
        else {
            if (-not (Test-Path -LiteralPath $resolved -PathType Leaf)) {
                $errors.Add("artifact not found: $path")
                continue
            }
            (Get-FileHash -LiteralPath $resolved -Algorithm SHA256).Hash
        }
        if ($actualHash -ne ([string]$artifact.sha256).ToUpperInvariant()) {
            $errors.Add("artifact hash mismatch: $path")
        }
    }

    $validStatuses = @('PASS', 'BLOCK', 'NOT_VERIFIED')
    $requiredChecks = @($manifest.required_checks)
    $acceptance = @($manifest.acceptance)
    $section7 = [regex]::Match($workItemText, '(?ms)^##\s+7\..*?(?=^##\s+8\.)').Value
    $requiredLineCount = @($section7 -split "`r?`n" | Where-Object { $_ -notmatch '^\s*#' -and $_ -match '(?i)REQUIRED' }).Count
    if ($requiredChecks.Count -lt $requiredLineCount) {
        $errors.Add("required_checks count $($requiredChecks.Count) is smaller than $requiredLineCount REQUIRED lines in Work Item section 7")
    }
    $section6 = [regex]::Match($workItemText, '(?ms)^##\s+6\..*?(?=^##\s+7\.)').Value
    $acceptanceCount = [regex]::Matches($section6, '(?m)^\s*\d+\.\s+').Count
    if ($acceptance.Count -lt $acceptanceCount) {
        $errors.Add("acceptance count $($acceptance.Count) is smaller than $acceptanceCount numbered items in Work Item section 6")
    }

    foreach ($entry in @($requiredChecks) + @($acceptance)) {
        $names = @($entry.PSObject.Properties.Name)
        if ($names -notcontains 'id' -or $names -notcontains 'status') {
            $errors.Add('each required_checks/acceptance entry requires id and status')
            continue
        }
        $status = [string]$entry.status
        if ($validStatuses -notcontains $status) {
            $errors.Add("invalid evidence status $status for $($entry.id)")
            continue
        }
        if ($status -eq 'PASS') {
            if ($names -notcontains 'evidence_ids' -or @($entry.evidence_ids).Count -eq 0) {
                $errors.Add("PASS entry $($entry.id) has no evidence_ids")
            }
            else {
                foreach ($evidenceId in @($entry.evidence_ids)) {
                    if (-not $artifactIds.Contains([string]$evidenceId)) {
                        $errors.Add("entry $($entry.id) references unknown evidence id $evidenceId")
                    }
                }
            }
            if ($names -contains 'kind' -and [string]$entry.kind -eq 'command') {
                if ($names -notcontains 'command' -or [string]::IsNullOrWhiteSpace([string]$entry.command)) {
                    $errors.Add("command PASS entry $($entry.id) has no command")
                }
                $parsedExitCode = -1
                $hasZeroExit = $names -contains 'exit_code' -and [int]::TryParse([string]$entry.exit_code, [ref]$parsedExitCode) -and $parsedExitCode -eq 0
                if (-not $hasZeroExit) {
                    $errors.Add("command PASS entry $($entry.id) does not have exit_code 0")
                }
            }
        }
        elseif ($names -notcontains 'reason' -or [string]::IsNullOrWhiteSpace([string]$entry.reason)) {
            $errors.Add("$status entry $($entry.id) requires a reason")
        }
    }

    if ($errors.Count -gt 0) {
        return New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'BLOCK' -Message ($errors -join '; ')
    }
    if ($isV2) {
        return New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'PASS' -Message "$($artifacts.Count) tracked artifacts, $($requiredChecks.Count) required checks, and $($acceptance.Count) acceptance mappings are hash-bound to audited commit $($manifest.audited_commit) in a path-confined evidence envelope."
    }
    return New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'PASS' -Message "$($artifacts.Count) artifacts, $($requiredChecks.Count) required checks, and $($acceptance.Count) acceptance mappings are complete and hash-bound to audited HEAD."
}

function Test-QiVisionEvidenceManifest {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$RepositoryRoot,
        [Parameter(Mandatory = $true)][string]$WorkItemPath,
        [Parameter(Mandatory = $true)][string]$EvidenceManifestPath,
        [Parameter(Mandatory = $true)][string]$ExpectedHead
    )

    try {
        return Invoke-QiVisionEvidenceManifestValidation @PSBoundParameters
    }
    catch {
        return New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'BLOCK' -Message ("Evidence Manifest validation failed closed: " + $_.Exception.Message)
    }
}

function Invoke-QiVisionBootstrapBuild {
    [CmdletBinding()]
    param([Parameter(Mandatory = $true)][string]$RepositoryRoot)

    if ($env:OS -eq 'Windows_NT') {
        $script = Join-Path $RepositoryRoot 'ci\windows-bootstrap.ps1'
        $command = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$script`""
        $output = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $script 2>&1)
    }
    else {
        $script = Join-Path $RepositoryRoot 'ci/linux-bootstrap.sh'
        $command = "bash $script"
        $output = @(& bash $script 2>&1)
    }
    $exitCode = $LASTEXITCODE
    [pscustomobject]@{
        command   = $command
        exit_code = $exitCode
        output    = @($output | ForEach-Object { [string]$_ })
    }
}

function Invoke-QiVisionGovernanceCheck {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$RepositoryRoot,
        [string]$BaseRef,
        [string]$WorkItemPath,
        [string]$EvidenceManifestPath,
        [switch]$EnforceBootstrapIsolation,
        [switch]$RunBuild
    )

    $root = [System.IO.Path]::GetFullPath($RepositoryRoot)
    if (-not (Test-Path -LiteralPath (Join-Path $root '.git'))) {
        throw "Not a Git repository/worktree: $root"
    }

    $checks = [System.Collections.Generic.List[object]]::new()
    $checks.Add((Test-QiVisionRepositoryLayout -RepositoryRoot $root))
    $checks.Add((Test-QiVisionMarkdown -RepositoryRoot $root))
    if ($EnforceBootstrapIsolation) {
        $checks.Add((Test-QiVisionBootstrapIsolation -RepositoryRoot $root))
    }

    $changedFiles = @()
    $scope = $null
    $resolvedWorkItem = $null
    if (-not [string]::IsNullOrWhiteSpace($WorkItemPath)) {
        $resolvedWorkItem = if ([System.IO.Path]::IsPathRooted($WorkItemPath)) { $WorkItemPath } else { Join-Path $root $WorkItemPath }
        if ([string]::IsNullOrWhiteSpace($BaseRef)) {
            throw 'BaseRef is required when WorkItemPath is supplied.'
        }
        $scope = Get-QiVisionWorkItemScope -WorkItemPath $resolvedWorkItem
        $changedFiles = @(Get-QiVisionChangedFiles -RepositoryRoot $root -BaseRef $BaseRef)
        foreach ($check in (Test-QiVisionWorkItemChanges -ChangedFiles $changedFiles -Scope $scope)) {
            $checks.Add($check)
        }
        foreach ($check in (Test-QiVisionWorkItemEvidenceShape -WorkItemPath $resolvedWorkItem)) {
            $checks.Add($check)
        }
        if ([string]::IsNullOrWhiteSpace($EvidenceManifestPath)) {
            $checks.Add((New-QiVisionCheck -Id 'EVIDENCE-003' -Status 'NOT_VERIFIED' -Message 'No Evidence Manifest was supplied; artifact hashes, required checks, and acceptance mappings were not mechanically verified.'))
        }
        else {
            $resolvedEvidenceManifest = if ([System.IO.Path]::IsPathRooted($EvidenceManifestPath)) { $EvidenceManifestPath } else { Join-Path $root $EvidenceManifestPath }
            $expectedHead = (Invoke-QiVisionGit -RepositoryRoot $root -GitArguments @('rev-parse', 'HEAD') | Select-Object -First 1)
            $checks.Add((Test-QiVisionEvidenceManifest -RepositoryRoot $root -WorkItemPath $resolvedWorkItem -EvidenceManifestPath $resolvedEvidenceManifest -ExpectedHead $expectedHead))
        }
    }

    $build = $null
    if ($RunBuild) {
        $build = Invoke-QiVisionBootstrapBuild -RepositoryRoot $root
        if ($build.exit_code -eq 0) {
            $checks.Add((New-QiVisionCheck -Id 'BUILD-001' -Status 'PASS' -Message "Bootstrap build passed: $($build.command)"))
        }
        else {
            $checks.Add((New-QiVisionCheck -Id 'BUILD-001' -Status 'BLOCK' -Message "Bootstrap build failed with exit code $($build.exit_code): $($build.command)"))
        }
    }
    else {
        $checks.Add((New-QiVisionCheck -Id 'BUILD-001' -Status 'NOT_VERIFIED' -Message 'Build was not requested for this invocation.'))
    }

    $branch = (Invoke-QiVisionGit -RepositoryRoot $root -GitArguments @('branch', '--show-current') | Select-Object -First 1)
    $head = (Invoke-QiVisionGit -RepositoryRoot $root -GitArguments @('rev-parse', 'HEAD') | Select-Object -First 1)
    $statusLines = @(Invoke-QiVisionGit -RepositoryRoot $root -GitArguments @('status', '--porcelain'))
    if ($statusLines.Count -eq 0) {
        $checks.Add((New-QiVisionCheck -Id 'GIT-001' -Status 'PASS' -Message 'Working tree is clean.'))
    }
    else {
        $checks.Add((New-QiVisionCheck -Id 'GIT-001' -Status 'BLOCK' -Message ("Working tree has uncommitted changes: " + ($statusLines -join '; '))))
    }

    $blockCount = @($checks | Where-Object { $_.status -eq 'BLOCK' }).Count
    $notVerifiedCount = @($checks | Where-Object { $_.status -eq 'NOT_VERIFIED' }).Count
    $overall = if ($blockCount -gt 0) { 'BLOCK' } elseif ($notVerifiedCount -gt 0) { 'NOT_VERIFIED' } else { 'PASS' }

    [pscustomobject]@{
        schema_version = 'qivision.integrator-review/1'
        generated_utc  = [DateTime]::UtcNow.ToString('o')
        repository     = $root
        branch         = [string]$branch
        head           = [string]$head
        base_ref       = $BaseRef
        work_item      = $resolvedWorkItem
        overall        = $overall
        checks         = @($checks)
        changed_files  = @($changedFiles)
        scope          = $scope
        evidence_manifest = $EvidenceManifestPath
        build          = $build
    }
}

Export-ModuleMember -Function @(
    'Get-QiVisionWorkItemScope',
    'Test-QiVisionPathMatch',
    'Get-QiVisionChangedFiles',
    'Test-QiVisionWorkItemChanges',
    'Test-QiVisionMarkdown',
    'Test-QiVisionBootstrapIsolation',
    'Test-QiVisionRepositoryLayout',
    'Test-QiVisionWorkItemEvidenceShape',
    'Test-QiVisionV2CommitRelation',
    'Test-QiVisionEvidenceManifest',
    'Invoke-QiVisionGovernanceCheck'
)
