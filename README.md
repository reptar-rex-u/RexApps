# RexApps

The [RexApps 2.0 Windows preview](preview/README.md) runs alongside 1.x. Its desktop shortcut opens `RexApps.exe` directly. See the preview guide for build instructions, separate key storage, prerequisites and upgrade tests. The instructions below describe the 1.x app.

Rex apps and recommended software for a Windows PC. It does not need Node, RexDesk, or this repo to already be there.

Family install: download `RexApps-Setup-1.2.0.exe` and double-click it. Setup uses the same dark theme as the app. Choose or paste `friends.key` and `notes.key` when asked. Setup installs for this Windows user, adds a desktop icon and a Start Menu shortcut, and can start RexApps at the end. After that, double-click the desktop **RexApps** icon to open it. The page is http://127.0.0.1:18770 and stays open until you close the RexApps window.

This copy is version 1.2.0. When a newer public setup is on GitHub, an Update button appears at the top. That downloads `RexApps-Setup-*.exe`, installs it, and restarts. `friends.key`, `notes.key`, and `Dolphin.exe.path` stay. A 1.0.0 folder can still update from `RexApps-*.zip`.

To build the setup on this PC, install Inno Setup 6 and run `Build-RexAppsSetup.ps1`. The files land in `dist\`. Do not put the key files in the setup or the zip.

You can still start from the folder with `Start-RexApps.cmd`.

RexDesk in the list is the **Friends** edition. RexNotes, RexHides, RexYTS, RexMessages, and RexRain are in the same list. RexRecommends has Surfshark and Brave. Gaming has Recomp Launcher and Dolphin. Each install or update waits until you agree in the RexApps window. RexDesk uses the Friends feed (`friends.key`). RexNotes uses its update feed (`notes.key`). RexHides, RexYTS, and RexRain use the latest GitHub release zip. RexMessages uses its latest GitHub setup on a family PC with no install, or with the public build. RexApps detects a personal RexMessages copy from the installed program. The card shows Personal. RexApps will not install the public GitHub RexMessages setup over that personal copy. If someone still tries, the page shows a warning and refuses. Surfshark and Brave can be installed from here, then they update themselves. If a newer version is out, the card shows Update available. Recomp Launcher uses its latest GitHub setup, including beta releases. Dolphin uses the latest Windows beta from dolphin-emu.org. The search icon on that card opens a file window; the chosen `Dolphin.exe` is remembered in `Dolphin.exe.path`. RexMessages and RexRain are found from the usual install folders, Start Menu shortcuts, or a running copy. Keys are not sent to the page. An update closes the app first and replaces the program only. RexDesk keeps `Documents\RexDesk`. RexNotes keeps `%USERPROFILE%\RexNotes` and `%APPDATA%\RexNotes`. RexHides keeps `%APPDATA%\RexHides`. RexYTS keeps `%APPDATA%\RexYTS`, and a `data` folder or `portable.txt` next to the program is left in place. RexMessages keeps `%APPDATA%\RexMessages`: settings, Google sign-in, and the notes token. RexRain keeps `%APPDATA%\RexRain`. Recomp Launcher keeps its AppData folders. Dolphin keeps `%APPDATA%\Dolphin Emulator` and a `User` folder next to the program.

**Installed only** hides apps that are not on this PC.

## Uninstalling

Close RexApps and let any active install or update finish before uninstalling. Uninstall removes RexApps, its Desktop and Start Menu shortcuts, its local key copies and remembered Dolphin path, and the `RexApps` download/extraction cache under the current user's `TEMP` directory. Empty install folders are removed, but unrelated files placed there are retained. Apps installed through RexApps and their documents, settings, and sign-ins are not removed. Keep your separately supplied key files for reinstalling. Windows-managed Prefetch records are left to Windows.

Cleanup changes take effect after installing a newly built setup; an already-installed older uninstaller is not updated by changing this source.

## Cursor subagents

- `rexapps-hub` — catalog server, page, and app install/update actions
- `rexapps-setup` — Setup.exe, key prompts, and the setup build
- `rexapps-docs` — README and PATH-MAP
