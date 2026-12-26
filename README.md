# RexApps

Rex apps and recommended software for a Windows PC. It does not need Node, RexDesk, or this repo to already be there.

Family install: download `RexApps-Setup-1.2.0.exe` and double-click it. Setup uses the same dark theme as the app. Choose or paste `friends.key` and `notes.key` when asked. Setup installs for this Windows user, adds a Start Menu shortcut, and can start RexApps at the end. The page is http://127.0.0.1:18770 and stays open until you close the RexApps window.

This copy is version 1.2.0. When a newer public setup is on GitHub, an Update button appears at the top. That downloads `RexApps-Setup-*.exe`, installs it, and restarts. `friends.key`, `notes.key`, and `Dolphin.exe.path` stay. A 1.0.0 folder can still update from `RexApps-*.zip`.

To build the setup on this PC, install Inno Setup 6 and run `Build-RexAppsSetup.ps1`. The files land in `dist\`. Do not put the key files in the setup or the zip.

You can still start from the folder with `Start-RexApps.cmd`.

RexDesk in the list is the **Friends** edition. RexNotes, RexHides, RexYTS, RexMessages, and RexRain are in the same list. RexRecommends has Surfshark and Brave. Gaming has Recomp Launcher and Dolphin. Each install or update waits until you agree in the RexApps window. RexDesk uses the Friends feed (`friends.key`). RexNotes uses its update feed (`notes.key`). RexHides, RexYTS, and RexRain use the latest GitHub release zip. RexMessages uses its latest GitHub setup. Surfshark and Brave can be installed from here, then they update themselves. Recomp Launcher uses its latest GitHub setup, including beta releases. Dolphin uses the latest Windows beta from dolphin-emu.org. The search icon on that card opens a file window; the chosen `Dolphin.exe` is remembered in `Dolphin.exe.path`. RexMessages and RexRain are found from the usual install folders, Start Menu shortcuts, or a running copy. Keys are not sent to the page. An update closes the app first and replaces the program only. RexDesk keeps `Documents\RexDesk`. RexNotes keeps `%USERPROFILE%\RexNotes` and `%APPDATA%\RexNotes`. RexHides keeps `%APPDATA%\RexHides`. RexYTS keeps `%APPDATA%\RexYTS`, and a `data` folder or `portable.txt` next to the program is left in place. RexMessages keeps `%APPDATA%\RexMessages`. RexRain keeps `%APPDATA%\RexRain`. Recomp Launcher keeps its AppData folders. Dolphin keeps `%APPDATA%\Dolphin Emulator` and a `User` folder next to the program.

**Installed only** hides apps that are not on this PC.

## Cursor subagents

- `rexapps-hub` — catalog server, page, and app install/update actions
- `rexapps-setup` — Setup.exe, key prompts, and the setup build
- `rexapps-docs` — README and PATH-MAP
