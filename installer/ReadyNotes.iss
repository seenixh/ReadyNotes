; The installer of Ready Notes (Inno Setup 6). Made by tools\build.ps1, which passes the version and the program's folder:
;   ISCC /DAppVersion=1.0.0 /DSource=<folder> /O<folder> /F<file name> installer\ReadyNotes.iss
; It installs for the current Windows account only (no administrator needed), in %LOCALAPPDATA%\Programs\Ready Notes,
; with a Start menu shortcut. It asks nothing, shows only its progress and then starts the app. The usual Inno Setup options
; work: /DIR="folder", /TASKS="desktopicon" for a desktop shortcut, /SILENT and /VERYSILENT (the app isn't started then).
; Your notes stay in %APPDATA%\Ready Notes when it is uninstalled.
;
; The app updates itself with this installer (see src\ReadyNotes\Services\Updates.cs). It then passes /UPDATE= and how:
;   auto   nothing is shown, and the app comes back without getting in the way (/BACK=quiet: only what it has on the
;          desktop, /BACK=minimized: minimized)
;   click  shows how far it is, and the app comes back with its settings
;   exit   nothing is shown, and the app isn't started again
; and /UPDATEPID=, its process, which the installer waits for. The app is started again also when the update didn't go in;
; it knows by its version.
;
; /DTestBuild makes a copy for testing the installer itself, with another name and ID. With /DTestFail it stops before it
; installs anything, as an update would that can't go in.

#ifndef AppVersion
  #error Pass the version: /DAppVersion=1.0.0
#endif
#ifndef Source
  #define Source "..\dist\app"
#endif
#define ExeName "ReadyNotes.exe"
#define IconFile "quill.ico"
#ifdef TestBuild
  #define AppId "{{70DC7B01-DB06-4FB6-97C6-8E539A050765}"
  #define AppName "Ready Notes Test"
  ; It asks the copy that uses the notes in the folder given with /TestData="folder", not the one that uses %APPDATA%
  #define Pinned "{param:TestPinned}"
  #define ExitOptions "'--exit --data-dir ""' + ExpandConstant('{param:TestData}') + '""'"
#else
  #define AppId "{{6D5CB7E9-0788-4C0D-BA6B-9A1248E568E7}"
  #define AppName "Ready Notes"
  #define Pinned "{userappdata}\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"
  #define ExitOptions "'--exit'"
#endif

[Setup]
AppId={#AppId}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=seenixh
AppPublisherURL=https://github.com/seenixh/ReadyNotes
AppSupportURL=https://github.com/seenixh/ReadyNotes/issues
AppUpdatesURL=https://github.com/seenixh/ReadyNotes/releases
AppCopyright=seenixh
VersionInfoVersion={#AppVersion}
VersionInfoProductName=Ready Notes
VersionInfoDescription={#AppName} Setup
; For this Windows account only: {autopf} is %LOCALAPPDATA%\Programs, and there's no administrator prompt.
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DisableWelcomePage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableFinishedPage=yes
; Windows 10 version 1809 or later, 64-bit.
MinVersion=10.0.17763
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
; Windows keeps a copy of every program's icon. This tells it at the end that they may have changed. Programs that are running,
; such as the taskbar with its menu, keep a picture they have loaded all the same: see [Icons].
ChangesAssociations=yes
SetupIconFile=..\src\ReadyNotes\Assets\app.ico
UninstallDisplayIcon={app}\{#IconFile}
UninstallDisplayName={#AppName}
#ifdef TestBuild
Compression=lzma2/fast
#else
Compression=lzma2/max
#endif
LZMANumBlockThreads=4
SolidCompression=yes
; A running copy is asked to close in PrepareToInstall below; this is for one that didn't. Only the program itself is
; looked up: checking every file for programs using it takes a long time.
CloseApplications=force
CloseApplicationsFilter={#ExeName}
RestartApplications=no

[Tasks]
Name: "desktopicon"; Description: "Put a shortcut on the desktop"; Flags: unchecked

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

; A picture that Windows has loaded for a file stays until the next sign-in, whatever comes into that file. So the icon has a
; file of its own, and WITH ANOTHER ICON THAT FILE NEEDS ANOTHER NAME (here, in ReadyNotes.csproj and in TaskbarMenu.cs).
[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#ExeName}"; IconFilename: "{app}\{#IconFile}"; Comment: "Notes in tabs that save themselves as you type"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#ExeName}"; IconFilename: "{app}\{#IconFile}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#ExeName}"; Flags: nowait skipifsilent

[Code]
function OpenProcess(dwDesiredAccess: Longword; bInheritHandle: Bool; dwProcessId: Longword): Longword;
external 'OpenProcess@kernel32.dll stdcall';
function WaitForSingleObject(hHandle: Longword; dwMilliseconds: Longword): Longword;
external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(hObject: Longword): Bool;
external 'CloseHandle@kernel32.dll stdcall';

// '' when somebody runs the installer; otherwise how the app runs it to update itself
function UpdateMode: String;
begin
  Result := Lowercase(ExpandConstant('{param:UPDATE|}'));
end;

procedure SHChangeNotify(wEventId: Longint; uFlags: Longword; dwItem1: String; dwItem2: Longword);
external 'SHChangeNotify@shell32.dll stdcall';

// The shortcut that Windows made when the app was pinned to the taskbar takes its icon from quill.ico too (see [Icons])
procedure RenewPinnedIcon;
var
  FileName, Icon: String;
  Shell, Link: Variant;
begin
  FileName := ExpandConstant('{#Pinned}\{#AppName}.lnk');
  Icon := ExpandConstant('{app}\{#IconFile},0');
  if not FileExists(FileName) then exit;
  try
    Shell := CreateOleObject('WScript.Shell');
    Link := Shell.CreateShortcut(FileName);
    if CompareText(Link.TargetPath, ExpandConstant('{app}\{#ExeName}')) <> 0 then exit;
    if CompareText(Link.IconLocation, Icon) = 0 then exit;
    Link.IconLocation := Icon;
    Link.Save;
    SHChangeNotify($00002000, $1005, FileName, 0);  // SHCNE_UPDATEITEM, SHCNF_PATHW or SHCNF_FLUSH
    Log('The pinned shortcut has the icon of its own file now');
  except
    Log('The pinned shortcut could not be changed: ' + GetExceptionMessage);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then RenewPinnedIcon;
end;

// The copy that started its own update saves and ends by itself
procedure WaitForUpdatingCopy;
var
  Handle: Longword;
begin
  Handle := OpenProcess($00100000, False, StrToIntDef(ExpandConstant('{param:UPDATEPID|0}'), 0));  // SYNCHRONIZE
  if Handle = 0 then exit;  // it has ended
  WaitForSingleObject(Handle, 30000);
  CloseHandle(Handle);
end;

procedure StartUpdatedApp;
var
  Options: String;
  Code, Show: Integer;
begin
  Options := '--updated';
  Show := SW_SHOWNORMAL;
  if UpdateMode = 'click' then
    Options := Options + ' --settings'
  else if UpdateMode = 'auto' then
  begin
    Show := 4;  // SW_SHOWNOACTIVATE
    if ExpandConstant('{param:BACK|}') = 'quiet' then Options := Options + ' --quiet'
    else if ExpandConstant('{param:BACK|}') = 'minimized' then Options := Options + ' --minimized';
  end
  else exit;
#ifdef TestBuild
  if ExpandConstant('{param:TestData|}') = '' then exit;
  Options := Options + ' --data-dir "' + ExpandConstant('{param:TestData}') + '"';
#endif
  try
    Exec(ExpandConstant('{app}\{#ExeName}'), Options, ExpandConstant('{app}'), Show, ewNoWait, Code);
  except
  end;
end;

// No questions: the desktop shortcut keeps its earlier choice (none on a first install).
function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := PageID = wpSelectTasks;
end;

// Inno Setup shows the Ready page when every other page is skipped. Setup goes straight on to installing instead, as
// soon as its window is up (a click on Install before then wouldn't count).
function SetTimer(hWnd, nIDEvent, uElapse, lpTimerFunc: Longword): Longword;
external 'SetTimer@user32.dll stdcall';
function KillTimer(hWnd, nIDEvent: Longword): Bool;
external 'KillTimer@user32.dll stdcall';

var
  StartTimer: Longword;

procedure StartInstalling(Arg1, Arg2, Arg3, Arg4: Longword);
begin
  KillTimer(0, StartTimer);
  StartTimer := 0;
  if (WizardForm <> nil) and (WizardForm.CurPageID = wpReady) then
    WizardForm.NextButton.OnClick(WizardForm.NextButton);
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID <> wpReady then exit;
  WizardForm.PageNameLabel.Caption := SetupMessage(msgWizardInstalling);
  WizardForm.PageDescriptionLabel.Caption := FmtMessage(SetupMessage(msgInstallingLabel), ['{#AppName}']);
  WizardForm.ReadyLabel.Visible := False;
  WizardForm.ReadyMemo.Visible := False;
  if StartTimer = 0 then
    StartTimer := SetTimer(0, 0, 50, CreateCallback(@StartInstalling));
end;

// Windows lets go of a program's files a moment after the program has ended. Installing in that moment fails.
function FilesAreFree: Boolean;
var
  Found: TFindRec;
  Stream: TFileStream;
begin
  Result := True;
  if not FindFirst(ExpandConstant('{app}\*'), Found) then exit;
  try
    repeat
      if (Found.Attributes and FILE_ATTRIBUTE_DIRECTORY = 0) and
         ((CompareText(ExtractFileExt(Found.Name), '.dll') = 0) or (CompareText(Found.Name, '{#ExeName}') = 0)) then
      begin
        try
          Stream := TFileStream.Create(ExpandConstant('{app}\') + Found.Name, fmOpenReadWrite or fmShareExclusive);
          Stream.Free;
        except
          Result := False;
        end;
      end;
    until not Result or not FindNext(Found);
  finally
    FindClose(Found);
  end;
end;

// Asks a running copy to close (everything typed is saved) and waits until it has.
procedure CloseRunningCopy;
var
  Code, Tries: Integer;
begin
  if not FileExists(ExpandConstant('{app}\{#ExeName}')) then exit;
  Exec(ExpandConstant('{app}\{#ExeName}'), {#ExitOptions}, '', SW_HIDE, ewWaitUntilTerminated, Code);
  for Tries := 1 to 100 do
  begin
    if FilesAreFree then break;
    Sleep(100);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  if UpdateMode <> '' then WaitForUpdatingCopy;
  CloseRunningCopy;
  Result := '';
#ifdef TestFail
  Result := 'This one stops on purpose.';
#endif
end;

function InitializeUninstall: Boolean;
begin
  CloseRunningCopy;
  Result := True;
end;

#ifndef TestBuild
// The app's entries in the Task Scheduler for automatic backups and reminders go with it, and so does the one that starts it
// with Windows. The notes and the backups stay.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    Exec(ExpandConstant('{sys}\schtasks.exe'), '/Delete /TN "Ready Notes backup" /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Exec(ExpandConstant('{sys}\schtasks.exe'), '/Delete /TN "Ready Notes reminders" /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Ready Notes');
  end;
end;
#endif

procedure DeinitializeSetup;
begin
  if StartTimer <> 0 then KillTimer(0, StartTimer);
  StartUpdatedApp;
end;
