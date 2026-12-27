#ifndef Version
  #define Version "2.0.1"
#endif
#ifdef TestInstall
  #define AppTitle "RexApps QA"
  #define RootName "RexAppsQA"
  #define Identity "{{D967C3A1-E42C-4B44-ABBC-61B73C5E09AA}"
#else
  #define AppTitle "RexApps"
  #define RootName "RexApps"
  #define Identity "{{A7C4E2B1-9D58-4F30-8A16-2E9B7C4D5F01}"
#endif

[Setup]
AppId={#Identity}
AppName={#AppTitle}
AppVersion={#Version}
AppPublisher=RexApps
AppMutex=Local\RexApps.Desktop
DefaultDirName={localappdata}\Programs\{#RootName}
UsePreviousAppDir=yes
DirExistsWarning=no
; Replace 1.x uninstall instructions that would delete user key files.
UninstallLogMode=overwrite
PrivilegesRequired=lowest
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=no
DisableReadyPage=yes
CloseApplications=no
RestartIfNeededByRun=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\RexApps.exe
SetupIconFile=Art\rexapps.ico
OutputDir=out
#ifdef TestInstall
OutputBaseFilename=QA-Setup
#else
OutputBaseFilename=RexApps-Setup-{#Version}
#endif
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern dark polar hidebevels includetitlebar
WizardBackColor=#10131b
WizardImageFile=Art\wizard-large.png
WizardSmallImageFile=Art\wizard-small.png
WizardImageBackColor=#10131b
WizardSmallImageBackColor=#10131b
WizardSizePercent=112

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
DialogFontName=Segoe UI
DialogFontSize=10
WelcomeLabel1=Install {#AppTitle}
WelcomeLabel2=Open RexApps directly from your desktop or Start menu.%n%nSetup updates RexApps 1.x in place and keeps your other applications. Use Keys to import your existing files or add private access later.
FinishedHeadingLabel={#AppTitle} is ready
FinishedLabel=Open the new desktop shortcut to browse your apps. Use Keys to add private downloads.
ConfirmUninstall=Remove %1 and clear its download cache and local installation reports?%n%nYour other applications, documents and original key files will stay on this PC.
UninstalledAll=%1 has been removed. Your other apps are still installed.
UninstallStatusLabel=Removing %1 and clearing downloads…
SetupAppRunningError=Close %1 to continue. Allow any active installation to finish first.
UninstallAppRunningError=Close %1 before removing it. Allow any active installation to finish first.

[Files]
Source: "out\app\RexApps.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userdesktop}\{#AppTitle}"; Filename: "{app}\RexApps.exe"; WorkingDir: "{app}"
Name: "{userprograms}\{#AppTitle}"; Filename: "{app}\RexApps.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\RexApps.exe"; Description: "Open {#AppTitle}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\RexApps.exe"; Flags: nowait; Check: RestartRexApps

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\{#RootName}\Downloads"
Type: dirifempty; Name: "{app}"

[Code]
function Updating: Boolean;
begin
  Result := ExpandConstant('{param:UPDATE|0}') = '1';
end;

function RestartRexApps: Boolean;
begin
  Result := WizardSilent and Updating;
end;

function InitializeSetup: Boolean;
var I: Integer;
begin
  Result := True;
  if Updating then
    for I := 1 to 75 do begin
      if not CheckForMutexes('Local\RexApps.Desktop,Local\RexApps') then Break;
      Sleep(200);
    end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
#ifndef TestInstall
var
  Previous: String;
#endif
begin
  Result := '';
#ifndef TestInstall
  if FileExists(ExpandConstant('{app}\Start-RexApps.ps1')) and CheckForMutexes('Local\RexApps') then begin
    Result := 'Close RexApps 1.x before upgrading, then try again.';
    Exit;
  end;
#endif
  if CompareText(ExpandConstant('{app}'), ExpandConstant('{localappdata}\Programs\{#RootName}')) = 0 then Exit;
#ifndef TestInstall
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{A7C4E2B1-9D58-4F30-8A16-2E9B7C4D5F01}_is1',
    'InstallLocation', Previous) then
    if CompareText(ExpandConstant('{app}'), RemoveBackslashUnlessRoot(Previous)) = 0 then Exit;
#endif
  Result := 'Run setup using the default folder or your existing RexApps installation.';
end;

function FileAttributes(Path: String): LongWord;
  external 'GetFileAttributesW@kernel32.dll stdcall';

function PlainFolder(Path: String): Boolean;
begin
  Result := DirExists(Path) and ((FileAttributes(Path) and $400) = 0);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Root, Web: String;
begin
  if CurStep <> ssPostInstall then Exit;
  Root := ExpandConstant('{app}');
  if not PlainFolder(Root) then Exit;
  if not (FileExists(Root + '\Start-RexApps.cmd') and FileExists(Root + '\Start-RexApps.ps1')) then Exit;
  { Only remove the 1.x payload after the new application is installed. }
  DeleteFile(Root + '\Start-RexApps.cmd');
  DeleteFile(Root + '\Start-RexApps.ps1');
  DeleteFile(Root + '\rexapps.ico');
  DeleteFile(Root + '\README.md');
  DeleteFile(Root + '\PATH-MAP.md');
  Web := Root + '\web';
  if not PlainFolder(Web) then Exit;
  DeleteFile(Web + '\index.html');
  DeleteFile(Web + '\app.js');
  DeleteFile(Web + '\styles.css');
  DeleteFile(Web + '\rexdesk.png');
  DeleteFile(Web + '\rexnotes.png');
  DeleteFile(Web + '\rexmessages.png');
  DeleteFile(Web + '\rexyts.png');
  DeleteFile(Web + '\rexrain.png');
  RemoveDir(Web);
end;

#ifndef TestInstall
procedure ClearLegacyDownloads;
var
  Cache: String;
  Item: TFindRec;
begin
  Cache := ExpandConstant('{localappdata}\Temp\RexApps');
  if not PlainFolder(Cache) then Exit;
  if FindFirst(Cache + '\*.exe', Item) then begin
    try
      repeat
        if ((Item.Attributes and $410) = 0) and
           ((Pos('RexApps-Setup-', Item.Name) = 1) or (Pos('RexNotes-Setup-', Item.Name) = 1) or
            (Pos('RexMessages-Setup-', Item.Name) = 1) or (Pos('RexDesk-Friends-Setup-', Item.Name) = 1)) then
          DeleteFile(Cache + '\' + Item.Name);
      until not FindNext(Item);
    finally
      FindClose(Item);
    end;
  end;
  RemoveDir(Cache);
end;
#endif

procedure InitializeWizard;
begin
  WizardForm.WelcomeLabel1.Font.Color := $FFB686;
  WizardForm.FinishedHeadingLabel.Font.Color := $FFB686;
  WizardForm.WelcomeLabel1.Font.Style := [fsBold];
  WizardForm.WelcomeLabel2.Font.Size := 11;
end;

procedure InitializeUninstallProgressForm;
begin
  UninstallProgressForm.PageNameLabel.Caption := 'Removing {#AppTitle}';
  UninstallProgressForm.PageNameLabel.Font.Color := $FFB686;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Data: String;
  Clear: Boolean;
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  Data := ExpandConstant('{localappdata}\{#RootName}');
#ifndef TestInstall
  ClearLegacyDownloads;
#endif
  Clear := False;
  if (FileExists(Data + '\settings.json') or DirExists(Data + '\Keys')) and not UninstallSilent then
    Clear := SuppressibleMsgBox('Also remove your RexApps settings and saved keys?'#13#10#13#10 +
      'Choose No to keep them for a future installation. Your original key files stay where you saved them.',
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES;
  if Clear then begin
    DeleteFile(Data + '\settings.json');
    DeleteFile(Data + '\Keys\friends.bin');
    DeleteFile(Data + '\Keys\notes.bin');
    DeleteFile(Data + '\Keys\messages.bin');
  end;
  DeleteFile(Data + '\install-reports.json');
  DeleteFile(Data + '\install-reports.json.new');
  DeleteFile(Data + '\settings.json.new');
  DeleteFile(Data + '\Keys\friends.bin.new');
  DeleteFile(Data + '\Keys\notes.bin.new');
  DeleteFile(Data + '\Keys\messages.bin.new');
  RemoveDir(Data + '\Keys');
  RemoveDir(Data);
end;
