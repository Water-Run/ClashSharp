#Requires -Version 7.4
<#
.SYNOPSIS
    Guards the upgrade-rehearsal workflow authority, key cleanup, and test-only boundaries.
.DESCRIPTION
    Verifies workflow least-privilege pinning, refusal outside disposable hosted CI, exact cleanup
    boundaries, and restoration of temporary version edits without creating certificates or packages.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$script:checks = 0

function Assert-UpgradeContractCondition {
    <#
    .SYNOPSIS
        Asserts one upgrade-rehearsal contract invariant.
    .DESCRIPTION
        Increments the contract assertion counter and throws on violation.
    .PARAMETER Value
        Boolean invariant result.
    .PARAMETER Message
        Diagnostic explanation when the invariant fails.
    #>
    param([bool] $Value, [string] $Message)
    $script:checks++
    if (-not $Value) { throw $Message }
}

function Assert-UpgradeContractRejected {
    <#
    .SYNOPSIS
        Asserts that an invalid operation is rejected with the expected stable error code.
    .DESCRIPTION
        Executes a preflight scriptblock and verifies it throws an error containing Code.
    .PARAMETER Action
        Scriptblock expected to fail.
    .PARAMETER Code
        Required substring in the thrown error message.
    #>
    param([scriptblock] $Action, [string] $Code)
    $rejected = $false
    try { $null = & $Action } catch {
        if (-not $_.Exception.Message.Contains($Code)) { throw }
        $rejected = $true
    }
    Assert-UpgradeContractCondition $rejected ('Expected refusal: ' + $Code)
}

$yaml = Get-Content "$repository/.github/workflows/upgrade-rehearsal.yml" -Raw
Assert-UpgradeContractCondition ($yaml.Contains('workflow_dispatch:') -and $yaml -notmatch '(?m)^  (push|pull_request|workflow_run):') 'Only manual mainline dispatch may build upgrade rehearsal packages.'
Assert-UpgradeContractCondition ($yaml.Contains("permissions:`n  contents: read") -or $yaml.Contains("permissions:`r`n  contents: read")) 'Workflow must start from read-only contents permission.'
Assert-UpgradeContractCondition ($yaml -notmatch '(?m)^\s+[a-z-]+:\s*write\s*$') 'Upgrade rehearsal workflow must not grant write permissions.'
Assert-UpgradeContractCondition ($yaml -notmatch 'secrets\.|self-hosted|(?m)^\s+environment:|gh\s+release') 'Upgrade rehearsal must not acquire release credentials or publish.'
$actions = [regex]::Matches($yaml, '(?m)^\s+uses: ([^\r\n]+)')
Assert-UpgradeContractCondition ($actions.Count -ge 4) 'Expected pinned actions in upgrade-rehearsal workflow.'
foreach ($action in $actions) {
    Assert-UpgradeContractCondition ($action.Groups[1].Value -cmatch '^actions/[a-z-]+@[0-9a-f]{40}\z') 'Every action must be pinned to a full commit SHA.'
}
Assert-UpgradeContractCondition ([regex]::Matches($yaml, 'persist-credentials: false').Count -eq 2) 'Both checkouts must disable credential persistence.'

$scriptText = Get-Content "$repository/Tools/New-UpgradeRehearsalPackages.ps1" -Raw
Assert-UpgradeContractCondition ($scriptText.Contains('upgrade-rehearsal.disposable-mainline-ci-required') -and $yaml.Contains('INTERNAL_DISPOSABLE_RUNNER: ${{ runner.environment }}')) 'Key creation must stay restricted to disposable hosted CI.'
Assert-UpgradeContractCondition ($scriptText.Contains('Close-ClashSharpInternalSigningLease') -and $scriptText.IndexOf('Close-ClashSharpInternalSigningLease') -lt $scriptText.IndexOf('$result.temporarySigningMaterialRemoved = $true')) 'Cleanup must precede marking temporary signing material removed.'
Assert-UpgradeContractCondition ($scriptText.Contains('publicReleaseAuthorized = $false') -and $scriptText.Contains('promotionAuthorized = $false')) 'Upgrade rehearsal packages cannot authorize public release or promotion.'
Assert-UpgradeContractCondition ($scriptText.Contains('WriteAllBytes($manifestPath, $originalManifestBytes)') -and $scriptText.Contains('WriteAllBytes($propsPath, $originalPropsBytes)')) 'Temporary version edits must be restored in finally.'

$previousDisposable = [Environment]::GetEnvironmentVariable('INTERNAL_DISPOSABLE_RUNNER', 'Process')
try {
    [Environment]::SetEnvironmentVariable('INTERNAL_DISPOSABLE_RUNNER', 'contract-no-signing', 'Process')
    Assert-UpgradeContractRejected {
        & "$repository/Tools/New-UpgradeRehearsalPackages.ps1" `
            -RepositoryRoot $repository `
            -SourceCommit ('a' * 40) `
            -OutputDirectory (Join-Path ([IO.Path]::GetTempPath()) 'never-created-upgrade-rehearsal')
    } 'upgrade-rehearsal.disposable-mainline-ci-required'
} finally {
    [Environment]::SetEnvironmentVariable('INTERNAL_DISPOSABLE_RUNNER', $previousDisposable, 'Process')
}

[pscustomobject]@{
    success = $true
    checks = $script:checks
    certificatesCreated = $false
    trustModified = $false
    promotionAuthorized = $false
}
