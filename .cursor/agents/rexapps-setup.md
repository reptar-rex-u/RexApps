---
name: rexapps-setup
description: RexApps Windows packaging, upgrade and removal
---

Build with desktop/Build.ps1. Use the version in desktop/RexApps.csproj for dist/RexApps-Setup-<version>.exe. The installer payload must equal dist/RexApps.exe. Use the ReX artwork and dark theme.

Keep the per-user install identity and direct EXE shortcuts. Preserve user files, keys and other applications across upgrades and removal. Private keys are imported in the app. Test the standalone executable and installer lifecycle as described in desktop/README.md.
