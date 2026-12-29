; Bastion Tweaker setup program, built with Inno Setup 7 by tools/build-setup.ps1:
;
;   ISCC.exe /DAppVersion=0.6.0 /DArch=x64 /DSourceDir=<published folder> /DOutputDir=<folder> installer\BastionTweaker.iss
;
; It installs into Program Files\Bastion Tweaker and nowhere else: automatic scans run
; Bastion's agent with administrator rights from that folder, so only administrators may
; change it. There is no page for choosing a folder.
;
; Pages: Welcome, Licence (MIT), Options, Installing, Finish.
;
; Silent use, for scripts:
;   BastionTweaker-<version>-setup-x64.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART [/MERGETASKS="desktopicon"] [/OPENBASTION]
; /OPENBASTION opens Bastion when setup finishes; Bastion's own update passes it.
;   "C:\Program Files\Bastion Tweaker\Uninstall\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES [/REMOVEDATA]
;
; Exit codes beyond Inno Setup's own: 20 when the installed folder fails Bastion's own
; check of its access list after copying.

#ifndef AppVersion
  #error Pass the version: /DAppVersion=x.y.z
#endif
#ifndef Arch
  #error Pass the architecture: /DArch=x64 or /DArch=arm64
#endif
#ifndef SourceDir
  #error Pass the published folder: /DSourceDir=<folder>
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

#define AppName "Bastion Tweaker"
#define AppPublisher "xmoxd"
#define AppUrl "https://github.com/xmoxd/BastionTweaker"
#define AppExe "BastionTweaker.exe"
#define AgentExe "Bastion.Agent.exe"

#if Arch == "x64"
  #define Architectures "x64os"
#elif Arch == "arm64"
  #define Architectures "arm64"
#else
  #error Arch must be x64 or arm64
#endif

[Setup]
; The Installed apps entry is Software\Microsoft\Windows\CurrentVersion\Uninstall\BastionTweaker_is1.
AppId=BastionTweaker
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
AppCopyright=Copyright (c) 2026 {#AppPublisher}
DefaultDirName={commonpf64}\{#AppName}
DisableDirPage=yes
UsePreviousAppDir=no
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableWelcomePage=no
DisableFinishedPage=no
LicenseFile=..\LICENSE
PrivilegesRequired=admin
ArchitecturesAllowed={#Architectures}
ArchitecturesInstallIn64BitMode={#Architectures}
MinVersion=10.0.22000
WizardStyle=modern
WizardImageFile=..\src\Bastion.App\Assets\Setup\WizardImage-100.png,..\src\Bastion.App\Assets\Setup\WizardImage-150.png,..\src\Bastion.App\Assets\Setup\WizardImage-200.png,..\src\Bastion.App\Assets\Setup\WizardImage-250.png
WizardSmallImageFile=..\src\Bastion.App\Assets\Setup\WizardSmallImage-100.png,..\src\Bastion.App\Assets\Setup\WizardSmallImage-150.png,..\src\Bastion.App\Assets\Setup\WizardSmallImage-200.png,..\src\Bastion.App\Assets\Setup\WizardSmallImage-250.png
SetupIconFile=..\src\Bastion.App\Assets\Bastion.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
UninstallFilesDir={app}\Uninstall
OutputDir={#OutputDir}
OutputBaseFilename=BastionTweaker-{#AppVersion}-setup-{#Arch}
Compression=lzma2/max
SolidCompression=yes
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoProductVersion={#AppVersion}
VersionInfoProductTextVersion={#AppVersion}
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppName} setup
VersionInfoCopyright=Copyright (c) 2026 {#AppPublisher}
; Programs still using the files after the close request, such as an older Bastion that
; cannot hear it, are closed through Windows' Restart Manager.
CloseApplications=force
CloseApplicationsFilter=*.exe
RestartApplications=no
SetupMutex=BastionTweakerSetup,Global\BastionTweakerSetup
SetupLogging=yes
; Code signing goes here once a certificate is available. Define a sign tool on the
; command line, for example
;   ISCC.exe "/Sbastionsign=signtool.exe sign /fd SHA256 /f $qcert.pfx$q /p $qpassword$q /tr http://timestamp.digicert.com /td SHA256 $f" ...
; and uncomment both lines, so the setup program and its uninstaller are signed:
; SignTool=bastionsign
; SignedUninstaller=yes

[Messages]
WizardSelectTasks=Options
SelectTasksDesc=Choose what setup does.
SelectTasksLabel2=Choose the options you want, then click Install.

[CustomMessages]
DesktopIcon=Create a desktop icon
StartApp=Start Bastion Tweaker when setup finishes
NewerInstalled=Bastion Tweaker %1 is already installed. This setup program has version %2, which is older, so it stops here and changes nothing.
FolderIsLink=Setup stopped because %1 is a link to another folder. Remove it and run setup again.
FolderNotSecured=Setup could not make %1 a folder only administrators can change, so it stopped. Windows said: %2
FolderCheckFailed=Bastion Tweaker was installed, but its folder did not pass Bastion's own check, so automatic scans will not start from it. Run setup again. The check said: %1
RemoveData=Also remove Bastion's settings and history?%n%nThat removes %1.%n%nYour vault and your subscriptions list are never removed. They stay in the Bastion folder inside each person's %2 folder, where you can delete them yourself.

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; Flags: unchecked
Name: "startapp"; Description: "{cm:StartApp}"

[Files]
; The published folder without the debugging symbols: exactly the files Bastion's own
; check expects, plus the uninstaller in Uninstall\.
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{commonprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Comment: "{#AppName}"
Name: "{commondesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Comment: "{#AppName}"; Tasks: desktopicon

[Registry]
; The entry the in-app installer of 0.5 and earlier wrote; this setup's own entry replaces it.
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\BastionTweaker"; ValueType: none; Flags: deletekey
; The link the notification's Open button uses. Bastion reads only a page name from it.
Root: HKLM; Subkey: "Software\Classes\bastion-tweaker"; ValueType: string; ValueName: ""; ValueData: "URL:{#AppName}"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Classes\bastion-tweaker"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKLM; Subkey: "Software\Classes\bastion-tweaker\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"",0"
Root: HKLM; Subkey: "Software\Classes\bastion-tweaker\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" --link ""%1"""
; The notification identity, so Windows shows the name and icon.
Root: HKLM; Subkey: "Software\Classes\AppUserModelId\BastionTweaker.Bastion"; ValueType: string; ValueName: "DisplayName"; ValueData: "{#AppName}"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Classes\AppUserModelId\BastionTweaker.Bastion"; ValueType: string; ValueName: "IconUri"; ValueData: "{app}\Assets\Bastion.png"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
const
  EventModifyState = $0002;
  ReparsePointAttribute = $0400;
  DirectoryAttribute = $0010;
  CloseWaitSeconds = 20;
  CloseSignalName = 'Global\BastionTweaker-Close';
  FolderCheckFailedExitCode = 20;
  AdministratorsSid = '*S-1-5-32-544';
  SystemSid = '*S-1-5-18';
  UsersSid = '*S-1-5-32-545';

var
  FolderCheckFailed: Boolean;
  CreatedFolder: Boolean;
  Installed: Boolean;
  RemoveDataChosen: Boolean;

function OpenEvent(DesiredAccess: Cardinal; InheritHandle: BOOL; Name: String): THandle;
  external 'OpenEventW@kernel32.dll stdcall';
function SetEvent(Handle: THandle): BOOL;
  external 'SetEvent@kernel32.dll stdcall';
function ResetEvent(Handle: THandle): BOOL;
  external 'ResetEvent@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): BOOL;
  external 'CloseHandle@kernel32.dll stdcall';

{ Versions are compared number by number; a "-preview" or "+build" part is ignored. }
function NextVersionPart(var Rest: String): Integer;
var
  Separator: Integer;
  Part: String;
begin
  Separator := Pos('.', Rest);
  if Separator = 0 then
  begin
    Part := Rest;
    Rest := '';
  end
  else
  begin
    Part := Copy(Rest, 1, Separator - 1);
    Delete(Rest, 1, Separator);
  end;
  Separator := Pos('-', Part);
  if Separator > 0 then
    Part := Copy(Part, 1, Separator - 1);
  Separator := Pos('+', Part);
  if Separator > 0 then
    Part := Copy(Part, 1, Separator - 1);
  Result := StrToIntDef(Trim(Part), 0);
end;

function CompareVersions(First, Second: String): Integer;
var
  Index, FirstPart, SecondPart: Integer;
begin
  Result := 0;
  for Index := 1 to 4 do
  begin
    FirstPart := NextVersionPart(First);
    SecondPart := NextVersionPart(Second);
    if FirstPart < SecondPart then
    begin
      Result := -1;
      Exit;
    end;
    if FirstPart > SecondPart then
    begin
      Result := 1;
      Exit;
    end;
  end;
end;

{ The version installed now, by this setup program or by the in-app installer of 0.5. }
function InstalledVersion(): String;
begin
  Result := '';
  if not RegQueryStringValue(HKLM64, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\BastionTweaker_is1', 'DisplayVersion', Result) then
    RegQueryStringValue(HKLM64, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\BastionTweaker', 'DisplayVersion', Result);
end;

function IsBastionRunning(): Boolean;
var
  Locator, Service, Processes: Variant;
begin
  Result := False;
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('.', 'root\CIMV2');
    Processes := Service.ExecQuery('SELECT ProcessId FROM Win32_Process WHERE Name = ''BastionTweaker.exe'' OR Name = ''Bastion.exe'' OR Name = ''Bastion.Background.exe''');
    Result := Processes.Count > 0;
  except
    Log('Could not list running programs: ' + GetExceptionMessage);
  end;
end;

{ Asks every Bastion that hears it to close, waits for them, then clears the request so a
  Bastion started afterwards is not asked to close. Older versions do not hear it; the
  Restart Manager closes those. }
procedure AskBastionToClose();
var
  Handle: THandle;
  Waited: Integer;
begin
  Handle := OpenEvent(EventModifyState, False, CloseSignalName);
  if Handle = 0 then
  begin
    Log('No Bastion is listening for the close request.');
    Exit;
  end;
  try
    if SetEvent(Handle) then
    begin
      Log('Sent the close request.');
      Waited := 0;
      while IsBastionRunning() and (Waited < CloseWaitSeconds * 2) do
      begin
        Sleep(500);
        Waited := Waited + 1;
      end;
      Log(Format('Waited %d ms for Bastion to close.', [Waited * 500]));
    end;
    ResetEvent(Handle);
  finally
    CloseHandle(Handle);
  end;
end;

function IsLink(Path: String): Boolean;
var
  Found: TFindRec;
begin
  Result := False;
  if FindFirst(Path, Found) then
  begin
    try
      Result := (Found.Attributes and ReparsePointAttribute) <> 0;
    finally
      FindClose(Found);
    end;
  end;
end;

function RunIcacls(Params: String; var Output: String): Boolean;
var
  ResultCode: Integer;
  Captured: TExecOutput;
  Index: Integer;
begin
  Output := '';
  Result := ExecAndCaptureOutput(ExpandConstant('{sys}\icacls.exe'), Params, ExpandConstant('{sys}'), SW_HIDE, ewWaitUntilTerminated, ResultCode, Captured);
  for Index := 0 to GetArrayLength(Captured.StdOut) - 1 do
    Output := Output + Captured.StdOut[Index] + ' ';
  for Index := 0 to GetArrayLength(Captured.StdErr) - 1 do
    Output := Output + Captured.StdErr[Index] + ' ';
  Log('icacls ' + Params + ' -> ' + IntToStr(ResultCode) + ' ' + Output);
  Result := Result and (ResultCode = 0);
  if not Result and (Output = '') then
    Output := SysErrorMessage(ResultCode);
end;

{ The folder gets the access list Bastion gives its own folders before anything is copied:
  owned by the Administrators group, nothing inherited from Program Files, administrators
  and SYSTEM may do anything, users may read and run. icacls is called by its full path in
  the system folder. }
function SecureFolder(Folder: String; var Problem: String): Boolean;
var
  Quoted: String;
begin
  Quoted := AddQuotes(Folder);
  Result := RunIcacls(Quoted + ' /setowner ' + AdministratorsSid + ' /T /C /Q', Problem)
    and RunIcacls(Quoted + ' /reset /T /C /Q', Problem)
    and RunIcacls(Quoted + ' /inheritance:r /grant:r ' + AdministratorsSid + ':(OI)(CI)F ' + SystemSid + ':(OI)(CI)F ' + UsersSid + ':(OI)(CI)RX /Q', Problem);
end;

{ Removes what an earlier version left in the folder, except the uninstaller, so the folder
  holds exactly this build's files afterwards and Bastion's own check passes. }
procedure RemoveEarlierFiles(Folder: String);
var
  Found: TFindRec;
  Path: String;
begin
  if not FindFirst(AddBackslash(Folder) + '*', Found) then
    Exit;
  try
    repeat
      if (Found.Name <> '.') and (Found.Name <> '..') and (CompareText(Found.Name, 'Uninstall') <> 0) then
      begin
        Path := AddBackslash(Folder) + Found.Name;
        if (Found.Attributes and DirectoryAttribute) <> 0 then
        begin
          if not DelTree(Path, True, True, True) then
            Log('Could not remove ' + Path);
        end
        else if not DeleteFile(Path) then
          Log('Could not remove ' + Path);
      end;
    until not FindNext(Found);
  finally
    FindClose(Found);
  end;
end;

function RunAgent(Command: String): Boolean;
var
  ResultCode, Index: Integer;
  Captured: TExecOutput;
begin
  Result := ExecAndCaptureOutput(ExpandConstant('{app}\{#AgentExe}'), Command, ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode, Captured);
  for Index := 0 to GetArrayLength(Captured.StdOut) - 1 do
    Log(Command + ': ' + Captured.StdOut[Index]);
  for Index := 0 to GetArrayLength(Captured.StdErr) - 1 do
    Log(Command + ': ' + Captured.StdErr[Index]);
  Log(Format('%s ended with %d.', [Command, ResultCode]));
  Result := Result and (ResultCode = 0);
end;

function AgentProblem(Command: String): String;
var
  ResultCode, Index: Integer;
  Captured: TExecOutput;
begin
  Result := '';
  if not ExecAndCaptureOutput(ExpandConstant('{app}\{#AgentExe}'), Command, ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode, Captured) then
  begin
    Result := SysErrorMessage(ResultCode);
    Exit;
  end;
  for Index := 0 to GetArrayLength(Captured.StdOut) - 1 do
    Log(Command + ': ' + Captured.StdOut[Index]);
  if ResultCode <> 0 then
    for Index := 0 to GetArrayLength(Captured.StdErr) - 1 do
      Result := Result + Captured.StdErr[Index] + ' ';
  if (ResultCode <> 0) and (Result = '') then
    Result := Format('It ended with %d.', [ResultCode]);
  Log(Format('%s ended with %d. %s', [Command, ResultCode, Result]));
end;

function HasParameter(Name: String): Boolean;
var
  Index: Integer;
begin
  Result := False;
  for Index := 1 to ParamCount do
    if CompareText(ParamStr(Index), Name) = 0 then
    begin
      Result := True;
      Exit;
    end;
end;

function InitializeSetup(): Boolean;
var
  Version: String;
begin
  Result := True;
  Version := InstalledVersion();
  Log('Installed version: ' + Version);
  { The same version again repairs the installed copy; an older one never replaces it. }
  if (Version <> '') and (CompareVersions(Version, '{#AppVersion}') > 0) then
  begin
    SuppressibleMsgBox(FmtMessage(CustomMessage('NewerInstalled'), [Version, '{#AppVersion}']), mbError, MB_OK, IDOK);
    Result := False;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Folder, Problem: String;
begin
  Result := '';
  Folder := ExpandConstant('{app}');
  AskBastionToClose();

  if DirExists(Folder) and IsLink(Folder) then
  begin
    Result := FmtMessage(CustomMessage('FolderIsLink'), [Folder]);
    Exit;
  end;

  CreatedFolder := not DirExists(Folder);
  if not ForceDirectories(Folder) or not SecureFolder(Folder, Problem) then
    Result := FmtMessage(CustomMessage('FolderNotSecured'), [Folder, Problem]);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Problem: String;
  ResultCode: Integer;
begin
  if CurStep = ssInstall then
    RemoveEarlierFiles(ExpandConstant('{app}'));

  if CurStep = ssPostInstall then
  begin
    Installed := True;
    { Only now, with the access list in place and every file copied, does setup run
      anything from the folder. }
    Problem := AgentProblem('check-install');
    if Problem <> '' then
    begin
      FolderCheckFailed := True;
      SuppressibleMsgBox(FmtMessage(CustomMessage('FolderCheckFailed'), [Problem]), mbError, MB_OK, IDOK);
    end
    else
      RunAgent('refresh-tasks');
  end;

  if (CurStep = ssDone) and not FolderCheckFailed and ((not WizardSilent and WizardIsTaskSelected('startapp')) or HasParameter('/OPENBASTION')) then
  begin
    { Bastion needs administrator rights, which setup already has, so starting it from
      here asks for no second permission. Bastion's own update runs setup silently with
      /OPENBASTION, so Bastion opens again once the update is installed. }
    if not Exec(ExpandConstant('{app}\{#AppExe}'), '', ExpandConstant('{app}'), SW_SHOWNORMAL, ewNoWait, ResultCode) then
      Log('Could not start Bastion: ' + SysErrorMessage(ResultCode));
  end;
end;

{ Cancelled before anything was installed: a folder this setup made is removed again, so
  nothing is left behind. Setup that ended before it reached the install, such as one
  refusing to replace a newer version, has no folder yet and must not ask for one. }
procedure DeinitializeSetup();
var
  Folder: String;
begin
  if not CreatedFolder or Installed then
    Exit;
  Folder := ExpandConstant('{app}');
  if DirExists(Folder) and not IsLink(Folder) then
    DelTree(Folder, True, True, True);
end;

{ There is no Ready page, so the Options page is the last before installing: its button
  says Install, as the page's own text tells the person to click. }
procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectTasks then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

function GetCustomSetupExitCode(): Integer;
begin
  Result := 0;
  if FolderCheckFailed then
    Result := FolderCheckFailedExitCode;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataFolder: String;
begin
  DataFolder := ExpandConstant('{commonappdata}\{#AppName}');

  if CurUninstallStep = usUninstall then
  begin
    RemoveDataChosen := HasParameter('/REMOVEDATA');
    if not RemoveDataChosen and not UninstallSilent then
      RemoveDataChosen := MsgBox(FmtMessage(CustomMessage('RemoveData'), [DataFolder, '%LOCALAPPDATA%']), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
    AskBastionToClose();
    RunAgent('prepare-uninstall');
  end;

  { The vault and the subscriptions list live in each person's %LOCALAPPDATA%\Bastion and
    are never touched here, whatever the answer. }
  if (CurUninstallStep = usPostUninstall) and RemoveDataChosen and DirExists(DataFolder) and not IsLink(DataFolder) then
  begin
    if DelTree(DataFolder, True, True, True) then
      Log('Removed ' + DataFolder)
    else
      Log('Could not remove all of ' + DataFolder);
  end;
end;
