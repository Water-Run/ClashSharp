Set-StrictMode -Version Latest

$script:VersionPattern = '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$'
$script:VersionHeadingPattern = '^## \[(?<version>[^\]]+)\] - (?<date>Unreleased|[0-9]{4}-[0-9]{2}-[0-9]{2})$'
$script:LinkReferencePattern = '^\[[^\]]+\]:\s+\S'

function Get-ClashSharpVersionPrefix {
    <#
    .SYNOPSIS
        Reads the single repository VersionPrefix that every product version derives from.
    .DESCRIPTION
        Parses Directory.Build.props as XML and returns its only VersionPrefix as a three-part
        numeric version without leading zeros. A missing, repeated or malformed value is a
        terminating error, so release notes are never selected for a guessed version.
    .PARAMETER RepositoryRoot
        Repository directory that contains Directory.Build.props.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string] $RepositoryRoot)

    $propsPath = Join-Path $RepositoryRoot 'Directory.Build.props'
    if (-not (Test-Path -LiteralPath $propsPath -PathType Leaf)) { throw 'release-notes.version-prefix-missing' }
    $document = [xml][IO.File]::ReadAllText($propsPath)
    $nodes = @($document.SelectNodes('/Project/PropertyGroup/VersionPrefix'))
    if ($nodes.Count -ne 1) { throw 'release-notes.version-prefix-count' }
    $version = [string]$nodes[0].InnerText
    if ($version -cnotmatch $script:VersionPattern) { throw 'release-notes.version-prefix-format' }
    return $version
}

function Get-ClashSharpReleaseNotes {
    <#
    .SYNOPSIS
        Selects the changelog section of one version as release notes.
    .DESCRIPTION
        Every second-level heading must be `## [Unreleased]` or `## [x.y.z] - Unreleased|YYYY-MM-DD`,
        and each version may appear once. Returns the version, its release date or null, and the
        section body without surrounding blank lines or trailing link reference definitions.
        An absent, duplicated or empty section, a malformed heading or an impossible date is a
        terminating error. With RequireReleased, a section still marked Unreleased is rejected.
    .PARAMETER Changelog
        Complete changelog text; CRLF and LF line endings are both accepted.
    .PARAMETER Version
        Exact three-part version whose section is returned.
    .PARAMETER RequireReleased
        Rejects a section whose heading has no release date.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][AllowEmptyString()][string] $Changelog,
        [Parameter(Mandatory)][string] $Version,
        [switch] $RequireReleased
    )

    if ($Version -cnotmatch $script:VersionPattern) { throw 'release-notes.version-format' }
    $lines = $Changelog.Replace("`r`n", "`n").Split([char]"`n")
    $headings = [Collections.Generic.List[int]]::new()
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $selected = -1
    $date = $null
    for ($index = 0; $index -lt $lines.Length; $index++) {
        $line = $lines[$index]
        if (-not $line.StartsWith('## ', [StringComparison]::Ordinal)) { continue }
        $headings.Add($index)
        if ($line -ceq '## [Unreleased]') { continue }
        if ($line -cnotmatch $script:VersionHeadingPattern) { throw 'release-notes.heading-format' }
        $headingVersion = $Matches['version']
        $headingDate = $Matches['date']
        if ($headingVersion -cnotmatch $script:VersionPattern) { throw 'release-notes.heading-version' }
        if (-not $seen.Add($headingVersion)) { throw 'release-notes.duplicate' }
        if ($headingDate -cne 'Unreleased') {
            $parsed = [DateTime]::MinValue
            if (-not [DateTime]::TryParseExact($headingDate, 'yyyy-MM-dd',
                    [Globalization.CultureInfo]::InvariantCulture,
                    [Globalization.DateTimeStyles]::None, [ref]$parsed)) {
                throw 'release-notes.date'
            }
        }
        if ($headingVersion -ceq $Version) {
            $selected = $index
            $date = if ($headingDate -ceq 'Unreleased') { $null } else { $headingDate }
        }
    }
    if ($selected -lt 0) { throw 'release-notes.missing' }
    if ($RequireReleased -and $null -eq $date) { throw 'release-notes.unreleased' }

    $end = $lines.Length
    foreach ($heading in $headings) {
        if ($heading -gt $selected) { $end = $heading; break }
    }
    $first = $selected + 1
    $last = $end - 1
    while ($last -ge $first -and ([string]::IsNullOrWhiteSpace($lines[$last]) -or $lines[$last] -cmatch $script:LinkReferencePattern)) {
        $last--
    }
    while ($first -le $last -and [string]::IsNullOrWhiteSpace($lines[$first])) { $first++ }
    if ($first -gt $last) { throw 'release-notes.empty' }

    [pscustomobject][ordered]@{
        Version = $Version
        Date = $date
        Released = $null -ne $date
        Body = [string]::Join("`n", $lines[$first..$last])
    }
}

Export-ModuleMember -Function Get-ClashSharpVersionPrefix, Get-ClashSharpReleaseNotes
