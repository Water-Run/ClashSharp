#Requires -Version 5.1
<#
.SYNOPSIS
    Checks the localized README and guide links, dark themes and reduced-motion alternatives.
.PARAMETER RepositoryRoot
    Checkout containing the README files and docs/assets. Defaults to this repository.
#>
[CmdletBinding()]
param([string] $RepositoryRoot)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$PSBoundParameters.ContainsKey('RepositoryRoot')) {
    $RepositoryRoot = Split-Path -Parent $PSScriptRoot
}
$root = (Get-Item -LiteralPath $RepositoryRoot).FullName
$languages = [ordered]@{
    'README.md' = 'en'
    'README-zh.md' = 'zh-Hans'
    'README-zh-Hant.md' = 'zh-Hant'
    'README-ko.md' = 'ko'
    'README-ru.md' = 'ru'
    'README-fa.md' = 'fa'
}
# GitHub paths are case-sensitive even on a Windows checkout.
$assets = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$used = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($folder in 'guide', 'screenshots') {
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $root "docs/assets/$folder") -Recurse -File) {
        if ($file.Extension -in '.webp', '.png') {
            [void]$assets.Add('./' + $file.FullName.Substring($root.Length + 1).Replace('\', '/'))
        }
    }
}

function Test-AnimatedImage([string] $RelativePath) {
    if (!$assets.Contains($RelativePath)) { throw "Unknown gallery image $RelativePath" }
    # WebP animation flag in the VP8X header, or APNG animation control before IDAT.
    $stream = [IO.File]::OpenRead((Join-Path $root $RelativePath))
    try {
        $buffer = [byte[]]::new(128)
        $length = $stream.Read($buffer, 0, $buffer.Length)
        $header = [Text.Encoding]::ASCII.GetString($buffer, 0, $length)
        if ($length -gt 20 -and $header.StartsWith('RIFF') -and $header.Substring(8, 8) -ceq 'WEBPVP8X') {
            return ($buffer[20] -band 2) -ne 0
        }
        return $header.Contains('IHDR') -and $header.Contains('acTL')
    } finally {
        $stream.Dispose()
    }
}

$dark = '(prefers-color-scheme: dark)'
$reduce = '(prefers-reduced-motion: reduce)'
function Read-Gallery([string] $doc, [string] $locale) {
    $pathToDoc = Join-Path $root $doc
    $directory = Split-Path -Parent $pathToDoc
    $markdown = [IO.File]::ReadAllText($pathToDoc)
    foreach ($link in [regex]::Matches($markdown, '(?:\]\(|href="|src="|srcset=")(\.{1,2}/[^"#)\s]+)')) {
        $target = [IO.Path]::GetFullPath((Join-Path $directory $link.Groups[1].Value))
        if (!$target.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::Ordinal) -or
            !(Test-Path -LiteralPath $target -PathType Leaf)) { throw "$doc broken link $($link.Groups[1].Value)" }
    }
    # Compare paths in the same coordinate system in the root and topic pages.
    if ($directory -ne $root) {
        $markdown = $markdown.Replace('../../assets/', './docs/assets/')
    } else {
        $pictures = [regex]::Matches($markdown, '<picture>').Count
        $linked = [regex]::Matches($markdown, ('<a href="\./docs/guides/' + $locale + '/[\w-]+\.md"><picture>')).Count
        if ($pictures -eq 0 -or $pictures -ne $linked) { throw "$doc missing localized guide link on a preview" }
    }
    $gallery = [Collections.Generic.List[string]]::new()
    foreach ($link in [regex]::Matches($markdown, '(?:src|srcset)="(\./docs/assets/[^"]+)"')) {
        $path = $link.Groups[1].Value
        if (!$assets.Contains($path)) { throw "$doc missing asset $path" }
        [void]$used.Add($path)
    }
    # Each local picture contains simple HTML void elements. Parse just these fragments.
    foreach ($match in [regex]::Matches($markdown, '(?s)<picture>.*?</picture>')) {
        $fragment = $match.Value -replace '(<(?:img|source)\b[^>]*?)/?>', '$1/>'
        # Keep HTML entities such as the Persian text's left-to-right mark intact.
        $picture = ([xml]$fragment.Replace('&', '&amp;')).DocumentElement
        $fallback = $picture.SelectSingleNode('img')
        if (!$fallback -or [string]::IsNullOrWhiteSpace($fallback.GetAttribute('alt'))) {
            throw "$doc picture without fallback or alternative text"
        }
        $src = $fallback.GetAttribute('src')
        $guide = "./docs/assets/guide/$locale/"
        $animated = Test-AnimatedImage $src
        # The theme comparison deliberately shows both themes in one recording.
        $comparison = $src -ceq "$($guide)theme.webp"
        $expected = [ordered]@{}
        if ($animated) {
            $poster = $src -replace '\.(webp|png)$', '.still.webp'
            if (!$comparison) { $expected["$dark and $reduce"] = $poster.Replace('.day.', '.night.') }
            $expected[$reduce] = $poster
        }
        if (!$comparison) {
            if ($src.StartsWith($guide)) {
                if (!$src.Contains('.day.')) { throw "$doc expected a light fallback for $src" }
                $expected[$dark] = $src.Replace('.day.', '.night.')
            } elseif ($src -cmatch '^\./docs/assets/screenshots/([^/]+)/([^/]+)\.png$') {
                $language = $Matches[1]
                $name = $Matches[2]
                if ($name -cne 'master' -and $language -cne $locale) { throw "$doc wrong locale for $src" }
                $expected[$dark] = "./docs/assets/guide/$language/$name.night.webp"
                if ($name -ceq 'master' -and $assets.Contains($src.Replace('master.png', 'master-dark.png'))) {
                    $expected[$dark] = $src.Replace('master.png', 'master-dark.png')
                }
            } else {
                throw "$doc unexpected picture path $src"
            }
        }
        # Browsers use the first matching source. Test the order as well as the paths.
        $sources = $picture.SelectNodes('source')
        if ($sources.Count -ne $expected.Count) { throw "$doc missing or extra source for $src" }
        $index = 0
        foreach ($pair in $expected.GetEnumerator()) {
            $source = $sources[$index++]
            if ($source.GetAttribute('media') -cne $pair.Key -or $source.GetAttribute('srcset') -cne $pair.Value) {
                throw "$doc expected $($pair.Key) to select $($pair.Value) for $src"
            }
            if ($pair.Key.Contains($reduce) -and (Test-AnimatedImage $pair.Value)) {
                throw "$doc animated reduced-motion fallback for $src"
            }
        }
        $gallery.Add([IO.Path]::GetFileName($src))
    }
    return $gallery -join ','
}

$baseline = $null
foreach ($entry in $languages.GetEnumerator()) {
    $locale = $entry.Value
    $pages = Get-ChildItem -LiteralPath (Join-Path $root "docs/guides/$locale") -File -Filter '*.md' |
        Sort-Object -Property Name
    $sections = @(
        Read-Gallery $entry.Key $locale
        foreach ($page in $pages) {
            $gallery = Read-Gallery "docs/guides/$locale/$($page.Name)" $locale
            "$($page.Name)=$gallery"
        }
    )
    $sequence = $sections -join '|'
    if ($null -eq $baseline) { $baseline = $sequence }
    if ($sequence -cne $baseline) { throw "$locale has different topics or images from the English guide" }
    Write-Output "$($entry.Key) and $(@($pages).Count) guide pages checked"
}

$assets.ExceptWith($used)
if ($assets.Count) { throw "Unreferenced gallery files: $($assets -join ', ')" }
Write-Output "Verified $($used.Count) image paths."
