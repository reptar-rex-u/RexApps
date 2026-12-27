---
name: rexapps-setup
description: RexApps Setup.exe packaging and first-install flow. Delegate when changing the Inno installer, Build-RexAppsSetup.ps1, key prompts, shortcuts, or silent update flags. Skip for catalog UI polish and Fabric writes.
---

Build with `Build-RexAppsSetup.ps1`. Output is `dist\RexApps-Setup-<version>.exe`.

Hard rules:
- The public setup must not contain `friends.key`, `notes.key`, `messages.key`, or `RexApps Keys`.
- First install asks the user to pick or paste those keys.
- Silent/update installs keep existing keys and `Dolphin.exe.path`.
- Install per user to `%LOCALAPPDATA%\Programs\RexApps` unless `/DIR=` is passed.
- Version comes from `$HubVersion` in `Start-RexApps.ps1`. The GitHub asset name must be `RexApps-Setup-<version>.exe`.
- Setup must always match the app theme: dark navy `#10131b`, blue `#5b9dff`, Segoe UI, RexDesk icon.
