# RexApps 2.0

RexApps is a standalone Windows x64 app for finding, opening, installing and updating your software. The ReX icon opens the desktop window directly. Everything needed to run RexApps is bundled in the EXE.

## Get RexApps

Choose **one** download from the [latest stable release](https://github.com/reptar-rex-u/RexApps/releases/latest).

| What you want | Download |
| --- | --- |
| Run immediately | [RexApps.exe](https://github.com/reptar-rex-u/RexApps/releases/latest/download/RexApps.exe). Keep it where you want and double-click it. |
| Install for your Windows account or upgrade 1.x | [RexApps-Setup-2.0.1.exe](https://github.com/reptar-rex-u/RexApps/releases/download/v2.0.1/RexApps-Setup-2.0.1.exe). Run it once, then use the desktop or Start menu shortcut. |

Both choices open the same native Windows app without a browser, script launcher, local server or separate .NET installation. Version 2.0.1 is unsigned. Windows may show an unknown publisher warning. Use the official release page to check the file name and SHA-256 digest.

## Upgrade and keys

Close RexApps 1.x and run Setup. Leave the old installation in place until setup finishes so it can replace the launchers and preserve your key files. In **Keys**, select **Import** to copy missing keys and the saved Dolphin location when detected. The testing preview used a separate profile. Use the original key files to add private access in 2.0.

Public apps work without keys. For private apps, use **Keys** to select a file or paste a value. RexApps protects saved keys for your Windows account. No keys come with either download. RexMessages Personal currently requires a GitHub credential with access to its private release. Keep personal GitHub tokens private.

## Using the library

- Search with **Ctrl+F**, filter by **Installed**, **Updates** or **Needs key**, and refresh with **F5**.
- Choose **Open** to launch an installed app. Review the proposed version and edition before approving an installation or update.
- Open **Requirements** to check for missing components. RexYTS includes Python. Dolphin and Recomp Launcher may need Microsoft components that RexApps can download and install with your approval.
- Use **Settings → RexApps updates** to check for a newer stable release. This version verifies the download and lets you choose where to save it. Close RexApps before opening the new EXE or installer.

## Installation reports

RexApps automatically saves each confirmed install, update and prerequisite attempt as it progresses. In **Activity → Installation reports**, find the app and time, then choose **Export report** for a text file or **Copy** to share the details. The last 10 attempts stay on this PC across restarts. No upload is automatic.

Reports include the Windows build, app versions, free space on the download drive, checks performed, timing, installer exit code when available and detection results. Keys, download addresses, user paths and raw installer output are excluded. If another installer shows its own error message, include a screenshot with the report. An interrupted attempt may show **No final result** and the last recorded stage.

## Removing RexApps

Use **Windows Settings → Apps → Installed apps → RexApps → Uninstall** for an installed copy. The uninstaller clears the download cache, local reports and shortcuts and asks whether to remove saved settings and protected keys. Original key files, other applications and their data stay on the PC. Folders containing your files stay in place.

For a standalone copy, close it and remove the downloaded EXE. Both launch methods use the same [Windows profile folder](PATH-MAP.md).

See the [desktop guide](desktop/README.md) for build instructions, tests and prerequisites.
