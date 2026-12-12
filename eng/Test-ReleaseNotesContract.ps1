#Requires -Version 5.1

<#
.SYNOPSIS
Checks that the changelog can supply release notes for the repository version.
.DESCRIPTION
Requires CHANGELOG.md to hold exactly one well-formed section for the VersionPrefix in
Directory.Build.props, then exercises section selection with independent fixtures: the body stops
at the next heading, CRLF input is accepted, trailing link references are dropped, and a missing,
duplicated, empty or unreleased section, a malformed heading, an impossible date and a malformed
VersionPrefix each fail with their own error. Uses only a temporary owned directory.
.PARAMETER RepositoryRoot
Repository whose Directory.Build.props and CHANGELOG.md are checked. Defaults to this repository.
#>
[CmdletBinding()]
param([ValidateNotNullOrEmpty()][string] $RepositoryRoot)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $PSBoundParameters.ContainsKey('RepositoryRoot')) { $RepositoryRoot = Split-Path -Parent $PSScriptRoot }
Import-Module (Join-Path $PSScriptRoot 'ReleaseNotes.psm1') -Force
$script:checks = 0

<#
.SYNOPSIS
Requires a script block to fail with one exact error identifier.
.DESCRIPTION
Fails the contract when the block succeeds or reports any other message.
.PARAMETER Expected
Exact terminating error message the block must produce.
.PARAMETER Action
Script block exercising one rejected input.
#>
function Assert-Rejected {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string] $Expected, [Parameter(Mandatory)][scriptblock] $Action)

    $message = $null
    try { $null = & $Action } catch { $message = $_.Exception.Message }
    if ($message -cne $Expected) { throw "Expected '$Expected' but observed '$message'." }
    $script:checks++
}

<#
.SYNOPSIS
Requires two values to be equal under ordinal comparison.
.DESCRIPTION
Fails the contract with both values when they differ.
.PARAMETER Expected
Required value.
.PARAMETER Actual
Observed value.
.PARAMETER Name
Description used in the failure message.
#>
function Assert-Equal {
    [CmdletBinding()]
    param([AllowNull()][object] $Expected, [AllowNull()][object] $Actual, [Parameter(Mandatory)][string] $Name)

    if ([string]$Expected -cne [string]$Actual) { throw "$Name differs. Expected '$Expected' but observed '$Actual'." }
    $script:checks++
}

$version = Get-ClashSharpVersionPrefix -RepositoryRoot $RepositoryRoot
$changelogPath = Join-Path $RepositoryRoot 'CHANGELOG.md'
$current = Get-ClashSharpReleaseNotes -Changelog ([IO.File]::ReadAllText($changelogPath)) -Version $version
Assert-Equal -Expected $version -Actual $current.Version -Name 'Repository release-notes version'
if ($current.Body -cnotmatch '(?m)^### ') { throw "The $version changelog section has no subsections." }
$script:checks++

$fixture = @(
    '# Changelog', '', 'Intro text.', '',
    '## [Unreleased]', '', '- pending', '',
    '## [1.2.0] - 2027-01-31', '', '### Added', '', '- second', '',
    '## [1.1.0] - Unreleased', '', '### Fixed', '- draft', '',
    '## [1.0.0] - 2026-12-20', '', '### Added', '- first', '',
    '[1.2.0]: https://example.invalid/1.2.0',
    '[1.0.0]: https://example.invalid/1.0.0', ''
) -join "`n"

$released = Get-ClashSharpReleaseNotes -Changelog $fixture -Version '1.2.0' -RequireReleased
Assert-Equal -Expected '2027-01-31' -Actual $released.Date -Name 'Released date'
Assert-Equal -Expected $true -Actual $released.Released -Name 'Released flag'
Assert-Equal -Expected "### Added`n`n- second" -Actual $released.Body -Name 'Body bounded by the next heading'

$last = Get-ClashSharpReleaseNotes -Changelog $fixture -Version '1.0.0' -RequireReleased
Assert-Equal -Expected "### Added`n- first" -Actual $last.Body -Name 'Last section without link references'

$crlf = Get-ClashSharpReleaseNotes -Changelog $fixture.Replace("`n", "`r`n") -Version '1.2.0'
Assert-Equal -Expected $released.Body -Actual $crlf.Body -Name 'CRLF body'

$draft = Get-ClashSharpReleaseNotes -Changelog $fixture -Version '1.1.0'
Assert-Equal -Expected $false -Actual $draft.Released -Name 'Unreleased flag'
Assert-Equal -Expected $null -Actual $draft.Date -Name 'Unreleased date'

Assert-Rejected 'release-notes.unreleased' { Get-ClashSharpReleaseNotes -Changelog $fixture -Version '1.1.0' -RequireReleased }
Assert-Rejected 'release-notes.missing' { Get-ClashSharpReleaseNotes -Changelog $fixture -Version '9.9.9' }
Assert-Rejected 'release-notes.version-format' { Get-ClashSharpReleaseNotes -Changelog $fixture -Version '1.2' }
Assert-Rejected 'release-notes.duplicate' {
    Get-ClashSharpReleaseNotes -Changelog "## [1.0.0] - 2026-12-20`n- a`n## [1.0.0] - 2026-12-21`n- b" -Version '1.0.0'
}
Assert-Rejected 'release-notes.heading-format' {
    Get-ClashSharpReleaseNotes -Changelog "## [1.0.0] 2026-12-20`n- a" -Version '1.0.0'
}
Assert-Rejected 'release-notes.heading-format' {
    Get-ClashSharpReleaseNotes -Changelog "## Notes`n- a`n## [1.0.0] - 2026-12-20`n- b" -Version '1.0.0'
}
Assert-Rejected 'release-notes.heading-version' {
    Get-ClashSharpReleaseNotes -Changelog "## [1.0.0-beta] - 2026-12-20`n- a" -Version '1.0.0'
}
Assert-Rejected 'release-notes.date' {
    Get-ClashSharpReleaseNotes -Changelog "## [1.0.0] - 2026-13-01`n- a" -Version '1.0.0'
}
Assert-Rejected 'release-notes.empty' {
    Get-ClashSharpReleaseNotes -Changelog "## [1.0.0] - 2026-12-20`n`n[1.0.0]: https://example.invalid`n## [0.9.0] - 2026-01-01`n- a" -Version '1.0.0'
}

$root = Join-Path ([IO.Path]::GetTempPath()) ('release-notes-contract-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $root
try {
    $props = Join-Path $root 'Directory.Build.props'
    [IO.File]::WriteAllText($props, '<Project><PropertyGroup><VersionPrefix>2.10.0</VersionPrefix></PropertyGroup></Project>')
    Assert-Equal -Expected '2.10.0' -Actual (Get-ClashSharpVersionPrefix -RepositoryRoot $root) -Name 'Fixture VersionPrefix'
    foreach ($invalid in @('1.0', '01.0.0', '1.0.0.0', ' 1.0.0', '1.0.0-rc.1')) {
        [IO.File]::WriteAllText($props, "<Project><PropertyGroup><VersionPrefix>$invalid</VersionPrefix></PropertyGroup></Project>")
        Assert-Rejected 'release-notes.version-prefix-format' { Get-ClashSharpVersionPrefix -RepositoryRoot $root }
    }
    [IO.File]::WriteAllText($props, '<Project><PropertyGroup><VersionPrefix>1.0.0</VersionPrefix><VersionPrefix>1.0.1</VersionPrefix></PropertyGroup></Project>')
    Assert-Rejected 'release-notes.version-prefix-count' { Get-ClashSharpVersionPrefix -RepositoryRoot $root }
    Remove-Item -LiteralPath $props
    Assert-Rejected 'release-notes.version-prefix-missing' { Get-ClashSharpVersionPrefix -RepositoryRoot $root }
} finally {
    Remove-Item -LiteralPath $root -Recurse -Force
}

"Release notes contract passed: $($script:checks) checks; CHANGELOG.md has the $version section ($(if ($current.Released) { $current.Date } else { 'unreleased' }))."
