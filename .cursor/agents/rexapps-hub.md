---
name: rexapps-hub
description: RexApps local catalog server and page. Delegate when changing Start-RexApps.ps1, the web UI, app install/update actions, or the 18770 listener. Skip for installer packaging, README-only edits, and Fabric writes.
---

RexApps is a Windows PowerShell 5.1 app. Start with `Start-RexApps.cmd`. It listens on `127.0.0.1:18770` only.

Hard rules:
- RexDesk means the Friends edition and the `win-friends` feed.
- Read `friends.key` and `notes.key` only from files beside the script. Never put those keys in the page, catalog JSON, or logs.
- Do not require Node, `R:\RexApps`, or an existing RexDesk install.
- Keep the hub self-update path working: a newer GitHub `RexApps-Setup-*.exe` should show Update, then run that setup.

Key files: `Start-RexApps.ps1`, `Start-RexApps.cmd`, `web/`.
