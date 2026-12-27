#Requires -Version 5.1
<#
.SYNOPSIS
    Shared test actions for an interactive, disposable Windows Sandbox.
.DESCRIPTION
    Dot-source only after validating the guest and the read-only inputs. All window queries
    are restricted to a process started by the current test.
#>
if ([Environment]::UserName -cne 'WDAGUtilityAccount' -or
    [Environment]::GetFolderPath([Environment+SpecialFolder]::UserProfile) -ine 'C:\Users\WDAGUtilityAccount' -or
    $env:USERNAME -cne 'WDAGUtilityAccount' -or $env:USERPROFILE -ine 'C:\Users\WDAGUtilityAccount') {
    throw 'sandbox.guest.required'
}

function Read-SandboxInstallerDistribution {
    <#
    .SYNOPSIS
        Verifies the idle WPF diagnostic and visible actions before any package operation.
    .DESCRIPTION
        Reads only a window of the started installer. A mismatch or timeout stops the test without
        confirming a mutation.
    .PARAMETER Process
        Installer process created by this test in the disposable guest.
    .PARAMETER WindowCondition
        Condition matching only this installer process ID.
    .PARAMETER ExpectedChannel
        Expected current-user registrations. NewerStandalone verifies the older installer offers removal only.
    #>
    param([Parameter(Mandatory)] $Process, [Parameter(Mandatory)] $WindowCondition,
        [Parameter(Mandatory)][ValidateSet('Store', 'Both', 'Standalone', 'NewerStandalone')][string] $ExpectedChannel)
    $expected = @{Store='installer.package.store_managed'; Both='installer.package.channels_conflict'; Standalone='installer.runtime.ready'; NewerStandalone='installer.runtime.ready'}
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $scope = [System.Windows.Automation.TreeScope]::Descendants
    $id = [System.Windows.Automation.AutomationElement]::AutomationIdProperty
    $edit = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $code = ''
    while ($clock.Elapsed.TotalSeconds -lt 60) {
        if ($Process.HasExited) { throw 'sandbox.installer.exited_before_inspection' }
        Start-Sleep -Milliseconds 250
        foreach ($window in $root.FindAll([System.Windows.Automation.TreeScope]::Children, $WindowCondition)) {
            try {
                $expander = $window.FindFirst($scope, [System.Windows.Automation.PropertyCondition]::new($id, 'DetailsExpander'))
                if ($null -eq $expander) { continue }
                $pattern = $expander.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
                if ($pattern.Current.ExpandCollapseState -eq [System.Windows.Automation.ExpandCollapseState]::Collapsed) {
                    $pattern.Expand()
                    continue
                }
                foreach ($field in $window.FindAll($scope, $edit)) {
                    $text = $field.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
                    if ($text -cmatch '^installer\.[a-z_.0-9]+$') { $code = $text; break }
                }
                if ($code -cne $expected[$ExpectedChannel]) { continue }
                $buttons = @()
                foreach ($name in 'PrimaryActionButton','SecondaryActionButton','CancelOperationButton') {
                    $button = $window.FindFirst($scope, [System.Windows.Automation.PropertyCondition]::new($id, $name))
                    if ($null -ne $button -and $button.Current.IsEnabled -and -not $button.Current.IsOffscreen) { $buttons += $name }
                }
                $actions = $buttons -join ','
                if ($actions -cne @{Store='';Both='PrimaryActionButton';Standalone='PrimaryActionButton,SecondaryActionButton';NewerStandalone='PrimaryActionButton'}[$ExpectedChannel]) { continue }
                return [ordered]@{ channel = $ExpectedChannel; diagnostic = $code; actions = $buttons }
            } catch [System.Windows.Automation.ElementNotAvailableException] { continue }
        }
    }
    throw ('sandbox.installer.channel_mismatch:' + $code)
}

function Stop-SandboxAppProcesses {
    <#
    .SYNOPSIS
        Stops the tracked ClashSharp application process and waits for ClashSharp helper processes to exit.
    .DESCRIPTION
        Terminates only the process started by this test. A foreign user process must block
        maintenance rather than be killed because it happens to have a similar name.
    #>
    param()
    if ($null -ne $script:launched) {
        try {
            if (-not $script:launched.HasExited) { $script:launched.Kill() }
            if (-not $script:launched.WaitForExit(10000)) { throw 'sandbox.process.cleanup_timeout' }
        } finally { $script:launched.Dispose(); $script:launched = $null }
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
    Import-Module (Join-Path $PSScriptRoot 'SandboxStartupEvidence.psm1') -Force -ErrorAction Stop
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
        WPF action AutomationId, or InspectOnly to verify an idle distribution without mutation.
    .PARAMETER ExpectedChannel
        If provided, check the visible actions and diagnostic before any invocation.
    .PARAMETER ConfirmStandaloneRemoval
        Allow confirmation of this guest's standalone uninstall after seeing the data-loss warning.
    .PARAMETER DeclineStandaloneRemoval
        For the coexistence test, choose the safe action and read back the idle channel state.
    .PARAMETER TimeoutSeconds
        Maximum duration to wait for the installer operation to finish.
    #>
    param(
        [Parameter(Mandatory)][string]$SetupPath,
        [Parameter(Mandatory)][ValidateSet('PrimaryActionButton', 'SecondaryActionButton', 'InspectOnly')][string]$ActionButtonId,
        [ValidateSet('Store', 'Both', 'Standalone', 'NewerStandalone')][string]$ExpectedChannel,
        [switch]$ConfirmStandaloneRemoval,
        [switch]$DeclineStandaloneRemoval,
        [int]$TimeoutSeconds = 300
    )
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
    if ($DeclineStandaloneRemoval -and ($ConfirmStandaloneRemoval -or $ExpectedChannel -ne 'Both' -or
        $ActionButtonId -ne 'PrimaryActionButton')) { throw 'sandbox.installer.decline_scope' }
    if ($ConfirmStandaloneRemoval -and $ActionButtonId -ne 'SecondaryActionButton' -and
        !($ExpectedChannel -eq 'Both' -and $ActionButtonId -eq 'PrimaryActionButton')) { throw 'sandbox.installer.removal_scope' }
    if ($ActionButtonId -eq 'InspectOnly' -and -not $ExpectedChannel) { throw 'sandbox.installer.channel_required' }
    if ($ExpectedChannel -eq 'NewerStandalone' -and $ActionButtonId -ne 'InspectOnly') { throw 'sandbox.installer.downgrade_read_only' }
    if ($ExpectedChannel -eq 'Store' -and $ActionButtonId -ne 'InspectOnly') { throw 'sandbox.installer.store_read_only' }
    $startInfo = [Diagnostics.ProcessStartInfo]::new($SetupPath)
    $startInfo.UseShellExecute = $false
    $startInfo.WorkingDirectory = [IO.Path]::GetDirectoryName($SetupPath)
    $proc = [Diagnostics.Process]::Start($startInfo)
    try {
        $root = [System.Windows.Automation.AutomationElement]::RootElement
        $windowCond = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
        $window = $null
        if ($ExpectedChannel) {
            $readiness = Read-SandboxInstallerDistribution -Process $proc -WindowCondition $windowCond -ExpectedChannel $ExpectedChannel
            if ($ActionButtonId -eq 'InspectOnly') {
                $null = $proc.CloseMainWindow()
                if (-not $proc.WaitForExit(15000)) { throw 'sandbox.installer.close_timeout' }
                return $readiness
            }
        }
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

        $confirmation = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'ConfirmStandaloneRemovalButton')
        $confirmationInvoked = $false
        $diagnosticCode = $null
        $waitDone = [Diagnostics.Stopwatch]::StartNew()
        $sawBusy = $false
        while ($waitDone.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
            if ($proc.HasExited) { throw 'sandbox.installer.exited_during_operation' }
            if (-not $confirmationInvoked) {
                $confirmButton = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $confirmation)
                if ($null -ne $confirmButton -and $confirmButton.Current.IsEnabled -and -not $confirmButton.Current.IsOffscreen) {
                    if ($DeclineStandaloneRemoval) {
                        $declineCondition = [System.Windows.Automation.PropertyCondition]::new(
                            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'DeclineStandaloneRemovalButton')
                        $decline = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $declineCondition)
                        if ($null -eq $decline -or -not $decline.Current.IsEnabled -or $decline.Current.IsOffscreen) {
                            throw 'sandbox.installer.decline_missing'
                        }
                        $hadFocus = $decline.Current.HasKeyboardFocus
                        ($decline.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)).Invoke()
                        $restored = Read-SandboxInstallerDistribution -Process $proc -WindowCondition $windowCond -ExpectedChannel Both
                        $restored.declined = $true
                        $restored.declineHadKeyboardFocus = $hadFocus
                        $null = $proc.CloseMainWindow()
                        if (-not $proc.WaitForExit(15000)) { throw 'sandbox.installer.close_timeout' }
                        return $restored
                    }
                    if (-not $ConfirmStandaloneRemoval) { throw 'sandbox.installer.unexpected_removal' }
                    $confirmationInvoked = $true
                    ($confirmButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)).Invoke()
                    Start-Sleep -Milliseconds 250
                    continue
                }
            }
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
        if ($DeclineStandaloneRemoval) { throw 'sandbox.installer.warning_missing' }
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
