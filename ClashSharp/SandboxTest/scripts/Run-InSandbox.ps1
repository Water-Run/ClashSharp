#Requires -Version 5.1
<#
.SYNOPSIS
    Executes one offline MSIX or standalone Setup.exe scenario inside a newly owned Windows Sandbox guest.
.DESCRIPTION
    Refuses host paths and accounts before importing helpers or creating output. Identity and
    read-only mapping checks precede every mutation. Cleanup owns only resources absent at entry.
.PARAMETER ExpectedPlanSha256
    Original host plan digest, supplied through the Sandbox logon command.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{64}$')][string]$ExpectedPlanSha256)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($PSCommandPath -ine 'C:\ClashSharpTestInput\Run-InSandbox.ps1' -or
    $env:USERNAME -cne 'WDAGUtilityAccount') { throw 'sandbox.guest.required' }
Import-Module 'C:\ClashSharpTestInput\SandboxInputContract.psm1' -Force -ErrorAction Stop
$planPath = 'C:\ClashSharpTestInput\scenario-plan.json'
if ((Get-SandboxFileSha256 $planPath) -cne $ExpectedPlanSha256) { throw 'sandbox.plan.changed' }
$plan = Read-SandboxJson $planPath
$environment = [pscustomobject]@{
    computerName = $env:COMPUTERNAME
    machineId = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Cryptography').MachineGuid
    userName = $env:USERNAME; profile = $env:USERPROFILE
    productType = (Get-ItemProperty -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\ProductOptions').ProductType
    osBuild = [string](Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').CurrentBuildNumber
    architecture = $env:PROCESSOR_ARCHITECTURE; scriptPath = $PSCommandPath
}
Assert-SandboxGuestIdentity $plan $environment
$candidate = $plan.candidate
$isInstaller = Test-SandboxInstallerScenario $plan.scenario
$dependencyPath = ($candidate.files | Where-Object role -CEQ 'dependency').path
$dependencyName = [IO.Path]::GetFileNameWithoutExtension($dependencyPath)
$startedAt = [DateTime]::UtcNow
$steps = [Collections.Generic.List[object]]::new()
$checks = [ordered]@{}
$failure = $null
$stage = 'C:\ClashSharpTestPayload'
$stageOwned = $false
$certificateOwned = $false
$packageAttempted = $false
$installerAttempted = $false
$installerUninstalled = $false
$installedPackage = $null
$launched = $null
$dependencyBefore = @()
$dependenciesAttempted = $false
$proxyBefore = $null
$servicesBefore = $null
$certificatePath = 'Cert:\LocalMachine\TrustedPeople\' + $candidate.certificateThumbprint
$userCertificatePath = 'Cert:\CurrentUser\TrustedPeople\' + $candidate.certificateThumbprint
$programFilesPath = 'C:\Program Files\ClashSharp'
$programDataPath = 'C:\ProgramData\ClashSharp'
$packageDataPath = Join-Path $env:LOCALAPPDATA ('Packages\' + $candidate.familyName)
$desktopShortcutPath = Join-Path $env:USERPROFILE 'Desktop\Clash#.lnk'
$installerCheck = $null
$proxyConfigCheck = $null
$lastLaunchStartedAt = 0L

function Invoke-SandboxStep {
    <#
    .SYNOPSIS
        Records one actually executed step using stable, non-sensitive error diagnostics.
    .DESCRIPTION
        Records elapsed time and terminal status, retains the first failure, and propagates errors
        after replacing raw exception text with a bounded type and HRESULT summary.
    .PARAMETER Name
        Contract-defined step name.
    .PARAMETER Action
        Synchronous operation whose output is not forwarded to the host.
    #>
    param([string]$Name, [scriptblock]$Action)
    $begin = [DateTime]::UtcNow
    $errorCode = $null
    try { $null = & $Action }
    catch {
        $errorCode = '{0}:{1}:0x{2:X8}' -f $Name, $_.Exception.GetType().Name, $_.Exception.HResult
        if (($Name -ceq 'launch-package' -or $Name -ceq 'relaunch-with-proxy-config') -and $null -ne $launched) {
            # Preserve bounded structural evidence before cleanup destroys this owned guest.
            # Raw exceptions, paths, log text and credential values never enter this receipt.
            try {
                $diagnosticRoots = [ordered]@{
                    package = (Join-Path $env:LOCALAPPDATA ('Packages\' + $candidate.familyName + '\LocalState'))
                    unpackagedFallback = (Join-Path $env:LOCALAPPDATA 'ClashSharp')
                }
                $layout = @(foreach ($entry in $diagnosticRoots.GetEnumerator()) {
                    $fallbackPath = Join-Path $entry.Value 'StartupDiagnostics.log'
                    $fallbackSteps = @()
                    if (Test-Path -LiteralPath $fallbackPath -PathType Leaf) {
                        $fallbackFile = Get-Item -LiteralPath $fallbackPath -Force
                        if ($fallbackFile.Length -le 131072 -and -not $fallbackFile.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
                            $fallbackSteps = @(foreach ($line in [IO.File]::ReadAllLines($fallbackPath)) {
                                $fields = $line.Split([char]9)
                                if ($fields.Length -ge 5 -and $fields[2] -ceq 'StartupPipeline' -and
                                    $fields[3] -cmatch "^Startup step '([a-z0-9-]{1,80})' (started|completed|failed)\.$") {
                                    $stepName = $Matches[1]
                                    $stepState = $Matches[2]
                                    $code = $null
                                    if ($fields[4] -cmatch '(?:^|; )code=([a-z][a-z0-9._-]{0,159})(?:;|$)') { $code = $Matches[1] }
                                    $exceptionType = $null
                                    if ($fields[4] -cmatch '(?:^|; )exceptionType=([A-Za-z][A-Za-z0-9_.+]{0,159})(?:;|$)') { $exceptionType = $Matches[1] }
                                    [ordered]@{ step = $stepName; state = $stepState; diagnostic = $code
                                        exceptionType = $exceptionType
                                        transitionOutcomes = @([regex]::Matches($fields[4], "outcome '([A-Za-z]{1,32})'") | ForEach-Object { $_.Groups[1].Value })
                                        transitionCodes = @([regex]::Matches($fields[4], "code '((?:service|installer|network|mutation|settings|runtime|controller|data-generation)\.[a-z0-9._-]{1,120})'") | ForEach-Object { $_.Groups[1].Value }) }
                                }
                            })
                        }
                    }
                    [ordered]@{ root = $entry.Key; exists = (Test-Path -LiteralPath $entry.Value -PathType Container)
                        currentGenerationPresent = (Test-Path -LiteralPath (Join-Path $entry.Value 'Data\v1\current-generation.json') -PathType Leaf)
                        legacyLogPresent = (Test-Path -LiteralPath (Join-Path $entry.Value 'ClashSharpLogs.sqlite3') -PathType Leaf)
                        fallbackLogPresent = (Test-Path -LiteralPath $fallbackPath -PathType Leaf); fallbackSteps = $fallbackSteps }
                })
                $launched.Refresh()
                $observedCounts = $null
                try {
                    if ('ClashSharpSandboxStartupReader' -as [type]) {
                        $lsPath = Join-Path $env:LOCALAPPDATA ('Packages\' + $candidate.familyName + '\LocalState')
                        $genObj = Resolve-SandboxStartupGeneration -LocalStatePath $lsPath
                        $rawCounts = [ClashSharpSandboxStartupReader]::Read($genObj.LogPath, $script:lastLaunchStartedAt)
                        $observedCounts = [ordered]@{ credential = $rawCounts[0]; window = $rawCounts[1]; pipeline = $rawCounts[2]; failures = $rawCounts[3]; startedAtUnixTime = $script:lastLaunchStartedAt }
                    }
                } catch { }
                $diagnostic = [ordered]@{ runId = $plan.runId; errorType = $_.Exception.GetType().Name
                    sourceFile = [IO.Path]::GetFileName($_.InvocationInfo.ScriptName); sourceLine = $_.InvocationInfo.ScriptLineNumber
                    processAlive = (-not $launched.HasExited); windowPresent = ($launched.MainWindowHandle -ne [IntPtr]::Zero); counts = $observedCounts; roots = $layout }
                [IO.File]::WriteAllText('C:\ClashSharpTestResults\startup-diagnostic.json',
                    ($diagnostic | ConvertTo-Json -Depth 7), [Text.UTF8Encoding]::new($false))
            } catch { }
        }
        $deploymentCodes = @([regex]::Matches($_.Exception.Message, '(?i)\b0x[0-9a-f]{8}\b') |
            ForEach-Object { $_.Value.ToUpperInvariant() } | Sort-Object -Unique | Select-Object -First 4)
        if ($deploymentCodes.Count -gt 0) { $errorCode += ':' + ($deploymentCodes -join ':') }
        if ($null -eq $script:failure) { $script:failure = $errorCode }
        throw
    } finally {
        $finish = [DateTime]::UtcNow
        $status = 'passed'
        if ($null -ne $errorCode) { $status = 'failed' }
        $steps.Add([ordered]@{ name = $Name; status = $status; startedAt = $begin.ToString('o')
            finishedAt = $finish.ToString('o'); durationMs = [long][Math]::Round(($finish - $begin).TotalMilliseconds)
            error = $errorCode })
    }
}

function Get-SandboxServices {
    <#
    .SYNOPSIS
        Reads only ClashSharp service identities and states in the isolated guest.
    .DESCRIPTION
        Returns a stable sorted before/after observation without changing services.
    #>
    param()
    return (@(Get-Service | Where-Object { $_.Name -like 'ClashSharp*' } |
        Sort-Object Name | ForEach-Object { '{0}:{1}' -f $_.Name, $_.Status }) -join '|')
}

function Stop-SandboxAppProcesses {
    <#
    .SYNOPSIS
        Stops the tracked ClashSharp application process and waits for ClashSharp helper processes to exit.
    .DESCRIPTION
        Terminates the owned application process and any remaining non-service ClashSharp user
        processes, then waits up to 15 seconds before installer maintenance proceeds.
    #>
    param()
    if ($null -ne $script:launched) {
        try {
            if (-not $script:launched.HasExited) { $script:launched.Kill() }
            if (-not $script:launched.WaitForExit(10000)) { throw 'sandbox.process.cleanup_timeout' }
        } finally { $script:launched.Dispose(); $script:launched = $null }
    }
    foreach ($proc in @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
        $_.ProcessName -like 'ClashSharp*' -and $_.ProcessName -ine 'ClashSharp.MihomoService'
    })) {
        try { $proc.Kill(); $null = $proc.WaitForExit(10000) } catch { }
    }
    $wait = [Diagnostics.Stopwatch]::StartNew()
    while ($wait.Elapsed.TotalSeconds -lt 15) {
        $alive = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
            $_.ProcessName -like 'ClashSharp*' -and $_.ProcessName -ine 'ClashSharp.MihomoService'
        })
        if ($alive.Count -eq 0) { return }
        Start-Sleep -Milliseconds 250
    }
    throw 'sandbox.process.still_running'
}

function Invoke-SandboxAppLaunchAndVerify {
    <#
    .SYNOPSIS
        Starts the installed packaged ClashSharp.exe, verifies 30s stability and SQLite startup evidence.
    .DESCRIPTION
        Checks the installed executable digest, confirms MSIX package full name on the live process,
        waits for the main window to remain present for 30 seconds, and reads aggregate startup counts.
    .PARAMETER InstalledPackage
        Registered AppX package object returned by Get-AppxPackage.
    .PARAMETER KeepRunning
        When false, terminates the owned application process after startup evidence is collected.
    .PARAMETER ExistingGeneration
        Permits pre-generation credential records to remain in the legacy log when relaunching against an already-initialized data generation.
    #>
    param([Parameter(Mandatory)][object]$InstalledPackage, [bool]$KeepRunning = $false, [switch]$ExistingGeneration)
    if (-not ('SandboxProcessIdentity' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
public static class SandboxProcessIdentity {
    [DllImport(@"C:\Windows\System32\kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
    [DllImport(@"C:\Windows\System32\kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackageFullName(SafeProcessHandle process, ref uint length, StringBuilder name);
    public static string Read(uint pid) {
        using (var process = OpenProcess(0x1000, false, pid)) {
            if (process.IsInvalid) { throw new InvalidOperationException("sandbox.process.open"); }
            uint length = 0;
            if (GetPackageFullName(process, ref length, null) != 122 || length > 4096) {
                throw new InvalidOperationException("sandbox.process.unpackaged");
            }
            var text = new StringBuilder((int)length);
            if (GetPackageFullName(process, ref length, text) != 0) {
                throw new InvalidOperationException("sandbox.process.identity");
            }
            return text.ToString();
        }
    }
}
'@
    }
    $executable = Join-Path $InstalledPackage.InstallLocation $candidate.executable
    if ((Get-SandboxFileSha256 $executable) -cne $candidate.executableSha256) { throw 'sandbox.executable.changed' }
    $startInfo = [Diagnostics.ProcessStartInfo]::new($executable)
    $startInfo.UseShellExecute = $false
    $startInfo.WorkingDirectory = $InstalledPackage.InstallLocation
    $launchStartedAt = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $script:lastLaunchStartedAt = $launchStartedAt
    $script:launched = [Diagnostics.Process]::Start($startInfo)
    if ([SandboxProcessIdentity]::Read([uint32]$launched.Id) -cne $candidate.fullName) {
        throw 'sandbox.process.wrong_package'
    }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 60) {
        $launched.Refresh()
        if ($launched.HasExited) { throw 'sandbox.process.early_exit' }
        if ($launched.MainWindowHandle -ne [IntPtr]::Zero) { break }
        Start-Sleep -Milliseconds 200
    }
    if ($launched.MainWindowHandle -eq [IntPtr]::Zero) { throw 'sandbox.window.missing' }
    $stable = [Diagnostics.Stopwatch]::StartNew()
    while ($stable.Elapsed.TotalMilliseconds -lt 30000) {
        Start-Sleep -Milliseconds 200
        $launched.Refresh()
        if ($launched.HasExited -or $launched.MainWindowHandle -eq [IntPtr]::Zero) {
            throw 'sandbox.window.unstable'
        }
    }
    Import-Module 'C:\ClashSharpTestInput\SandboxStartupEvidence.psm1' -Force -ErrorAction Stop
    $localStatePath = Join-Path $env:LOCALAPPDATA ('Packages\' + $candidate.familyName + '\LocalState')
    $startup = Get-SandboxStartupEvidence -LocalStatePath $localStatePath -StartedAtUnixTime $launchStartedAt -ExistingGeneration:$ExistingGeneration
    $launched.Refresh()
    if ($launched.HasExited -or $launched.MainWindowHandle -eq [IntPtr]::Zero) {
        throw 'sandbox.window.unstable'
    }
    $result = [ordered]@{
        processId = $launched.Id; packageFullName = $candidate.fullName
        executableSha256 = (Get-SandboxFileSha256 $executable); mainWindowObserved = $true
        stabilizationMs = [long]$stable.Elapsed.TotalMilliseconds; termination = 'owned-process'; startup = $startup
    }
    if (-not $KeepRunning) { Stop-SandboxAppProcesses }
    return $result
}

function Invoke-SandboxInstallerAction {
    <#
    .SYNOPSIS
        Drives Setup.exe in the isolated guest through native UI Automation and reads its terminal diagnostic code.
    .DESCRIPTION
        Launches Setup.exe from the staged release directory, waits for the requested action button
        to become enabled, invokes it, polls the read-only diagnostic code until installer.completed
        is observed, and closes the installer window cleanly.
    .PARAMETER SetupPath
        Exact staged Setup.exe path.
    .PARAMETER ActionButtonId
        WPF AutomationId of the button to invoke (PrimaryActionButton or SecondaryActionButton).
    .PARAMETER TimeoutSeconds
        Maximum duration to wait for the installer operation to finish.
    #>
    param(
        [Parameter(Mandatory)][string]$SetupPath,
        [Parameter(Mandatory)][ValidateSet('PrimaryActionButton', 'SecondaryActionButton')][string]$ActionButtonId,
        [int]$TimeoutSeconds = 300
    )
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
    $startInfo = [Diagnostics.ProcessStartInfo]::new($SetupPath)
    $startInfo.UseShellExecute = $false
    $startInfo.WorkingDirectory = [IO.Path]::GetDirectoryName($SetupPath)
    $proc = [Diagnostics.Process]::Start($startInfo)
    try {
        $root = [System.Windows.Automation.AutomationElement]::RootElement
        $windowCond = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
        $window = $null
        $buttonCond = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $ActionButtonId)
        $button = $null
        $observedWindow = $false
        $waitBtn = [Diagnostics.Stopwatch]::StartNew()
        while ($waitBtn.Elapsed.TotalSeconds -lt 60) {
            if ($proc.HasExited) { throw 'sandbox.installer.early_exit' }
            # A transient HWND can be the first child for the Setup PID. Acquire the
            # window and action together and never invoke an operation more than once.
            foreach ($candidate in $root.FindAll([System.Windows.Automation.TreeScope]::Children, $windowCond)) {
                $observedWindow = $true
                try {
                    $candidateBtn = $candidate.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $buttonCond)
                    if ($null -ne $candidateBtn -and $candidateBtn.Current.IsEnabled -and
                        -not $candidateBtn.Current.IsOffscreen -and $candidateBtn.Current.BoundingRectangle.Width -gt 0) {
                        $button = $candidateBtn
                        $window = $candidate
                        break
                    }
                } catch [System.Windows.Automation.ElementNotAvailableException] {
                    continue
                }
            }
            if ($null -ne $button) { break }
            Start-Sleep -Milliseconds 250
        }
        if (-not $observedWindow) { throw 'sandbox.installer.window_missing' }
        if ($null -eq $button) { throw ('sandbox.installer.button_missing:' + $ActionButtonId) }

        $invoke = $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
        $invoke.Invoke()
        Start-Sleep -Milliseconds 1000

        $expanderCond = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'DetailsExpander')
        $cancelCond = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'CancelOperationButton')
        $editCond = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)

        $diagnosticCode = $null
        $waitDone = [Diagnostics.Stopwatch]::StartNew()
        $sawBusy = $false
        while ($waitDone.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
            if ($proc.HasExited) { throw 'sandbox.installer.exited_during_operation' }
            $cancelBtn = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cancelCond)
            $isBusy = ($null -ne $cancelBtn -and -not $cancelBtn.Current.IsOffscreen)
            if ($isBusy) { $sawBusy = $true }
            if (-not $isBusy) {
                $expander = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $expanderCond)
                if ($null -ne $expander) {
                    try {
                        $ec = $expander.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
                        if ($ec.Current.ExpandCollapseState -eq [System.Windows.Automation.ExpandCollapseState]::Collapsed) {
                            $ec.Expand()
                            Start-Sleep -Milliseconds 150
                        }
                    } catch { }
                }
                $edit = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $editCond)
                if ($null -ne $edit) {
                    try {
                        $vp = $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
                        $code = [string]$vp.Current.Value
                        if (-not [string]::IsNullOrWhiteSpace($code) -and
                            $code -cne 'installer.runtime.ready' -and
                            $code -cne 'installer.runtime.inspecting') {
                            $diagnosticCode = $code.Trim()
                            if ($diagnosticCode -ceq 'installer.completed') { break }
                            if ($sawBusy -or $waitDone.Elapsed.TotalSeconds -gt 10) {
                                throw ('sandbox.installer.failed:' + $diagnosticCode)
                            }
                        }
                    } catch {
                        if ($_.Exception.Message -like 'sandbox.installer.failed:*') { throw }
                    }
                }
            }
            Start-Sleep -Milliseconds 500
        }
        if ($diagnosticCode -cne 'installer.completed') {
            throw ('sandbox.installer.timeout:' + [string]$diagnosticCode)
        }
        $closeCond = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'CloseInstallerButton')
        $closeBtn = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $closeCond)
        if ($null -ne $closeBtn -and $closeBtn.Current.IsEnabled) {
            try { ($closeBtn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)).Invoke() } catch { }
        }
        if (-not $proc.WaitForExit(15000)) {
            $null = $proc.CloseMainWindow()
            if (-not $proc.WaitForExit(5000)) { $proc.Kill(); $null = $proc.WaitForExit(5000) }
        }
        return $diagnosticCode
    } finally {
        if (-not $proc.HasExited) {
            try { $proc.Kill(); $null = $proc.WaitForExit(5000) } catch { }
        }
        $proc.Dispose()
    }
}

function Remove-SandboxStage {
    <#
    .SYNOPSIS
        Deletes the exact guest-owned staging tree after rejecting all reparse entries.
    .DESCRIPTION
        Requires the previously created fixed root, walks ordinary descendants without following
        reparse entries, and only then removes the contained test tree.
    #>
    param()
    if (-not $script:stageOwned -or -not (Test-Path -LiteralPath $stage)) { return }
    $resolved = (Resolve-Path -LiteralPath $stage).ProviderPath
    if ($resolved -ine 'C:\ClashSharpTestPayload') { throw 'sandbox.cleanup.path' }
    $pending = [Collections.Generic.Queue[string]]::new()
    $pending.Enqueue($resolved)
    while ($pending.Count -gt 0) {
        $path = $pending.Dequeue()
        $item = Get-Item -LiteralPath $path -Force
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'sandbox.cleanup.reparse' }
        if ($item.PSIsContainer) {
            foreach ($child in Get-ChildItem -LiteralPath $path -Force) {
                if (-not $child.FullName.StartsWith($resolved + '\', [StringComparison]::OrdinalIgnoreCase)) {
                    throw 'sandbox.cleanup.escape'
                }
                $pending.Enqueue($child.FullName)
            }
        }
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction Stop
}

try {
    Invoke-SandboxStep 'verify-isolation' {
        $readOnly = $false
        try {
            $writeProbe = [IO.File]::Open($planPath, 'Open', 'Write', 'Read')
            $writeProbe.Dispose()
        } catch [UnauthorizedAccessException] { $readOnly = $true }
        if (-not $readOnly) { throw 'sandbox.input.writable' }
        $adapterCount = @([Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() |
            Where-Object { $_.OperationalStatus -eq 'Up' -and $_.NetworkInterfaceType -ne 'Loopback' }).Count
        if ($adapterCount -ne 0) { throw 'sandbox.network.enabled' }
        if (@(Get-AppxPackage -Name $candidate.packageName).Count -ne 0 -or
            (Test-Path -LiteralPath $stage) -or (Test-Path -LiteralPath $certificatePath)) {
            throw 'sandbox.preexisting.resource'
        }
        if ($isInstaller) {
            if ((Test-Path -LiteralPath $userCertificatePath) -or
                (Test-Path -LiteralPath $programFilesPath) -or
                (Test-Path -LiteralPath $programDataPath) -or
                (Test-Path -LiteralPath $packageDataPath) -or
                (Test-Path -LiteralPath $desktopShortcutPath) -or
                @(Get-Service | Where-Object { $_.Name -like 'ClashSharp*' }).Count -ne 0) {
                throw 'sandbox.preexisting.installer_resource'
            }
        }
        $proxyKey = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey(
            'Software\Microsoft\Windows\CurrentVersion\Internet Settings', $false)
        try {
            if ($null -ne $proxyKey -and [int]$proxyKey.GetValue('ProxyEnable', 0) -ne 0) {
                throw 'sandbox.proxy.preexisting'
            }
        } finally { if ($null -ne $proxyKey) { $proxyKey.Dispose() } }
        $script:proxyBefore = Get-SandboxProxyFingerprint
        $script:servicesBefore = Get-SandboxServices
        $script:dependencyBefore = @(Get-AppxPackage -Name $dependencyName |
            Select-Object -ExpandProperty PackageFullName | Sort-Object)
        $checks.isolation = [ordered]@{ inputReadOnly = $true; externalAdapterCount = $adapterCount; payloadFilesVerified = 0 }
    }
    Invoke-SandboxStep 'verify-payload' {
        Assert-SandboxPayload $plan 'C:\ClashSharpTestInput\payload'
        if ($isInstaller) { $checks.isolation.payloadFilesVerified = 10 } else { $checks.isolation.payloadFilesVerified = 4 }
    }
    Invoke-SandboxStep 'copy-payload' {
        $null = New-Item -ItemType Directory -Path $stage -ErrorAction Stop
        $script:stageOwned = $true
        if ($isInstaller) {
            foreach ($file in $candidate.installer.files) {
                $target = Join-Path $stage $file.path
                $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
                [IO.File]::Copy((Join-Path 'C:\ClashSharpTestInput\payload' $file.path), $target, $false)
            }
            $nestedStage = Join-Path $stage 'payload'
            foreach ($file in $candidate.files) {
                $target = Join-Path $nestedStage $file.path
                $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
                [IO.File]::Copy((Join-Path 'C:\ClashSharpTestInput\payload\payload' $file.path), $target, $false)
            }
        } else {
            foreach ($file in $candidate.files) {
                $target = Join-Path $stage $file.path
                $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
                [IO.File]::Copy((Join-Path 'C:\ClashSharpTestInput\payload' $file.path), $target, $false)
            }
        }
        Assert-SandboxPayload $plan $stage
    }
    if ($isInstaller) {
        $setupPath = Join-Path $stage 'Setup.exe'
        $script:installerCheck = [ordered]@{
            verifyPayloadPassed = $false
            installDiagnostic = $null
            uninstallDiagnostic = $null
            serviceInstalled = $false
            setupSha256 = (Get-SandboxFileSha256 $setupPath)
        }
        Invoke-SandboxStep 'verify-installer-payload' {
            $psi = [Diagnostics.ProcessStartInfo]::new($setupPath)
            $psi.Arguments = '--verify-payload'
            $psi.UseShellExecute = $false
            $psi.CreateNoWindow = $true
            $psi.RedirectStandardOutput = $true
            $psi.RedirectStandardError = $true
            $p = [Diagnostics.Process]::Start($psi)
            try {
                $outText = $p.StandardOutput.ReadToEnd()
                $errText = $p.StandardError.ReadToEnd()
                if (-not $p.WaitForExit(90000)) { $p.Kill(); throw 'sandbox.installer.verify_timeout' }
                if ($p.ExitCode -ne 0 -or -not [string]::IsNullOrWhiteSpace($errText)) { throw 'sandbox.installer.verify_failed' }
                $audit = $outText | ConvertFrom-Json
                if ($audit.schemaVersion -ne 1 -or $audit.status -cne 'passed' -or $audit.packageVersion -cne $candidate.version) {
                    throw 'sandbox.installer.verify_contract'
                }
                $script:installerCheck.verifyPayloadPassed = $true
            } finally { $p.Dispose() }
        }
        Invoke-SandboxStep 'installer-install' {
            $script:installerAttempted = $true
            $script:installerCheck.installDiagnostic = Invoke-SandboxInstallerAction -SetupPath $setupPath -ActionButtonId 'PrimaryActionButton'
        }
        Invoke-SandboxStep 'verify-package' {
            $packages = @(Get-AppxPackage -Name $candidate.packageName)
            if ($packages.Count -ne 1 -or $packages[0].PackageFullName -cne $candidate.fullName -or
                $packages[0].PackageFamilyName -cne $candidate.familyName -or
                [string]$packages[0].Version -cne $candidate.version -or $packages[0].Status -ne 'Ok') {
                throw 'sandbox.package.registration'
            }
            $svc = Get-Service -Name 'ClashSharpMihomo' -ErrorAction Stop
            if ($svc.Status -ne [ServiceProcess.ServiceControllerStatus]::Running) { throw 'sandbox.service.not_running' }
            if (-not (Test-Path -LiteralPath $certificatePath) -or -not (Test-Path -LiteralPath $programFilesPath)) {
                throw 'sandbox.installer.artifacts_missing'
            }
            $script:installerCheck.serviceInstalled = $true
            $script:installedPackage = $packages[0]
            $checks.package = [ordered]@{ installed = $true; name = $candidate.packageName
                fullName = $packages[0].PackageFullName; version = [string]$packages[0].Version
                source = 'ClashSharp_1.0.0.0_x64.msix'; dependencyCount = 1; certificateStore = 'LocalMachine/TrustedPeople' }
        }
        Invoke-SandboxStep 'launch-package' {
            $checks.launch = Invoke-SandboxAppLaunchAndVerify -InstalledPackage $installedPackage -KeepRunning $false
        }
        if ($plan.scenario -ceq 'startup-with-proxy-config') {
            $script:proxyConfigCheck = [ordered]@{
                staged = $false
                configSha256 = $null
                relaunchProcessId = 0
                relaunchStabilizationMs = 0L
                relaunchStartup = $null
            }
            Invoke-SandboxStep 'stage-proxy-config' {
                Import-Module 'C:\ClashSharpTestInput\SandboxStartupEvidence.psm1' -Force -ErrorAction Stop
                $localStatePath = Join-Path $env:LOCALAPPDATA ('Packages\' + $candidate.familyName + '\LocalState')
                $generation = Resolve-SandboxStartupGeneration -LocalStatePath $localStatePath
                $mihomoDir = Join-Path $generation.GenerationRoot 'mihomo'
                $null = [IO.Directory]::CreateDirectory($mihomoDir)
                $configPath = Join-Path $mihomoDir 'config.yaml'
                $script:generatedConfigPath = $configPath
                $script:generatedConfigHash = Get-SandboxFileSha256 $configPath
                $offlineConfig = "mixed-port: 10000`nallow-lan: false`nmode: rule`nlog-level: info`nproxies: []`nproxy-groups: []`nrules:`n  - MATCH,DIRECT`n"
                [IO.File]::WriteAllText($configPath, $offlineConfig, [Text.UTF8Encoding]::new($false))
                $script:proxyConfigCheck.staged = $true
                $script:proxyConfigCheck.configSha256 = Get-SandboxFileSha256 $configPath
            }
            Invoke-SandboxStep 'relaunch-with-proxy-config' {
                $relaunch = Invoke-SandboxAppLaunchAndVerify -InstalledPackage $installedPackage -KeepRunning $false -ExistingGeneration
                # Reaching the main window alone cannot prove that network transactions
                # and shutdown will work after a replacement of the derived runtime file.
                $preserved = @(Get-ChildItem -LiteralPath (Split-Path -Parent $script:generatedConfigPath) -Filter 'config.yaml.unverified.*' -File)
                if ($preserved.Count -ne 1 -or
                    (Get-SandboxFileSha256 $preserved[0].FullName) -cne $script:proxyConfigCheck.configSha256 -or
                    (Get-SandboxFileSha256 $script:generatedConfigPath) -cne $script:generatedConfigHash) {
                    throw 'sandbox.config.restore_mismatch'
                }
                $script:proxyConfigCheck.relaunchProcessId = $relaunch.processId
                $script:proxyConfigCheck.relaunchStabilizationMs = $relaunch.stabilizationMs
                $script:proxyConfigCheck.relaunchStartup = $relaunch.startup
                $checks.proxyConfig = $script:proxyConfigCheck
            }
        }
        Invoke-SandboxStep 'installer-uninstall' {
            Stop-SandboxAppProcesses
            $script:installerCheck.uninstallDiagnostic = Invoke-SandboxInstallerAction -SetupPath $setupPath -ActionButtonId 'SecondaryActionButton'
            $script:installerUninstalled = $true
            $checks.installer = $script:installerCheck
        }
    } else {
        Invoke-SandboxStep 'import-certificate' {
            $script:certificateOwned = $true
            $cert = Import-Certificate -FilePath (Join-Path $stage 'ClashSharp_TemporaryKey.cer') -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople'
            if ($cert.Thumbprint -cne $candidate.certificateThumbprint) { throw 'sandbox.certificate.identity' }
        }
        Invoke-SandboxStep 'install-dependencies' {
            $script:dependenciesAttempted = $true
            Add-AppxPackage -Path (Join-Path $stage $dependencyPath)
        }
        Invoke-SandboxStep 'install-package' {
            $script:packageAttempted = $true
            Add-AppxPackage -Path (Join-Path $stage 'ClashSharp_1.0.0.0_x64.msix')
        }
        Invoke-SandboxStep 'verify-package' {
            $packages = @(Get-AppxPackage -Name $candidate.packageName)
            if ($packages.Count -ne 1 -or $packages[0].PackageFullName -cne $candidate.fullName -or
                $packages[0].PackageFamilyName -cne $candidate.familyName -or
                [string]$packages[0].Version -cne $candidate.version -or $packages[0].Status -ne 'Ok') {
                throw 'sandbox.package.registration'
            }
            $script:installedPackage = $packages[0]
            $checks.package = [ordered]@{ installed = $true; name = $candidate.packageName
                fullName = $packages[0].PackageFullName; version = [string]$packages[0].Version
                source = 'ClashSharp_1.0.0.0_x64.msix'; dependencyCount = 1; certificateStore = 'LocalMachine/TrustedPeople' }
        }
        if ($plan.scenario -ceq 'launch-no-proxy') {
            Invoke-SandboxStep 'launch-package' {
                $checks.launch = Invoke-SandboxAppLaunchAndVerify -InstalledPackage $installedPackage -KeepRunning $true
            }
        }
    }
} catch {
    if ($null -eq $failure) { $failure = 'sandbox.scenario.failed' }
} finally {
    if ($isInstaller) {
        try { Stop-SandboxAppProcesses } catch { }
        if ($script:installerAttempted -and -not $script:installerUninstalled -and (Test-Path -LiteralPath (Join-Path $stage 'Setup.exe'))) {
            try { $null = Invoke-SandboxInstallerAction -SetupPath (Join-Path $stage 'Setup.exe') -ActionButtonId 'SecondaryActionButton' } catch { }
        }
        foreach ($cleanup in @(
            @{ Name = 'cleanup-payload'; Action = { Remove-SandboxStage } },
            @{ Name = 'verify-cleanup'; Action = {
                $proxyAfter = Get-SandboxProxyFingerprint
                $checks.proxy = [ordered]@{ beforeSha256 = $proxyBefore; afterSha256 = $proxyAfter
                    enabledBefore = $false; unchanged = ($proxyBefore -ceq $proxyAfter) }
                $processes = @([Diagnostics.Process]::GetProcesses())
                try {
                    $checks.cleanup = [ordered]@{
                        packageAbsent = (@(Get-AppxPackage -Name $candidate.packageName).Count -eq 0)
                        certificateAbsent = ((-not (Test-Path -LiteralPath $certificatePath)) -and (-not (Test-Path -LiteralPath $userCertificatePath)))
                        stagingAbsent = (-not (Test-Path -LiteralPath $stage))
                        ownedProcessesAbsent = (@($processes | Where-Object { $_.ProcessName -like 'ClashSharp*' -or $_.ProcessName -ceq 'mihomo' }).Count -eq 0)
                        serviceAbsent = (@(Get-Service | Where-Object { $_.Name -like 'ClashSharp*' }).Count -eq 0)
                        programFilesAbsent = (-not (Test-Path -LiteralPath $programFilesPath))
                        programDataAbsent = (-not (Test-Path -LiteralPath $programDataPath))
                        packageDataAbsent = (-not (Test-Path -LiteralPath $packageDataPath))
                        desktopShortcutAbsent = (-not (Test-Path -LiteralPath $desktopShortcutPath))
                        proxyUnchanged = ($proxyBefore -ceq $proxyAfter)
                    }
                } finally { foreach ($process in $processes) { $process.Dispose() } }
                if (@($checks.cleanup.Values | Where-Object { -not $_ }).Count -ne 0) {
                    throw 'sandbox.cleanup.postcondition'
                }
            } }
        )) {
            try { Invoke-SandboxStep $cleanup.Name $cleanup.Action } catch { }
        }
    } else {
        foreach ($cleanup in @(
            @{ Name = 'cleanup-package'; Action = {
                if ($null -ne $script:launched) {
                    try {
                        if (-not $script:launched.HasExited) { $script:launched.Kill() }
                        if (-not $script:launched.WaitForExit(10000)) { throw 'sandbox.process.cleanup_timeout' }
                    } finally { $script:launched.Dispose(); $script:launched = $null }
                }
                if ($script:packageAttempted) {
                    $owned = @(Get-AppxPackage -Name $candidate.packageName |
                        Where-Object PackageFullName -CEQ $candidate.fullName)
                    foreach ($package in $owned) { Remove-AppxPackage -Package $package.PackageFullName }
                }
                if ($script:dependenciesAttempted) {
                    for ($attempt = 0; $attempt -lt 5; $attempt++) {
                        $remaining = @(Get-AppxPackage -Name $dependencyName | Where-Object { $script:dependencyBefore -cnotcontains $_.PackageFullName })
                        if ($remaining.Count -eq 0) { break }
                        $depError = $null
                        foreach ($dependency in $remaining) {
                            try { Remove-AppxPackage -Package $dependency.PackageFullName } catch { $depError = $_ }
                        }
                        if ($null -eq $depError) { break }
                        if ($attempt -eq 4) { throw $depError }
                        Start-Sleep -Seconds 2
                    }
                }
            } },
            @{ Name = 'cleanup-certificate'; Action = {
                if ($script:certificateOwned -and (Test-Path -LiteralPath $certificatePath)) {
                    Remove-Item -LiteralPath $certificatePath -ErrorAction Stop
                }
            } },
            @{ Name = 'cleanup-payload'; Action = { Remove-SandboxStage } },
            @{ Name = 'verify-cleanup'; Action = {
                $dependencyAfter = @(Get-AppxPackage -Name $dependencyName |
                    Select-Object -ExpandProperty PackageFullName | Sort-Object)
                $proxyAfter = Get-SandboxProxyFingerprint
                $checks.proxy = [ordered]@{ beforeSha256 = $proxyBefore; afterSha256 = $proxyAfter
                    enabledBefore = $false; unchanged = ($proxyBefore -ceq $proxyAfter) }
                $processes = @([Diagnostics.Process]::GetProcesses())
                try {
                    $checks.cleanup = [ordered]@{
                        packageAbsent = (@(Get-AppxPackage -Name $candidate.packageName).Count -eq 0)
                        certificateAbsent = (-not (Test-Path -LiteralPath $certificatePath))
                        stagingAbsent = (-not (Test-Path -LiteralPath $stage))
                        ownedProcessesAbsent = (@($processes | Where-Object { $_.ProcessName -like 'ClashSharp*' }).Count -eq 0)
                        dependenciesRestored = (($dependencyBefore -join '|') -ceq ($dependencyAfter -join '|'))
                        servicesUnchanged = ($servicesBefore -ceq (Get-SandboxServices))
                        proxyUnchanged = ($proxyBefore -ceq $proxyAfter)
                    }
                } finally { foreach ($process in $processes) { $process.Dispose() } }
                if (@($checks.cleanup.Values | Where-Object { -not $_ }).Count -ne 0) {
                    throw 'sandbox.cleanup.postcondition'
                }
            } }
        )) {
            try { Invoke-SandboxStep $cleanup.Name $cleanup.Action } catch { }
        }
    }
    $status = 'passed'
    if ($null -ne $failure) { $status = 'failed' }
    $report = [ordered]@{ schemaVersion = 2; scenario = $plan.scenario; runId = $plan.runId
        sandboxId = $plan.sandboxId; planSha256 = $ExpectedPlanSha256; status = $status
        startedAt = $startedAt.ToString('o'); finishedAt = [DateTime]::UtcNow.ToString('o')
        environment = $environment; steps = @($steps.ToArray()); checks = $checks; failure = $failure }
    $temporary = 'C:\ClashSharpTestResults\result.json.tmp'
    $stream = [IO.File]::Open($temporary, 'CreateNew', 'Write', 'None')
    try {
        $bytes = [Text.UTF8Encoding]::new($false).GetBytes(($report | ConvertTo-Json -Depth 12))
        if ($bytes.Length -gt 1048576) { throw 'sandbox.report.length' }
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Flush($true)
    } finally { $stream.Dispose() }
    [IO.File]::Move($temporary, 'C:\ClashSharpTestResults\result.json')
}
if ($null -ne $failure) { exit 1 }
