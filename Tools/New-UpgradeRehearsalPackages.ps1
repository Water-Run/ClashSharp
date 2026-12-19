#Requires -Version 7.4
<#
.SYNOPSIS
    Builds a matched pair of self-signed 1.0.0.0 and 1.0.0.1 test installers under one temporary certificate.
.DESCRIPTION
    Runs only in this repository's disposable hosted CI context for in-place upgrade rehearsal.
    Both installers share the same short-lived MSIX and Authenticode keys so the Windows Sandbox
    can exercise the real Setup.exe update path without exposing the maintainer's long-lived key.
    Restores temporary version edits, removes all temporary keys and trust before returning, and
    never authorizes public release or promotion.
.PARAMETER RepositoryRoot
    Clean source checkout with its pinned offline release inputs staged.
.PARAMETER SourceCommit
    Exact lowercase commit hash of the checkout under rehearsal.
.PARAMETER OutputDirectory
    New absolute operation directory outside the source checkout.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $RepositoryRoot,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}\z')][string] $SourceCommit,
    [Parameter(Mandatory)][string] $OutputDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($env:GITHUB_ACTIONS -cne 'true' -or
    $env:GITHUB_REPOSITORY -cne 'Water-Run/ClashSharp' -or
    $env:GITHUB_REF -cne 'refs/heads/main' -or
    $env:GITHUB_EVENT_NAME -cne 'workflow_dispatch' -or
    $env:GITHUB_WORKFLOW_REF -cne 'Water-Run/ClashSharp/.github/workflows/upgrade-rehearsal.yml@refs/heads/main' -or
    $env:INTERNAL_DISPOSABLE_RUNNER -cne 'github-hosted') {
    throw 'upgrade-rehearsal.disposable-mainline-ci-required'
}

$controllerRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Import-Module "$controllerRoot/ClashSharp/Installer/InternalSigning.psm1" -Force
Import-Module "$controllerRoot/ClashSharp/Installer/PackagingContract.psm1" -Force

function New-UpgradeRehearsalArchive {
    <#
    .SYNOPSIS
        Packs one verified release directory into a deterministic ZIP archive and reads it back.
    .DESCRIPTION
        Enumerates every ordinary file below ReleaseDirectory, writes sorted NoCompression entries
        with a fixed UTC timestamp, then verifies every archived entry length and SHA-256 digest.
    .PARAMETER ReleaseDirectory
        Completed artifacts/installer/release directory from build.ps1.
    .PARAMETER DestinationPath
        New ZIP file path outside ReleaseDirectory.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string] $ReleaseDirectory,
        [Parameter(Mandatory)][string] $DestinationPath
    )
    $release = Assert-ClashSharpOrdinaryPath -LiteralPath $ReleaseDirectory -RequireDirectory
    $destination = Assert-ClashSharpOrdinaryPath -LiteralPath $DestinationPath -AllowMissing
    if (Test-Path -LiteralPath $destination) { throw 'upgrade-rehearsal.archive-exists' }
    $contract = @(Get-ClashSharpDirectoryContract -LiteralPath $release | Sort-Object -Property RelativePath -CaseSensitive)
    if ($contract.Count -ne 10) { throw 'upgrade-rehearsal.release-file-count' }
    $fixedTime = [DateTimeOffset]::new(2020, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
    $stream = [IO.File]::Open($destination, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    try {
        $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            foreach ($entry in $contract) {
                $sourcePath = Join-Path $release ($entry.RelativePath.Replace('/', [IO.Path]::DirectorySeparatorChar))
                $zipEntry = $archive.CreateEntry($entry.RelativePath, [IO.Compression.CompressionLevel]::NoCompression)
                $zipEntry.LastWriteTime = $fixedTime
                $zipEntry.ExternalAttributes = 0
                $inputStream = [IO.File]::Open($sourcePath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
                try {
                    $targetStream = $zipEntry.Open()
                    try { $inputStream.CopyTo($targetStream) } finally { $targetStream.Dispose() }
                } finally { $inputStream.Dispose() }
            }
        } finally { $archive.Dispose() }
        $stream.Flush($true)
    } finally { $stream.Dispose() }

    $verifyStream = [IO.File]::Open($destination, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        $readZip = [IO.Compression.ZipArchive]::new($verifyStream, [IO.Compression.ZipArchiveMode]::Read, $true)
        try {
            if ($readZip.Entries.Count -ne $contract.Count) { throw 'upgrade-rehearsal.archive-readback-count' }
            for ($index = 0; $index -lt $contract.Count; $index++) {
                $expected = $contract[$index]
                $actual = $readZip.Entries[$index]
                if ($actual.FullName -cne $expected.RelativePath -or $actual.Length -ne $expected.Length) {
                    throw 'upgrade-rehearsal.archive-readback-entry'
                }
                $entryStream = $actual.Open()
                try {
                    $hash = [Security.Cryptography.SHA256]::Create()
                    try {
                        $actualHash = ([BitConverter]::ToString($hash.ComputeHash($entryStream))).Replace('-', '').ToLowerInvariant()
                    } finally { $hash.Dispose() }
                } finally { $entryStream.Dispose() }
                if ($actualHash -cne $expected.Sha256) { throw 'upgrade-rehearsal.archive-readback-digest' }
            }
        } finally { $readZip.Dispose() }
        $verifyStream.Position = 0
        $archiveHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($verifyStream)).ToLowerInvariant()
        return [pscustomobject]@{
            path = $destination
            length = [long]$verifyStream.Length
            sha256 = $archiveHash
            fileCount = $contract.Count
        }
    } finally { $verifyStream.Dispose() }
}

function Get-UpgradeRehearsalPackageSummary {
    <#
    .SYNOPSIS
        Verifies one built rehearsal installer directory and captures its signed package identity.
    .DESCRIPTION
        Checks the expected MSIX filename and version, Setup.exe and MSIX signatures against the
        active temporary signing lease, and returns the verified metadata for cross-version checks.
    .PARAMETER ReleaseDirectory
        Completed artifacts/installer/release directory.
    .PARAMETER ExpectedVersion
        Four-part MSIX version expected in this build.
    .PARAMETER ExpectedPublisher
        MSIX publisher subject from Package.appxmanifest.
    .PARAMETER Signers
        Public signer metadata returned by Get-ClashSharpInternalSigningLeaseInfo.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string] $ReleaseDirectory,
        [Parameter(Mandatory)][ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+\z')][string] $ExpectedVersion,
        [Parameter(Mandatory)][string] $ExpectedPublisher,
        [Parameter(Mandatory)][object] $Signers
    )
    $release = Assert-ClashSharpOrdinaryPath -LiteralPath $ReleaseDirectory -RequireDirectory
    $setupPath = Assert-ClashSharpOrdinaryPath -LiteralPath (Join-Path $release 'Setup.exe') -RequireFile
    $msixName = "ClashSharp_${ExpectedVersion}_x64.msix"
    $msixPath = Assert-ClashSharpOrdinaryPath -LiteralPath (Join-Path $release "payload/$msixName") -RequireFile
    $cerPath = Assert-ClashSharpOrdinaryPath -LiteralPath (Join-Path $release 'payload/ClashSharp_TemporaryKey.cer') -RequireFile

    $identity = Get-ClashSharpMsixIdentity -LiteralPath $msixPath
    if ($identity.Version -cne $ExpectedVersion -or
        $identity.Publisher -cne $ExpectedPublisher -or
        $identity.Architecture -cne 'x64') {
        throw 'upgrade-rehearsal.msix-identity-mismatch'
    }
    $null = Get-ClashSharpPackageSignature -LiteralPath $setupPath `
        -ExpectedSubject $Signers.authenticodeSubject `
        -ExpectedThumbprint $Signers.authenticodeThumbprint `
        -RequireTrusted -RequireTimestamp
    $null = Get-ClashSharpPackageSignature -LiteralPath $msixPath `
        -ExpectedSubject $ExpectedPublisher `
        -ExpectedThumbprint $Signers.msixThumbprint `
        -RequireTrusted
    return [pscustomobject]@{
        version = $identity.Version
        packageName = $identity.Name
        packageFullName = $identity.PackageFullName
        packageFamilyName = $identity.PackageFamilyName
        msixFile = $msixName
        msixSha256 = (Get-FileHash -LiteralPath $msixPath -Algorithm SHA256).Hash.ToLowerInvariant()
        setupSha256 = (Get-FileHash -LiteralPath $setupPath -Algorithm SHA256).Hash.ToLowerInvariant()
        certificateSha256 = (Get-FileHash -LiteralPath $cerPath -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}

function Set-UpgradeRehearsalSourceVersion {
    <#
    .SYNOPSIS
        Updates Package.appxmanifest and Directory.Build.props in place for the 1.0.0.1 test build.
    .DESCRIPTION
        Performs exact single-occurrence XML text replacements from 1.0.0.0 to TargetVersion so
        the second rehearsal package carries a higher MSIX and assembly version while keeping
        VersionPrefix aligned with pinned 1.0.0 release inputs.
    .PARAMETER SourceDirectory
        Disposable checkout root whose temporary edits will be restored in finally.
    .PARAMETER TargetVersion
        Four-part target version, such as 1.0.0.1.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string] $SourceDirectory,
        [Parameter(Mandatory)][ValidatePattern('^1\.0\.0\.[1-9][0-9]*\z')][string] $TargetVersion
    )
    $manifestPath = Assert-ClashSharpOrdinaryPath -LiteralPath (Join-Path $SourceDirectory 'ClashSharp/ClashSharp/Package.appxmanifest') -RequireFile
    $propsPath = Assert-ClashSharpOrdinaryPath -LiteralPath (Join-Path $SourceDirectory 'Directory.Build.props') -RequireFile

    $manifestText = [IO.File]::ReadAllText($manifestPath, [Text.UTF8Encoding]::new($false, $true))
    $manifestMatches = [regex]::Matches($manifestText, 'Version="1\.0\.0\.0"')
    if ($manifestMatches.Count -ne 1) { throw 'upgrade-rehearsal.manifest-version-anchor' }
    $updatedManifest = $manifestText.Replace('Version="1.0.0.0"', ('Version="' + $TargetVersion + '"'))
    [IO.File]::WriteAllText($manifestPath, $updatedManifest, [Text.UTF8Encoding]::new($false))

    $propsText = [IO.File]::ReadAllText($propsPath, [Text.UTF8Encoding]::new($false, $true))
    if ([regex]::Matches($propsText, '<AssemblyVersion>1\.0\.0\.0</AssemblyVersion>').Count -ne 1 -or
        [regex]::Matches($propsText, '<FileVersion>1\.0\.0\.0</FileVersion>').Count -ne 1) {
        throw 'upgrade-rehearsal.props-version-anchor'
    }
    $updatedProps = $propsText.Replace('<AssemblyVersion>1.0.0.0</AssemblyVersion>', "<AssemblyVersion>$TargetVersion</AssemblyVersion>").Replace(
        '<FileVersion>1.0.0.0</FileVersion>', "<FileVersion>$TargetVersion</FileVersion>")
    [IO.File]::WriteAllText($propsPath, $updatedProps, [Text.UTF8Encoding]::new($false))
}

$source = Assert-ClashSharpOrdinaryPath -LiteralPath $RepositoryRoot -RequireDirectory
$git = (Get-Command git -CommandType Application | Select-Object -First 1).Source
$toolCommit = [string](& $git -C $controllerRoot rev-parse HEAD)
if ($LASTEXITCODE -or $toolCommit -cnotmatch '^[0-9a-f]{40}\z') { throw 'upgrade-rehearsal.controller-identity' }
$trackedController = @(& $git -C $controllerRoot ls-files --error-unmatch -- 'Tools/New-UpgradeRehearsalPackages.ps1')
if ($LASTEXITCODE -or $trackedController.Count -ne 1) { throw 'upgrade-rehearsal.tracked-controller-required' }
$controllerDirty = @(& $git -C $controllerRoot status --porcelain --untracked-files=no)
if ($LASTEXITCODE -or $controllerDirty.Count) { throw 'upgrade-rehearsal.clean-controller-required' }
$sourceHead = [string](& $git -C $source rev-parse HEAD)
if ($LASTEXITCODE -or $sourceHead -cne $SourceCommit) { throw 'upgrade-rehearsal.source-identity' }
$sourceDirty = @(& $git -C $source status --porcelain --untracked-files=no)
if ($LASTEXITCODE -or $sourceDirty.Count) { throw 'upgrade-rehearsal.clean-source-required' }
if (Test-Path (Join-Path $source 'artifacts/installer/release')) { throw 'upgrade-rehearsal.observe-existing-build' }
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'upgrade-rehearsal.absolute-output-required' }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$null = Assert-ClashSharpOrdinaryPath -LiteralPath (Split-Path -Parent $output) -RequireDirectory
if ((Test-Path -LiteralPath $output) -or
    $output.StartsWith($source.TrimEnd([char[]]@('\', '/')) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'upgrade-rehearsal.new-external-output-required'
}

$manifestPath = Assert-ClashSharpOrdinaryPath -LiteralPath (Join-Path $source 'ClashSharp/ClashSharp/Package.appxmanifest') -RequireFile
$propsPath = Assert-ClashSharpOrdinaryPath -LiteralPath (Join-Path $source 'Directory.Build.props') -RequireFile
$originalManifestBytes = [IO.File]::ReadAllBytes($manifestPath)
$originalPropsBytes = [IO.File]::ReadAllBytes($propsPath)

$xmlSettings = [Xml.XmlReaderSettings]::new()
$xmlSettings.DtdProcessing = [Xml.DtdProcessing]::Prohibit
$xmlSettings.XmlResolver = $null
$xmlReader = [Xml.XmlReader]::Create($manifestPath, $xmlSettings)
try {
    $manifestDoc = [Xml.XmlDocument]::new()
    $manifestDoc.XmlResolver = $null
    $manifestDoc.Load($xmlReader)
} finally { $xmlReader.Dispose() }
$identityNodes = @($manifestDoc.SelectNodes("/*[local-name()='Package']/*[local-name()='Identity']"))
if ($identityNodes.Count -ne 1) { throw 'upgrade-rehearsal.package-publisher' }
$publisher = [string]$identityNodes[0].GetAttribute('Publisher')

$sdk = Get-ClashSharpInternalSigningSdk
$signingLease = $null
$cleanup = $null
$failure = $null
$result = $null
$outputCreated = $false
$stage = 'init'
$variables = @(
    'CLASHSHARP_AUTHENTICODE_CERTIFICATE_THUMBPRINT',
    'CLASHSHARP_MSIX_CERTIFICATE_THUMBPRINT',
    'CLASHSHARP_AUTHENTICODE_TIMESTAMP_URL',
    'CLASHSHARP_CERTIFICATE_PASSWORD',
    'CLASHSHARP_WINDOWS_SDK_VERSION'
)
$beforeEnvironment = @{}
foreach ($name in $variables) { $beforeEnvironment[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }

try {
    $null = [IO.Directory]::CreateDirectory($output)
    $outputCreated = $true
    $public = Join-Path $output 'public'
    $null = [IO.Directory]::CreateDirectory($public)

    $stage = 'signing-material'
    $signingLease = New-ClashSharpInternalSigningLease -Publisher $publisher -SigningDirectory (Join-Path $source 'ClashSharp/Installer/signing')
    $signers = Get-ClashSharpInternalSigningLeaseInfo -Lease $signingLease
    [Environment]::SetEnvironmentVariable('CLASHSHARP_AUTHENTICODE_CERTIFICATE_THUMBPRINT', $signers.authenticodeThumbprint, 'Process')
    [Environment]::SetEnvironmentVariable('CLASHSHARP_MSIX_CERTIFICATE_THUMBPRINT', $signers.msixThumbprint, 'Process')
    [Environment]::SetEnvironmentVariable('CLASHSHARP_AUTHENTICODE_TIMESTAMP_URL', 'http://timestamp.digicert.com', 'Process')
    [Environment]::SetEnvironmentVariable('CLASHSHARP_CERTIFICATE_PASSWORD', $null, 'Process')
    [Environment]::SetEnvironmentVariable('CLASHSHARP_WINDOWS_SDK_VERSION', $sdk.version, 'Process')

    $stage = 'build-1.0.0.0'
    Push-Location -LiteralPath $source
    try { & "$source/ClashSharp/Installer/build.ps1" -InternalCandidate *> "$output/build-1.0.0.0.log" } finally { Pop-Location }
    $fromInfo = Get-UpgradeRehearsalPackageSummary -ReleaseDirectory "$source/artifacts/installer/release" `
        -ExpectedVersion '1.0.0.0' -ExpectedPublisher $publisher -Signers $signers
    $fromArchive = New-UpgradeRehearsalArchive -ReleaseDirectory "$source/artifacts/installer/release" `
        -DestinationPath "$public/upgrade-1.0.0.0.zip"

    $stage = 'build-1.0.0.1'
    Set-UpgradeRehearsalSourceVersion -SourceDirectory $source -TargetVersion '1.0.0.1'
    Push-Location -LiteralPath $source
    try { & "$source/ClashSharp/Installer/build.ps1" -InternalCandidate *> "$output/build-1.0.0.1.log" } finally { Pop-Location }
    $toInfo = Get-UpgradeRehearsalPackageSummary -ReleaseDirectory "$source/artifacts/installer/release" `
        -ExpectedVersion '1.0.0.1' -ExpectedPublisher $publisher -Signers $signers
    if ($toInfo.packageFamilyName -cne $fromInfo.packageFamilyName -or
        $toInfo.certificateSha256 -cne $fromInfo.certificateSha256) {
        throw 'upgrade-rehearsal.identity-continuity-mismatch'
    }
    $toArchive = New-UpgradeRehearsalArchive -ReleaseDirectory "$source/artifacts/installer/release" `
        -DestinationPath "$public/upgrade-1.0.0.1.zip"

    $result = [ordered]@{
        schemaVersion = 1
        kind = 'clashsharp-upgrade-rehearsal'
        scope = 'internal-self-signed-upgrade-rehearsal'
        toolCommit = $toolCommit
        sourceCommit = $SourceCommit
        windowsSdkVersion = $sdk.version
        packageFamilyName = $fromInfo.packageFamilyName
        msixThumbprint = $signers.msixThumbprint
        authenticodeThumbprint = $signers.authenticodeThumbprint
        sameSigningIdentity = $true
        samePackageFamilyName = $true
        fromPackage = [ordered]@{
            version = $fromInfo.version
            packageFullName = $fromInfo.packageFullName
            msixFile = $fromInfo.msixFile
            msixSha256 = $fromInfo.msixSha256
            setupSha256 = $fromInfo.setupSha256
            certificateSha256 = $fromInfo.certificateSha256
            archiveFile = 'upgrade-1.0.0.0.zip'
            archiveLength = $fromArchive.length
            archiveSha256 = $fromArchive.sha256
        }
        toPackage = [ordered]@{
            version = $toInfo.version
            packageFullName = $toInfo.packageFullName
            msixFile = $toInfo.msixFile
            msixSha256 = $toInfo.msixSha256
            setupSha256 = $toInfo.setupSha256
            certificateSha256 = $toInfo.certificateSha256
            archiveFile = 'upgrade-1.0.0.1.zip'
            archiveLength = $toArchive.length
            archiveSha256 = $toArchive.sha256
        }
        temporarySigningMaterialRemoved = $false
        publicReleaseAuthorized = $false
        promotionAuthorized = $false
    }
} catch {
    $failure = $_
} finally {
    try {
        [IO.File]::WriteAllBytes($manifestPath, $originalManifestBytes)
        [IO.File]::WriteAllBytes($propsPath, $originalPropsBytes)
    } catch {
        if ($null -eq $failure) { $failure = $_ }
    }
    try {
        if ($null -ne $signingLease) { $cleanup = Close-ClashSharpInternalSigningLease -Lease $signingLease }
    } catch {
        if ($null -eq $failure) { $failure = $_ }
    }
    foreach ($name in $variables) { [Environment]::SetEnvironmentVariable($name, $beforeEnvironment[$name], 'Process') }
    if ($outputCreated) {
        $observation = [ordered]@{
            schemaVersion = 1
            kind = 'upgrade-rehearsal-cleanup-observation'
            toolCommit = $toolCommit
            sourceCommit = $SourceCommit
            stage = $stage
            failureObserved = ($null -ne $failure)
            rehearsalPackagesCreated = ($null -ne $result)
            cleanupConfirmed = ($null -ne $cleanup -and $cleanup.success)
            cleanup = $cleanup
            publicReleaseAuthorized = $false
            promotionAuthorized = $false
        }
        $bytes = [Text.UTF8Encoding]::new($false).GetBytes(($observation | ConvertTo-Json -Depth 8) + [char]10)
        $writer = [IO.File]::Open("$output/operation-result.json", [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try { $writer.Write($bytes); $writer.Flush($true) } finally { $writer.Dispose() }
    }
}

if ($null -ne $failure) { throw $failure }
if ($null -eq $result -or $null -eq $cleanup -or -not $cleanup.success) { throw 'upgrade-rehearsal.cleanup-required' }
$dirtyAfter = @(& $git -C $source status --porcelain --untracked-files=no)
if ($LASTEXITCODE -or $dirtyAfter.Count) { throw 'upgrade-rehearsal.source-restore-failed' }
$result.temporarySigningMaterialRemoved = $true
$result.cleanup = $cleanup
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$public/upgrade-rehearsal-result.json" -Encoding utf8NoBOM
[pscustomobject]$result
