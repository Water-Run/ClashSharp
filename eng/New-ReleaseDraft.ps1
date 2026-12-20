#Requires -Version 5.1
<#
.SYNOPSIS
    Checks the target repository before requesting one draft from a verified bundle.
.DESCRIPTION
    The caller supplies the GitHub CLI transport. Only an explicit missing tag and a
    successful release listing allow creation. A failed lookup never means absence.
.PARAMETER Repository
    GitHub repository in owner/name form.
.PARAMETER Commit
    Full build commit from the signed installer.
.PARAMETER Version
    Three-component release version.
.PARAMETER ArchivePath
    Verified ZIP asset.
.PARAMETER SumsPath
    SHA-256 file accompanying the ZIP.
.PARAMETER NotesPath
    Release notes produced by the bundle tool.
.PARAMETER InvokeGitHub
    Runs one argument vector and returns ExitCode and Lines. Tests provide an offline recorder.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Repository,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}\z')][string] $Commit,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+\z')][string] $Version,
    [Parameter(Mandatory)][string] $ArchivePath,
    [Parameter(Mandatory)][string] $SumsPath,
    [Parameter(Mandatory)][string] $NotesPath,
    [Parameter(Mandatory)][scriptblock] $InvokeGitHub
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$tag = "v$Version"
$compare = & $InvokeGitHub -Arguments @('api', "repos/$Repository/compare/$Commit...main", '--jq', '.status')
if ($compare.ExitCode -ne 0 -or $compare.Lines.Count -ne 1 -or $compare.Lines[0] -cnotin @('ahead', 'identical')) {
    throw 'release-bundle.commit-not-on-main'
}

$ref = & $InvokeGitHub -Arguments @('api', '--include', "repos/$Repository/git/ref/tags/$tag")
if ($ref.ExitCode -eq 0) { throw 'release-bundle.tag-exists' }
if ($ref.ExitCode -ne 1 -or $ref.Lines.Count -lt 1 -or $ref.Lines[0] -cnotmatch '^HTTP/[0-9.]+ 404(?: |$)') {
    throw 'release-bundle.tag-lookup-failed'
}

# Include drafts visible to the publishing account even when no Git tag exists yet.
$list = & $InvokeGitHub -Arguments @('api', "repos/$Repository/releases?per_page=100", '--paginate', '--jq', '.[].tag_name')
if ($list.ExitCode -ne 0) { throw 'release-bundle.release-lookup-failed' }
if ($list.Lines -ccontains $tag) { throw 'release-bundle.release-exists' }

$created = & $InvokeGitHub -Arguments @('release', 'create', $tag, $ArchivePath, $SumsPath, '--repo', $Repository,
    '--draft', '--target', $Commit, '--title', "Clash# $Version", '--notes-file', $NotesPath)
if ($created.ExitCode -ne 0 -or !$created.Lines.Count -or [string]::IsNullOrWhiteSpace($created.Lines[-1])) {
    throw 'release-bundle.draft-failed'
}
return $created.Lines[-1]
