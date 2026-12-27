#Requires -Version 7.4
<#
.SYNOPSIS
    Builds and verifies a separate x64 Microsoft Store MSIX from a locked solution restore.
.DESCRIPTION
    Preview uses an explicitly local identity. Submission requires the reserved Partner Center
    identity. Neither path signs a package, imports trust, changes the installer or uploads a file.
    The MSIX in the delivery directory is unsigned. Windows Sandbox signs a copy for testing.
.PARAMETER Mode
    Preview or Submission. No fallback from missing production values to the preview identity.
.PARAMETER OutputRoot
    Optional new output directory. Defaults to a unique directory beneath artifacts/store.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Preview', 'Submission')][string] $Mode,
    [string] $OutputRoot
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'PackagingContract.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'StoreDistribution.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'ThirdPartyNotices.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'SourceMaterials.psm1') -Force
$profileInfo = Get-ClashSharpStoreProfile -Mode $Mode
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$release = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'release-inputs.json') -Raw | ConvertFrom-Json
$app = Join-Path $root 'ClashSharp/ClashSharp'
$watchdog = Join-Path $root 'ClashSharp/ClashSharp.RecoveryWatchdog/ClashSharp.RecoveryWatchdog.csproj'
if (-not $OutputRoot) {
    $OutputRoot = Join-Path $root ('artifacts/store/' + $profileInfo.Distribution + '-' + [guid]::NewGuid().ToString('N'))
}
$run = Assert-ClashSharpOrdinaryPath -LiteralPath ([IO.Path]::GetFullPath($OutputRoot)) -AllowMissing
if (Test-Path -LiteralPath $run) { throw 'store.output.must_be_new' }
$stage = Join-Path $run 'stage'
$delivery = Join-Path $run 'delivery'
$packageRoot = (Join-Path $stage 'packages') + [IO.Path]::DirectorySeparatorChar
$helpers = Join-Path $stage 'watchdog'
$noticesPath = Join-Path $stage 'THIRD-PARTY-NOTICES.zip'
$materialsPath = Join-Path $stage 'MIHOMO-SOURCE-MATERIALS.zip'
$manifestPath = Join-Path $stage 'Package.appxmanifest'
$null = [IO.Directory]::CreateDirectory($packageRoot)
$null = Assert-ClashSharpOrdinaryPath -LiteralPath $packageRoot -RequireDirectory
$manifest = New-ClashSharpStoreManifest -Profile $profileInfo -Source (Join-Path $app 'Package.appxmanifest') -Destination $manifestPath
if ($manifest.Package.Identity.Version -cne ($release.productVersion + '.0')) { throw 'store.release.version' }

Push-Location -LiteralPath $root
try {
    $sdk = (dotnet --version)
    if ($LASTEXITCODE -ne 0 -or $sdk -cne $release.dotnetSdkVersion) { throw 'store.release.sdk' }
    $notices = New-ClashSharpThirdPartyNotices -RepositoryRoot $root -OutputPath $noticesPath
    $null = Get-ClashSharpThirdPartyNoticesContract -LiteralPath $noticesPath
    $materials = New-ClashSharpMihomoSourceMaterials -RepositoryRoot $root -InputRoot (
        Join-Path $root ('artifacts/release-inputs/' + $release.productVersion + '/source-materials')
    ) -OutputPath $materialsPath

    $common = @(
        '-c', 'Release', '--no-restore', '-p:Platform=x64', '-r', 'win-x64', '--self-contained', 'true',
        '-p:DebugSymbols=false', '-p:DebugType=None', '-p:PublishReadyToRun=true',
        '-p:PublishTrimmed=false', ('-p:ClashSharpDistribution=' + $profileInfo.Distribution)
    )
    $component = @(
        '-p:ClashSharpFormalInstallerComponent=true', '-p:PublishSingleFile=true',
        '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true',
        '-p:PublishDocumentationFiles=false', '-o', $helpers
    )
    dotnet publish $watchdog @common @component
    if ($LASTEXITCODE -ne 0) { throw 'store.watchdog.publish' }
    $null = Get-ClashSharpDirectoryContract -LiteralPath $helpers
    $package = @(
        '-p:GenerateAppxPackageOnBuild=true', '-p:WindowsAppSDKSelfContained=false',
        '-p:AppxBundle=Never', '-p:AppxSymbolPackageEnabled=false', '-p:AppxPackageSigningEnabled=false',
        ('-p:AppxPackageDir=' + $packageRoot), ('-p:PublishDir=' + (Join-Path $stage 'publish')),
        ('-p:ClashSharpInstallerWatchdogRoot=' + $helpers), ('-p:ClashSharpStoreManifestPath=' + $manifestPath),
        ('-p:ClashSharpThirdPartyNoticesPath=' + $noticesPath)
    )
    dotnet publish (Join-Path $app 'ClashSharp.csproj') @common @package
    if ($LASTEXITCODE -ne 0) { throw 'store.app.publish' }
    $null = Get-ClashSharpDirectoryContract -LiteralPath $packageRoot
    $all = @(Get-ChildItem -LiteralPath $packageRoot -File -Recurse -Filter '*.msix')
    $primary = @($all | Where-Object { $_.FullName -notmatch '[\\/]Dependencies[\\/]' })
    $runtime = @($all | Where-Object { $_.FullName -match '[\\/]Dependencies[\\/]x64[\\/]' })
    if ($primary.Count -ne 1 -or $runtime.Count -ne 1 -or
        (Get-FileHash -LiteralPath $runtime[0].FullName).Hash.ToLowerInvariant() -cne $release.windowsAppRuntime.sha256) {
        throw 'store.package.layout'
    }
    $msix = $primary[0].FullName
    $null = Assert-ClashSharpMsixThirdPartyNotices -LiteralPath $msix -ExpectedContract $notices
    $identity = Assert-ClashSharpStorePackage -LiteralPath $msix -Manifest $manifest -Profile $profileInfo -Release $release
    $null = [IO.Directory]::CreateDirectory($delivery)
    $null = Assert-ClashSharpOrdinaryPath -LiteralPath $delivery -RequireDirectory
    $fileName = 'ClashSharp-' + $profileInfo.Distribution + '-' + $identity.Version + '-x64.msix'
    $sources = [ordered]@{ $fileName = $msix; 'THIRD-PARTY-NOTICES.zip' = $noticesPath; 'MIHOMO-SOURCE-MATERIALS.zip' = $materialsPath }
    if ($Mode -eq 'Preview') { $sources['Microsoft.WindowsAppRuntime.2.msix'] = $runtime[0].FullName }
    $files = foreach ($name in $sources.Keys) {
        $dest = Join-Path $delivery $name
        $hash = (Get-FileHash -LiteralPath $sources[$name]).Hash
        [IO.File]::Copy($sources[$name], $dest, $false)
        if ((Get-FileHash -LiteralPath $dest).Hash -cne $hash) { throw 'store.output.hash' }
        [ordered]@{ file = $name; sha256 = $hash.ToLowerInvariant(); length = (Get-Item -LiteralPath $dest).Length }
    }
    $receipt = [ordered]@{
        schemaVersion = 1
        channel = $profileInfo.Distribution
        packageFamilyName = $identity.PackageFamilyName
        version = $identity.Version
        package = $fileName
        productId = $profileInfo.ProductId
        listing = $profileInfo.PublicUrl
        signed = $false
        previewOnly = $Mode -eq 'Preview'
        transparentProxyService = $false
        mihomoSource = $materials.SourceCommit
        sdk = $sdk
        files = @($files)
    }
    $receipt | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $delivery 'store-package.json') -Encoding utf8NoBOM
    Write-Host "Verified unsigned $($profileInfo.Distribution) package at $delivery"
} finally {
    Pop-Location
}
