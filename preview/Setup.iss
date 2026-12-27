#ifndef Version
  #define Version "2.0.0-preview.3"
#endif
#ifdef TestInstall
  #define AppTitle "RexApps Preview QA"
  #define RootName "RexAppsPreviewQA"
  #define Identity "{{D967C3A1-E42C-4B44-ABBC-61B73C5E09AA}"
#else
  #define AppTitle "RexApps Preview"
  #define RootName "RexAppsPreview"
  #define Identity "{{9394948E-8B18-4D32-A692-F269190058AE}"
#endif

[Setup]
AppId={#Identity}
AppName={#AppTitle}
AppVersion={#Version}
AppPublisher=RexApps
AppMutex=Local\RexAppsPreview
DefaultDirName={localappdata}\Programs\{#RootName}
UsePreviousAppDir=no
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
OutputBaseFilename=RexApps-Preview-Setup-{#Version}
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
WelcomeLabel2=Try the new Windows app alongside RexApps 1.x.%n%nYou’ll get a separate desktop shortcut, settings and key storage. You can add your private keys in the app whenever you’re ready.%n%nSetup won’t change your other apps.
FinishedHeadingLabel={#AppTitle} is ready
FinishedLabel=Open the new desktop shortcut to browse your apps. Use Keys to add private downloads.
ConfirmUninstall=Remove %1 and clear its download cache?%n%nYour other applications, documents and original key files will stay on this PC.
UninstalledAll=%1 has been removed. Your other apps are still installed.
UninstallStatusLabel=Removing %1 and clearing preview downloads…
SetupAppRunningError=Close %1 to continue. Allow any active installation to finish first.
UninstallAppRunningError=Close %1 before removing it. Allow any active installation to finish first.

[Files]
Source: "out\app\RexApps.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userdesktop}\{#AppTitle}"; Filename: "{app}\RexApps.exe"; WorkingDir: "{app}"
Name: "{userprograms}\{#AppTitle}"; Filename: "{app}\RexApps.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\RexApps.exe"; Description: "Open {#AppTitle}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\RexApps.exe"; Flags: nowait; Check: RestartPreview

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\{#RootName}\Downloads"
Type: dirifempty; Name: "{app}"

[Code]
function Updating: Boolean;
begin
  Result := ExpandConstant('{param:UPDATE|0}') = '1';
end;

function RestartPreview: Boolean;
begin
  Result := WizardSilent and Updating;
end;

function InitializeSetup: Boolean;
var I: Integer;
begin
  Result := True;
  if Updating then
    for I := 1 to 75 do begin
      if not CheckForMutexes('Local\RexAppsPreview') then Break;
      Sleep(200);
    end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if CompareText(ExpandConstant('{app}'), ExpandConstant('{localappdata}\Programs\{#RootName}')) <> 0 then
    Result := 'This preview requires its separate install folder.';
end;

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
  Clear := False;
  if (FileExists(Data + '\settings.json') or DirExists(Data + '\Keys')) and not UninstallSilent then
    Clear := SuppressibleMsgBox('Also remove your preview settings and saved keys?'#13#10#13#10 +
      'Choose No to keep them for a future preview install. Your original key files stay where you saved them.',
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES;
  if Clear then begin
    DeleteFile(Data + '\settings.json');
    DeleteFile(Data + '\Keys\friends.bin');
    DeleteFile(Data + '\Keys\notes.bin');
    DeleteFile(Data + '\Keys\messages.bin');
  end;
  DeleteFile(Data + '\settings.json.new');
  DeleteFile(Data + '\Keys\friends.bin.new');
  DeleteFile(Data + '\Keys\notes.bin.new');
  DeleteFile(Data + '\Keys\messages.bin.new');
  RemoveDir(Data + '\Keys');
  RemoveDir(Data);
end;
