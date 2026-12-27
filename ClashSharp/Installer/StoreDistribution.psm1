#Requires -Version 7.4
Set-StrictMode -Version Latest
Import-Module (Join-Path $PSScriptRoot 'PackagingContract.psm1')

function Get-ClashSharpStoreProfile {
    <#
    .SYNOPSIS
        Validates the embedded Store catalog before a package or link is generated.
    .DESCRIPTION
        Requires the exact package family, canonical publisher and a separate activation switch.
        The preview has no Store product ID and cannot be published.
    .PARAMETER Mode
        Selects the isolated local identity or the reserved Partner Center product.
    .PARAMETER CatalogPath
        Catalog file. Production callers always use the tracked catalog.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][ValidateSet('Preview', 'Submission')][string] $Mode,
        [string] $CatalogPath
    )

    if (-not $PSBoundParameters.ContainsKey('CatalogPath')) {
        $CatalogPath = Join-Path $PSScriptRoot '../ClashSharp.Core/Distribution/MicrosoftStore.json'
    }
    $path = Assert-ClashSharpOrdinaryPath -LiteralPath ([IO.Path]::GetFullPath($CatalogPath)) -RequireFile
    if ((Get-Item -LiteralPath $path).Length -gt 16384) { throw 'store.catalog.length' }
    $text = [IO.File]::ReadAllText($path, [Text.UTF8Encoding]::new($false, $true))
    $document = [System.Text.Json.JsonDocument]::Parse($text)
    try {
        $root = $document.RootElement
        $keys = @($root.EnumerateObject() | ForEach-Object Name | Sort-Object -CaseSensitive)
        if (($keys -join ',') -cne 'preview,product,schemaVersion' -or $root.GetProperty('schemaVersion').GetInt32() -ne 1) {
            throw 'store.catalog.schema'
        }
        $identities = @{}
        foreach ($role in @('preview', 'product')) {
            $node = $root.GetProperty($role)
            if ($role -ceq 'product' -and $node.ValueKind -eq 'Null') { continue }
            $fields = @($node.EnumerateObject() | ForEach-Object Name | Sort-Object -CaseSensitive)
            if (($fields -join ',') -cne 'name,packageFamilyName,productId,published,publisher,publisherDisplayName') {
                throw 'store.catalog.fields'
            }

            $name = $node.GetProperty('name').GetString()
            $publisher = $node.GetProperty('publisher').GetString()
            $display = $node.GetProperty('publisherDisplayName').GetString()
            $family = $node.GetProperty('packageFamilyName').GetString()
            $id = $node.GetProperty('productId').GetString()
            $published = $node.GetProperty('published').GetBoolean()
            if ($name -cnotmatch '^[a-zA-Z0-9.-]{3,50}\z' -or $name -ieq '67dc1dc3-13fd-46c5-84f4-2932d94b566f' -or
                $publisher -cnotmatch '^CN=[^\p{Cc}]{1,509}\z' -or $publisher.Trim() -cne $publisher -or
                $display -cnotmatch '^[^\p{Cc}]{1,256}\z' -or $display.Trim() -cne $display -or
                $family -cne ($name + '_' + (Get-ClashSharpPublisherId -Publisher $publisher))) {
                throw 'store.catalog.identity'
            }
            if ($role -ceq 'preview') {
                if ($null -ne $id -or $published -or $name -cne 'WaterRun.ClashSharp.StorePreview' -or
                    $publisher -cne 'CN=ClashSharp Store Preview') { throw 'store.catalog.preview' }
            } elseif ($id -cnotmatch '^[A-Z0-9]{12}\z' -or $name -ieq $identities.preview.Name -or
                $publisher -ieq $identities.preview.Publisher) {
                throw 'store.catalog.reservation'
            }

            $identities[$role] = [pscustomobject]@{
                Name = $name
                Publisher = $publisher
                PublisherDisplayName = $display
                PackageFamilyName = $family
                ProductId = $id
                Published = $published
                Distribution = if ($role -ceq 'preview') { 'StorePreview' } else { 'Store' }
                Activator = if ($role -ceq 'preview') { '227F604B-9781-4E4A-B160-034AA4064DD9' } else { '0EECB0BD-D942-4BE9-B9FA-99A5621ECF4E' }
                PublicUrl = if ($published) { 'https://apps.microsoft.com/detail/' + $id } else { $null }
            }
        }
        if ($Mode -eq 'Preview') { return $identities.preview }
        if (-not $identities.ContainsKey('product')) { throw 'store.product.not_reserved' }
        return $identities.product
    } finally {
        $document.Dispose()
    }
}

function New-ClashSharpStoreManifest {
    <#
    .SYNOPSIS
        Derives a separate Store manifest without changing the standalone application manifest.
    .DESCRIPTION
        Creates a fresh output and changes identity, publisher and notification registration
        while preserving application, proxy recovery and resource declarations.
    .PARAMETER Profile
        Validated profile from Get-ClashSharpStoreProfile.
    .PARAMETER Source
        Standalone source manifest.
    .PARAMETER Destination
        New manifest in a private staging directory.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] $Profile,
        [Parameter(Mandatory)][string] $Source,
        [Parameter(Mandatory)][string] $Destination
    )

    $inputPath = Assert-ClashSharpOrdinaryPath -LiteralPath $Source -RequireFile
    $output = Assert-ClashSharpOrdinaryPath -LiteralPath $Destination -AllowMissing
    $options = [Xml.XmlReaderSettings]::new()
    $options.DtdProcessing = [Xml.DtdProcessing]::Prohibit
    $options.MaxCharactersInDocument = 1048576
    $reader = [Xml.XmlReader]::Create($inputPath, $options)
    $manifest = [Xml.XmlDocument]::new()
    try { $manifest.Load($reader) } finally { $reader.Dispose() }

    $package = $manifest.DocumentElement
    $identity = $package.SelectSingleNode("*[local-name()='Identity']")
    $version = [version]$identity.GetAttribute('Version')
    if ($version.Major -lt 1 -or $version.Revision -ne 0 -or $version.ToString(4) -cne $identity.GetAttribute('Version') -or
        [Math]::Max([Math]::Max($version.Major, $version.Minor), $version.Build) -gt 65535) { throw 'store.manifest.version' }
    if ($identity.GetAttribute('Name') -ieq $Profile.Name) { throw 'store.manifest.shared_identity' }
    $identity.SetAttribute('Name', $Profile.Name)
    $identity.SetAttribute('Publisher', $Profile.Publisher)
    $phone = $package.SelectSingleNode("*[local-name()='PhoneIdentity']")
    if ($phone) { $null = $package.RemoveChild($phone) }
    $properties = $package.SelectSingleNode("*[local-name()='Properties']")
    $properties.SelectSingleNode("*[local-name()='PublisherDisplayName']").InnerText = $Profile.PublisherDisplayName
    $toast = $package.SelectSingleNode(".//*[local-name()='ToastNotificationActivation']")
    $comClass = $package.SelectSingleNode(".//*[local-name()='ExeServer']/*[local-name()='Class']")
    if ($toast.GetAttribute('ToastActivatorCLSID') -cne $comClass.GetAttribute('Id') -or
        $toast.GetAttribute('ToastActivatorCLSID') -ieq $Profile.Activator) { throw 'store.manifest.activator' }
    $toast.SetAttribute('ToastActivatorCLSID', $Profile.Activator)
    $comClass.SetAttribute('Id', $Profile.Activator)
    if ($Profile.Distribution -ceq 'StorePreview') {
        $properties.SelectSingleNode("*[local-name()='DisplayName']").InnerText = 'Clash# Store Preview'
        foreach ($element in $package.SelectNodes('.//*[@DisplayName]')) {
            $element.SetAttribute('DisplayName', $element.GetAttribute('DisplayName').Replace('Clash#', 'Clash# Store Preview'))
        }
    }
    $file = [IO.File]::Open($output, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $manifest.Save($file) } finally { $file.Dispose() }
    return $manifest
}

function Assert-ClashSharpStorePackage {
    <#
    .SYNOPSIS
        Verifies the actual unsigned Store package and its distribution-specific managed resources.
    .DESCRIPTION
        Compares the packaged manifest, runtime, service boundary, pinned data and managed
        resource marker with the release inputs. Does not execute the payload.
    .PARAMETER LiteralPath
        Completed unsigned .msix.
    .PARAMETER Manifest
        Manifest generated for this build.
    .PARAMETER Profile
        Validated Store catalog entry.
    .PARAMETER Release
        Locked release inputs.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string] $LiteralPath,
        [Parameter(Mandatory)][xml] $Manifest,
        [Parameter(Mandatory)] $Profile,
        [Parameter(Mandatory)] $Release
    )

    $identity = Get-ClashSharpMsixIdentity -LiteralPath $LiteralPath
    Assert-ClashSharpMsixDeviceFamilies -SourceManifest $Manifest -PackageManifest $identity.Document
    $package = $identity.Document.DocumentElement
    $display = $package.SelectSingleNode("*[local-name()='Properties']/*[local-name()='PublisherDisplayName']")
    if ($identity.Name -cne $Profile.Name -or $identity.Publisher -cne $Profile.Publisher -or
        $display.InnerText -cne $Profile.PublisherDisplayName -or $identity.PackageFamilyName -cne $Profile.PackageFamilyName -or
        $identity.Version -cne ($Release.productVersion + '.0') -or $identity.Architecture -cne 'x64' -or
        $identity.IsFramework -or $identity.ResourceId -cne '' -or $identity.ApplicationId -cne 'App' -or
        $identity.ApplicationExecutable -cne 'ClashSharp.exe' -or $identity.ApplicationEntryPoint -cne 'Windows.FullTrustApplication') {
        throw 'store.package.identity'
    }
    $capabilities = @($package.SelectNodes("*[local-name()='Capabilities']/*") |
        ForEach-Object { $_.GetAttribute('Name') } | Sort-Object -CaseSensitive)
    if (($capabilities -join ',') -cne 'runFullTrust,unvirtualizedResources' -or
        $package.SelectNodes(".//*[@Category='windows.service' or local-name()='Service']").Count -ne 0 -or
        $package.SelectNodes(".//*[local-name()='StartupTask']").Count -ne 2 -or
        $package.SelectSingleNode(".//*[local-name()='ToastNotificationActivation']").GetAttribute('ToastActivatorCLSID') -cne $Profile.Activator -or
        $package.SelectSingleNode(".//*[local-name()='ExeServer']/*[local-name()='Class']").GetAttribute('Id') -cne $Profile.Activator) {
        throw 'store.package.extensions'
    }
    $dependencies = @(Get-ClashSharpMainPackageDependency -ManifestDocument $identity.Document)
    if ($dependencies.Count -ne 1 -or $dependencies[0].Name -cne $Release.windowsAppRuntime.name -or
        $dependencies[0].MinVersion -cne $Release.windowsAppRuntime.version -or
        $dependencies[0].Publisher -cne 'CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US') {
        throw 'store.package.framework'
    }
    $runtime = Get-ClashSharpMsixDotNetRuntimeContract -LiteralPath $LiteralPath
    if ($runtime.version -cne $Release.dotnetRuntimeVersion) { throw 'store.package.runtime' }
    $binaryDir = Join-Path $PSScriptRoot '../ClashSharp/Binaries'
    $mihomo = Get-Content -LiteralPath (Join-Path $binaryDir 'mihomo-manifest.json') -Raw | ConvertFrom-Json
    $zip = [IO.Compression.ZipFile]::OpenRead($LiteralPath)
    try {
        foreach ($file in $zip.Entries) {
            if ($file.FullName -match '(^|[/\\])(Setup\.exe|ClashSharp\.MihomoService[^/\\]*|AppxSignature\.p7x)$|^Binaries[/\\]Service[/\\]|\.(pfx|p12|cer|key|pdb)$') {
                throw 'store.package.forbidden_content'
            }
        }
        $helper = $zip.GetEntry('ClashSharp.RecoveryWatchdog.exe')
        if ($null -eq $helper -or $helper.Length -lt 1) { throw 'store.package.watchdog' }
        foreach ($asset in @($mihomo) + @($Release.geoData.files)) {
            $entryName = if ($asset -eq $mihomo) { 'Binaries/mihomo.exe' } else { 'Binaries/GeoData/' + $asset.name }
            $file = $zip.GetEntry($entryName)
            if ($null -eq $file -or $file.Length -ne $asset.length) { throw "store.package.asset $entryName" }
            $stream = $file.Open()
            try { $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
            finally { $stream.Dispose() }
            if ($digest.ToLowerInvariant() -cne $asset.sha256) { throw "store.package.digest $entryName" }
        }
        # Inspect PE metadata without loading or executing the packaged managed code.
        $core = $zip.GetEntry('ClashSharp.Core.dll')
        if ($null -eq $core -or $core.Length -gt 33554432) { throw 'store.package.core' }
        $memory = [IO.MemoryStream]::new()
        $source = $core.Open()
        try {
            $source.CopyTo($memory)
            $memory.Position = 0
            $pe = [System.Reflection.PortableExecutable.PEReader]::new($memory)
            try {
                $reader = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
                $catalogs = @($reader.ManifestResources | ForEach-Object {
                    $reader.GetString($reader.GetManifestResource($_).Name)
                } | Where-Object { $_.EndsWith('.MicrosoftStore.json', [StringComparison]::Ordinal) })
                if ($catalogs.Count -ne 1 -or $catalogs[0] -cne ('ClashSharp.' + $Profile.Distribution + '.MicrosoftStore.json')) {
                    throw 'store.package.channel_mismatch'
                }
            } finally { $pe.Dispose() }
        } finally {
            $source.Dispose()
            $memory.Dispose()
        }
    } finally {
        $zip.Dispose()
    }
    return $identity
}

Export-ModuleMember -Function Get-ClashSharpStoreProfile, New-ClashSharpStoreManifest, Assert-ClashSharpStorePackage
