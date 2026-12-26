#Requires -Version 7.0

<#
.SYNOPSIS
Expands the offline GeoData inputs pinned for ClashSharp 1.0.0.
.DESCRIPTION
Verifies the compressed and expanded bytes and enforces a per-file length ceiling.
No network access is needed. Existing cache files must match the current pins.
Does not install anything or modify system networking. Run Prepare-GeoData.ps1 to stage the cache.
.PARAMETER Destination
Ordinary local cache directory. Defaults to the ignored release-inputs artifact directory.
.PARAMETER StageGeoData
Copies the verified cache to the application content directory before building or testing.
#>
[CmdletBinding()]
param(
    [ValidateNotNullOrEmpty()]
    [string] $Destination = (Join-Path $PSScriptRoot '..\artifacts\release-inputs\1.0.0\geodata'),
    [switch] $StageGeoData
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$installerRoot = Join-Path $PSScriptRoot '..\ClashSharp\Installer'
Import-Module -Name (Join-Path $installerRoot 'PackagingContract.psm1') -Force
$pinPath = Assert-ClashSharpOrdinaryPath -LiteralPath (Join-Path $installerRoot 'release-inputs.json') -RequireFile
if ((Get-Item -LiteralPath $pinPath).Length -gt 65536) {
    throw 'Release input manifest exceeds its byte budget.'
}
$pins = Get-Content -LiteralPath $pinPath -Raw | ConvertFrom-Json -AsHashtable -Depth 8
$expectedNames = @('Country.mmdb', 'GeoIP.dat', 'GeoSite.dat', 'ASN.mmdb')
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
if ($pins.schemaVersion -ne 1 -or $pins.productVersion -cne '1.0.0' -or
    $pins.geoData.dbIpMonth -cnotmatch '^\d{4}-(0[1-9]|1[0-2])\z' -or
    $pins.geoData.geoSiteRelease -cnotmatch '^[0-9]{14}\z' -or
    $pins.geoData.geoSiteCommit -cnotmatch '^[0-9a-f]{40}\z' -or $pins.geoData.files.Count -ne 4) {
    throw 'Release input manifest is outside the 1.0.0 acquisition contract.'
}
foreach ($asset in $pins.geoData.files) {
    if ($asset.name -cnotin $expectedNames -or -not $seen.Add($asset.name) -or
        $asset.sha256 -cnotmatch '^[0-9a-f]{64}\z' -or $asset.compressedSha256 -cnotmatch '^[0-9a-f]{64}\z' -or
        $asset.sourceSha256 -cnotmatch '^[0-9a-f]{64}\z' -or
        ($asset.length -isnot [long] -and $asset.length -isnot [int]) -or
        ($asset.compressedLength -isnot [long] -and $asset.compressedLength -isnot [int]) -or
        $asset.compressedLength -lt 1 -or $asset.compressedLength -gt 67108864 -or
        $asset.length -lt 1 -or $asset.length -gt 268435456) {
        throw 'Release input manifest contains an invalid asset.'
    }
    if ($asset.name -ceq 'GeoIP.dat') {
        $converter = Assert-ClashSharpOrdinaryPath -LiteralPath (Join-Path $PSScriptRoot 'Build-GeoIp.py') -RequireFile
        if ((Get-FileHash -LiteralPath $converter -Algorithm SHA256).Hash.ToLowerInvariant() -cne $asset.converterSha256) {
            throw 'The GeoIP converter does not match the reviewed source.'
        }
    }
}
$root = Assert-ClashSharpOrdinaryPath -LiteralPath $Destination -AllowMissing
$null = New-Item -ItemType Directory -Path $root -Force
$root = Assert-ClashSharpOrdinaryPath -LiteralPath $root -RequireDirectory
foreach ($asset in $pins.geoData.files) {
    $path = Assert-ClashSharpOrdinaryPath -LiteralPath (Join-Path $root $asset.name) -AllowMissing
    $archive = Assert-ClashSharpOrdinaryPath -LiteralPath (Join-Path $installerRoot "GeoDataInputs/$($asset.name).gz") -RequireFile
    $inputStream = [IO.File]::Open($archive, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        if ($inputStream.Length -ne $asset.compressedLength -or
            [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($inputStream)).ToLowerInvariant() -cne $asset.compressedSha256) {
            throw "Compressed GeoData input differs from its pin: $($asset.name)"
        }
        if (-not (Test-Path -LiteralPath $path)) {
            $inputStream.Position = 0
            $temporaryPath = Join-Path $root ('.expand-' + [Guid]::NewGuid().ToString('N'))
            $outputStream = [IO.File]::Open($temporaryPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
            try {
                $gzip = [IO.Compression.GZipStream]::new($inputStream, [IO.Compression.CompressionMode]::Decompress, $true)
                try {
                    $buffer = [byte[]]::new(65536)
                    $received = 0L
                    while (($count = $gzip.Read($buffer, 0, $buffer.Length)) -gt 0) {
                        $received += $count
                        if ($received -gt $asset.length) { throw "GeoData input exceeded its declared length: $($asset.name)" }
                        $outputStream.Write($buffer, 0, $count)
                    }
                    $outputStream.Flush($true)
                } finally { $gzip.Dispose() }
                $outputStream.Dispose()
                if ($received -ne $asset.length -or
                    (Get-FileHash -LiteralPath $temporaryPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $asset.sha256) {
                    throw "Expanded GeoData input differs from its pin: $($asset.name)"
                }
                [IO.File]::Move($temporaryPath, $path)
            } finally {
                $outputStream.Dispose()
                if (Test-Path -LiteralPath $temporaryPath) { Remove-Item -LiteralPath $temporaryPath -Force }
            }
        }
    } finally { $inputStream.Dispose() }
    $file = Get-Item -LiteralPath (Assert-ClashSharpOrdinaryPath -LiteralPath $path -RequireFile)
    if ($file.Length -ne $asset.length -or
        (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $asset.sha256) {
        throw "Cached input does not match the release pin: $($asset.name)"
    }
    Write-Output "Verified $($asset.name): $($asset.length) bytes, SHA-256 $($asset.sha256)"
}
Write-Output "All four pinned GeoData inputs are ready in $root"
if ($StageGeoData) {
    $assets = foreach ($asset in $pins.geoData.files) { Join-Path $root $asset.name }
    & (Join-Path $PSScriptRoot 'Prepare-GeoData.ps1') -AssetPath $assets
}
