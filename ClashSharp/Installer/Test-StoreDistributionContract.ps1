#Requires -Version 7.4
<#
.SYNOPSIS
    Checks the two installation identities and Store link activation without building or signing.
.DESCRIPTION
    Checks a local-only preview, a synthetic reservation before and after publication, manifest
    isolation, malformed catalogs and the build guards. Does not install an application or access a Store account.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'PackagingContract.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'StoreDistribution.psm1') -Force

function Assert-StoreContractRejection {
    <#
    .SYNOPSIS
        Confirms the specific rejection, including the stable diagnostic.
    .DESCRIPTION
        Fails the contract if an invalid input is accepted or rejected for an unrelated reason.
    .PARAMETER Operation
        Read-only validation or an isolated fixture operation.
    .PARAMETER Diagnostic
        Expected rejection.
    #>
    param([Parameter(Mandatory)][scriptblock] $Operation, [Parameter(Mandatory)][string] $Diagnostic)
    try { $null = & $Operation } catch {
        if ($_.Exception.Message -ceq $Diagnostic) { return }
        throw
    }
    throw "Expected rejection: $Diagnostic"
}

$parent = Assert-ClashSharpOrdinaryPath -LiteralPath ([IO.Path]::GetTempPath().TrimEnd('\')) -RequireDirectory
$root = Join-Path $parent ('clashsharp-store-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $root
$catalog = Join-Path $root 'catalog.json'
$previewFile = Join-Path $root 'Preview.appxmanifest'
$officialFile = Join-Path $root 'Submission.appxmanifest'
$source = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../ClashSharp/Package.appxmanifest'))
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../ClashSharp/ClashSharp.csproj'))
$before = (Get-FileHash -LiteralPath $source).Hash
try {
    $preview = Get-ClashSharpStoreProfile -Mode Preview
    if ($preview.PublicUrl -or $preview.ProductId -or $preview.Published -or
        $preview.PackageFamilyName -cne 'WaterRun.ClashSharp.StorePreview_p0ne6qnv360kj') { throw 'store.test.preview' }
    $previewXml = New-ClashSharpStoreManifest -Profile $preview -Source $source -Destination $previewFile
    $data = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../ClashSharp.Core/Distribution/MicrosoftStore.json') -Raw | ConvertFrom-Json -AsHashtable
    $data.product = $null
    $data | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $catalog
    Assert-StoreContractRejection { Get-ClashSharpStoreProfile -Mode Submission -CatalogPath $catalog } 'store.product.not_reserved'
    $publisher = 'CN=Offline identity test'
    $test = [ordered]@{
        name = 'Example.TestPackage'
        publisher = $publisher
        publisherDisplayName = 'Test & Company'
        packageFamilyName = 'Example.TestPackage_' + (Get-ClashSharpPublisherId -Publisher $publisher)
        productId = '9TEST0000000'
        published = $false
    }
    $data.product = $test
    $data | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $catalog
    $reserved = Get-ClashSharpStoreProfile -Mode Submission -CatalogPath $catalog
    if ($reserved.PublicUrl -or $reserved.Distribution -cne 'Store') { throw 'store.test.unpublished' }
    $official = New-ClashSharpStoreManifest -Profile $reserved -Source $source -Destination $officialFile
    if ($official.Package.Identity.Name -cne $test.name -or $official.Package.Identity.Publisher -cne $test.publisher -or
        $official.Package.Properties.PublisherDisplayName -cne $test.publisherDisplayName -or
        $official.Package.Properties.DisplayName -cne 'Clash#' -or $previewXml.Package.Properties.DisplayName -cne 'Clash# Store Preview' -or
        $official.OuterXml.Contains($preview.Activator) -or -not $official.OuterXml.Contains($reserved.Activator) -or
        $official.OuterXml.Contains('PhoneIdentity') -or $official.OuterXml.Contains('windows.service') -or
        (Get-FileHash -LiteralPath $source).Hash -cne $before) { throw 'store.test.isolation' }

    $test.published = $true
    $data | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $catalog
    $published = Get-ClashSharpStoreProfile -Mode Submission -CatalogPath $catalog
    if ($published.PublicUrl -cne 'https://apps.microsoft.com/detail/9TEST0000000') { throw 'store.test.listing' }
    foreach ($field in @('name', 'publisher', 'packageFamilyName', 'publisherDisplayName', 'productId')) {
        $previous = $test[$field]
        $test[$field] = if ($field -eq 'productId') { '9TEST0000000#redirect' } else { '' }
        $data | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $catalog
        $code = if ($field -eq 'productId') { 'store.catalog.reservation' } else { 'store.catalog.identity' }
        Assert-StoreContractRejection { Get-ClashSharpStoreProfile -Mode Submission -CatalogPath $catalog } $code
        $test[$field] = $previous
    }
    $data.preview.published = $true
    $data | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $catalog
    Assert-StoreContractRejection { Get-ClashSharpStoreProfile -Mode Preview -CatalogPath $catalog } 'store.catalog.preview'
    '{"schemaVersion":1,"schemaVersion":1,"product":null,"preview":null}' | Set-Content -LiteralPath $catalog
    Assert-StoreContractRejection { Get-ClashSharpStoreProfile -Mode Preview -CatalogPath $catalog } 'store.catalog.schema'

    $cases = @(
        @{ properties = @('-p:ClashSharpDistribution=StorePreview', '-p:ClashSharpInstallerServiceRoot=unexpected'); reason = 'cannot contain the installer service' }
        @{ properties = @('-p:ClashSharpDistribution=Invalid'); reason = 'Unknown ClashSharp distribution' }
        @{ properties = @('-p:ClashSharpDistribution=Store', '-p:GenerateAppxPackageOnBuild=true'); reason = 'requires a generated Store manifest' }
        @{ properties = @("-p:ClashSharpStoreManifestPath=$previewFile"); reason = 'must use its own manifest' }
    )
    foreach ($case in $cases) {
        $arguments = @('msbuild', $project, '-nologo', '-t:ValidateClashSharpDistribution', '-p:Platform=x64') + $case.properties
        $lines = dotnet @arguments 2>&1 | Out-String
        if ($LASTEXITCODE -eq 0 -or -not $lines.Contains($case.reason, [StringComparison]::Ordinal)) {
            throw "Store build guard failed: $lines"
        }
    }
    dotnet msbuild $project -nologo -t:ValidateClashSharpDistribution -p:Platform=x64 -p:GenerateAppxPackageOnBuild=true -p:ClashSharpDistribution=StorePreview "-p:ClashSharpStoreManifestPath=$previewFile"
    if ($LASTEXITCODE -ne 0) { throw 'store.test.valid_profile' }
    Write-Output 'Store contracts passed for isolated identity, unlisted and published products, catalog validation and four MSBuild guards.'
} finally {
    $resolved = Assert-ClashSharpOrdinaryPath -LiteralPath $root -RequireDirectory
    if ([IO.Path]::GetDirectoryName($resolved) -cne $parent -or
        [IO.Path]::GetFileName($resolved) -cnotmatch '^clashsharp-store-[a-f0-9]{32}$') { throw 'store.fixture.root' }
    foreach ($file in @($catalog, $previewFile, $officialFile)) {
        if (Test-Path -LiteralPath $file) {
            $null = Assert-ClashSharpOrdinaryPath -LiteralPath $file -RequireFile
            Remove-Item -LiteralPath $file -Force
        }
    }
    if (@(Get-ChildItem -LiteralPath $resolved -Force).Count) { throw 'store.fixture.unexpected' }
    Remove-Item -LiteralPath $resolved
}
