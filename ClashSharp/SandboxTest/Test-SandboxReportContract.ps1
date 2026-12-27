#Requires -Version 5.1
<#
.SYNOPSIS
    Exercises Sandbox input, isolation, payload, and terminal evidence without guest mutations.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'SandboxReportContract.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'SandboxInputContract.psm1')
$assertions = 0
$packageName = '67dc1dc3-13fd-46c5-84f4-2932d94b566f'
$fullName = $packageName + '_1.0.0.0_x64__abcde12345xyz'
$validPlan = [ordered]@{
    schemaVersion = 2; scenario = 'install-only'; runId = ('a' * 32)
    sandboxId = '11111111-1111-1111-1111-111111111111'
    host = @{ computerName = 'TEST-HOST'; machineId = '22222222-2222-2222-2222-222222222222' }
    candidate = @{
        packageName = $packageName; fullName = $fullName; familyName = $packageName + '_abcde12345xyz'
        version = '1.0.0.0'; applicationId = 'App'; executable = 'ClashSharp.exe'
        executableSha256 = ('a' * 64); certificateThumbprint = ('A' * 40)
        files = @(
            @{ role = 'package'; path = 'ClashSharp_1.0.0.0_x64.msix'; length = 1; sha256 = ('a' * 64) },
            @{ role = 'certificate'; path = 'ClashSharp_TemporaryKey.cer'; length = 1; sha256 = ('a' * 64) },
            @{ role = 'dependency'; path = 'Dependencies/x64/Microsoft.WindowsAppRuntime.1.8.msix'; length = 1; sha256 = ('a' * 64) },
            @{ role = 'provenance'; path = 'payload-provenance.json'; length = 1; sha256 = ('a' * 64) })
    }
} | ConvertTo-Json -Depth 10 | ConvertFrom-Json
$validEnvironment = [pscustomobject]@{
    computerName = 'TEST-GUEST'; machineId = '33333333-3333-3333-3333-333333333333'
    userName = 'WDAGUtilityAccount'; profile = 'C:\Users\WDAGUtilityAccount'
    productType = 'WinNT'; osBuild = '26100'; architecture = 'AMD64'
    scriptPath = 'C:\ClashSharpTestInput\Run-InSandbox.ps1'
}
$planHash = 'b' * 64

function Copy-SandboxFixture {
    <#
    .SYNOPSIS
        Copies a synthetic JSON fixture without sharing mutable properties.
    .DESCRIPTION
        Round-trips fixture data through JSON while retaining timestamp strings.
    .PARAMETER Value
        Fixture to copy.
    #>
    param([object]$Value)
    $options = @{}
    if ((Get-Command ConvertFrom-Json).Parameters.ContainsKey('DateKind')) { $options.DateKind = 'String' }
    return ($Value | ConvertTo-Json -Depth 15 | ConvertFrom-Json @options)
}

function New-SandboxPlanFixture {
    <#
    .SYNOPSIS
        Builds a valid synthetic plan fixture for any supported Sandbox scenario.
    .DESCRIPTION
        Retains the four payload files for MSIX scenarios and appends the six release files under
        candidate.installer for standalone Setup.exe scenarios.
    .PARAMETER Scenario
        Supported scenario name.
    #>
    param([string]$Scenario)
    $plan = Copy-SandboxFixture $validPlan
    $plan.scenario = $Scenario
    if (Test-SandboxInstallerScenario $Scenario) {
        $installer = [pscustomobject]@{
            executable = 'Setup.exe'
            length = 1
            sha256 = ('e' * 64)
            signerThumbprint = ('B' * 40)
            files = @(
                [pscustomobject]@{ role = 'setup'; path = 'Setup.exe'; length = 1; sha256 = ('e' * 64) },
                [pscustomobject]@{ role = 'license'; path = 'LICENSE'; length = 1; sha256 = ('a' * 64) },
                [pscustomobject]@{ role = 'readme'; path = 'README.md'; length = 1; sha256 = ('a' * 64) },
                [pscustomobject]@{ role = 'notices'; path = 'licenses/THIRD-PARTY-NOTICES.zip'; length = 1; sha256 = ('a' * 64) },
                [pscustomobject]@{ role = 'sources'; path = 'licenses/MIHOMO-SOURCE-MATERIALS.zip'; length = 1; sha256 = ('a' * 64) },
                [pscustomobject]@{ role = 'setupDigest'; path = 'metadata/Setup.exe.sha256'; length = 1; sha256 = ('a' * 64) }
            )
        }
        $plan.candidate | Add-Member -NotePropertyName installer -NotePropertyValue $installer
    }
    return (Copy-SandboxFixture $plan)
}

function New-SandboxReportFixture {
    <#
    .SYNOPSIS
        Builds complete synthetic executed evidence for one supported scenario.
    .DESCRIPTION
        Supplies exact step order, consistent timestamps, package and proxy checks, and cleanup evidence.
    .PARAMETER Scenario
        Report scenario name.
    #>
    param([string]$Scenario)
    $isInstaller = Test-SandboxInstallerScenario $Scenario
    if ($isInstaller) {
        $names = @('verify-isolation', 'verify-payload', 'copy-payload', 'verify-installer-payload',
            'installer-install', 'verify-package', 'launch-package')
        if ($Scenario -ceq 'startup-with-proxy-config') {
            $names += @('stage-proxy-config', 'relaunch-with-proxy-config')
        }
        $names += @('installer-uninstall', 'cleanup-payload', 'verify-cleanup')
    } else {
        $names = @('verify-isolation', 'verify-payload', 'copy-payload', 'import-certificate',
            'install-dependencies', 'install-package', 'verify-package')
        if ($Scenario -ceq 'launch-no-proxy') { $names += 'launch-package' }
        $names += @('cleanup-package', 'cleanup-certificate', 'cleanup-payload', 'verify-cleanup')
    }
    $start = [DateTimeOffset]::Parse('2026-09-07T00:00:00+00:00')
    $cursor = $start
    $stepList = @()
    $stepStarts = @{}
    for ($index = 0; $index -lt $names.Count; $index++) {
        $stepStarts[$names[$index]] = $cursor
        $duration = 1000
        if ($names[$index] -ceq 'launch-package' -or $names[$index] -ceq 'relaunch-with-proxy-config') { $duration = 30000 }
        $stepFinish = $cursor.AddMilliseconds($duration)
        $stepList += @{ name = $names[$index]; status = 'passed'
            startedAt = $cursor.ToString('o'); finishedAt = $stepFinish.ToString('o')
            durationMs = $duration; error = $null }
        $cursor = $stepFinish
    }
    $payloadCount = 4
    if ($isInstaller) { $payloadCount = 10 }
    $cleanupCheck = @{ packageAbsent = $true; certificateAbsent = $true; stagingAbsent = $true
        ownedProcessesAbsent = $true; dependenciesRestored = $true; servicesUnchanged = $true; proxyUnchanged = $true }
    if ($isInstaller) {
        $cleanupCheck = @{ packageAbsent = $true; certificateAbsent = $true; stagingAbsent = $true
            ownedProcessesAbsent = $true; serviceAbsent = $true; programFilesAbsent = $true
            programDataAbsent = $true; packageDataAbsent = $true; desktopShortcutAbsent = $true; proxyUnchanged = $true }
    }
    $checks = [ordered]@{
        isolation = @{ inputReadOnly = $true; externalAdapterCount = 0; payloadFilesVerified = $payloadCount }
        package = @{ installed = $true; name = $packageName; fullName = $fullName
            version = '1.0.0.0'; source = 'ClashSharp_1.0.0.0_x64.msix'; dependencyCount = 1; certificateStore = 'LocalMachine/TrustedPeople' }
        proxy = @{ beforeSha256 = ('c' * 64); afterSha256 = ('c' * 64); enabledBefore = $false; unchanged = $true }
        cleanup = $cleanupCheck
    }
    if ($isInstaller) {
        $checks.installer = @{ verifyPayloadPassed = $true; installDiagnostic = 'installer.completed'
            uninstallDiagnostic = 'installer.completed'; serviceInstalled = $true; setupSha256 = ('e' * 64) }
    }
    if ($Scenario -ceq 'launch-no-proxy' -or $isInstaller) {
        $checks.launch = @{ processId = 123; packageFullName = $fullName; executableSha256 = ('a' * 64)
            mainWindowObserved = $true; stabilizationMs = 30000; termination = 'owned-process'
            startup = @{ credentialCompletions = 1; windowCompletions = 1; pipelineCompletions = 1
                failures = 0; startedAtUnixTime = $stepStarts['launch-package'].ToUnixTimeSeconds() } }
    }
    if ($Scenario -ceq 'startup-with-proxy-config') {
        $checks.proxyConfig = @{ staged = $true; configSha256 = ('f' * 64); relaunchProcessId = 456
            relaunchStabilizationMs = 30000
            relaunchStartup = @{ credentialCompletions = 1; windowCompletions = 1; pipelineCompletions = 1
                failures = 0; startedAtUnixTime = $stepStarts['relaunch-with-proxy-config'].ToUnixTimeSeconds() } }
    }
    return (Copy-SandboxFixture ([ordered]@{ schemaVersion = 2; scenario = $Scenario
        runId = $validPlan.runId; sandboxId = $validPlan.sandboxId; planSha256 = $planHash
        status = 'passed'; startedAt = $start.ToString('o'); finishedAt = $cursor.ToString('o')
        environment = $validEnvironment; steps = $stepList; checks = $checks; failure = $null }))
}

function Assert-SandboxRejected {
    <#
    .SYNOPSIS
        Requires a contract call to reject a prepared invalid fixture.
    .DESCRIPTION
        Counts a negative assertion only when validation throws; fixture mutation occurs outside this helper.
    .PARAMETER Name
        Stable failure-case label.
    .PARAMETER Action
        Validation call only; fixture mutations happen before this call.
    #>
    param([string]$Name, [scriptblock]$Action)
    $rejected = $false
    try { $null = & $Action } catch { $rejected = $true }
    if (-not $rejected) { throw "Accepted invalid Sandbox evidence: $Name" }
    $script:assertions++
}

foreach ($scenario in @('install-only', 'launch-no-proxy', 'cleanup-uninstall', 'startup-with-proxy-config')) {
    $plan = New-SandboxPlanFixture $scenario
    Assert-SandboxPlan $plan
    Assert-SandboxGuestIdentity $plan $validEnvironment
    Assert-SandboxScenarioReport (New-SandboxReportFixture $scenario) $plan $planHash
    $assertions += 3
}
$installerCleanupPlan = New-SandboxPlanFixture 'cleanup-uninstall'
$installerProxyPlan = New-SandboxPlanFixture 'startup-with-proxy-config'
foreach ($case in @(
    @{ Name = 'installer verify failed'; Change = { param($r) $r.checks.installer.verifyPayloadPassed = $false } },
    @{ Name = 'installer install failed'; Change = { param($r) $r.checks.installer.installDiagnostic = 'installer.machine.service_readiness_failed' } },
    @{ Name = 'installer uninstall failed'; Change = { param($r) $r.checks.installer.uninstallDiagnostic = 'installer.cancelled' } },
    @{ Name = 'installer service missing'; Change = { param($r) $r.checks.installer.serviceInstalled = $false } },
    @{ Name = 'installer setup hash mismatch'; Change = { param($r) $r.checks.installer.setupSha256 = 'f' * 64 } },
    @{ Name = 'installer partial payload count'; Change = { param($r) $r.checks.isolation.payloadFilesVerified = 4 } },
    @{ Name = 'installer service leftover'; Change = { param($r) $r.checks.cleanup.serviceAbsent = $false } },
    @{ Name = 'installer programFiles leftover'; Change = { param($r) $r.checks.cleanup.programFilesAbsent = $false } },
    @{ Name = 'installer programData leftover'; Change = { param($r) $r.checks.cleanup.programDataAbsent = $false } },
    @{ Name = 'installer packageData leftover'; Change = { param($r) $r.checks.cleanup.packageDataAbsent = $false } },
    @{ Name = 'installer shortcut leftover'; Change = { param($r) $r.checks.cleanup.desktopShortcutAbsent = $false } }
)) {
    $report = New-SandboxReportFixture 'cleanup-uninstall'
    & $case.Change $report
    Assert-SandboxRejected $case.Name { Assert-SandboxScenarioReport $report $installerCleanupPlan $planHash }
}
$relaunchZeroCredReport = New-SandboxReportFixture 'startup-with-proxy-config'
$relaunchZeroCredReport.checks.proxyConfig.relaunchStartup.credentialCompletions = 0
Assert-SandboxScenarioReport $relaunchZeroCredReport $installerProxyPlan $planHash
$assertions++
foreach ($case in @(
    @{ Name = 'proxy config unstaged'; Change = { param($r) $r.checks.proxyConfig.staged = $false } },
    @{ Name = 'proxy config bad hash'; Change = { param($r) $r.checks.proxyConfig.configSha256 = 'invalid' } },
    @{ Name = 'proxy config no relaunch pid'; Change = { param($r) $r.checks.proxyConfig.relaunchProcessId = 0 } },
    @{ Name = 'proxy config short stabilization'; Change = { param($r) $r.checks.proxyConfig.relaunchStabilizationMs = 29999 } },
    @{ Name = 'proxy config duplicate credential'; Change = { param($r) $r.checks.proxyConfig.relaunchStartup.credentialCompletions = 2 } },
    @{ Name = 'proxy config negative credential'; Change = { param($r) $r.checks.proxyConfig.relaunchStartup.credentialCompletions = -1 } },
    @{ Name = 'proxy config missing window'; Change = { param($r) $r.checks.proxyConfig.relaunchStartup.windowCompletions = 0 } },
    @{ Name = 'proxy config missing pipeline'; Change = { param($r) $r.checks.proxyConfig.relaunchStartup.pipelineCompletions = 0 } },
    @{ Name = 'proxy config startup failure'; Change = { param($r) $r.checks.proxyConfig.relaunchStartup.failures = 1 } },
    @{ Name = 'proxy config stale startup time'; Change = { param($r) $r.checks.proxyConfig.relaunchStartup.startedAtUnixTime-- } }
)) {
    $report = New-SandboxReportFixture 'startup-with-proxy-config'
    & $case.Change $report
    Assert-SandboxRejected $case.Name { Assert-SandboxScenarioReport $report $installerProxyPlan $planHash }
}
foreach ($case in @(
    @{ Name = 'installer missing metadata'; Change = { param($p) $p.candidate.PSObject.Properties.Remove('installer') } },
    @{ Name = 'installer wrong executable'; Change = { param($p) $p.candidate.installer.executable = 'Other.exe' } },
    @{ Name = 'installer missing file'; Change = { param($p) $p.candidate.installer.files = @($p.candidate.installer.files | Select-Object -Skip 1) } },
    @{ Name = 'installer setup hash mismatch'; Change = { param($p) $p.candidate.installer.files[0].sha256 = 'd' * 64 } }
)) {
    $plan = New-SandboxPlanFixture 'cleanup-uninstall'
    & $case.Change $plan
    Assert-SandboxRejected $case.Name { Assert-SandboxPlan $plan }
}
$reportCases = @(
    @{ Name = 'legacy schema'; Change = { param($r) $r.schemaVersion = 1 } },
    @{ Name = 'string schema'; Change = { param($r) $r.schemaVersion = '2' } },
    @{ Name = 'wrong scenario'; Change = { param($r) $r.scenario = 'cleanup-uninstall' } },
    @{ Name = 'wrong run'; Change = { param($r) $r.runId = 'b' * 32 } },
    @{ Name = 'wrong guest ID'; Change = { param($r) $r.sandboxId = '44444444-4444-4444-4444-444444444444' } },
    @{ Name = 'wrong plan'; Change = { param($r) $r.planSha256 = 'd' * 64 } },
    @{ Name = 'skipped'; Change = { param($r) $r.status = 'skipped' } },
    @{ Name = 'failed'; Change = { param($r) $r.status = 'failed' } },
    @{ Name = 'timed out'; Change = { param($r) $r.status = 'timedOut' } },
    @{ Name = 'empty failure'; Change = { param($r) $r.failure = '' } },
    @{ Name = 'failure'; Change = { param($r) $r.failure = 'failed' } },
    @{ Name = 'extra field'; Change = { param($r) $r | Add-Member unexpected $true } },
    @{ Name = 'missing field'; Change = { param($r) $r.PSObject.Properties.Remove('runId') } },
    @{ Name = 'bad timestamp'; Change = { param($r) $r.startedAt = 'invalid' } },
    @{ Name = 'reversed timestamps'; Change = { param($r) $r.finishedAt = '2020-01-01T00:00:00.0000000+00:00' } },
    @{ Name = 'overlong run'; Change = { param($r) $r.finishedAt = '2026-09-07T01:00:00.0000000+00:00' } },
    @{ Name = 'no steps'; Change = { param($r) $r.steps = @() } },
    @{ Name = 'missing step'; Change = { param($r) $r.steps = @($r.steps | Select-Object -Skip 1) } },
    @{ Name = 'duplicate step'; Change = { param($r) $r.steps[1].name = $r.steps[0].name } },
    @{ Name = 'failed step'; Change = { param($r) $r.steps[0].status = 'failed' } },
    @{ Name = 'step error'; Change = { param($r) $r.steps[0].error = '' } },
    @{ Name = 'duration mismatch'; Change = { param($r) $r.steps[0].durationMs = 1 } },
    @{ Name = 'negative duration'; Change = { param($r) $r.steps[0].durationMs = -1 } },
    @{ Name = 'duration type'; Change = { param($r) $r.steps[0].durationMs = '1000' } },
    @{ Name = 'step overlap'; Change = { param($r) $r.steps[1].startedAt = $r.steps[0].startedAt } },
    @{ Name = 'empty checks'; Change = { param($r) $r.checks = [pscustomobject]@{} } },
    @{ Name = 'scalar checks'; Change = { param($r) $r.checks = 'passed' } },
    @{ Name = 'writable inputs'; Change = { param($r) $r.checks.isolation.inputReadOnly = $false } },
    @{ Name = 'string isolation'; Change = { param($r) $r.checks.isolation.inputReadOnly = 'true' } },
    @{ Name = 'online guest'; Change = { param($r) $r.checks.isolation.externalAdapterCount = 1 } },
    @{ Name = 'string adapter count'; Change = { param($r) $r.checks.isolation.externalAdapterCount = '0' } },
    @{ Name = 'partial payload'; Change = { param($r) $r.checks.isolation.payloadFilesVerified = 3 } },
    @{ Name = 'uninstalled'; Change = { param($r) $r.checks.package.installed = $false } },
    @{ Name = 'wrong package'; Change = { param($r) $r.checks.package.name = 'other' } },
    @{ Name = 'wrong full name'; Change = { param($r) $r.checks.package.fullName += 'x' } },
    @{ Name = 'array full name'; Change = { param($r) $r.checks.package.fullName = @($r.checks.package.fullName) } },
    @{ Name = 'array status'; Change = { param($r) $r.status = @('passed') } },
    @{ Name = 'wrong version'; Change = { param($r) $r.checks.package.version = '1.2.3.4' } },
    @{ Name = 'wrong source'; Change = { param($r) $r.checks.package.source = '..\other.msix' } },
    @{ Name = 'missing dependency'; Change = { param($r) $r.checks.package.dependencyCount = 0 } },
    @{ Name = 'wrong trust scope'; Change = { param($r) $r.checks.package.certificateStore = 'CurrentUser/TrustedPeople' } },
    @{ Name = 'changed proxy'; Change = { param($r) $r.checks.proxy.afterSha256 = 'd' * 64 } },
    @{ Name = 'proxy pre-enabled'; Change = { param($r) $r.checks.proxy.enabledBefore = $true } },
    @{ Name = 'invalid proxy hash'; Change = { param($r) $r.checks.proxy.beforeSha256 = '' } },
    @{ Name = 'no process'; Change = { param($r) $r.checks.launch.processId = 0 } },
    @{ Name = 'unpackaged process'; Change = { param($r) $r.checks.launch.packageFullName = '' } },
    @{ Name = 'wrong executable'; Change = { param($r) $r.checks.launch.executableSha256 = 'd' * 64 } },
    @{ Name = 'no window'; Change = { param($r) $r.checks.launch.mainWindowObserved = $false } },
    @{ Name = 'startup shell only'; Change = { param($r) $r.checks.launch.startup.windowCompletions = 0 } },
    @{ Name = 'credentials not initialized'; Change = { param($r) $r.checks.launch.startup.credentialCompletions = 0 } },
    @{ Name = 'pipeline incomplete'; Change = { param($r) $r.checks.launch.startup.pipelineCompletions = 0 } },
    @{ Name = 'startup failure'; Change = { param($r) $r.checks.launch.startup.failures = 1 } },
    @{ Name = 'duplicate startup'; Change = { param($r) $r.checks.launch.startup.credentialCompletions = 2 } },
    @{ Name = 'string readiness'; Change = { param($r) $r.checks.launch.startup.windowCompletions = '1' } },
    @{ Name = 'stale readiness'; Change = { param($r) $r.checks.launch.startup.startedAtUnixTime-- } },
    @{ Name = 'future readiness'; Change = { param($r) $r.checks.launch.startup.startedAtUnixTime += 31 } },
    @{ Name = 'no stabilization'; Change = { param($r) $r.checks.launch.stabilizationMs = 29999 } },
    @{ Name = 'observation exceeds step duration'; Change = { param($r) $r.checks.launch.stabilizationMs = 30001 } },
    @{ Name = 'claims graceful exit'; Change = { param($r) $r.checks.launch.termination = 'graceful' } }
)
$launchPlan = Copy-SandboxFixture $validPlan
$launchPlan.scenario = 'launch-no-proxy'
foreach ($case in $reportCases) {
    $report = New-SandboxReportFixture 'launch-no-proxy'
    & $case.Change $report
    Assert-SandboxRejected $case.Name { Assert-SandboxScenarioReport $report $launchPlan $planHash }
}
foreach ($name in @('packageAbsent', 'certificateAbsent', 'stagingAbsent', 'ownedProcessesAbsent',
        'dependenciesRestored', 'servicesUnchanged', 'proxyUnchanged')) {
    $report = New-SandboxReportFixture 'install-only'
    $report.checks.cleanup.$name = $false
    Assert-SandboxRejected "cleanup $name" { Assert-SandboxScenarioReport $report $validPlan $planHash }
}
$environmentCases = @(
    @{ Name = 'host computer'; Property = 'computerName'; Value = $validPlan.host.computerName },
    @{ Name = 'host machine'; Property = 'machineId'; Value = $validPlan.host.machineId },
    @{ Name = 'regular user'; Property = 'userName'; Value = 'Administrator' },
    @{ Name = 'host profile'; Property = 'profile'; Value = 'C:\Users\Administrator' },
    @{ Name = 'Server'; Property = 'productType'; Value = 'ServerNT' },
    @{ Name = 'Windows 10'; Property = 'osBuild'; Value = '19045' },
    @{ Name = 'wrong architecture'; Property = 'architecture'; Value = 'x86' },
    @{ Name = 'host script'; Property = 'scriptPath'; Value = $PSCommandPath }
)
foreach ($case in $environmentCases) {
    $environment = Copy-SandboxFixture $validEnvironment
    $environment.($case.Property) = $case.Value
    Assert-SandboxRejected $case.Name { Assert-SandboxGuestIdentity $validPlan $environment }
    $report = New-SandboxReportFixture 'install-only'
    $report.environment = $environment
    Assert-SandboxRejected $case.Name { Assert-SandboxScenarioReport $report $validPlan $planHash }
}
$planCases = @(
    @{ Name = 'unsupported scenario'; Change = { param($p) $p.scenario = 'real-proxy-optional' } },
    @{ Name = 'extra plan'; Change = { param($p) $p | Add-Member repoRoot 'C:\private' } },
    @{ Name = 'bad run ID'; Change = { param($p) $p.runId = '..\host' } },
    @{ Name = 'bad Sandbox ID'; Change = { param($p) $p.sandboxId = 'not-an-id' } },
    @{ Name = 'wrong application'; Change = { param($p) $p.candidate.applicationId = 'AnotherApp' } },
    @{ Name = 'array application'; Change = { param($p) $p.candidate.applicationId = @('App') } },
    @{ Name = 'array file'; Change = { param($p) $p.candidate.files[0].path = @($p.candidate.files[0].path) } },
    @{ Name = 'wrong executable path'; Change = { param($p) $p.candidate.executable = '..\host.exe' } },
    @{ Name = 'missing file'; Change = { param($p) $p.candidate.files = @($p.candidate.files | Select-Object -Skip 1) } },
    @{ Name = 'duplicate role'; Change = { param($p) $p.candidate.files[1] = $p.candidate.files[0] } },
    @{ Name = 'traversal'; Change = { param($p) $p.candidate.files[0].path = '..\ClashSharp_1.0.0.0_x64.msix' } },
    @{ Name = 'absolute file'; Change = { param($p) $p.candidate.files[0].path = 'C:\private.msix' } },
    @{ Name = 'uppercase digest'; Change = { param($p) $p.candidate.files[0].sha256 = 'A' * 64 } },
    @{ Name = 'zero file'; Change = { param($p) $p.candidate.files[0].length = 0 } },
    @{ Name = 'huge file'; Change = { param($p) $p.candidate.files[0].length = 1073741825 } },
    @{ Name = 'string length'; Change = { param($p) $p.candidate.files[0].length = '1' } }
)
foreach ($case in $planCases) {
    $plan = Copy-SandboxFixture $validPlan
    & $case.Change $plan
    Assert-SandboxRejected $case.Name { Assert-SandboxPlan $plan }
}
$fixtureRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot ('..\..\artifacts\validation\sandbox-contract-' + [Guid]::NewGuid().ToString('N'))))
$validationRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\artifacts\validation'))
if (-not $fixtureRoot.StartsWith($validationRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $fixtureRoot)) { throw 'Invalid fixture scope.' }
try {
    $plan = Copy-SandboxFixture $validPlan
    foreach ($file in $plan.candidate.files) {
        $path = Join-Path $fixtureRoot $file.path
        $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
        [IO.File]::WriteAllBytes($path, [byte[]]@(42))
        $file.sha256 = Get-SandboxFileSha256 $path
    }
    Assert-SandboxPayload $plan $fixtureRoot
    $assertions++
    $primary = Join-Path $fixtureRoot $plan.candidate.files[0].path
    [IO.File]::WriteAllBytes($primary, [byte[]]@(43))
    Assert-SandboxRejected 'same-size modified payload' { Assert-SandboxPayload $plan $fixtureRoot }
    [IO.File]::WriteAllBytes($primary, [byte[]]@(42, 43))
    Assert-SandboxRejected 'changed length' { Assert-SandboxPayload $plan $fixtureRoot }
    Remove-Item -LiteralPath $primary
    Assert-SandboxRejected 'missing payload' { Assert-SandboxPayload $plan $fixtureRoot }
    $jsonPath = Join-Path $fixtureRoot 'fixture.json'
    [IO.File]::WriteAllText($jsonPath, '{"incomplete":')
    Assert-SandboxRejected 'partial JSON' { Read-SandboxJson $jsonPath }
    [IO.File]::WriteAllBytes($jsonPath, [byte[]]::new(1048577))
    Assert-SandboxRejected 'oversize JSON' { Read-SandboxJson $jsonPath }
} finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        $resolved = (Resolve-Path -LiteralPath $fixtureRoot).ProviderPath
        $entries = @((Get-Item -LiteralPath $resolved)) + @(Get-ChildItem -LiteralPath $resolved -Recurse -Force)
        if ($resolved -cne $fixtureRoot -or
            -not $resolved.StartsWith($validationRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
            @($entries |
                Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }).Count -ne 0) {
            throw 'Refused unsafe fixture cleanup.'
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
$guestPath = Join-Path $PSScriptRoot 'scripts\Run-InSandbox.ps1'
$hostRefused = $false
try { & $guestPath -ExpectedPlanSha256 ('a' * 64) }
catch { if ($_.Exception.Message -ceq 'sandbox.guest.required') { $hostRefused = $true } else { throw } }
if (-not $hostRefused) { throw 'Guest script admitted host execution.' }
$assertions++

# Guest-only helpers must reject the actual process identity before touching paths,
# even if the environment variables passed to a child process resemble the sandbox.
foreach ($child in @('SandboxProductActions.ps1', 'Test-InstalledNetwork.ps1', 'Test-StorePreview.ps1')) {
    $refused = $false
    $arguments = @{}
    if ($child -eq 'Test-StorePreview.ps1') {
        $arguments = @{ PreviewDirectory = 'fixture-only'; ReceiptSha256 = 'a' * 64; ResultsDirectory = 'fixture-only' }
    }
    try { & (Join-Path $PSScriptRoot $child) @arguments }
    catch { if ($_.Exception.Message -ceq 'sandbox.guest.required') { $refused = $true } else { throw } }
    if (-not $refused) { throw "Guest helper admitted host execution: $child" }
    $assertions++
}

if ($PSVersionTable.PSVersion -ge [version]'7.4') {
    $hostModule = Import-Module (Join-Path $PSScriptRoot 'SandboxHost.psm1') -Force -PassThru
    $assertions += & $hostModule {
        $owned = '11111111-1111-1111-1111-111111111111'
        $foreign = '22222222-2222-2222-2222-222222222222'
        $listed = @{ WindowsSandboxEnvironments = @(@{Id=$foreign}, @{Id=$owned}) } | ConvertTo-Json -Compress
        $absent = @{ WindowsSandboxEnvironments = @(@{Id=$foreign}) } | ConvertTo-Json -Compress
        $cases = @(
            @{ replies=@($absent); calls='list'; error='' }
            @{ replies=@($listed,'{}',$absent); calls='list,stop,list'; error='' }
            @{ replies=@($listed,'stop-error',$absent); calls='list,stop,list'; error='' }
            @{ replies=@($listed,'stop-error',$listed); calls='list,stop,list'; error='fixture.stop' }
            @{ replies=@($listed,'{}',$listed); calls='list,stop,list'; error='sandbox.host.session_still_present' }
            @{ replies=@('{"WindowsSandboxEnvironments":null}'); calls='list'; error='sandbox.cli.invalid_inventory' }
        )
        # Local fixture never resolves or launches a native executable.
        function Invoke-SandboxCli {
            <#
            .SYNOPSIS
                Replays recorded inventory and stop outcomes in the host module scope.
            .DESCRIPTION
                Checks the requested verb and target before consuming the next fixture response.
            .PARAMETER Executable
                Inert fixture label used in place of a native executable.
            .PARAMETER Arguments
                Exact arguments the cleanup operation would pass to the CLI.
            #>
            param($Executable, $Arguments)
            if ($Executable -cne 'fixture-only') { throw 'fixture.executable' }
            $calls.Add($Arguments[0])
            if (($Arguments -join ' ') -cnotin @('list --raw', "stop --id $owned --raw")) { throw 'fixture.target' }
            $reply = $queue.Dequeue()
            if ($reply -ceq 'stop-error') { throw 'fixture.stop' }
            return $reply
        }
        foreach ($case in $cases) {
            $queue = [Collections.Generic.Queue[string]]::new([string[]]$case.replies)
            $calls = [Collections.Generic.List[string]]::new()
            $failure = ''
            try { Close-SandboxOwnedSession 'fixture-only' $owned } catch { $failure = $_.Exception.Message }
            if ($failure -cne $case.error -or ($calls -join ',') -cne $case.calls -or $queue.Count -ne 0) {
                throw "Unexpected cleanup outcome: $failure ($($calls -join ','))."
            }
        }
        return $cases.Count
    }
}
Write-Host "Sandbox contracts passed: $assertions assertions; no package, certificate, service, or proxy mutations."
