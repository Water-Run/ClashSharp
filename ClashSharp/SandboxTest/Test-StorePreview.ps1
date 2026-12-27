#Requires -Version 5.1
<#
.SYNOPSIS
    Qualifies the local Store preview and optionally its interaction with a matching internal Setup.exe.
.DESCRIPTION
    Windows Sandbox only. Signs a private copy with a nonexportable short-lived guest key, tests the
    real registration, UI and data boundaries, and removes the exact preview and temporary trust.
    This does not reproduce Microsoft Store signing or online servicing. Use a fresh disposable guest.
.PARAMETER PreviewDirectory
    Read-only copy of the preview delivery folder.
.PARAMETER ReceiptSha256
    Host-verified SHA-256 of the preview delivery receipt.
.PARAMETER ResultsDirectory
    New guest output directory for the redacted observation.
.PARAMETER SetupPath
    Optional matching internal-candidate Setup.exe in its complete release directory.
.PARAMETER SetupSha256
    Host-verified SHA-256 of the internal candidate, required together with SetupPath.
.PARAMETER ExerciseNetwork
    While both editions are present, run the opt-in installed network test. Requires the guest SDK,
    locked solution restore, staged GeoData and matching source checkout. Compares WinHTTP as well
    as application ownership and records raw WinINet changes independently of package cleanup.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $PreviewDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string] $ReceiptSha256,
    [Parameter(Mandatory)][string] $ResultsDirectory,
    [string] $SetupPath,
    [ValidatePattern('^[A-Fa-f0-9]{64}$')][string] $SetupSha256,
    [switch] $ExerciseNetwork
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
if ([Environment]::UserName -cne 'WDAGUtilityAccount' -or
    [Environment]::GetFolderPath([Environment+SpecialFolder]::UserProfile) -ine 'C:\Users\WDAGUtilityAccount' -or
    $env:USERNAME -cne 'WDAGUtilityAccount' -or $env:USERPROFILE -ine 'C:\Users\WDAGUtilityAccount' -or
    $env:PROCESSOR_ARCHITECTURE -cne 'AMD64' -or $PSVersionTable.PSEdition -cne 'Desktop' -or
    (Get-ItemPropertyValue -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\ProductOptions' -Name ProductType) -cne 'WinNT') {
    throw 'sandbox.guest.required'
}
$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'sandbox.guest.elevation_required' }
Import-Module (Join-Path $PSScriptRoot 'SandboxInputContract.psm1') -Force
. (Join-Path $PSScriptRoot 'SandboxProductActions.ps1')
$previewName = 'WaterRun.ClashSharp.StorePreview'
$previewFamily = $previewName + '_p0ne6qnv360kj'
$standaloneName = '67dc1dc3-13fd-46c5-84f4-2932d94b566f'
$framework = 'Microsoft.WindowsAppRuntime.2'
$publisher = 'CN=ClashSharp Store Preview'
if ((Get-AppxPackage -Name $previewName) -or (Get-AppxPackage -Name $standaloneName) -or
    (Get-Service 'ClashSharpMihomo' -ErrorAction SilentlyContinue) -or (Get-Process 'ClashSharp*' -ErrorAction SilentlyContinue)) {
    throw 'sandbox.store.clean_guest_required'
}
if ($ExerciseNetwork -and -not $SetupPath) { throw 'sandbox.store.network_requires_setup' }
if ([bool]$SetupPath -ne [bool]$SetupSha256 -or
    ($SetupPath -and ((Split-Path -Leaf $SetupPath) -cne 'Setup.exe' -or (Get-SandboxFileSha256 $SetupPath) -ine $SetupSha256))) {
    throw 'sandbox.store.setup_identity'
}
$receiptPath = Join-Path $PreviewDirectory 'store-package.json'
if ((Get-SandboxFileSha256 $receiptPath) -ine $ReceiptSha256) { throw 'sandbox.store.receipt_digest' }
$receipt = Read-SandboxJson $receiptPath
if ($receipt.schemaVersion -ne 1 -or $receipt.channel -cne 'StorePreview' -or $receipt.previewOnly -ne $true -or
    $receipt.packageFamilyName -cne $previewFamily -or $receipt.productId -or $receipt.listing -or
    $receipt.signed -or $receipt.transparentProxyService -or $receipt.version -cnotmatch '^[1-9][0-9]*\.[0-9]+\.[0-9]+\.0$' -or
    $receipt.package -cne ('ClashSharp-StorePreview-' + $receipt.version + '-x64.msix')) { throw 'sandbox.store.preview_only' }
$previewFullName = $previewName + '_' + $receipt.version + '_x64__p0ne6qnv360kj'
$packageFile = Join-Path $PreviewDirectory $receipt.package
$dependency = Join-Path $PreviewDirectory ($framework + '.msix')
foreach ($file in @($packageFile, $dependency)) {
    $record = @($receipt.files | Where-Object file -CEQ ([IO.Path]::GetFileName($file)))
    if ($record.Count -ne 1 -or (Get-SandboxFileSha256 $file) -cne $record[0].sha256) { throw 'sandbox.store.file_digest' }
}
$kit = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\signtool.exe'
$signature = Get-AuthenticodeSignature -LiteralPath $kit
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -cnotmatch '(^|,\s*)O=Microsoft Corporation(,|$)' -or
    $null -eq $signature.TimeStamperCertificate) { throw 'sandbox.store.signing_tool' }
$before = Get-SandboxProxyFingerprint
$expectedProxy = $before
$frameworkBefore = @(Get-AppxPackage -Name $framework | ForEach-Object PackageFullName | Sort-Object)
$stage = Join-Path $env:TEMP ('clashsharp-store-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $ResultsDirectory
$null = New-Item -ItemType Directory -Path $stage
$msix = Join-Path $stage 'preview.msix'
$public = Join-Path $stage 'preview.cer'
$cert = $null
$trust = $null
$launched = $null
$lastLaunchStartedAt = 0
$frameworkAdded = $null
$report = [ordered]@{schemaVersion=1; previewOnly=$true; source=$ReceiptSha256; setup=$SetupSha256; stage='prepare'; passed=$false}

function Get-StoreTestFrameworkIdentity {
    <#
    .SYNOPSIS
        Resolves only the verified Microsoft x64 runtime expected by this test.
    .DESCRIPTION
        The manifest identifies the exact framework the guest may need to clean up, even
        if deployment fails between registering the framework and the main package.
    .PARAMETER Path
        Preview dependency from the host-verified receipt.
    #>
    param([Parameter(Mandatory)][string] $Path)
    $zip = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $entry = $zip.GetEntry('AppxManifest.xml')
        if ($null -eq $entry -or $entry.Length -gt 1048576) { throw 'sandbox.store.framework_manifest' }
        $options = [Xml.XmlReaderSettings]::new()
        $options.DtdProcessing = [Xml.DtdProcessing]::Prohibit
        $options.MaxCharactersInDocument = 1048576
        $stream = $entry.Open()
        try {
            $reader = [Xml.XmlReader]::Create($stream, $options)
            try {
                $document = [Xml.XmlDocument]::new()
                $document.Load($reader)
            } finally { $reader.Dispose() }
        } finally { $stream.Dispose() }
        $identity = $document.Package.Identity
        if ($identity.Name -cne 'Microsoft.WindowsAppRuntime.2' -or $identity.ProcessorArchitecture -ine 'x64' -or
            $identity.Publisher -cne 'CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US' -or
            $identity.Version -cnotmatch '^\d+\.\d+\.\d+\.\d+$' -or $document.Package.Properties.Framework -ine 'true') {
            throw 'sandbox.store.framework_identity'
        }
        return ($identity.Name + '_' + $identity.Version + '_x64__8wekyb3d8bbwe')
    } finally { $zip.Dispose() }
}

function Get-StoreTestRegistration {
    <#
    .SYNOPSIS
        Rejects ambiguous, untrusted or unexpected guest registrations before launch or removal.
    .DESCRIPTION
        Reads the identity, exact version, publisher and signature kind of the test-only package
        in the current guest account.
    #>
    param()
    $registered = @(Get-AppxPackage -Name $previewName)
    if ($registered.Count -ne 1 -or $registered[0].PackageFullName -cne $previewFullName -or
        $registered[0].PackageFamilyName -cne $previewFamily -or $registered[0].Publisher -cne $publisher -or
        [string]$registered[0].Status -ne 'Ok' -or [string]$registered[0].SignatureKind -notin 'Developer','Enterprise') {
        throw 'sandbox.store.registration'
    }
    return $registered[0]
}

try {
    [IO.File]::Copy($packageFile, $msix, $false)
    if ((Get-SandboxFileSha256 $msix) -cne ($receipt.files | Where-Object file -CEQ $receipt.package).sha256) {
        throw 'sandbox.store.stage_digest'
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($msix)
    try {
        if (@($archive.Entries | Where-Object { $_.FullName -match '(^AppxSignature\.p7x$|^Binaries/Service/|MihomoService\.exe$)' }).Count) {
            throw 'sandbox.store.forbidden_content'
        }
        $stream = $archive.GetEntry('ClashSharp.exe').Open()
        $hash = [Security.Cryptography.SHA256]::Create()
        try { $executableHash = [BitConverter]::ToString($hash.ComputeHash($stream)).Replace('-', '').ToLowerInvariant() }
        finally { $stream.Dispose(); $hash.Dispose() }
    } finally { $archive.Dispose() }
    $candidate = [pscustomobject]@{executable='ClashSharp.exe';executableSha256=$executableHash;familyName=$previewFamily;fullName=$previewFullName}
    $report.stage = 'sign'
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $publisher -KeyExportPolicy NonExportable -KeyLength 2048 -HashAlgorithm SHA256 -NotAfter ([DateTime]::Now.AddDays(1)) -CertStoreLocation 'Cert:\CurrentUser\My'
    $thumbprint = $cert.Thumbprint
    $null = Export-Certificate -Cert $cert -FilePath $public -Type CERT
    & $kit sign /fd SHA256 /sha1 $thumbprint $msix
    if ($LASTEXITCODE -ne 0) { throw 'sandbox.store.sign' }
    Remove-Item -LiteralPath ('Cert:\CurrentUser\My\' + $thumbprint) -DeleteKey
    $cert = $null
    $path = 'Cert:\LocalMachine\TrustedPeople\' + $thumbprint
    if (Test-Path -LiteralPath $path) { throw 'sandbox.store.trust_exists' }
    $trust = Import-Certificate -FilePath $public -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople'
    if ($trust.Thumbprint -cne $thumbprint -or $trust.HasPrivateKey) { throw 'sandbox.store.trust' }
    $report.signedSha256 = Get-SandboxFileSha256 $msix
    $report.stage = 'register'
    # Windows can remove an unused framework after it has been enumerated.
    # Supply the checked dependency to the same deployment as the package.
    $expectedFramework = Get-StoreTestFrameworkIdentity -Path $dependency
    if ($frameworkBefore.Count -gt 0 -and $frameworkBefore -cnotcontains $expectedFramework) {
        throw 'sandbox.store.foreign_framework'
    }
    if (-not $frameworkBefore.Count) { $frameworkAdded = $expectedFramework }
    $report.frameworkPresentAtEntry = $frameworkBefore.Count -gt 0
    Add-AppxPackage -Path $msix -DependencyPath $dependency
    if (-not (Get-AppxPackage -Name $framework | Where-Object PackageFullName -CEQ $expectedFramework)) {
        throw 'sandbox.store.framework_identity'
    }
    $app = Get-StoreTestRegistration
    $report.signatureKind = [string]$app.SignatureKind
    $report.stage = 'launch-store'
    $report.launch = Invoke-SandboxAppLaunchAndVerify -InstalledPackage $app
    if ((Get-Service ClashSharpMihomo -ErrorAction SilentlyContinue) -or (Get-SandboxProxyFingerprint) -cne $before) {
        throw 'sandbox.store.unexpected_machine_change'
    }
    if ($SetupPath) {
        $report.stage = 'inspect-store'
        $report.storeOnly = Invoke-SandboxInstallerAction -SetupPath $SetupPath -ExpectedChannel Store -ActionButtonId InspectOnly
        if ((Get-AppxPackage -Name $standaloneName) -or (Get-Service ClashSharpMihomo -ErrorAction SilentlyContinue)) {
            throw 'sandbox.store.unexpected_install'
        }
        $report.stage = 'install-standalone'
        Remove-AppxPackage -Package (Get-StoreTestRegistration).PackageFullName
        $report.installed = Invoke-SandboxInstallerAction -SetupPath $SetupPath -ActionButtonId PrimaryActionButton
        if ((Get-AppxPackage -Name $standaloneName).PackageFamilyName -cne ($standaloneName + '_n1h4vndby9va0') -or
            (Get-Service ClashSharpMihomo).Status -ne 'Running') { throw 'sandbox.store.standalone' }
        $report.standalone = Invoke-SandboxInstallerAction -SetupPath $SetupPath -ExpectedChannel Standalone -ActionButtonId InspectOnly
        $report.stage = 'coexist'
        Add-AppxPackage -Path $msix -DependencyPath $dependency
        $app = Get-StoreTestRegistration
        $serviceBefore = (Get-CimInstance Win32_Service -Filter "Name='ClashSharpMihomo'").ProcessId
        $report.launchWithService = Invoke-SandboxAppLaunchAndVerify -InstalledPackage $app
        if ($ExerciseNetwork) {
            if ((Get-SandboxProxyFingerprint) -cne $before) { throw 'sandbox.store.pre_network_proxy_change' }
            $report.stage = 'store-network'
            $network = Join-Path $ResultsDirectory 'network'
            & (Join-Path $PSScriptRoot 'Test-InstalledNetwork.ps1') -StorePreview -ResultsDirectory $network *> (Join-Path $ResultsDirectory 'network.log')
            $proof = Read-SandboxJson (Join-Path $network 'product.json')
            if (-not $proof.winHttpRestored -or $proof.packageFullName -cne $previewFullName) { throw 'sandbox.store.network_evidence' }
            $expectedProxy = Get-SandboxProxyFingerprint
            $report.networkWinHttpRestored = $true
            $report.networkRawFingerprintChanged = $before -cne $expectedProxy
        }
        if ($serviceBefore -eq 0 -or (Get-CimInstance Win32_Service -Filter "Name='ClashSharpMihomo'").ProcessId -ne $serviceBefore) {
            throw 'sandbox.store.service_changed'
        }
        $localState = Join-Path $env:LOCALAPPDATA ('Packages\' + $previewFamily + '\LocalState')
        $pointer = Join-Path $localState 'Data\v1\current-generation.json'
        $generation = Get-SandboxFileSha256 $pointer
        $report.both = Invoke-SandboxInstallerAction -SetupPath $SetupPath -ExpectedChannel Both -ActionButtonId InspectOnly
        $report.stage = 'decline-removal'
        $report.decline = Invoke-SandboxInstallerAction -SetupPath $SetupPath -ExpectedChannel Both -ActionButtonId PrimaryActionButton -DeclineStandaloneRemoval
        if (-not $report.decline.declined -or (Get-AppxPackage -Name $standaloneName).PackageFamilyName -cne ($standaloneName + '_n1h4vndby9va0') -or
            (Get-CimInstance Win32_Service -Filter "Name='ClashSharpMihomo'").ProcessId -ne $serviceBefore -or
            (Get-SandboxFileSha256 $pointer) -cne $generation) { throw 'sandbox.store.decline_changed_installation' }
        $report.stage = 'remove-standalone'
        $report.removed = Invoke-SandboxInstallerAction -SetupPath $SetupPath -ExpectedChannel Both -ActionButtonId PrimaryActionButton -ConfirmStandaloneRemoval
        if ((Get-AppxPackage -Name $standaloneName) -or (Get-Service ClashSharpMihomo -ErrorAction SilentlyContinue) -or
            (Get-SandboxFileSha256 $pointer) -cne $generation) { throw 'sandbox.store.removal_boundary' }
        $report.retainedGeneration = $true
        $report.afterRemoval = Invoke-SandboxInstallerAction -SetupPath $SetupPath -ExpectedChannel Store -ActionButtonId InspectOnly
        $report.stage = 'relaunch-store'
        $report.relaunch = Invoke-SandboxAppLaunchAndVerify -InstalledPackage (Get-StoreTestRegistration) -ExistingGeneration
    }
    $report.stage = 'cleanup'
} finally {
    try {
        Stop-SandboxAppProcesses
        if (Get-AppxPackage -Name $previewName) { Remove-AppxPackage -Package (Get-StoreTestRegistration).PackageFullName }
        if ($frameworkAdded -and $frameworkAdded -cnotin $frameworkBefore -and
            $frameworkAdded -cmatch '^Microsoft\.WindowsAppRuntime\.2_[0-9.]+_x64__8wekyb3d8bbwe$' -and
            -not (Get-AppxPackage -Name $standaloneName)) {
            # AppXSVC can queue the removal and report a transient error while the
            # registration still exists. Re-read the exact family and dependent set.
            $report.frameworkCleanupAttempts = 0
            $report.frameworkCleanupErrors = 0
            for ($attempt = 1; $attempt -le 4; $attempt++) {
                $remaining = @(Get-AppxPackage -Name $framework | Where-Object PackageFullName -CEQ $frameworkAdded)
                if ($remaining.Count -eq 0) { break }
                $inUse = @(Get-AppxPackage -PackageTypeFilter Main,Framework | Where-Object {
                    @($_.Dependencies | Select-Object -ExpandProperty PackageFullName) -ccontains $frameworkAdded
                })
                if ($remaining.Count -ne 1 -or $inUse.Count) { throw 'sandbox.store.framework_busy' }
                $report.frameworkCleanupAttempts = $attempt
                try { Remove-AppxPackage -Package $frameworkAdded }
                catch {
                    $report.frameworkCleanupErrors++
                    if ($attempt -eq 4 -or $_.Exception.Message -notmatch '0x80073CF[A1]|0x80073D02') { throw }
                }
                for ($sample = 0; $sample -lt 10; $sample++) {
                    if (-not (Get-AppxPackage -Name $framework | Where-Object PackageFullName -CEQ $frameworkAdded)) { break }
                    Start-Sleep -Milliseconds 500
                }
            }
        }
    } finally {
        try {
            if ($null -ne $cert) { Remove-Item -LiteralPath ('Cert:\CurrentUser\My\' + $cert.Thumbprint) -DeleteKey }
            if ($null -ne $trust -and $trust.Thumbprint -ceq $thumbprint) { Remove-Item -LiteralPath $path }
            $resolved = [IO.Path]::GetFullPath($stage)
            if ([IO.Path]::GetDirectoryName($resolved) -ine $env:TEMP.TrimEnd('\') -or
                [IO.Path]::GetFileName($resolved) -cnotmatch '^clashsharp-store-[a-f0-9]{32}$' -or
                ((Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'sandbox.store.stage_path' }
            foreach ($file in @($msix, $public)) {
                if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
            }
            if (@(Get-ChildItem -LiteralPath $resolved -Force).Count -eq 0) { Remove-Item -LiteralPath $resolved }
            $finalProxy = Get-SandboxProxyFingerprint
            $report.proxyUnchanged = $finalProxy -ceq $before
            $report.maintenanceProxyUnchanged = $finalProxy -ceq $expectedProxy
            $report.registrationRemoved = -not (Get-AppxPackage -Name $previewName)
            $report.trustRemoved = $null -eq $trust -or (-not (Test-Path -LiteralPath $path) -and
                -not (Test-Path -LiteralPath ('Cert:\CurrentUser\My\' + $thumbprint)))
            $report.dependenciesRestored = (@(Get-AppxPackage -Name $framework | ForEach-Object PackageFullName | Sort-Object) -join '|') -ceq ($frameworkBefore -join '|')
            if ($report.stage -ceq 'cleanup' -and $report.maintenanceProxyUnchanged -and
                (-not $ExerciseNetwork -or $report.networkWinHttpRestored) -and $report.registrationRemoved -and
                $report.trustRemoved -and $report.dependenciesRestored -and -not (Test-Path -LiteralPath $resolved)) {
                $report.stage = 'complete'
                $report.passed = $true
            }
        } finally {
            $report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $ResultsDirectory 'store-validation.json') -Encoding UTF8
        }
    }
}
if (-not $report.passed) { throw 'sandbox.store.cleanup' }
