<#
.SYNOPSIS
    Undoes Initialize-E2EGuest.ps1 inside the test machine: removes the automatic sign-in
    password and settings, the runner task and the marker. The results stay in the run
    folder. Runs inside the test machine, as an administrator.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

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

$markerFolder = 'C:\ProgramData\BastionE2E'
$winlogon = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
$passwordless = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device'

Unregister-ScheduledTask -TaskPath '\BastionE2E\' -TaskName 'Runner' -Confirm:$false -ErrorAction SilentlyContinue
[BastionE2E.Lsa]::Store('DefaultPassword', [IntPtr]::Zero, 0)

$backup = Join-Path $markerFolder 'signin-backup.json'
if (Test-Path $backup) {
    $saved = Get-Content $backup -Raw | ConvertFrom-Json
    foreach ($name in 'AutoAdminLogon', 'DefaultUserName', 'DefaultDomainName', 'ForceAutoLogon', 'AutoLogonCount') {
        $value = $saved.$name
        if ($null -eq $value) { Remove-ItemProperty $winlogon -Name $name -ErrorAction SilentlyContinue }
        else { Set-ItemProperty $winlogon -Name $name -Value $value }
    }
    if ($null -ne $saved.DevicePasswordLessBuildVersion -and (Test-Path $passwordless)) {
        Set-ItemProperty $passwordless -Name DevicePasswordLessBuildVersion -Value ([int]$saved.DevicePasswordLessBuildVersion) -Type DWord
    }
}
else {
    Set-ItemProperty $winlogon -Name AutoAdminLogon -Value '0'
    Remove-ItemProperty $winlogon -Name ForceAutoLogon -ErrorAction SilentlyContinue
}

Remove-Item $markerFolder -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\BastionTweaker.exe' -Force -ErrorAction SilentlyContinue
Write-Output 'Automatic sign-in, the runner task and the marker are removed.'
