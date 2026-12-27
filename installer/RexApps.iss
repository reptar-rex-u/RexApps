#ifndef MyAppVersion
  #define MyAppVersion "1.2.0"
#endif

#define MyAppName "RexApps"
#define MyAppPublisher "RexApps"

[Setup]
AppId={{A7C4E2B1-9D58-4F30-8A16-2E9B7C4D5F01}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\RexApps
DefaultGroupName=RexApps
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=RexApps-Setup-{#MyAppVersion}
Compression=lzma
SolidCompression=yes
WizardStyle=modern dark hidebevels
WizardBackColor=#10131b
WizardImageFile=wizard-large.png
WizardSmallImageFile=wizard-small.png
WizardImageBackColor=#10131b
WizardSmallImageBackColor=#10131b
SetupIconFile=rexapps.ico
UninstallDisplayName=RexApps
CloseApplications=no
RestartIfNeededByRun=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UsePreviousAppDir=yes
DirExistsWarning=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "..\Start-RexApps.cmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\Start-RexApps.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\PATH-MAP.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\web\*"; DestDir: "{app}\web"; Flags: ignoreversion recursesubdirs
Source: "rexapps.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\RexApps"; Filename: "{app}\Start-RexApps.cmd"; WorkingDir: "{app}"
Name: "{userdesktop}\RexApps"; Filename: "{app}\Start-RexApps.cmd"; WorkingDir: "{app}"; IconFilename: "{app}\rexapps.ico"

[Run]
Filename: "{app}\Start-RexApps.cmd"; Description: "Start RexApps"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Start-RexApps.cmd"; Flags: nowait; Check: ShouldLaunchAfterUpdate

[UninstallDelete]
Type: files; Name: "{app}\friends.key"
Type: files; Name: "{app}\notes.key"
Type: files; Name: "{app}\messages.key"
Type: files; Name: "{app}\Dolphin.exe.path"
; Explicit legacy leftovers: never recursively delete the install directory.
Type: files; Name: "{app}\rexapps.ico"
Type: files; Name: "{userdesktop}\RexApps.lnk"
Type: files; Name: "{userprograms}\RexApps.lnk"
Type: dirifempty; Name: "{app}\web"
Type: dirifempty; Name: "{app}"
; Downloads/extraction staging only, not the installed apps or their data.
; {tmp} is Inno's own working folder, not the application's TEMP directory.
Type: filesandordirs; Name: "{code:GetDownloadCache}"; Check: CanRemoveDownloadCache

[Code]
var
  KeysPage: TWizardPage;
  FriendsEdit: TNewEdit;
  NotesEdit: TNewEdit;
  MessagesEdit: TNewEdit;

function GetDownloadCache(Param: String): String;
var
  TempRoot: String;
begin
  TempRoot := GetEnv('TEMP');
  if TempRoot = '' then
    TempRoot := ExpandConstant('{localappdata}\Temp');
  Result := AddBackslash(ExpandFileName(TempRoot)) + 'RexApps';
end;

function CanRemoveDownloadCache: Boolean;
var
  CachePath, AppPath: String;
begin
  CachePath := AddBackslash(GetDownloadCache(''));
  AppPath := AddBackslash(ExpandFileName(ExpandConstant('{app}')));
  { Never remove a cache tree that contains the installed application. }
  Result := CompareText(Copy(AppPath, 1, Length(CachePath)), CachePath) <> 0;
end;

function InitializeUninstall: Boolean;
begin
  Result := not CheckForMutexes('Local\RexApps');
  if not Result then
    MsgBox('Close the RexApps window before uninstalling. If an install or update is running, let it finish first.', mbError, MB_OK);
end;

function IsUpdate: Boolean;
begin
  Result := ExpandConstant('{param:UPDATE|0}') = '1';
end;

function ShouldLaunchAfterUpdate: Boolean;
begin
  Result := WizardSilent and IsUpdate;
end;

function KeyFileValue(const FileName: String): String;
var
  Lines: TArrayOfString;
begin
  Result := '';
  if LoadStringsFromFile(FileName, Lines) and (GetArrayLength(Lines) > 0) then
    Result := Trim(Lines[0]);
end;

procedure WriteKeyFile(const Name, Value: String);
var
  Lines: TArrayOfString;
begin
  if Trim(Value) = '' then
    Exit;
  SetArrayLength(Lines, 1);
  Lines[0] := Trim(Value);
  SaveStringsToFile(ExpandConstant('{app}\' + Name), Lines, False);
end;

procedure BrowseInto(Edit: TNewEdit);
var
  FileName: String;
begin
  FileName := '';
  if GetOpenFileName('Choose a key file', FileName, '', 'Key files|*.key|All files|*.*', 'key') then
    Edit.Text := KeyFileValue(FileName);
end;

procedure FriendsBrowseClick(Sender: TObject);
begin
  BrowseInto(FriendsEdit);
end;

procedure NotesBrowseClick(Sender: TObject);
begin
  BrowseInto(NotesEdit);
end;

procedure MessagesBrowseClick(Sender: TObject);
begin
  BrowseInto(MessagesEdit);
end;

procedure AddKeyRow(Page: TWizardPage; Top: Integer; const Caption: String; var Edit: TNewEdit; BrowseClick: TNotifyEvent);
var
  LabelText: TNewStaticText;
  Browse: TNewButton;
begin
  LabelText := TNewStaticText.Create(Page);
  LabelText.Parent := Page.Surface;
  LabelText.Caption := Caption;
  LabelText.Left := 0;
  LabelText.Top := Top;
  LabelText.Width := Page.SurfaceWidth;
  LabelText.Font.Color := $FBF5F2;
  LabelText.Font.Name := 'Segoe UI';

  Edit := TNewEdit.Create(Page);
  Edit.Parent := Page.Surface;
  Edit.Left := 0;
  Edit.Top := Top + ScaleY(18);
  Edit.Width := Page.SurfaceWidth - ScaleX(90);
  Edit.PasswordChar := '*';
  Edit.Color := $1B1310;
  Edit.Font.Color := $FBF5F2;
  Edit.Font.Name := 'Segoe UI';

  Browse := TNewButton.Create(Page);
  Browse.Parent := Page.Surface;
  Browse.Caption := 'Choose file';
  Browse.Left := Edit.Left + Edit.Width + ScaleX(8);
  Browse.Top := Edit.Top - ScaleY(2);
  Browse.Width := ScaleX(82);
  Browse.Height := Edit.Height + ScaleY(4);
  Browse.Font.Name := 'Segoe UI';
  Browse.OnClick := BrowseClick;
end;

procedure InitializeWizard;
begin
  WizardForm.Color := $1B1310;
  WizardForm.Font.Name := 'Segoe UI';
  WizardForm.Font.Color := $FBF5F2;
  KeysPage := CreateCustomPage(wpSelectDir, 'RexApps keys', 'Pick each key file, or paste the key. These stay on this PC and are not uploaded.');
  if KeysPage.SurfaceHeight < ScaleY(168) then
    WizardForm.ClientHeight := WizardForm.ClientHeight + (ScaleY(168) - KeysPage.SurfaceHeight);
  AddKeyRow(KeysPage, 0, 'Friends key for RexDesk (friends.key)', FriendsEdit, @FriendsBrowseClick);
  AddKeyRow(KeysPage, ScaleY(56), 'RexNotes key (notes.key)', NotesEdit, @NotesBrowseClick);
  AddKeyRow(KeysPage, ScaleY(112), 'RexMessages GitHub token (messages.key)', MessagesEdit, @MessagesBrowseClick);
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := WizardSilent and (PageID = KeysPage.ID);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if WizardSilent then
    Exit;
  if CurPageID = KeysPage.ID then
  begin
    if (Trim(FriendsEdit.Text) = '') or (Trim(NotesEdit.Text) = '') or (Trim(MessagesEdit.Text) = '') then
    begin
      if MsgBox('RexDesk Friends, RexNotes, and RexMessages need these keys. Install anyway?', mbConfirmation, MB_YESNO) = IDNO then
        Result := False;
    end;
  end;
end;

function InitializeSetup: Boolean;
var
  I: Integer;
begin
  Result := True;
  if IsUpdate then
  begin
    for I := 1 to 75 do
    begin
      if not CheckForMutexes('Local\RexApps') then
        Break;
      Sleep(200);
    end;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    if not WizardSilent then
    begin
      WriteKeyFile('friends.key', FriendsEdit.Text);
      WriteKeyFile('notes.key', NotesEdit.Text);
      WriteKeyFile('messages.key', MessagesEdit.Text);
    end;
  end;
end;
