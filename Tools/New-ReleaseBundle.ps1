#Requires -Version 7.4
<#
.SYNOPSIS
    Seals a signed formal release directory into the files attached to a GitHub release.
.DESCRIPTION
    Reads the version and source commit stamped into the signed Setup.exe and requires the exact
    release signer with an RFC3161 timestamp, the formal six-entry layout without development
    markers, a matching Setup.exe digest record, a passing read-only payload audit by Setup.exe
    itself, and dated release notes for that version in CHANGELOG.md at that commit. Writes
    ClashSharp-<version>-win-x64.zip, SHA256SUMS.txt, RELEASE-NOTES.md and release-bundle.json
    into a new directory, then reads the archive back against the directory contract.

    With -PublishDraft, also requires the commit to be on the remote main branch and the tag to
    be unused, then creates a draft GitHub release for tag v<version> at that commit. Publishing
    the draft remains a separate manual step; the About page sees a release only once it is
    published. The script never builds, signs, installs, changes trust or publishes a release.
.PARAMETER OutputDirectory
    New directory that receives the release files. It must not exist and must lie outside the
    release directory.
.PARAMETER ReleaseDirectory
    Formal release directory produced by ClashSharp/Installer/build.ps1. Defaults to
    artifacts/installer/release in this repository.
.PARAMETER SignerThumbprint
    Exact Authenticode signer required on Setup.exe. Defaults to the long-lived release
    certificate.
.PARAMETER AllowUnreleasedNotes
    Rehearsal only: takes the notes from the working-tree CHANGELOG.md and accepts a section
    still marked Unreleased. Cannot be combined with PublishDraft.
.PARAMETER PublishDraft
    Creates a draft GitHub release with the GitHub CLI after every local check has passed.
.PARAMETER Repository
    GitHub repository that receives the draft release.
.EXAMPLE
    ./Tools/New-ReleaseBundle.ps1 -OutputDirectory D:\release\1.0.0
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string] $OutputDirectory,
    [ValidateNotNullOrEmpty()][string] $ReleaseDirectory,
    [ValidatePattern('^[0-9A-F]{40}\z')][string] $SignerThumbprint = '59ED7BC900A39027FBEBCEE33D6AF3AC2A954773',
    [switch] $AllowUnreleasedNotes,
    [switch] $PublishDraft,
    [ValidatePattern('^[A-Za-z0-9-]+/[A-Za-z0-9._-]+\z')][string] $Repository = 'Water-Run/ClashSharp'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Import-Module (Join-Path $repoRoot 'eng/ReleaseNotes.psm1') -Force
Import-Module (Join-Path $repoRoot 'ClashSharp/Installer/PackagingContract.psm1') -Force

<#
.SYNOPSIS
    Runs Git in this repository and returns its standard output lines.
.DESCRIPTION
    Uses separate arguments and fails on a non-zero exit code instead of returning partial output.
.PARAMETER Argument
    Fixed Git operation and its already validated arguments.
#>
function Invoke-ReleaseGit {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string[]] $Argument)

    $lines = @(& git -C $repoRoot @Argument)
    if ($LASTEXITCODE -ne 0) { throw "release-bundle.git-failed: git $($Argument[0])" }
    return $lines
}

<#
.SYNOPSIS
    Requires a release file to equal the repository file at the build commit.
.DESCRIPTION
    Hashes the file as Git would store it at that repository path, so attribute-driven line
    ending normalization does not cause a false mismatch.
.PARAMETER LiteralPath
    File inside the release directory.
.PARAMETER RepositoryPath
    Repository-relative path of the source file.
.PARAMETER Commit
    Build commit read from Setup.exe.
#>
function Assert-ReleaseFileFromCommit {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string] $LiteralPath, [Parameter(Mandatory)][string] $RepositoryPath,
        [Parameter(Mandatory)][string] $Commit)

    $actual = @(Invoke-ReleaseGit -Argument @('hash-object', "--path=$RepositoryPath", '--', $LiteralPath))
    $expected = @(Invoke-ReleaseGit -Argument @('rev-parse', '--verify', "$($Commit):$RepositoryPath"))
    if ($actual.Count -ne 1 -or $expected.Count -ne 1 -or $actual[0] -cne $expected[0]) {
        throw "release-bundle.source-mismatch: $RepositoryPath"
    }
}

<#
.SYNOPSIS
    Returns the lowercase SHA-256 of one file.
.DESCRIPTION
    Reads the file with shared read access only.
.PARAMETER LiteralPath
    File to hash.
#>
function Get-ReleaseSha256 {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string] $LiteralPath)

    return (Get-FileHash -LiteralPath $LiteralPath -Algorithm SHA256).Hash.ToLowerInvariant()
}

if ($PublishDraft -and $AllowUnreleasedNotes) { throw 'release-bundle.draft-requires-released-notes' }
if (-not $PSBoundParameters.ContainsKey('ReleaseDirectory')) {
    $ReleaseDirectory = Join-Path $repoRoot 'artifacts/installer/release'
}
$release = Assert-ClashSharpOrdinaryPath -LiteralPath ([IO.Path]::GetFullPath($ReleaseDirectory)) -RequireDirectory
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd([char[]]@('\', '/'))
if (Test-Path -LiteralPath $output) { throw 'release-bundle.output-exists' }
$null = Assert-ClashSharpOrdinaryPath -LiteralPath $output -AllowMissing
if ($output.StartsWith($release.TrimEnd([char[]]@('\', '/')) + [IO.Path]::DirectorySeparatorChar,
        [StringComparison]::OrdinalIgnoreCase)) {
    throw 'release-bundle.output-inside-release'
}

# The formal build promotes exactly these entries; development and candidate builds differ.
[string[]]$topLevel = @(Get-ChildItem -LiteralPath $release -Force | ForEach-Object {
        if ($_.PSIsContainer) { $_.Name + '/' } else { $_.Name }
    })
[Array]::Sort($topLevel, [StringComparer]::Ordinal)
$expectedTopLevel = @('LICENSE', 'README.md', 'Setup.exe', 'licenses/', 'metadata/', 'payload/')
if (($topLevel -join '|') -cne ($expectedTopLevel -join '|')) { throw 'release-bundle.layout' }
$metadataEntries = @(Get-ChildItem -LiteralPath (Join-Path $release 'metadata') -Force | ForEach-Object Name)
if ($metadataEntries.Count -ne 1 -or $metadataEntries[0] -cne 'Setup.exe.sha256') { throw 'release-bundle.metadata' }
$contract = @(Get-ClashSharpDirectoryContract -LiteralPath $release)

$setupPath = Join-Path $release 'Setup.exe'
$setupSha256 = Get-ReleaseSha256 -LiteralPath $setupPath
$recordedSetup = [IO.File]::ReadAllText((Join-Path $release 'metadata/Setup.exe.sha256')).TrimEnd("`r", "`n")
if ($recordedSetup -cne "$setupSha256 *Setup.exe") { throw 'release-bundle.setup-digest-record' }

$signature = Microsoft.PowerShell.Security\Get-AuthenticodeSignature -LiteralPath $setupPath
if ($signature.Status -ne [Management.Automation.SignatureStatus]::Valid -or
    $null -eq $signature.SignerCertificate -or
    $signature.SignerCertificate.Thumbprint -cne $SignerThumbprint -or
    $null -eq $signature.TimeStamperCertificate) {
    throw 'release-bundle.setup-signature'
}

$productVersion = [string][Diagnostics.FileVersionInfo]::GetVersionInfo($setupPath).ProductVersion
if ($productVersion -cnotmatch '^(?<version>[0-9]+\.[0-9]+\.[0-9]+)\+(?<commit>[0-9a-f]{40})$') {
    throw 'release-bundle.setup-product-version'
}
$version = $Matches['version']
$commit = $Matches['commit']
if ($version -cne (Get-ClashSharpVersionPrefix -RepositoryRoot $repoRoot)) { throw 'release-bundle.version-prefix' }
$null = Invoke-ReleaseGit -Argument @('cat-file', '-e', "$commit^{commit}")
Assert-ReleaseFileFromCommit -LiteralPath (Join-Path $release 'LICENSE') -RepositoryPath 'LICENSE' -Commit $commit
Assert-ReleaseFileFromCommit -LiteralPath (Join-Path $release 'README.md') `
    -RepositoryPath 'ClashSharp/Installer/ReleaseREADME.md' -Commit $commit

# Setup.exe verifies its embedded manifest against the adjacent payload without UI or elevation.
$auditStart = [Diagnostics.ProcessStartInfo]::new($setupPath)
$auditStart.ArgumentList.Add('--verify-payload')
$auditStart.UseShellExecute = $false
$auditStart.CreateNoWindow = $true
$auditStart.RedirectStandardOutput = $true
$auditStart.RedirectStandardError = $true
$auditProcess = [Diagnostics.Process]::Start($auditStart)
try {
    $auditOutputTask = $auditProcess.StandardOutput.ReadToEndAsync()
    $auditErrorTask = $auditProcess.StandardError.ReadToEndAsync()
    if (-not $auditProcess.WaitForExit(90000)) {
        $auditProcess.Kill($true)
        $auditProcess.WaitForExit()
        throw 'release-bundle.payload-audit-timeout'
    }
    $auditOutput = $auditOutputTask.GetAwaiter().GetResult()
    $auditError = $auditErrorTask.GetAwaiter().GetResult()
    $auditExitCode = $auditProcess.ExitCode
} finally {
    $auditProcess.Dispose()
}
if ($auditExitCode -ne 0 -or $auditOutput.Length -gt 4096 -or -not [string]::IsNullOrWhiteSpace($auditError)) {
    throw 'release-bundle.payload-audit'
}
$audit = ConvertFrom-Json -InputObject $auditOutput
if ($audit.schemaVersion -ne 1 -or $audit.status -cne 'passed' -or $audit.publishedExecutable -cne 'Setup.exe' -or
    $audit.packageVersion -cne "$version.0") {
    throw 'release-bundle.payload-audit-result'
}

if ($AllowUnreleasedNotes) {
    $changelog = [IO.File]::ReadAllText((Join-Path $repoRoot 'CHANGELOG.md'))
} else {
    # Decode Git's raw blob bytes as UTF-8 regardless of the console code page.
    $previousEncoding = [Console]::OutputEncoding
    try {
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        $changelog = (Invoke-ReleaseGit -Argument @('cat-file', 'blob', "$($commit):CHANGELOG.md")) -join "`n"
    } finally {
        [Console]::OutputEncoding = $previousEncoding
    }
}
$notes = Get-ClashSharpReleaseNotes -Changelog $changelog -Version $version -RequireReleased:(-not $AllowUnreleasedNotes)

$tag = "v$version"
$archiveName = "ClashSharp-$version-win-x64.zip"
$null = [IO.Directory]::CreateDirectory($output)
$archivePath = Join-Path $output $archiveName
$partialPath = $archivePath + '.partial'
$entryTime = [DateTimeOffset]::new(1980, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
$stream = [IO.File]::Open($partialPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
try {
    $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
    try {
        foreach ($file in $contract) {
            $entry = $zip.CreateEntry($file.RelativePath, [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = $entryTime
            $source = [IO.File]::Open((Join-Path $release $file.RelativePath), [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
            try {
                $hash = [Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA256)
                $target = $entry.Open()
                try {
                    $buffer = [byte[]]::new(1048576)
                    $copied = 0L
                    while (($count = $source.Read($buffer, 0, $buffer.Length)) -gt 0) {
                        $copied += $count
                        if ($copied -gt $file.Length) { throw "release-bundle.source-changed: $($file.RelativePath)" }
                        $hash.AppendData($buffer, 0, $count)
                        $target.Write($buffer, 0, $count)
                    }
                } finally {
                    $target.Dispose()
                }
                $observed = [Convert]::ToHexString($hash.GetHashAndReset()).ToLowerInvariant()
                $hash.Dispose()
                if ($copied -ne $file.Length -or $observed -cne $file.Sha256) {
                    throw "release-bundle.source-changed: $($file.RelativePath)"
                }
            } finally {
                $source.Dispose()
            }
        }
    } finally {
        $zip.Dispose()
    }
    $stream.Flush($true)
} finally {
    $stream.Dispose()
}

# Read the archive back: every entry must match the contract and nothing else may be present.
$readStream = [IO.File]::Open($partialPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
try {
    $readZip = [IO.Compression.ZipArchive]::new($readStream, [IO.Compression.ZipArchiveMode]::Read, $false)
    try {
        if ($readZip.Entries.Count -ne $contract.Count) { throw 'release-bundle.archive-entry-count' }
        for ($index = 0; $index -lt $contract.Count; $index++) {
            $entry = $readZip.Entries[$index]
            $file = $contract[$index]
            if ($entry.FullName -cne $file.RelativePath -or $entry.Length -ne $file.Length) {
                throw "release-bundle.archive-entry: $($entry.FullName)"
            }
            $entryStream = $entry.Open()
            try {
                $entryHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($entryStream)).ToLowerInvariant()
            } finally {
                $entryStream.Dispose()
            }
            if ($entryHash -cne $file.Sha256) { throw "release-bundle.archive-entry: $($entry.FullName)" }
        }
    } finally {
        $readZip.Dispose()
    }
} finally {
    $readStream.Dispose()
}
Move-Item -LiteralPath $partialPath -Destination $archivePath
$archive = Get-Item -LiteralPath $archivePath
$archiveSha256 = Get-ReleaseSha256 -LiteralPath $archivePath

$sumsPath = Join-Path $output 'SHA256SUMS.txt'
[IO.File]::WriteAllText($sumsPath, "$archiveSha256 *$archiveName`n", [Text.UTF8Encoding]::new($false))

# Release pages resolve relative links against /releases/tag/, so point them at the build commit.
$body = [regex]::Replace($notes.Body, '\]\(\./(?<path>[^)\s]+)\)', {
        param($match)
        "](https://github.com/$Repository/blob/$commit/$($match.Groups['path'].Value))"
    })
$notesText = @(
    $body
    ''
    '## Verification'
    ''
    '| File | SHA-256 |'
    '| :--- | :--- |'
    "| ``$archiveName`` | ``$archiveSha256`` |"
    "| ``Setup.exe`` inside the archive | ``$setupSha256`` |"
    ''
    "``Setup.exe`` and the app package are signed by ``$($signature.SignerCertificate.Subject)``, thumbprint ``$SignerThumbprint``. See [verifying a download](https://github.com/$Repository/blob/$commit/SECURITY.md#verifying-a-download)."
    ''
    "Built from commit [``$($commit.Substring(0, 12))``](https://github.com/$Repository/commit/$commit)."
    ''
) -join "`n"
$notesPath = Join-Path $output 'RELEASE-NOTES.md'
[IO.File]::WriteAllText($notesPath, $notesText, [Text.UTF8Encoding]::new($false))

$receipt = [ordered]@{
    schemaVersion = 1
    version = $version
    tag = $tag
    sourceCommit = $commit
    releaseNotes = [ordered]@{ released = $notes.Released; date = $notes.Date; sha256 = (Get-ReleaseSha256 -LiteralPath $notesPath) }
    archive = [ordered]@{ name = $archiveName; length = $archive.Length; sha256 = $archiveSha256; entries = $contract.Count }
    setup = [ordered]@{ sha256 = $setupSha256; signerThumbprint = $SignerThumbprint; timestamped = $true }
    payloadAudit = [ordered]@{ packageVersion = [string]$audit.packageVersion; fileCount = $audit.fileCount; totalBytes = $audit.totalBytes }
    draftRelease = $null
}

if ($PublishDraft) {
    $null = Get-Command gh -CommandType Application -ErrorAction Stop
    $comparison = @(& gh api "repos/$Repository/compare/$commit...main" --jq '.status')
    if ($LASTEXITCODE -ne 0 -or $comparison.Count -ne 1 -or $comparison[0] -cnotin @('ahead', 'identical')) {
        throw 'release-bundle.commit-not-on-main'
    }
    $null = & gh api "repos/$Repository/git/ref/tags/$tag" 2>$null
    if ($LASTEXITCODE -eq 0) { throw 'release-bundle.tag-exists' }
    $null = & gh release view $tag --repo $Repository 2>$null
    if ($LASTEXITCODE -eq 0) { throw 'release-bundle.release-exists' }
    $url = @(& gh release create $tag $archivePath $sumsPath --repo $Repository --draft --target $commit `
            --title "Clash# $version" --notes-file $notesPath)
    if ($LASTEXITCODE -ne 0) { throw 'release-bundle.draft-failed' }
    $receipt.draftRelease = [string]($url | Select-Object -Last 1)
}

$receiptPath = Join-Path $output 'release-bundle.json'
[IO.File]::WriteAllText($receiptPath, ($receipt | ConvertTo-Json -Depth 5) + "`n", [Text.UTF8Encoding]::new($false))
[pscustomobject]$receipt
