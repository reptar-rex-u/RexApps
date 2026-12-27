# RexApps 2.0 paths

| Item | Location |
| --- | --- |
| Release files | `dist\RexApps.exe` and `dist\RexApps-Setup-2.0.1.exe` |
| Installed program | `%LOCALAPPDATA%\Programs\RexApps\RexApps.exe` or the existing registered location |
| Shortcuts | Desktop and Start menu **RexApps** both target the installed EXE directly |
| Standalone program | Wherever the user saves `RexApps.exe` |
| Preferences and recent activity | `%LOCALAPPDATA%\RexApps\settings.json` |
| Automatic installation reports | `%LOCALAPPDATA%\RexApps\install-reports.json` (last 10 attempts) |
| Exported text reports | Location selected in **Activity → Export report** |
| Protected keys | `%LOCALAPPDATA%\RexApps\Keys\` |
| Temporary downloads | `%LOCALAPPDATA%\RexApps\Downloads\` |
| Optional import | `friends.key`, `notes.key`, `messages.key` and `Dolphin.exe.path` in the previous installation folder |
| Release checks | [Latest stable release](https://github.com/reptar-rex-u/RexApps/releases/latest) |
| App catalog and publishers | [Catalog.cs](desktop/Catalog.cs), [Feeds.cs](desktop/Feeds.cs) and [Requirements.cs](desktop/Requirements.cs) |
| Installer and version | [Setup.iss](desktop/Setup.iss) and [RexApps.csproj](desktop/RexApps.csproj) |

The Windows app opens directly. It has no listening port. Standalone and installed copies share settings and protected keys for the same Windows user. The bundled runtime may extract native files to the Windows user’s temporary folder.
