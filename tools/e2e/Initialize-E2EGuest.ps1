<#
.SYNOPSIS
    Prepares a disposable test machine for the end-to-end tests. Runs inside the test
    machine, as an administrator. Never run it on a computer you use.

.DESCRIPTION
    1. Refuses unless this is a virtual machine.
    2. Writes the marker C:\ProgramData\BastionE2E\marker.json, naming this machine; the
       tests refuse to run without it.
    3. Turns on automatic sign-in for the run: the password goes into the LSA secret
       DefaultPassword, never into the registry in plain text. Clear-E2EGuest.ps1 removes
       it and puts the sign-in settings back.
    4. Keeps the screen on and unlocked during the run.
    5. Registers the task \BastionE2E\Runner, which starts the runner elevated in the
       signed-in session, now and at every sign-in until the run ends.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Root,
    [Parameter(Mandatory = $true)][string]$UserName,
    [Parameter(Mandatory = $true)][SecureString]$Password,
    [string]$RunnerArguments = ''
)

$ErrorActionPreference = 'Stop'

function Test-VirtualMachine {
    $computer = Get-CimInstance Win32_ComputerSystem
    $bios = Get-CimInstance Win32_BIOS
    if (-not $computer.HypervisorPresent) { return $false }
    $maker = "$($computer.Manufacturer)".Trim()
    $model = "$($computer.Model)".Trim()
    if ($maker -eq 'Microsoft Corporation' -and $model -eq 'Virtual Machine') { return $true }
    foreach ($virtualMaker in 'VMware, Inc.', 'innotek GmbH', 'QEMU', 'Xen', 'Parallels Software International Inc.', 'Parallels International GmbH.') {
        if ($maker -eq $virtualMaker) { return $true }
    }
    if ($model -eq 'VirtualBox' -or $model -eq 'KVM') { return $true }
    foreach ($name in 'Hyper-V', 'VirtualBox', 'SeaBIOS', 'Parallels', 'Xen') {
        if ("$($bios.Manufacturer) $($bios.SMBIOSBIOSVersion)" -like "*$name*") { return $true }
    }
    return $false
}

# Automatic sign-in reads its password from the LSA secret "DefaultPassword", which only
# SYSTEM can read; nothing is written to the registry in plain text.
Add-Type -Namespace BastionE2E -Name Lsa -MemberDefinition @'
[StructLayout(LayoutKind.Sequential)]
public struct UnicodeString { public ushort Length; public ushort MaximumLength; public IntPtr Buffer; }
[StructLayout(LayoutKind.Sequential)]
public struct ObjectAttributes { public int Length; public IntPtr RootDirectory; public IntPtr ObjectName; public uint Attributes; public IntPtr SecurityDescriptor; public IntPtr SecurityQualityOfService; }
[DllImport("advapi32.dll")] public static extern uint LsaOpenPolicy(IntPtr systemName, ref ObjectAttributes attributes, uint access, out IntPtr policy);
[DllImport("advapi32.dll")] public static extern uint LsaStorePrivateData(IntPtr policy, ref UnicodeString key, IntPtr data);
[DllImport("advapi32.dll")] public static extern uint LsaClose(IntPtr policy);
[DllImport("advapi32.dll")] public static extern uint LsaNtStatusToWinError(uint status);
public static void Store(string name, IntPtr value, int bytes)
{
    ObjectAttributes attributes = new ObjectAttributes();
    IntPtr policy;
    uint status = LsaOpenPolicy(IntPtr.Zero, ref attributes, 0x00000020, out policy);
    if (status != 0) throw new System.ComponentModel.Win32Exception((int)LsaNtStatusToWinError(status));
    IntPtr keyBuffer = Marshal.StringToHGlobalUni(name);
    IntPtr data = IntPtr.Zero;
    try
    {
        UnicodeString key = new UnicodeString { Buffer = keyBuffer, Length = (ushort)(name.Length * 2), MaximumLength = (ushort)(name.Length * 2 + 2) };
        if (value != IntPtr.Zero)
        {
            UnicodeString secret = new UnicodeString { Buffer = value, Length = (ushort)bytes, MaximumLength = (ushort)(bytes + 2) };
            data = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(UnicodeString)));
            Marshal.StructureToPtr(secret, data, false);
        }
        status = LsaStorePrivateData(policy, ref key, data);
        // Deleting a secret that is not there is fine.
        if (status != 0 && !(value == IntPtr.Zero && LsaNtStatusToWinError(status) == 2)) throw new System.ComponentModel.Win32Exception((int)LsaNtStatusToWinError(status));
    }
    finally
    {
        if (data != IntPtr.Zero) Marshal.FreeHGlobal(data);
        Marshal.FreeHGlobal(keyBuffer);
        LsaClose(policy);
    }
}
'@

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Initialize-E2EGuest.ps1 needs administrator rights.' }
if (-not (Test-VirtualMachine)) { throw 'This is not a virtual machine. The end-to-end tests change Windows and only run on a disposable virtual machine.' }

$markerFolder = 'C:\ProgramData\BastionE2E'
New-Item -ItemType Directory -Force $markerFolder | Out-Null
$machineGuid = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Cryptography').MachineGuid

# The account to sign in as, as DOMAIN\user or the computer's own account.
$domain = $env:COMPUTERNAME
$user = $UserName
if ($UserName.Contains('\')) {
    $domain = $UserName.Split('\')[0]
    $user = $UserName.Split('\')[1]
    if ($domain -eq '.') { $domain = $env:COMPUTERNAME }
}

# Save the sign-in settings as they are, so Clear-E2EGuest.ps1 can put them back.
$winlogon = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
$passwordless = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device'
$saved = @{}
foreach ($name in 'AutoAdminLogon', 'DefaultUserName', 'DefaultDomainName', 'ForceAutoLogon', 'AutoLogonCount') {
    $value = (Get-ItemProperty $winlogon -Name $name -ErrorAction SilentlyContinue).$name
    $saved[$name] = $value
}
$saved['DevicePasswordLessBuildVersion'] = (Get-ItemProperty $passwordless -Name DevicePasswordLessBuildVersion -ErrorAction SilentlyContinue).DevicePasswordLessBuildVersion
$saved | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $markerFolder 'signin-backup.json')

$marker = [ordered]@{ purpose = 'bastion-end-to-end'; machineGuid = $machineGuid; createdUtc = [DateTime]::UtcNow.ToString('o'); root = $Root }
[IO.File]::WriteAllText((Join-Path $markerFolder 'marker.json'), ($marker | ConvertTo-Json))

$secret = [Runtime.InteropServices.Marshal]::SecureStringToGlobalAllocUnicode($Password)
try {
    [BastionE2E.Lsa]::Store('DefaultPassword', $secret, $Password.Length * 2)
}
finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeGlobalAllocUnicode($secret)
}
Set-ItemProperty $winlogon -Name AutoAdminLogon -Value '1'
Set-ItemProperty $winlogon -Name DefaultUserName -Value $user
Set-ItemProperty $winlogon -Name DefaultDomainName -Value $domain
Set-ItemProperty $winlogon -Name ForceAutoLogon -Value '1'
Remove-ItemProperty $winlogon -Name AutoLogonCount -ErrorAction SilentlyContinue
if (Test-Path $passwordless) { Set-ItemProperty $passwordless -Name DevicePasswordLessBuildVersion -Value 0 -Type DWord }

# The screen must stay on and unlocked for the window to be driven.
& powercfg.exe /change monitor-timeout-ac 0 | Out-Null
& powercfg.exe /change standby-timeout-ac 0 | Out-Null
& powercfg.exe /change hibernate-timeout-ac 0 | Out-Null

# If Bastion crashes, Windows keeps a full dump of it, so the crash can be explained; the
# host reads the dumps after the run (Read-CrashDumps.ps1) and brings back what they say.
# Clear-E2EGuest.ps1 and the checkpoint restore take the setting away again.
$dumps = 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\BastionTweaker.exe'
New-Item -Force $dumps | Out-Null
Set-ItemProperty $dumps -Name DumpFolder -Value (Join-Path $Root 'dumps') -Type ExpandString
Set-ItemProperty $dumps -Name DumpType -Value 2 -Type DWord
Set-ItemProperty $dumps -Name DumpCount -Value 5 -Type DWord

$runner = Join-Path $Root 'runner\Bastion.EndToEnd.exe'
$arguments = "run --root `"$Root`" $RunnerArguments".Trim()
$action = New-ScheduledTaskAction -Execute $runner -Argument $arguments -WorkingDirectory (Join-Path $Root 'runner')
$trigger = New-ScheduledTaskTrigger -AtLogOn -User "$domain\$user"
$taskPrincipal = New-ScheduledTaskPrincipal -UserId "$domain\$user" -LogonType Interactive -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskPath '\BastionE2E\' -TaskName 'Runner' -Action $action -Trigger $trigger -Principal $taskPrincipal -Settings $settings -Force | Out-Null
Write-Output 'The test machine is ready.'
