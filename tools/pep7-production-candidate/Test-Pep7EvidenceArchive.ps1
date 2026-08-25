[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ArchivePath,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9a-f]{64}$')]
    [string]$ExpectedSha256
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-Sha256([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
function Require([bool]$Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
function Read-CapturedJson([string]$Root, [string]$Relative) {
    $capture = Get-Content -LiteralPath (Join-Path $Root $Relative) -Raw -Encoding utf8 | ConvertFrom-Json
    Require ([int]$capture.exit_code -eq 0) "Captured command did not succeed: $Relative"
    Require (-not [string]::IsNullOrWhiteSpace([string]$capture.stdout)) "Captured command has no machine output: $Relative"
    return ([string]$capture.stdout | ConvertFrom-Json)
}
function Test-SpkiSignature([object]$Key, [string]$Algorithm, [byte[]]$Data, [byte[]]$Signature) {
    $spki = [Convert]::FromBase64String([string]$Key.public_key_base64)
    $read = 0
    if ($Algorithm -eq 'ecdsa-p256-sha256') {
        $algorithm = [Security.Cryptography.ECDsa]::Create()
        try {
            $algorithm.ImportSubjectPublicKeyInfo($spki, [ref]$read)
            return $read -eq $spki.Length -and $algorithm.VerifyData($Data, $Signature, [Security.Cryptography.HashAlgorithmName]::SHA256)
        } finally { $algorithm.Dispose() }
    }
    if ($Algorithm -eq 'rsa-pkcs1-sha256') {
        $algorithm = [Security.Cryptography.RSA]::Create()
        try {
            $algorithm.ImportSubjectPublicKeyInfo($spki, [ref]$read)
            return $read -eq $spki.Length -and $algorithm.VerifyData($Data, $Signature, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
        } finally { $algorithm.Dispose() }
    }
    return $false
}

$archive = [IO.Path]::GetFullPath($ArchivePath)
Require (Test-Path -LiteralPath $archive -PathType Leaf) 'Evidence archive is missing.'
Require ((Get-Sha256 $archive) -eq $ExpectedSha256) 'Evidence archive outer SHA-256 mismatch.'
$temporary = Join-Path ([IO.Path]::GetTempPath()) ('qivision-pep7-evidence-verify-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $temporary | Out-Null
try {
    Expand-Archive -LiteralPath $archive -DestinationPath $temporary
    $manifestPath = Join-Path $temporary 'evidence-pack.json'
    Require (Test-Path -LiteralPath $manifestPath -PathType Leaf) 'Evidence Pack manifest is missing.'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding utf8 | ConvertFrom-Json
    Require ($manifest.schema -eq 'qivision.pep7-production-candidate-evidence-pack/v1') 'Evidence Pack schema is unsupported.'

    $actual = @(
        Get-ChildItem -LiteralPath $temporary -Recurse -File |
            Where-Object Name -NE 'evidence-pack.json' |
            ForEach-Object {
                [ordered]@{
                    path=$_.FullName.Substring($temporary.Length).TrimStart('\').Replace('\','/')
                    size=$_.Length
                    sha256=Get-Sha256 $_.FullName
                }
            } | Sort-Object path
    )
    $declared = @($manifest.files | ForEach-Object { [ordered]@{ path=$_.path; size=[long]$_.size; sha256=$_.sha256 } })
    Require (($actual | ConvertTo-Json -Depth 4 -Compress) -eq ($declared | ConvertTo-Json -Depth 4 -Compress)) 'Evidence Pack inventory is incomplete or has a digest mismatch.'

    $required = @(
        $manifest.source_archive_file,
        $manifest.source_bundle_file,
        'build-input/manifest.json','build-profile.json','toolchain-closure.json','build-provenance.json',
        'formal-export/distribution-manifest.json','formal-export/signature-envelope.json',
        'publication-binding.json','trust-root.json','build-record-view.json',
        'launcher-stdout.txt','launcher-stderr.txt','production-candidate-summary.json',
        'self-contained-build.json','windows-delivery-evidence.json',
        'installed-formal-flow/installed-formal-flow.json',
        'installed-formal-flow/cli-create.json','installed-formal-flow/cli-open.json',
        'installed-formal-flow/cli-derive.json','installed-formal-flow/cli-record.json',
        'installed-formal-flow/cli-publish.json','installed-formal-flow/cli-export.json',
        'installed-formal-flow/trust-bootstrap.json','installed-formal-flow/trust-status.json',
        'installed-formal-flow/product-install.json','installed-formal-flow/product-activate.json',
        'installed-formal-flow/launcher.json','installed-formal-flow/installed-lifecycle-inventory.json',
        'installed-formal-flow/input-tool.json',
        'installed-formal-flow/formal-inputs-evidence/production-host-profile.json',
        'installed-formal-flow/formal-inputs-evidence/build-profile.json',
        'installed-formal-flow/formal-inputs-evidence/toolchain-closure.json',
        'installed-formal-flow/formal-inputs-evidence/trust-root.json',
        'installed-formal-flow/formal-inputs-evidence/profile-signer-pin.json',
        'installed-formal-flow/formal-inputs-evidence/installed-production-launch-policy.json',
        'installer-logs/certificate-store-before.txt','installer-logs/certificate-store-after.txt',
        'installer-logs/private-key-containers-before.txt','installer-logs/private-key-containers-after.txt',
        'installer-logs/qivision-pep-authoring-1.0.0-package-manifest.json',
        'installer-logs/qivision-pep-authoring-2.0.0-package-manifest.json',
        'installer-logs/qivision-pep-authoring-2.0.0-rollback-package-manifest.json',
        'installer-logs/qivision-product-lifecycle-kit-1.0.0-package-manifest.json',
        'installer-logs/qivision-product-lifecycle-kit-2.0.0-package-manifest.json',
        'installer-logs/qivision-product-lifecycle-kit-2.0.0-rollback-package-manifest.json',
        'installer-logs/qivision-pep-authoring-behavior-v1.json',
        'installer-logs/qivision-pep-authoring-behavior-v2.json',
        'installer-logs/qivision-pep-authoring-behavior-failed-rollback.json',
        'installer-logs/qivision-pep-authoring-behavior-successful-rollback.json',
        'installer-logs/qivision-product-lifecycle-kit-behavior-v1.json',
        'installer-logs/qivision-product-lifecycle-kit-behavior-v2.json',
        'installer-logs/qivision-product-lifecycle-kit-behavior-failed-rollback.json',
        'installer-logs/qivision-product-lifecycle-kit-behavior-successful-rollback.json'
    )
    foreach ($relative in $required) { Require (Test-Path -LiteralPath (Join-Path $temporary $relative) -PathType Leaf) "Required evidence is missing: $relative" }
    Require ($manifest.source_commit -match '^[0-9a-f]{40}$') 'Evidence Pack source commit is malformed.'
    Require ($manifest.source_archive_file -eq "source-$($manifest.source_commit).zip") 'Source archive name does not bind the exact source commit.'
    Require ((Get-Sha256 (Join-Path $temporary $manifest.source_archive_file)) -eq $manifest.source_archive_sha256) 'Source archive digest mismatch.'
    $bundlePath = Join-Path $temporary $manifest.source_bundle_file
    Require ((Get-Sha256 $bundlePath) -eq $manifest.source_bundle_sha256) 'Source Git bundle digest mismatch.'
    & git bundle verify $bundlePath | Out-Null
    Require ($LASTEXITCODE -eq 0) 'Source Git bundle is invalid.'
    $bundleRepository = Join-Path $temporary 'bundle-repository'
    & git clone --quiet --no-checkout $bundlePath $bundleRepository
    Require ($LASTEXITCODE -eq 0) 'Source Git bundle cannot be cloned.'
    $bundledCommit = (& git -C $bundleRepository rev-parse "$($manifest.source_commit)^{commit}").Trim()
    Require ($LASTEXITCODE -eq 0 -and $bundledCommit -eq $manifest.source_commit) 'Git bundle does not contain the declared source commit.'
    $rebuiltArchive = Join-Path $temporary 'source-from-bundle.zip'
    & git -C $bundleRepository archive --format=zip --output=$rebuiltArchive $manifest.source_commit
    Require ($LASTEXITCODE -eq 0 -and (Get-Sha256 $rebuiltArchive) -eq $manifest.source_archive_sha256) 'Source archive does not reproduce from the bundled commit tree.'

    Require ([int]$manifest.test_programs -eq 25) 'The closed formal test program count is not 25.'
    $testProjects = @($manifest.test_projects)
    Require ($testProjects.Count -eq 25) 'The Evidence Pack does not describe exactly 25 test projects.'
    $testProjectPaths = @($testProjects | ForEach-Object { [string]$_.path })
    Require ((@($testProjectPaths | Sort-Object -Unique)).Count -eq 25) 'The Evidence Pack contains duplicate test project paths.'
    foreach ($project in $testProjects) {
        Require ([string]$project.path -match '^(pep-dotnet/tests|product-dotnet/[^/]+/tests)/.+\.csproj$') "Test project path is outside the closed test roots: $($project.path)"
        Require ([long]$project.size -gt 0) "Test project size is invalid: $($project.path)"
        Require ([string]$project.sha256 -match '^[0-9a-f]{64}$') "Test project digest is invalid: $($project.path)"
    }
    $sourceCheck = Join-Path $temporary 'source-check'
    New-Item -ItemType Directory -Force -Path $sourceCheck | Out-Null
    Expand-Archive -LiteralPath (Join-Path $temporary $manifest.source_archive_file) -DestinationPath $sourceCheck
    $closedTestManifestPath = Join-Path $sourceCheck 'tools/pep7-production-candidate/test-program-manifest.json'
    Require (Test-Path -LiteralPath $closedTestManifestPath -PathType Leaf) 'The committed test program manifest is absent from the source archive.'
    Require ((Get-Sha256 $closedTestManifestPath) -eq $manifest.test_program_manifest_sha256) 'The committed test program manifest digest is not reproducible.'
    $closedTestManifest = Get-Content -LiteralPath $closedTestManifestPath -Raw -Encoding utf8 | ConvertFrom-Json
    Require ($closedTestManifest.schema -eq 'qivision.pep7-test-program-manifest/v1') 'The committed test program manifest schema is unsupported.'
    $closedPaths = @($closedTestManifest.projects | Sort-Object -Unique)
    Require (($closedPaths -join "`n") -eq ((@($testProjectPaths | Sort-Object -Unique)) -join "`n")) 'Evidence test projects differ from the committed closed manifest.'
    foreach ($project in $testProjects) {
        $sourceProject = Join-Path $sourceCheck ([string]$project.path)
        Require (Test-Path -LiteralPath $sourceProject -PathType Leaf) "Test project is missing from the source archive: $($project.path)"
        Require ((Get-Item -LiteralPath $sourceProject).Length -eq [long]$project.size) "Test project size differs from the source archive: $($project.path)"
        Require ((Get-Sha256 $sourceProject) -eq [string]$project.sha256) "Test project digest differs from the source archive: $($project.path)"
    }

    $summary = Get-Content -LiteralPath (Join-Path $temporary 'production-candidate-summary.json') -Raw -Encoding utf8 | ConvertFrom-Json
    Require (('sha256:' + (Get-Sha256 (Join-Path $temporary 'build-input/manifest.json'))) -eq $summary.build_input_digest) 'Build Input identity is not reproducible.'
    Require (('sha256:' + (Get-Sha256 (Join-Path $temporary 'build-profile.json'))) -eq $summary.build_profile_digest) 'Build Profile identity is not reproducible.'
    $profile = Get-Content -LiteralPath (Join-Path $temporary 'build-profile.json') -Raw -Encoding utf8 | ConvertFrom-Json
    Require (('sha256:' + (Get-Sha256 (Join-Path $temporary 'toolchain-closure.json'))) -eq $profile.toolchain.closure_digest) 'Toolchain closure is not bound by the Build Profile.'
    Require (('sha256:' + (Get-Sha256 (Join-Path $temporary 'formal-export/distribution-manifest.json'))) -eq $summary.distribution_manifest_digest) 'Distribution Manifest identity mismatch.'
    $envelope = Get-Content -LiteralPath (Join-Path $temporary 'formal-export/signature-envelope.json') -Raw -Encoding utf8 | ConvertFrom-Json
    Require ($envelope.signed_projection.digest -eq $summary.distribution_manifest_digest) 'Signature Envelope does not bind the Distribution Manifest.'
    $formalTrustRoot = Get-Content -LiteralPath (Join-Path $temporary 'trust-root.json') -Raw -Encoding utf8 | ConvertFrom-Json
    Require ($formalTrustRoot.trust_domain -eq $envelope.trust_domain -and [long]$formalTrustRoot.root_generation -eq [long]$envelope.root_generation) 'Signature Envelope trust identity differs from its archived Trust Root.'
    $targetsRole = @($formalTrustRoot.roles | Where-Object role -eq 'targets')
    Require ($targetsRole.Count -eq 1) 'Archived Trust Root has no unique targets role.'
    $authorizedKeys = @($targetsRole[0].key_ids)
    $verifiedKeys = @()
    $manifestBytes = [IO.File]::ReadAllBytes((Join-Path $temporary 'formal-export/distribution-manifest.json'))
    foreach ($signature in @($envelope.signatures | Where-Object role -eq 'targets')) {
        if ($signature.key_id -notin $authorizedKeys -or $signature.key_id -in $verifiedKeys) { continue }
        $key = @($formalTrustRoot.keys | Where-Object { $_.key_id -eq $signature.key_id -and $_.status -eq 'active' })
        Require ($key.Count -eq 1 -and $key[0].algorithm -eq $signature.algorithm) "Targets signature key is not active or algorithm-bound: $($signature.key_id)"
        $signatureBytes = [Convert]::FromBase64String([string]$signature.signature_base64)
        Require (Test-SpkiSignature $key[0] ([string]$signature.algorithm) $manifestBytes $signatureBytes) "Targets signature failed cryptographic verification: $($signature.key_id)"
        $verifiedKeys += [string]$signature.key_id
    }
    Require ($verifiedKeys.Count -ge [int]$targetsRole[0].threshold) 'Distribution signatures do not satisfy the archived targets threshold.'
    $binding = Get-Content -LiteralPath (Join-Path $temporary 'publication-binding.json') -Raw -Encoding utf8 | ConvertFrom-Json
    Require ($binding.candidate_id -eq $summary.candidate_id -and $binding.distribution_id -eq $summary.distribution_id -and $binding.publication_id -eq $summary.publication_id) 'Publication binding identity disagrees with the production summary.'
    $ready = Get-Content -LiteralPath (Join-Path $temporary 'launcher-stdout.txt') -Raw -Encoding utf8
    Require ($ready.Contains('"schema":"qivision.product-ready/v1"') -and $ready.Contains('"status":"started_and_verified"')) 'Lifecycle launcher readiness evidence is absent.'

    $installedFlow = Get-Content -LiteralPath (Join-Path $temporary 'installed-formal-flow/installed-formal-flow.json') -Raw -Encoding utf8 | ConvertFrom-Json
    Require ($installedFlow.schema -eq 'qivision.pep7-installed-formal-flow/v1') 'Installed formal-flow evidence schema is unsupported.'
    Require ($installedFlow.package_only_executables -eq $true) 'Installed formal flow did not use package-only executables.'
    Require ($installedFlow.signer_removed_before_launch -eq $true) 'Acceptance signer removal before launch is not proven.'
    Require ($installedFlow.forge_profile_and_export_removed_before_launch -eq $true) 'Forge inputs and export removal before launch is not proven.'
    Require ($installedFlow.ready_protocol -eq 'qivision.product-ready/v1') 'Installed product readiness protocol is not the approved v1 protocol.'
    Require ($installedFlow.product_id -eq 'qivision.reference-product') 'Installed Reference Product identity is wrong.'
    foreach ($capture in @(
        'cli-create.json','cli-open.json','cli-derive.json','cli-record.json','cli-publish.json','cli-export.json',
        'trust-bootstrap.json','trust-status.json','product-install.json','product-activate.json','launcher.json','input-tool.json')) {
        $wrapper = Get-Content -LiteralPath (Join-Path $temporary ('installed-formal-flow/' + $capture)) -Raw -Encoding utf8 | ConvertFrom-Json
        Require ([int]$wrapper.exit_code -eq 0) "Installed formal-flow command failed: $capture"
    }
    $inputTool = Read-CapturedJson $temporary 'installed-formal-flow/input-tool.json'
    Require ($inputTool.build_input_digest -eq $installedFlow.build_input_digest -and $inputTool.build_profile_digest -eq $installedFlow.build_profile_digest) 'Installed formal-flow build binding disagrees with its signed Host Profile input.'
    $formalInputRoot = Join-Path $temporary 'installed-formal-flow/formal-inputs-evidence'
    $hostProfilePath = Join-Path $formalInputRoot 'production-host-profile.json'
    $hostProfileRaw = Get-Content -LiteralPath $hostProfilePath -Raw -Encoding utf8
    $hostProfile = $hostProfileRaw | ConvertFrom-Json
    $hostBuildProfile = Join-Path $formalInputRoot 'build-profile.json'
    $hostClosure = Join-Path $formalInputRoot 'toolchain-closure.json'
    Require (('sha256:' + (Get-Sha256 $hostBuildProfile)) -eq $hostProfile.payload.build_profile_digest) 'Installed Host Profile Build Profile digest is not reproducible.'
    $parsedHostBuildProfile = Get-Content -LiteralPath $hostBuildProfile -Raw -Encoding utf8 | ConvertFrom-Json
    Require (('sha256:' + (Get-Sha256 $hostClosure)) -eq $parsedHostBuildProfile.toolchain.closure_digest) 'Installed Host Profile toolchain closure digest is not reproducible.'
    $inputManifests = @(Get-ChildItem -LiteralPath (Join-Path $formalInputRoot 'build-contracts/inputs') -Filter manifest.json -File -Recurse)
    Require ($inputManifests.Count -eq 1 -and ('sha256:' + (Get-Sha256 $inputManifests[0].FullName)) -eq $hostProfile.payload.build_input_digest) 'Installed Host Profile Build Input manifest is not reproducible.'
    $pin = Get-Content -LiteralPath (Join-Path $formalInputRoot 'profile-signer-pin.json') -Raw -Encoding utf8 | ConvertFrom-Json
    Require ($pin.require_signed_host_profile -eq $true -and $pin.allow_internal_pilot -eq $false -and $pin.certificate_thumbprint -eq $hostProfile.profile_signature.certificate_thumbprint.ToLowerInvariant()) 'Independent Host Profile signer pin or launch policy is wrong.'
    $installedLaunchPolicy = Get-Content -LiteralPath (Join-Path $formalInputRoot 'installed-production-launch-policy.json') -Raw -Encoding utf8 | ConvertFrom-Json
    Require ($installedLaunchPolicy.require_signed_host_profile -eq $true -and $installedLaunchPolicy.allow_internal_pilot -eq $false) 'Installed Authoring package does not disable internal-pilot mode.'
    $installedTrustRoot = Get-Content -LiteralPath (Join-Path $formalInputRoot 'trust-root.json') -Raw -Encoding utf8 | ConvertFrom-Json
    $hostSigner = @($installedTrustRoot.keys | Where-Object status -eq 'active' | Select-Object -First 1)[0]
    # The Host Profile is required to be canonical JSON.  Verify the exact signed payload bytes
    # captured in that document instead of reserializing through PowerShell (which is not JCS).
    $payloadPrefix = '{"payload":'
    $payloadSuffix = ',"profile_signature":'
    Require ($hostProfileRaw.StartsWith($payloadPrefix, [StringComparison]::Ordinal)) 'Installed Host Profile is not canonical or has an unexpected root ordering.'
    $payloadEnd = $hostProfileRaw.IndexOf($payloadSuffix, $payloadPrefix.Length, [StringComparison]::Ordinal)
    Require ($payloadEnd -gt $payloadPrefix.Length) 'Installed Host Profile payload boundary is unavailable.'
    $payloadBytes = [Text.Encoding]::UTF8.GetBytes($hostProfileRaw.Substring($payloadPrefix.Length, $payloadEnd - $payloadPrefix.Length))
    $profileSignature = [Convert]::FromBase64String([string]$hostProfile.profile_signature.signature_base64)
    Require (Test-SpkiSignature $hostSigner ([string]$hostProfile.profile_signature.algorithm) $payloadBytes $profileSignature) 'Installed Host Profile signature does not verify against the archived trust root.'
    $derive = Read-CapturedJson $temporary 'installed-formal-flow/cli-derive.json'
    Require ($derive.disposition -eq 'completed' -and $derive.value.state -eq 'succeeded' -and $derive.value.build_record_id -eq $installedFlow.build_record_id) 'Installed CLI derivation did not reach its recorded successful Build Record.'
    $record = Read-CapturedJson $temporary 'installed-formal-flow/cli-record.json'
    Require ($record.value.build_record_id -eq $installedFlow.build_record_id -and $record.value.candidate.candidate_id -eq $installedFlow.candidate_id -and $record.value.candidate.distribution_id -eq $installedFlow.distribution_id) 'Installed Build Record does not bind the recorded Candidate and Distribution.'
    $publish = Read-CapturedJson $temporary 'installed-formal-flow/cli-publish.json'
    $export = Read-CapturedJson $temporary 'installed-formal-flow/cli-export.json'
    Require ($export.value.candidate_id -eq $installedFlow.candidate_id -and $export.value.distribution_id -eq $installedFlow.distribution_id -and $export.value.publication_id -eq $publish.value.publication_id -and $export.value.release_key -eq $installedFlow.release_key) 'Installed publish/export identities do not converge.'
    $installed = Read-CapturedJson $temporary 'installed-formal-flow/product-install.json'
    $activated = Read-CapturedJson $temporary 'installed-formal-flow/product-activate.json'
    Require ($installed.Version.ProductId -eq $installedFlow.product_id -and $installed.Version.DistributionId -eq $installedFlow.distribution_id -and $installed.Version.CandidateId -eq $installedFlow.candidate_id) 'Installed Lifecycle version identity disagrees with the formal flow.'
    Require ($activated.Active.ProductId -eq $installedFlow.product_id -and $activated.Active.DistributionId -eq $installedFlow.distribution_id -and $activated.Active.CandidateId -eq $installedFlow.candidate_id) 'Activated Lifecycle identity disagrees with the formal flow.'
    $launcherCapture = Get-Content -LiteralPath (Join-Path $temporary 'installed-formal-flow/launcher.json') -Raw -Encoding utf8 | ConvertFrom-Json
    Require ([string]$launcherCapture.stdout -match [regex]::Escape($installedFlow.ready_protocol) -and [string]$launcherCapture.stdout -match [regex]::Escape($installedFlow.product_id) -and [string]$launcherCapture.stdout -match [regex]::Escape($installedFlow.distribution_id)) 'Installed launcher output does not bind the Ready protocol and exact product identity.'
    $windowsDelivery = Get-Content -LiteralPath (Join-Path $temporary 'windows-delivery-evidence.json') -Raw -Encoding utf8 | ConvertFrom-Json
    Require ($windowsDelivery.schema -eq 'qivision.pep7-windows-delivery-evidence/v1') 'Windows delivery evidence schema is unsupported.'
    Require ($windowsDelivery.certificate_store_delta -eq 'zero-after-delete-key' -and $windowsDelivery.private_key_container_delta -eq 'zero-after-delete-key') 'Acceptance certificate or private-key cleanup is not closed.'
    Require ((Get-Content -LiteralPath (Join-Path $temporary 'installer-logs/certificate-store-before.txt') -Raw -Encoding utf8) -eq
             (Get-Content -LiteralPath (Join-Path $temporary 'installer-logs/certificate-store-after.txt') -Raw -Encoding utf8)) 'Archived certificate Store inventories do not match.'
    Require ((Get-Content -LiteralPath (Join-Path $temporary 'installer-logs/private-key-containers-before.txt') -Raw -Encoding utf8) -eq
             (Get-Content -LiteralPath (Join-Path $temporary 'installer-logs/private-key-containers-after.txt') -Raw -Encoding utf8)) 'Archived private-key container inventories do not match.'
    $packageManifestExpectations = @(
        @('qivision-pep-authoring-1.0.0-package-manifest.json','qivision-pep-authoring','1.0.0','1.0.0'),
        @('qivision-pep-authoring-2.0.0-package-manifest.json','qivision-pep-authoring','2.0.0','2.0.0'),
        @('qivision-pep-authoring-2.0.0-rollback-package-manifest.json','qivision-pep-authoring','2.0.0','1.0.0'),
        @('qivision-product-lifecycle-kit-1.0.0-package-manifest.json','qivision-product-lifecycle-kit','1.0.0','1.0.0'),
        @('qivision-product-lifecycle-kit-2.0.0-package-manifest.json','qivision-product-lifecycle-kit','2.0.0','2.0.0'),
        @('qivision-product-lifecycle-kit-2.0.0-rollback-package-manifest.json','qivision-product-lifecycle-kit','2.0.0','1.0.0')
    )
    foreach ($expectation in $packageManifestExpectations) {
        $packageManifest = Get-Content -LiteralPath (Join-Path $temporary ('installer-logs/' + $expectation[0])) -Raw -Encoding utf8 | ConvertFrom-Json
        Require ($packageManifest.schema -eq 'qivision.pep7-windows-package/v1' -and
                 $packageManifest.product_id -eq $expectation[1] -and
                 $packageManifest.version -eq $expectation[2] -and
                 $packageManifest.payload_version -eq $expectation[3] -and
                 $packageManifest.self_contained -eq $true) "Archived package Manifest identity is wrong: $($expectation[0])"
        $packagePaths = @($packageManifest.files | ForEach-Object { [string]$_.path })
        Require ($packagePaths -contains '.qivision-installer-version' -and $packagePaths -contains 'installed-release.json' -and $packagePaths -contains 'runtime-behavior.json') "Archived package Manifest omits version-bearing runtime payload files: $($expectation[0])"
    }
    foreach ($productId in @('qivision-pep-authoring','qivision-product-lifecycle-kit')) {
        $v1Manifest = Get-Content -LiteralPath (Join-Path $temporary "installer-logs/$productId-1.0.0-package-manifest.json") -Raw -Encoding utf8 | ConvertFrom-Json
        $v2Manifest = Get-Content -LiteralPath (Join-Path $temporary "installer-logs/$productId-2.0.0-package-manifest.json") -Raw -Encoding utf8 | ConvertFrom-Json
        $rollbackManifest = Get-Content -LiteralPath (Join-Path $temporary "installer-logs/$productId-2.0.0-rollback-package-manifest.json") -Raw -Encoding utf8 | ConvertFrom-Json
        $v1Behavior = @($v1Manifest.files | Where-Object path -eq 'runtime-behavior.json')[0]
        $v2Behavior = @($v2Manifest.files | Where-Object path -eq 'runtime-behavior.json')[0]
        $rollbackBehavior = @($rollbackManifest.files | Where-Object path -eq 'runtime-behavior.json')[0]
        Require ($v1Behavior.sha256 -ne $v2Behavior.sha256 -and $v1Behavior.sha256 -eq $rollbackBehavior.sha256) "$productId does not contain a real versioned runtime behavior payload with rollback to v1."
        $observedV1 = Read-CapturedJson $temporary "installer-logs/$productId-behavior-v1.json"
        $observedV2 = Read-CapturedJson $temporary "installer-logs/$productId-behavior-v2.json"
        $observedFailed = Read-CapturedJson $temporary "installer-logs/$productId-behavior-failed-rollback.json"
        $observedRollback = Read-CapturedJson $temporary "installer-logs/$productId-behavior-successful-rollback.json"
        Require ($observedV1.payload_version -eq '1.0.0' -and $observedV2.payload_version -eq '2.0.0' -and
                 $observedFailed.payload_version -eq '2.0.0' -and $observedRollback.payload_version -eq '1.0.0') "$productId runtime behavior did not prove v2 retention and v1 rollback."
    }
    Require (($windowsDelivery.installed_formal_flow | ConvertTo-Json -Depth 8 -Compress) -eq ($installedFlow | ConvertTo-Json -Depth 8 -Compress)) 'Windows delivery and standalone installed-flow evidence disagree.'

    $packageOnlyExport = Join-Path $temporary 'installed-formal-flow/verified-export-evidence'
    $packageOnlyInstalled = Join-Path $temporary 'installed-formal-flow/installed-version-evidence'
    $distribution = Get-Content -LiteralPath (Join-Path $packageOnlyExport 'distribution-manifest.json') -Raw -Encoding utf8 | ConvertFrom-Json
    Require ($distribution.product_id -eq $installedFlow.product_id -and $distribution.distribution_id -eq $installedFlow.distribution_id) 'Package-only export Manifest identity disagrees with the installed formal flow.'
    foreach ($payload in $distribution.payloads) {
        $exportPath = Join-Path $packageOnlyExport $payload.path
        $installedPath = Join-Path $packageOnlyInstalled $payload.path
        Require (Test-Path -LiteralPath $exportPath -PathType Leaf) "Formal export payload is missing: $($payload.path)"
        Require (Test-Path -LiteralPath $installedPath -PathType Leaf) "Installed payload is missing: $($payload.path)"
        Require (('sha256:' + (Get-Sha256 $exportPath)) -eq $payload.sha256) "Formal export payload digest mismatch: $($payload.path)"
        Require ((Get-Sha256 $installedPath) -eq (Get-Sha256 $exportPath)) "Installed payload differs from formal export: $($payload.path)"
    }
}
finally {
    if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Recurse -Force }
}

Write-Host "PEP7_EVIDENCE_ARCHIVE_PASS archive=$archive sha256=$ExpectedSha256"
