# RexApps Preview

The Windows x64 preview runs alongside RexApps 1.x. Install the versioned setup in `out` and use the **RexApps Preview** desktop or Start Menu shortcut with the silver and blue ReX logo. The app also runs directly from `out\app\RexApps.exe`. Both launch methods share the preview profile and focus the same window.

## Try the preview

1. Open the library, search for an app, and switch between Installed, Updates, Needs key and the collections. Use the refresh arrow or F5 for a new check.
2. Use the three dots on a card for details, folder access, and app-specific options. Installed apps can open directly. Automatic installation is disabled when an edition cannot be identified.
3. In **Keys**, choose a separate file or paste a key for the corresponding private app. Each saved value is protected for your Windows account. If the old default install still has key files or a saved Dolphin path, **Import** copies missing items only after confirmation. The legacy files stay in place.
4. Review the target version, edition and location before confirming any install. **Confirmed catalog installs and updates affect the real programs on your PC.** Use Cancel to test the prompt without making changes. Installers from other publishers may display their own windows.
5. Test closing and reopening. Check Activity for recent operations. Settings controls startup checks, Dolphin detection, download cleanup and preview release checks.

Preview data lives in `%LOCALAPPDATA%\RexAppsPreview`. The program and Inno uninstall files live in `%LOCALAPPDATA%\Programs\RexAppsPreview`. To remove just the preview, close it and choose **RexApps Preview** in Windows Installed apps. Removal clears the preview download cache and offers to erase its settings and saved keys. Managed apps and original key files are separate.

## Requirements and updates in Preview 3

Open **Requirements** for a per-app summary and to install missing components. Refresh reruns detection. RexApps asks before starting publisher setup, verifies the download signature, and checks for the component again after setup returns. Administrator approval or a Windows restart may be required. Uninstalling this preview leaves shared components in place.

| App | What a Windows user needs |
| --- | --- |
| RexYTS | Python and PySide6 ship inside the x64 ZIP. Surfshark is optional at install time. A connected VPN and active account are needed for online use. An external magnet handler is optional. |
| Dolphin | [Visual C++ v14 x64](https://dolphin-emu.org/download/). RexApps checks the runtime registration and DLLs, then offers the [Microsoft download](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist/) if missing. |
| Recomp Launcher | The Windows build uses [WebView2](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution). RexApps checks user and machine registrations and offers Microsoft’s Evergreen installer. |
| RexDesk, RexNotes, RexMessages | The installer includes Electron and Node. Private access is separate. RexMessages also requires pairing with an Android phone. |
| RexRain, RexHides | The x64 builds include the C++ or .NET runtime they use. RexControls can manage RexRain. |
| Brave, Surfshark | The publisher installer handles its own components. Surfshark’s current desktop build includes .NET. Sign in and connect separately. |

RexApps selects the exact Windows x64 ZIP matching the public RexYTS release tag. Version 0.3.0 and later require a root executable with a matching product version and a matching rexapps-version.txt. The 0.2.0 package predates those stamps. The executable stamp takes precedence over a stale local marker. RexApps replaces the bundled _internal runtime as a unit and rolls back the runtime and program files together on a copy failure. Keep personal files outside _internal. User data, portable.txt, data, posters, and downloads stay outside the replacement.

## Build and verification

Use the .NET 10 SDK and Inno Setup 6.7 or later on Windows. Run these developer commands from this folder. The normal build uses the checked-in ReX artwork. Regenerate it after changing the letterforms with `dotnet run --project branding/Branding.csproj -c Release -- Art`.

```powershell
.\Build.ps1
dotnet run --project tests\RexApps.Tests.csproj -c Release
```

The build checks the dependency lock and restricts the setup payload to the single published EXE. It includes the named public artwork in the parent web directory. The test harness uses dummy credentials, temporary archive fixtures and sample app states. Review images in `out\review` show those sample states. Append `-- --public` to the test command to check public metadata and extract RexRain and Dolphin into a temporary directory without running them.

For the installer lifecycle test, use a disposable Windows profile with no preview running and no saved preview keys. Run `./Build.ps1 -TestInstall` and then `./tests/Lifecycle.ps1`. This exercises the QA installation, shortcuts, second launch, reinstall, cache cleanup and uninstall. The QA app shares the preview data location when launched.

To exercise the real upgrade path in a disposable folder, pass --yts followed by the verified 0.2.0 and 0.3.0 archive paths to the test harness. Pass --dependencies to download, authenticate and discard the three prerequisite installers. These checks do not launch vendor programs. Also test the actual prerequisite installers on a clean Windows VM before promoting the preview.

## Before promoting this build

- Test private downloads with authorized credentials. RexMessages still expects a GitHub credential. Replace shared GitHub access with per-person download keys before broad distribution.
- Test actual vendor installation, edition switching, error recovery, accessibility, display scaling and visible setup and removal steps on representative PCs. A failed archive copy rolls back changed files. A power interruption can require manual recovery from the .rexapps-backup folder in the managed program directory.
- This local build is unsigned. Install a newer preview manually by running its setup after closing the app. The built-in preview updater requires a newer preview release, matching checksums and a trusted signer shared with the running app.
- Validate a separate stable upgrade path from 1.x before changing installer identity, shortcut names or release discovery. The preview deliberately uses a separate identity. It has not replaced the stable release.
