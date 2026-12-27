#Requires -Version 5.1
<#
.SYNOPSIS
    Exercises WinINet, real proxy traffic and an installed Clash# edition in Windows Sandbox.
.DESCRIPTION
    Run in the disposable guest after a locked restore and staging GeoData. Builds only the opt-in
    test host, then uses the exact installed application DLLs, core and data files in a private
    test directory. The standalone case also creates a TUN adapter and interrupts only its own
    service child. The Store case must never use the Windows service. Discard the guest after use.
.PARAMETER ResultsDirectory
    New output folder for the TRX and checked evidence.
.PARAMETER StorePreview
    Qualify the separate test-only Store registration and its user-mode proxy.
#>
[CmdletBinding()]
param([ValidateNotNullOrEmpty()][string]$ResultsDirectory, [switch]$StorePreview)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Environment]::UserName -cne 'WDAGUtilityAccount' -or
    [Environment]::GetFolderPath([Environment+SpecialFolder]::UserProfile) -ine 'C:\Users\WDAGUtilityAccount' -or
    $env:USERNAME -cne 'WDAGUtilityAccount' -or $env:USERPROFILE -ine 'C:\Users\WDAGUtilityAccount' -or
    $env:PROCESSOR_ARCHITECTURE -cne 'AMD64' -or
    (Get-ItemPropertyValue -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\ProductOptions' -Name ProductType) -cne 'WinNT') {
    throw 'sandbox.guest.required'
}
$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'sandbox.guest.elevation_required' }
$family = if ($StorePreview) { 'WaterRun.ClashSharp.StorePreview_p0ne6qnv360kj' } else { '67dc1dc3-13fd-46c5-84f4-2932d94b566f_n1h4vndby9va0' }
$packages = @(Get-AppxPackage -Name $family.Split('_')[0])
if ($packages.Count -ne 1 -or [string]$packages[0].Status -ne 'Ok' -or
    $packages[0].PackageFamilyName -cne $family -or $packages[0].IsDevelopmentMode -or
    ($StorePreview -and [string]$packages[0].SignatureKind -notin 'Developer','Enterprise')) {
    throw 'sandbox.package.registration'
}
if ((-not $StorePreview -and (Get-Service -Name 'ClashSharpMihomo').Status -ne 'Running') -or
    @(Get-Process -Name 'mihomo','ClashSharp' -ErrorAction SilentlyContinue).Count -ne 0) {
    throw 'sandbox.network.service_must_be_idle'
}
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $PSBoundParameters.ContainsKey('ResultsDirectory')) {
    $ResultsDirectory = Join-Path $root ('artifacts\validation\installed-network-' + [guid]::NewGuid().ToString('N'))
}
$results = [IO.Path]::GetFullPath($ResultsDirectory)
if (Test-Path -LiteralPath $results) { throw 'sandbox.network.results_exist' }
$null = New-Item -ItemType Directory -Path $results
if (-not ('SandboxWinHttpObservation' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class SandboxWinHttpObservation
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Config { public int Detect; public IntPtr Pac, Proxy, Bypass; }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winhttp.dll", SetLastError = true, ExactSpelling = true)]
    private static extern bool WinHttpGetIEProxyConfigForCurrentUser(out Config config);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr GlobalFree(IntPtr pointer);
    public static string[] Read()
    {
        Config config;
        if (!WinHttpGetIEProxyConfigForCurrentUser(out config))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            return new [] { config.Detect.ToString(), Marshal.PtrToStringUni(config.Pac),
                Marshal.PtrToStringUni(config.Proxy), Marshal.PtrToStringUni(config.Bypass) };
        }
        finally
        {
            if (config.Pac != IntPtr.Zero) { GlobalFree(config.Pac); }
            if (config.Proxy != IntPtr.Zero) { GlobalFree(config.Proxy); }
            if (config.Bypass != IntPtr.Zero) { GlobalFree(config.Bypass); }
        }
    }
}
'@
}
$previous = [Environment]::GetEnvironmentVariable('CLASHSHARP_SANDBOX_FAMILY', 'Process')
Push-Location -LiteralPath $root
try {
    $env:CLASHSHARP_SANDBOX_FAMILY = $family
    $project = 'ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj'
    $runId = [guid]::NewGuid().ToString('N')
    $runner = Join-Path $root ('artifacts\validation\installed-runner-' + $runId)
    # Keep the compiler output and the product checkout intact. Only the guest's disposable test copy is overlaid.
    dotnet build $project -c Release -p:Platform=x64 -p:ClashSharpSandboxNetworkTests=true --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'sandbox.network.build_failed' }
    $built = Join-Path $root 'ClashSharp\ClashSharp.Tests\bin\x64\Release\net10.0-windows10.0.22000.0'
    if ((Test-Path -LiteralPath $runner) -or @(Get-ChildItem -LiteralPath $built -Force -Recurse |
        Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }).Count) { throw 'sandbox.network.runner_path' }
    $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $runner))
    Copy-Item -LiteralPath $built -Destination $runner -Recurse
    $digests = [ordered]@{}
    foreach ($relative in @('ClashSharp.dll','ClashSharp.Application.dll','ClashSharp.Core.dll',
        'ClashSharp.Infrastructure.dll','ClashSharp.Infrastructure.Mcp.dll','YamlDotNet.dll','Binaries\mihomo.exe',
        'Binaries\mihomo-manifest.json','Binaries\GeoData\manifest.json','Binaries\GeoData\GeoIP.dat',
        'Binaries\GeoData\GeoSite.dat','Binaries\GeoData\Country.mmdb','Binaries\GeoData\ASN.mmdb')) {
        $actual = Join-Path $packages[0].InstallLocation $relative
        $copy = Join-Path $runner $relative
        $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $copy))
        $sourceDigest = (Get-FileHash -LiteralPath $actual).Hash
        [IO.File]::Copy($actual, $copy, $true)
        if ((Get-FileHash -LiteralPath $copy).Hash -cne $sourceDigest) { throw 'sandbox.network.product_mismatch' }
        $digests[$relative] = $sourceDigest
    }
    $initial = [SandboxWinHttpObservation]::Read()
    $arguments = @('test', (Join-Path $runner 'ClashSharp.Tests.dll'),
        '--filter', 'FullyQualifiedName=ClashSharp.Tests.Integration.InstalledNetworkRoundTrip.SubscriptionRefreshAndOwnerTransferPreserveNetworkState',
        '--logger', 'trx;LogFileName=installed-network.trx', '--results-directory', $results)
    dotnet @arguments
    if ($LASTEXITCODE -ne 0) { throw 'sandbox.network.test_failed' }
    $after = [SandboxWinHttpObservation]::Read()
    for ($index = 0; $index -lt 4; $index++) {
        if (-not [string]::Equals($initial[$index], $after[$index], [StringComparison]::Ordinal)) {
            throw 'sandbox.network.winhttp_mismatch'
        }
    }
    $summary = & (Join-Path $root 'eng\Test-DotNetResults.ps1') -ResultPath (Join-Path $results 'installed-network.trx') -SummaryPath (Join-Path $results 'evidence.json')
    if ($summary.total -ne 1 -or $summary.passed -ne 1) { throw 'sandbox.network.result_missing' }
    [ordered]@{ packageFullName = $packages[0].PackageFullName; winHttpRestored = $true; files = $digests } |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $results 'product.json') -Encoding utf8
    $summary
} finally {
    Pop-Location
    [Environment]::SetEnvironmentVariable('CLASHSHARP_SANDBOX_FAMILY', $previous, 'Process')
}
