<#
.SYNOPSIS
    Runs the end-to-end tests inside a disposable Windows 11 test machine, without a
    Hyper-V host. Never run it on a computer you use: it changes Windows on purpose.

.DESCRIPTION
    Copy the folder Build-E2E.ps1 made (.e2e\build) into the test machine and run this
    script from its tools folder, as the signed-in administrator:

        .\tools\Run-E2E.ps1

    It refuses unless the machine is a virtual machine and you type RUN to confirm. It asks
    for this account's password with the standard Windows prompt, only to sign back in
    automatically after the restarts the tests need; the password is kept as an LSA secret
    and removed when the run ends. The runner restarts and signs out the machine itself and
    carries on after each sign-in. Results are written to C:\BastionE2E\results. Throw the
    machine away, or return it to a snapshot, afterwards.
#>
[CmdletBinding()]
param(
    [string]$Build = (Split-Path -Parent $PSScriptRoot),
    [string]$Root = 'C:\BastionE2E',
    [switch]$Fast,
    [string[]]$Only
)

$ErrorActionPreference = 'Stop'
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-Build', "`"$Build`"", '-Root', "`"$Root`"")
    if ($Fast) { $arguments += '-Fast' }
    if ($Only) { $arguments += '-Only'; $arguments += "`"$($Only -join ',')`"" }
    Start-Process powershell.exe -Verb RunAs -ArgumentList $arguments
    exit 0
}

Write-Host 'The Bastion end-to-end tests install test services, write startup entries, apply every tweak,'
Write-Host 'delete files and restart this machine several times. Run them only on a disposable test machine.'
if ((Read-Host 'Type RUN to continue') -cne 'RUN') { Write-Host 'Nothing was changed.'; exit 1 }

$credential = Get-Credential -UserName "$env:USERDOMAIN\$env:USERNAME" -Message 'Password of this account, to sign back in automatically after each restart during the run.'
if (-not $credential) { Write-Host 'No password was given. Nothing was changed.'; exit 1 }

if (Test-Path $Root) { Remove-Item $Root -Recurse -Force }
New-Item -ItemType Directory -Force $Root | Out-Null
foreach ($part in 'app', 'runner', 'git', 'tools') {
    Copy-Item (Join-Path $Build $part) (Join-Path $Root $part) -Recurse
}

$runnerArguments = @('--self-managed')
if ($Fast) { $runnerArguments += '--fast' }
if ($Only) { $runnerArguments += '--only'; $runnerArguments += "`"$($Only -join ',')`"" }
& (Join-Path $Root 'tools\Initialize-E2EGuest.ps1') -Root $Root -UserName $credential.UserName -Password $credential.Password -RunnerArguments ($runnerArguments -join ' ')
Start-ScheduledTask -TaskPath '\BastionE2E\' -TaskName 'Runner'
Write-Host "The tests are running. Results: $Root\results (report.html and summary.txt)."
