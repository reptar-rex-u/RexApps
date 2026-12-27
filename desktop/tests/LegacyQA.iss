; Isolated replica of the 1.x install layout. The launcher files are inert test data.
[Setup]
AppId={{D967C3A1-E42C-4B44-ABBC-61B73C5E09AA}
AppName=RexApps QA
AppVersion=1.2.0
DefaultDirName={localappdata}\Programs\RexAppsQA
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\out
OutputBaseFilename=Legacy-QA-Setup
CloseApplications=no
UsePreviousAppDir=no

[Files]
Source: "..\Art\rexapps.ico"; DestDir: "{app}"
Source: "..\Art\rexapps.ico"; DestDir: "{app}"; DestName: "Start-RexApps.cmd"
Source: "..\Art\rexapps.ico"; DestDir: "{app}"; DestName: "Start-RexApps.ps1"
Source: "..\Art\rexapps.ico"; DestDir: "{app}\web"; DestName: "index.html"

[Icons]
Name: "{userdesktop}\RexApps QA"; Filename: "{app}\Start-RexApps.cmd"; IconFilename: "{app}\rexapps.ico"
Name: "{userprograms}\RexApps QA"; Filename: "{app}\Start-RexApps.cmd"

[UninstallDelete]
Type: files; Name: "{app}\friends.key"
Type: files; Name: "{app}\Dolphin.exe.path"
