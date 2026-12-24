<#
.SYNOPSIS
    Runs the end-to-end tests on a Hyper-V virtual machine, from start to finish, with
    one command on the host.

.DESCRIPTION
    1. Reads .e2e\settings.json (git ignores .e2e) and asks for the virtual machine's name
       if it is not there. The first time, asks for the test machine's sign-in with the
       standard Windows prompt and keeps it in .e2e, encrypted for your Windows account.
       Neither is ever printed, logged or committed.
    2. Builds the app, the runner and a copy of git (Build-E2E.ps1).
    3. Takes a standard checkpoint with a unique name. Existing checkpoints are left alone.
    4. Copies the build in through PowerShell Direct, prepares the machine
       (Initialize-E2EGuest.ps1) and restarts it, so it signs in by itself and the runner
       starts in the desktop session, where the window is visible.
    5. Follows the run, restarting or signing out the machine when a step asks for it.
    6. Copies the results to .e2e\runs\<time>, removes the automatic sign-in, then returns
       the machine to the checkpoint and deletes it, even when the run fails. If returning
       fails, the checkpoint is kept and everything stops.
    7. Whether the run passed or failed, deletes the build (.e2e\build and .e2e\package.zip)
       and keeps only the five newest folders in .e2e\runs. The settings, the saved sign-in
       and the logs stay.

    If Bastion crashes, Windows keeps a full dump in the test machine; after the run the
    dumps are read there with cdb.exe from this computer's Windows Kits, and what they say
    comes back as dumps.txt among the results, with the newest dump.

    -Package takes a release zip, such as one downloaded from GitHub, and tests that instead
    of building the app. Its SHA-256 is written to the log. Use it with -Only Published for
    the short pass over a release: start, open every page, scan.

    -Setup takes the folder Get-SetupFromBuild.ps1 checked: the setup programs the CI build
    made for this commit, an older one and the latest release's zip. They go to the test
    machine for the Setup area, which checks them again before it runs any of them.

    Hyper-V commands need administrator rights or membership of Hyper-V Administrators.
    Without either, the script asks once to run elevated and writes everything to
    .e2e\host.log.

.EXAMPLE
    ./tools/e2e/Invoke-E2E.ps1 -VMName <name>

.EXAMPLE
    ./tools/e2e/Invoke-E2E.ps1 -Package .\BastionTweaker-0.5.0-win-x64.zip -Only Published

.EXAMPLE
    ./tools/e2e/Invoke-E2E.ps1 -Setup .\artifacts\setup-build\setup -Only Setup
#>
[CmdletBinding()]
param(
    [string]$VMName,
    [string]$GuestUser,
    [switch]$VerifySignIn,
    [switch]$Fast,
    [string[]]$Only,
    [string]$Package,
    [string]$Setup,
    [switch]$Elevated
)

$ErrorActionPreference = 'Stop'
# $package below is the build's own zip and PowerShell names ignore case, so the requested
# release zip is kept under another name before anything else.
$requestedPackage = $Package
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$local = Join-Path $repository '.e2e'
$logPath = Join-Path $local 'host.log'
$settingsPath = Join-Path $local 'settings.json'
$credentialPath = Join-Path $local 'guest-credential.xml'
$buildFolder = Join-Path $local 'build'
$package = Join-Path $local 'package.zip'
$runsFolder = Join-Path $local 'runs'
$keptRuns = 5
$guestBackSeconds = 300
$steadyHeartbeatSeconds = 20
$stagingMade = $false
New-Item -ItemType Directory -Force $local | Out-Null

# Someone following the log may hold it open, so the line is written with shared access and
# tried a few times. A line that cannot be written never stops the run.
function Write-Log([string]$message) {
    $line = '{0}  {1}' -f (Get-Date -Format 'HH:mm:ss'), $message
    Write-Host $line
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($line + [Environment]::NewLine)
    for ($attempt = 1; $attempt -le 20; $attempt++) {
        try {
            $stream = [System.IO.File]::Open($logPath, [System.IO.FileMode]::Append, [System.IO.FileAccess]::Write, [System.IO.FileShare]::ReadWrite)
            try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
            return
        }
        catch [System.IO.IOException] {
            Start-Sleep -Milliseconds 250
        }
    }
}

# The build is large and is made afresh for every run, so it never outlives one. Only the
# newest run folders are kept.
function Clear-Staging {
    if (-not $script:stagingMade) { return }
    foreach ($path in @($buildFolder, $package)) {
        if (Test-Path $path) { Remove-Item $path -Recurse -Force -ErrorAction SilentlyContinue }
    }
    if (Test-Path $runsFolder) {
        Get-ChildItem $runsFolder -Directory | Sort-Object Name -Descending | Select-Object -Skip $keptRuns | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    }
    try { Write-Log "Deleted the build; kept the newest $keptRuns run folders." } catch { }
}

function Stop-Run([string]$message, [int]$code) {
    Write-Log "STOPPED: $message"
    Clear-Staging
    exit $code
}

# An error no step handles still ends the run the same way.
trap {
    try { Write-Log "STOPPED: $($_.Exception.Message)" } catch { }
    Clear-Staging
    break
}

# Checked once the functions the trap uses exist.
$releaseZip = $null
if ($requestedPackage) {
    if (-not (Test-Path -LiteralPath $requestedPackage -PathType Leaf)) { throw "No package at $requestedPackage." }
    $releaseZip = (Resolve-Path -LiteralPath $requestedPackage).Path
}
$setupFolder = $null
if ($Setup) {
    if (-not (Test-Path -LiteralPath (Join-Path $Setup 'version.txt') -PathType Leaf)) { throw "No checked setup programs in $Setup; run Get-SetupFromBuild.ps1 first." }
    $setupFolder = (Resolve-Path -LiteralPath $Setup).Path
}

# --- Settings -------------------------------------------------------------------------
$settings = [ordered]@{ vmName = ''; guestUser = ''; guestRoot = 'C:\BastionE2E'; watch = $true; areas = @() }
if (Test-Path $settingsPath) {
    $saved = Get-Content $settingsPath -Raw | ConvertFrom-Json
    foreach ($name in @($settings.Keys)) { if ($null -ne $saved.$name) { $settings[$name] = $saved.$name } }
}
if ($VMName) { $settings.vmName = $VMName }
if ($GuestUser) { $settings.guestUser = $GuestUser }
if (-not $settings.vmName) {
    if ($Elevated) { Stop-Run 'No virtual machine name.' 2 }
    $settings.vmName = Read-Host 'Name of the Hyper-V virtual machine to test on'
}
if (-not $Elevated) { $settings | ConvertTo-Json | Set-Content -Encoding UTF8 $settingsPath }
$name = $settings.vmName
$root = $settings.guestRoot
if ($Only) { $settings.areas = $Only }

if (-not $Elevated) {
    try { [System.IO.File]::Open($logPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write, [System.IO.FileShare]::ReadWrite).Dispose() } catch [System.IO.IOException] { }
}

# --- Credential: asked once, kept encrypted for this Windows account -------------------
if (Test-Path $credentialPath) {
    $credential = Import-Clixml $credentialPath
}
else {
    Write-Log 'Asking for the test machine''s sign-in (standard Windows prompt).'
    $promptArguments = @{}
    if ($settings.guestUser) { $promptArguments.UserName = $settings.guestUser }
    $credential = Get-Credential @promptArguments -Message "Sign-in for the test virtual machine. A local account: its name. A Microsoft account: MicrosoftAccount\you@example.com. The account needs a password; a PIN alone is not enough. It is kept in .e2e, encrypted for your Windows account."
    if (-not $credential) { Stop-Run 'No sign-in was given.' 2 }
    # Saved only once the test machine has accepted it (below), or for the elevated copy.
    $unsavedCredential = $true
}

# --- Rights: run elevated only when Hyper-V refuses this account -----------------------
if (-not $Elevated) {
    $canManage = $true
    try {
        $probe = Get-VM -Name $name -ErrorAction Stop
        # PowerShell Direct can be refused even where Get-VM works.
        if ($probe.State -eq 'Running') { Invoke-Command -VMName $name -Credential $credential -ScriptBlock { 'ready' } -ErrorAction Stop | Out-Null }
    }
    catch [Microsoft.HyperV.PowerShell.VirtualizationException] { $canManage = $false }
    catch {
        if ("$_" -match 'credential|password|user name|logon failure') {
            Write-Log "The test machine answered: $($_.Exception.Message)"
            if ($unsavedCredential) { Stop-Run 'The test machine refused that sign-in; it was not saved. Run again to enter it anew. Nothing was changed.' 2 }
            Stop-Run 'The test machine refused the saved sign-in. Delete .e2e\guest-credential.xml and run again to enter it anew. Nothing was changed.' 2
        }
        if ("$_" -match 'permission|access|authoriz|elevat|administrator') { $canManage = $false } else { throw }
    }

    if ($unsavedCredential) { $credential | Export-Clixml $credentialPath; $unsavedCredential = $false }

    if ($VerifySignIn) {
        if ($probe.State -ne 'Running') { Stop-Run "The virtual machine is $($probe.State); start it to check the sign-in. Nothing was changed." 2 }
        Write-Log 'The test machine accepted the sign-in; it is saved in .e2e, encrypted for your Windows account. Nothing else was done.'
        exit 0
    }

    if (-not $canManage) {
        Write-Log 'Hyper-V needs administrator rights here: Windows will ask once to run this script elevated.'
        $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-VMName', "`"$name`"", '-Elevated')
        if ($Fast) { $arguments += '-Fast' }
        if ($Only) { $arguments += '-Only'; $arguments += "`"$($Only -join ',')`"" }
        if ($releaseZip) { $arguments += '-Package'; $arguments += "`"$releaseZip`"" }
        if ($setupFolder) { $arguments += '-Setup'; $arguments += "`"$setupFolder`"" }
        try {
            $process = Start-Process powershell.exe -Verb RunAs -ArgumentList $arguments -PassThru -WindowStyle Minimized
        }
        catch {
            Stop-Run 'The administrator prompt was declined or timed out. Nothing was changed.' 5
        }
        $process.WaitForExit()
        exit $process.ExitCode
    }
}

# --- The virtual machine as it is now ----------------------------------------------------
$vm = Get-VM -Name $name
if ($vm.CheckpointType -ne 'Standard') { Stop-Run "The virtual machine makes '$($vm.CheckpointType)' checkpoints; the run needs standard checkpoints. Nothing was changed." 2 }
$wasRunning = $vm.State -eq 'Running'
if (-not $wasRunning -and $vm.State -ne 'Off') { Stop-Run "The virtual machine is '$($vm.State)'; start it or turn it off first. Nothing was changed." 2 }
Write-Log ("Virtual machine found ({0}), {1} existing checkpoints left alone." -f $vm.State, @(Get-VMSnapshot -VMName $name).Count)

# --- Build ---------------------------------------------------------------------------------
$stagingMade = $true
if ($releaseZip) {
    Write-Log ("Testing the package {0}, SHA-256 {1}, instead of building the app." -f (Split-Path -Leaf $releaseZip), (Get-FileHash -LiteralPath $releaseZip -Algorithm SHA256).Hash.ToLowerInvariant())
    Write-Log 'Building the runner and the git copy.'
    & (Join-Path $PSScriptRoot 'Build-E2E.ps1') -Output $buildFolder -AppZip $releaseZip *>> $logPath
}
else {
    Write-Log 'Building the app, the runner and the git copy.'
    & (Join-Path $PSScriptRoot 'Build-E2E.ps1') -Output $buildFolder *>> $logPath
}
if (-not (Test-Path $package)) { Stop-Run 'The build failed; see the lines above.' 4 }
if (-not (Test-Path (Join-Path $buildFolder 'runner\Bastion.EndToEnd.exe'))) {
    Stop-Run 'The end-to-end runner is missing from .e2e\build: an antivirus probably removed it. No exclusion was added and no security setting was changed.' 4
}

# --- Helpers for the guest -----------------------------------------------------------------
function Wait-Guest([int]$minutes) {
    $deadline = (Get-Date).AddMinutes($minutes)
    while ((Get-Date) -lt $deadline) {
        try {
            $ready = Invoke-Command -VMName $name -Credential $credential -ScriptBlock { 'ready' } -ErrorAction Stop
            if ($ready -eq 'ready') { return }
        }
        catch {
            if ("$_" -match 'credential|password|user name|logon failure') { throw "The test machine refused the saved sign-in. It answered: $($_.Exception.Message) Delete .e2e\guest-credential.xml and run again to enter it anew." }
            if ("$_" -match 'permission|access is denied|elevat') { throw "PowerShell Direct was refused: $_" }
        }
        Start-Sleep -Seconds 5
    }
    throw "The test machine did not answer within $minutes minutes."
}

function Read-Status {
    try {
        return Invoke-Command -VMName $name -Credential $credential -ErrorAction Stop -ArgumentList $root -ScriptBlock {
            param($guestRoot)
            $path = Join-Path $guestRoot 'results\status.json'
            $task = Get-ScheduledTask -TaskPath '\BastionE2E\' -TaskName 'Runner' -ErrorAction SilentlyContinue
            $info = if ($task) { Get-ScheduledTaskInfo -InputObject $task } else { $null }
            [pscustomobject]@{
                Status = if (Test-Path $path) { Get-Content $path -Raw | ConvertFrom-Json } else { $null }
                TaskState = if ($task) { "$($task.State)" } else { 'missing' }
                LastResult = if ($info) { $info.LastTaskResult } else { $null }
                SignedIn = [bool](Get-Process explorer -ErrorAction SilentlyContinue)
            }
        }
    }
    catch { return $null }
}

# After a restart, or a start from off, the guest is not asked anything until Hyper-V's
# heartbeat, which needs no sign-in, has been steady for a while: while a guest shuts down and
# starts again, PowerShell Direct answers "The credential is invalid" although the credential is
# fine. Then the guest must answer a PowerShell Direct connection. Everything has five minutes.
# Only a sign-in refused once the guest is confirmed up counts as refused, and it is never tried
# again; running out of time is reported as the guest not coming back.
function Wait-GuestBack([switch]$restarting) {
    $deadline = (Get-Date).AddSeconds($guestBackSeconds)
    $notBack = "The guest did not come back within $($guestBackSeconds / 60) minutes"

    if ($restarting) {
        while ("$((Get-VM -Name $name).Heartbeat)" -match '^Ok') {
            if ((Get-Date) -ge $deadline) { throw "$notBack`: it never went down for the restart." }
            Start-Sleep -Seconds 1
        }
    }

    $steadySince = $null
    while ($true) {
        if ((Get-Date) -ge $deadline) { throw "$notBack`: Hyper-V's heartbeat is $((Get-VM -Name $name).Heartbeat)." }
        if ("$((Get-VM -Name $name).Heartbeat)" -match '^Ok') {
            if (-not $steadySince) { $steadySince = Get-Date }
            if (((Get-Date) - $steadySince).TotalSeconds -ge $steadyHeartbeatSeconds) { break }
        }
        else {
            $steadySince = $null
        }
        Start-Sleep -Seconds 1
    }

    $lastError = 'no answer yet'
    while ((Get-Date) -lt $deadline) {
        try {
            $ready = Invoke-Command -VMName $name -Credential $credential -ScriptBlock { 'ready' } -ErrorAction Stop
            if ($ready -eq 'ready') { return }
        }
        catch {
            $lastError = $_.Exception.Message
            if ($lastError -match 'credential|password|user name|logon failure') { throw "The test machine refused the saved sign-in although it was up (its heartbeat was steady). It answered: $lastError" }
            if ($lastError -match 'permission|access is denied|elevat') { throw "PowerShell Direct was refused: $lastError" }
        }
        Start-Sleep -Seconds 5
    }
    throw "$notBack`: it did not answer a PowerShell Direct connection. Last answer: $lastError"
}

function Restart-Guest {
    Write-Log 'Restarting the test machine.'
    try { Invoke-Command -VMName $name -Credential $credential -ScriptBlock { Restart-Computer -Force } -ErrorAction Stop } catch { }
    Wait-GuestBack -restarting
    Write-Log 'The test machine is back.'
}

function Exit-GuestSession {
    Write-Log 'Signing the test user out; Windows signs it back in automatically.'
    Invoke-Command -VMName $name -Credential $credential -ScriptBlock {
        $session = (Get-CimInstance Win32_Process -Filter "Name='explorer.exe'" | Select-Object -First 1).SessionId
        if ($null -ne $session) { & logoff.exe $session }
    }
}

function Unlock-Guest {
    # A step locked the guest's session (as Windows+L does) and waits. The lock screen needs the
    # password typed in the guest, so it is typed through the virtual machine's keyboard, from
    # the saved credential; it is never printed or logged.
    Write-Log 'Unlocking the test machine through its virtual keyboard.'
    $machine = Get-CimInstance -Namespace root\virtualization\v2 -ClassName Msvm_ComputerSystem -Filter "ElementName='$name'"
    $keyboard = Get-CimAssociatedInstance -InputObject $machine -ResultClassName Msvm_Keyboard
    for ($attempt = 1; $attempt -le 2; $attempt++) {
        Invoke-CimMethod -InputObject $keyboard -MethodName TypeCtrlAltDel | Out-Null
        Start-Sleep -Seconds 4
        Invoke-CimMethod -InputObject $keyboard -MethodName TypeText -Arguments @{ asciiText = $credential.GetNetworkCredential().Password } | Out-Null
        Invoke-CimMethod -InputObject $keyboard -MethodName TypeKey -Arguments @{ keyCode = 13 } | Out-Null
        Start-Sleep -Seconds 10
        $locked = Invoke-Command -VMName $name -Credential $credential -ScriptBlock { [bool](Get-Process LogonUI -ErrorAction SilentlyContinue) }
        if (-not $locked) { Write-Log 'The test machine is unlocked.'; return }
    }
    Write-Log 'The lock screen did not take the password (a PIN may be the default sign-in); restarting the test machine.'
    Restart-Guest
}

function Close-ConsentPrompt {
    # A step raised an administrator prompt to dim the screen and could not end it itself.
    # The prompt is ended unanswered by stopping the program that shows it.
    Write-Log 'Ending the administrator prompt in the test machine, unanswered.'
    Invoke-Command -VMName $name -Credential $credential -ScriptBlock { Get-Process consent -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue }
}

function Read-GuestDumps([System.Management.Automation.Runspaces.PSSession]$session) {
    # Windows kept a full dump of each Bastion crash. The console debugger from the host's
    # Windows Kits is copied in only when there is one to read; it runs in the test machine.
    $count = Invoke-Command -Session $session -ArgumentList $root -ScriptBlock { param($guestRoot) @(Get-ChildItem (Join-Path $guestRoot 'dumps') -Filter '*.dmp' -File -ErrorAction SilentlyContinue).Count }
    if (-not $count) { return }
    $debuggers = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\Debuggers\x64'
    if (-not (Test-Path (Join-Path $debuggers 'cdb.exe'))) { Write-Log "Bastion crashed $count times, but this computer has no cdb.exe to read the dumps with."; return }
    Write-Log "Bastion crashed $count times in the test machine; reading the dumps there with cdb."
    Copy-Item -ToSession $session -Path $debuggers -Destination "$root\debuggers" -Recurse -Force
    Invoke-Command -Session $session -FilePath (Join-Path $PSScriptRoot 'Read-CrashDumps.ps1') -ArgumentList $root, "$root\debuggers" | ForEach-Object { Write-Log "guest: $_" }
    # The newest dump comes back too, for a closer look.
    $newest = Invoke-Command -Session $session -ArgumentList $root -ScriptBlock { param($guestRoot) (Get-ChildItem (Join-Path $guestRoot 'dumps') -Filter '*.dmp' -File | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1).FullName }
    if ($newest) { Copy-Item -FromSession $session -Path $newest -Destination $runFolder -ErrorAction SilentlyContinue }
}

# --- Run -------------------------------------------------------------------------------------
function Add-SecondDisk {
    # The Large files steps move between two drives. A guest with one drive gets a small
    # disk for the run, made after the checkpoint so that returning to it detaches the disk,
    # which is then deleted.
    $fixed = Invoke-Command -VMName $name -Credential $credential -ScriptBlock { @(Get-Volume | Where-Object { $_.DriveType -eq 'Fixed' -and $_.DriveLetter }).Count }
    if ($fixed -ge 2) { Write-Log "The test machine has $fixed drives; no disk is added."; return }

    try {
        $path = Join-Path $local "second-disk-$runId.vhdx"
        New-VHD -Path $path -SizeBytes 12GB -Dynamic -ErrorAction Stop | Out-Null
        $script:secondDisk = $path
        Add-VMHardDiskDrive -VMName $name -ControllerType SCSI -Path $path -ErrorAction Stop
        $letter = Invoke-Command -VMName $name -Credential $credential -ErrorAction Stop -ScriptBlock {
            $deadline = (Get-Date).AddSeconds(60)
            do {
                $disk = Get-Disk | Where-Object { $_.PartitionStyle -eq 'RAW' } | Select-Object -First 1
                if (-not $disk) { Start-Sleep -Seconds 2 }
            } while (-not $disk -and (Get-Date) -lt $deadline)
            if (-not $disk) { throw 'The new disk did not appear in the test machine.' }
            if ($disk.IsOffline) { Set-Disk -Number $disk.Number -IsOffline $false }
            if ($disk.IsReadOnly) { Set-Disk -Number $disk.Number -IsReadOnly $false }
            Initialize-Disk -Number $disk.Number -PartitionStyle GPT
            $partition = New-Partition -DiskNumber $disk.Number -UseMaximumSize -AssignDriveLetter
            Format-Volume -Partition $partition -FileSystem NTFS -NewFileSystemLabel 'BastionE2E' -Confirm:$false | Out-Null
            "$($partition.DriveLetter):"
        }
        Write-Log "Added a 12 GB virtual disk for the run; the test machine sees it as $letter."
    }
    catch {
        Write-Log "Adding a second disk failed: $($_.Exception.Message). The moves between drives are skipped in this run."
    }
}

function Remove-SecondDisk {
    if (-not $secondDisk) { return }
    $attached = Get-VMHardDiskDrive -VMName $name | Where-Object { $_.Path -eq $secondDisk }
    if ($attached) { $attached | Remove-VMHardDiskDrive -ErrorAction SilentlyContinue }
    Remove-Item -LiteralPath $secondDisk -Force -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $secondDisk) { Write-Log "The run's disk $secondDisk could not be deleted; delete it by hand." }
    else { Write-Log 'The run''s second disk is detached and deleted.' }
}

$runId = Get-Date -Format 'yyyyMMdd-HHmmss'
$checkpoint = 'bastion-e2e-{0}-{1}' -f $runId, ([Guid]::NewGuid().ToString('N').Substring(0, 6))
$runFolder = Join-Path $local "runs\$runId"
$exitCode = 1

if (-not $wasRunning) {
    Write-Log 'Starting the virtual machine.'
    Start-VM -Name $name
    Wait-GuestBack
}
else {
    Wait-Guest 15
}
Write-Log "Taking checkpoint $checkpoint."
Checkpoint-VM -Name $name -SnapshotName $checkpoint
$restoreNeeded = $true
$secondDisk = $null

try {
    Add-SecondDisk
    Write-Log 'Copying the build into the test machine.'
    $session = New-PSSession -VMName $name -Credential $credential
    Invoke-Command -Session $session -ArgumentList $root -ScriptBlock {
        param($guestRoot)
        if (Test-Path $guestRoot) { Remove-Item $guestRoot -Recurse -Force }
        New-Item -ItemType Directory -Force $guestRoot | Out-Null
    }
    Copy-Item -ToSession $session -Path $package -Destination "$root\package.zip"
    Invoke-Command -Session $session -ArgumentList $root -ScriptBlock {
        param($guestRoot)
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $guestRoot 'package.zip'), $guestRoot)
        Remove-Item (Join-Path $guestRoot 'package.zip')
    }
    if ($setupFolder) {
        Write-Log ('Copying the setup programs into the test machine: ' + ((Get-Content -LiteralPath (Join-Path (Split-Path -Parent $setupFolder) 'checked.txt') -ErrorAction SilentlyContinue) -join '; '))
        Invoke-Command -Session $session -ArgumentList $root -ScriptBlock { param($guestRoot) New-Item -ItemType Directory -Force (Join-Path $guestRoot 'setup') | Out-Null }
        Copy-Item -ToSession $session -Path (Join-Path $setupFolder '*') -Destination "$root\setup" -Force
    }

    $runnerArguments = @()
    if ($Fast -or -not $settings.watch) { $runnerArguments += '--fast' }
    if ($settings.areas -and @($settings.areas).Count -gt 0) { $runnerArguments += '--only'; $runnerArguments += "`"$(@($settings.areas) -join ',')`"" }
    Write-Log 'Preparing the test machine: marker, automatic sign-in, runner task.'
    Invoke-Command -Session $session -FilePath (Join-Path $PSScriptRoot 'Initialize-E2EGuest.ps1') -ArgumentList $root, $credential.UserName, $credential.Password, ($runnerArguments -join ' ') | ForEach-Object { Write-Log "guest: $_" }
    Remove-PSSession $session

    # A fresh sign-in starts the runner in the desktop session.
    Restart-Guest
    $lastLine = ''
    $quietSince = Get-Date
    $deadline = (Get-Date).AddHours(6)

    while ($true) {
        Start-Sleep -Seconds 10
        $state = Read-Status
        if (-not $state) { continue }
        $status = $state.Status

        if ($status) {
            $line = '{0}/{1} {2}  (passed {3}, failed {4}, findings {5})' -f $status.index, $status.total, $status.step, $status.passed, $status.failed, $status.findings
            if ($line -ne $lastLine) { Write-Log $line; $lastLine = $line; $quietSince = Get-Date }

            if ($status.state -eq 'done') { Write-Log 'The run finished.'; break }

            if ($status.state -eq 'waiting') {
                # Marked first, so a status read before the runner resumes is not acted on twice.
                Invoke-Command -VMName $name -Credential $credential -ArgumentList $root -ScriptBlock {
                    param($guestRoot)
                    $path = Join-Path $guestRoot 'results\status.json'
                    $current = Get-Content $path -Raw | ConvertFrom-Json
                    $current.state = 'resuming'
                    $current | ConvertTo-Json | Set-Content -Path $path -Encoding UTF8
                }
                if ($status.request -eq 'restart') { Restart-Guest }
                elseif ($status.request -eq 'signout') { Exit-GuestSession; Start-Sleep -Seconds 30; Wait-Guest 10 }
                elseif ($status.request -eq 'unlock') { Unlock-Guest }
                elseif ($status.request -eq 'dismiss-consent') { Close-ConsentPrompt }
                $lastLine = ''
                $quietSince = Get-Date
                continue
            }
        }

        if ($state.TaskState -ne 'Running' -and (Get-Date) -gt $quietSince.AddMinutes(3)) {
            if ($state.LastResult -eq 3) { throw 'The runner refused to run in the test machine (it did not find the marker or a virtual machine).' }
            throw "The runner stopped before finishing (task $($state.TaskState), result $($state.LastResult))."
        }
        if ((Get-Date) -gt $quietSince.AddMinutes(30)) { throw 'Nothing happened for 30 minutes; the run is stuck.' }
        if ((Get-Date) -gt $deadline) { throw 'The run took more than six hours.' }
    }
    $exitCode = 0
}
catch {
    Write-Log "The run failed: $($_.Exception.Message)"
    $exitCode = 1
}
finally {
    try {
        Write-Log "Copying the results to $runFolder."
        New-Item -ItemType Directory -Force $runFolder | Out-Null
        $copy = New-PSSession -VMName $name -Credential $credential
        try { Read-GuestDumps $copy } catch { Write-Log "Reading the crash dumps failed: $($_.Exception.Message)" }
        Copy-Item -FromSession $copy -Path "$root\results\*" -Destination $runFolder -Recurse -ErrorAction SilentlyContinue
        Write-Log 'Removing automatic sign-in and the runner task from the test machine.'
        Invoke-Command -Session $copy -FilePath (Join-Path $PSScriptRoot 'Clear-E2EGuest.ps1') | ForEach-Object { Write-Log "guest: $_" }
        Remove-PSSession $copy
    }
    catch {
        Write-Log "Collecting results or clearing the test machine failed: $($_.Exception.Message). The checkpoint restore removes everything anyway."
    }

    if ($restoreNeeded) {
        Write-Log "Returning the test machine to checkpoint $checkpoint."
        try {
            # Everything since the checkpoint is thrown away, so the machine is turned off
            # rather than shut down.
            if ((Get-VM -Name $name).State -ne 'Off') { Stop-VM -Name $name -TurnOff -Force -ErrorAction Stop }
            Restore-VMSnapshot -VMName $name -Name $checkpoint -Confirm:$false -ErrorAction Stop
        }
        catch {
            $now = Get-VM -Name $name
            Write-Log "STOPPED: returning to checkpoint $checkpoint failed: $($_.Exception.Message)"
            Write-Log "The checkpoint is kept. The virtual machine is $($now.State), with every test change still in it. Nothing else was done."
            Clear-Staging
            exit 6
        }
        Remove-VMSnapshot -VMName $name -Name $checkpoint -Confirm:$false
        Write-Log 'Checkpoint restored and deleted.'
        Remove-SecondDisk
        if ($wasRunning) { Start-VM -Name $name; Write-Log 'The virtual machine is running again, as it was before the run.' }
        else { Write-Log 'The virtual machine is off, as it was before the run.' }
    }
}

$summary = Join-Path $runFolder 'summary.txt'
if (Test-Path $summary) { Get-Content $summary | ForEach-Object { Write-Log $_ } }
Clear-Staging
Write-Log "Results: $runFolder"
exit $exitCode
