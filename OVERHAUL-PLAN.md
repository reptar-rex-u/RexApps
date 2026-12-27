# RexApps 2.0: executable rewrite and improvement plan

This historical plan records the original 1.x findings and proposed work. See the [RexApps 2.0 guide](README.md) for current release instructions and the [desktop guide](desktop/README.md) for implementation details and remaining limitations.

## 1. Outcome

Distribute one installer, `RexApps-Setup-<version>.exe`. It installs one application entry point, `RexApps.exe`, and creates Desktop and Start Menu shortcuts that point directly to it. Double-clicking opens a normal Windows window without a terminal, browser, script association, or separately installed development runtime.

Keep all private keys separate from the installer and application. Rex distributes keys separately; recipients import or paste them inside the app. Public apps remain usable without keys.

“One EXE” means a self-contained application executable with its code, UI resources, and runtime bundled. Windows uninstall metadata, settings, logs, downloaded installers, and protected credentials still live separately. The bundled .NET native components may extract into a runtime cache. We should not promise literally one file anywhere on disk.

## 2. Findings from this project

| Finding | Evidence | Implication |
| --- | --- | --- |
| The 1.x desktop shortcut targets a script | The desktop shortcut pointed to `%LOCALAPPDATA%\Programs\RexApps\Start-RexApps.cmd` | This confirms the script-based launch chain. The precise Windows association problem was not reproduced or diagnosed. |
| Setup deliberately installs script launchers | `installer/RexApps.iss` uses the CMD file for Desktop, Start Menu, and post-install launch | A new build must change all launch paths, including update restart. |
| The CMD file invokes PowerShell | `Start-RexApps.cmd` runs `powershell.exe ... -ExecutionPolicy Bypass -File ...` | Giving that script an EXE wrapper would retain the underlying dependency. |
| Most application behavior is in one approximately 62 KB PowerShell file | `Start-RexApps.ps1` contains detection, feeds, downloads, installation, updates, and a hand-written local HTTP server | Split these responsibilities into independently testable components. |
| The interface is a browser page | The script opens `http://127.0.0.1:18770/` and runs a listener | Replace the web server and browser lifecycle with a desktop window. |
| Keys live alongside installed program files | Setup writes `friends.key`, `notes.key`, and `messages.key`; uninstall explicitly deletes them | Separate credentials from application files and define migration/uninstall behavior. |
| Public packaging already uses explicit input files | `Build-RexAppsSetup.ps1`, `installer/RexApps.iss`, and `.gitignore` exclude the named key files through their current packaging/ignore arrangements | Retain this separation and enforce it at release time; ignore rules alone are insufficient. |
| RexMessages documentation disagrees with current code | README describes public installs, while `Update-RexMessagesFeed` targets `RexMessages-Personal` using `messages.key` | Treat the current private feed as the migration baseline and document edition rules explicitly. |
| Hash checking is conditional | `Test-InstallerHash` accepts a missing expected hash | Define verification policy per provider, and never describe unchecked packages as verified. |
| Some updates overwrite files and force-stop processes | `Start-RemoteApply` contains in-place archive copying and `Stop-Process -Force` | Add staged updates, graceful shutdown, recovery, and explicit data preservation. |
| Dolphin extraction can fetch a helper executable | `Expand-SevenZip` downloads `7zr.exe` if needed | Prove an embedded extraction library supports the actual archives, or package a vetted helper internally. |

Inspection used current source directly because graph metadata reported changed files and partial PowerShell coverage. Key contents were not opened. No app installs or updates were executed.

## 3. Recommended architecture

Use **C# with WPF on .NET 10 LTS**, published self-contained for Windows x64, and retain **Inno Setup** for the installer. Build ARM64 separately only if required and validated. Target supported Windows editions; establish the exact Windows compatibility matrix during the packaging prototype.

WPF fits a Windows-only app catalog with native dialogs, progress indicators, accessibility, and a themed interface. Recreate the current dark navy design and card layout in XAML. Use native Windows APIs and .NET libraries for the application logic. Do not carry the PowerShell server into the finished product.

Microsoft documents self-contained single-file publishing, including native-library extraction. Start with `PublishSingleFile=true`, `SelfContained=true`, `IncludeNativeLibrariesForSelfExtract=true`, and embedded resources. Keep trimming disabled initially for WPF compatibility; prove the publish output and clean-machine startup before porting the full app. Pin the SDK and dependencies, and keep the bundled runtime patched through application releases.

Alternatives considered: a script-to-EXE wrapper leaves the runtime design intact; Electron carries a larger browser runtime and a multi-file application distribution; a WebView-based shell could preserve HTML but introduces a browser runtime dependency. The recommended native rewrite best matches the requested Windows executable experience, at the cost of rebuilding the UI.

Suggested source structure:

```text
src/
  RexApps.Desktop/       WPF window, view models, embedded theme and icons
  RexApps.Core/          Catalog models, edition rules, job state, interfaces
  RexApps.Windows/       Detection, process control, shortcuts, credential storage
  RexApps.Providers/     Private feeds, GitHub, vendor feeds, archive handlers
tests/                  Provider fixtures, lifecycle and migration tests
installer/              Inno Setup configuration and artwork
build/                  Developer-only build and release automation
```

These are source modules, not folders the user must manage. Publish them as the bundled executable. Developer build scripts can remain in the repository; they are not the installed application's runtime.

## 4. Installation, startup, and self-update

1. Preserve the existing Inno Setup AppId so upgrades recognize the installed product. Default to `%LOCALAPPDATA%\Programs\RexApps`, retain a supported existing custom installation path, and install per user.
2. Bundle the application icon and resources. Use the same navy background, blue accents, and Segoe UI in app and installer.
3. Point Desktop, Start Menu, post-install launch, and update restart directly to `RexApps.exe`. Give the EXE proper product name, icon, version metadata, and an `asInvoker` manifest.
4. Use a single-instance mutex and user-scoped IPC so a second launch focuses the existing window. Closing the window exits normally unless a running operation requires a clear choice.
5. Keep application data at `%LOCALAPPDATA%\RexApps`, outside the binary directory. Store settings, bounded logs, feed cache, migration state, and operation recovery records there.
6. Reuse the setup EXE as the self-update worker: download and validate it, request confirmation, stop accepting new operations, close RexApps, let Setup wait for the old process to exit, replace files, then relaunch. Do not generate restart scripts or require a separately distributed updater EXE.
7. Handle installer launch failure without closing the working app. Timeout if the old process does not exit; do not overwrite running binaries blindly. On failed installation, leave a recoverable prior version and clear instructions.
8. Keep versioned release asset names compatible with the existing `RexApps-Setup-*.exe` discovery path. Test 1.1/1.2 upgrades. Verify 1.0 compatibility separately; offer a manual setup upgrade if its ZIP-only updater cannot bridge safely. Do not publish a misleading 2.0 ZIP containing the old script app.
9. On uninstall, remove program files and shortcuts; retain settings and imported credentials by default. Offer an explicit “remove my RexApps settings and keys” choice. Never remove managed apps or their data as a side effect.

Uninstall cleanup acceptance: remove RexApps-owned downloaded installers, incomplete downloads, and extraction staging; explicitly remove legacy shortcuts/icons and empty installation folders. Require active RexApps operations to finish before uninstalling. Preserve unrelated files, separately distributed key originals, and every managed app's install/data directories. Leave Windows-managed Prefetch records alone. The current script-based installer still removes its local plaintext key copies; the retain/optional-removal policy above is for the native rewrite.

Normal launch needs no administrator privileges. Individual third-party installers may still require their own UAC prompt.

## 5. Separate key distribution and storage

The installed app gets a **Keys** page, also offered on first run, with one row per private app: Missing, Saved / not checked, Valid, Rejected, or Could not check. Offline failures must not be reported as invalid keys.

- Accept existing `friends.key`, `notes.key`, and `messages.key` files, or pasted values. Mask input and show only status afterward.
- Keep key entry optional. A locked private app shows “Add key”; unrelated apps continue to work.
- Preserve the existing server credential formats initially. Store imported values using Windows DPAPI scoped to the current user, in a restricted per-user data directory. Use established APIs, not a custom encryption format.
- Provide replace, revalidate, and remove actions. Do not export plaintext keys by default. Tell users that moving to a different Windows account requires reimporting the separately supplied keys.
- Never embed keys in the EXE, installer, catalog, source, release assets, logs, diagnostic bundles, screenshots used for support, or command-line arguments.
- Send credentials only to their intended feed/API over HTTPS. Restrict redirects and strip credentials before cross-host artifact downloads. Audit custom feed headers as well as GitHub authorization.
- Correct the existing setup copy claiming keys “are not uploaded”: keys are stored locally but used to authenticate requests to the relevant update service.
- Treat `messages.key` as a GitHub credential, not an ordinary product license. Before wider distribution, replace direct GitHub credentials with a download service that retains the repository token server-side and issues separate revocable user credentials. That is additional backend work, not something the desktop rewrite alone provides.
- If the direct GitHub approach remains temporarily, use least-privilege credentials limited to the required repository and read access; never distribute a broad personal token. Existing shared feed keys remain shared until their backend supports per-recipient issuance and revocation.

DPAPI protects stored credentials against casual file copying; it does not make a credential inaccessible to its authorized Windows user or software running as that user.

Build from a clean, allowlisted staging directory. Add a packaging check that rejects `.key` files, `RexApps Keys/`, credential-bearing configuration, and unintended source artifacts. Add secret scanning and artifact review without printing discovered values.

## 6. Preserve the catalog and improve the experience

| App/provider | Required migration behavior |
| --- | --- |
| RexDesk | Friends/private feed with `friends.key`; detect edition and confirm any edition switch; preserve `Documents\RexDesk`. |
| RexNotes | Private update feed with `notes.key`; preserve user-profile and AppData notes directories. |
| RexMessages | Current Personal/private GitHub feed with `messages.key`; distinguish public, personal, and unknown installs; never silently replace a private copy with a public release; preserve settings and sign-ins. |
| RexHides, RexYTS, RexRain | Preserve release matching and installed-path detection; keep AppData and portable user data, including RexYTS `data` and `portable.txt`. |
| Surfshark, Brave | Support initial installation and show that these apps manage their own updates. Keep provider-specific version comparison and privilege handling. |
| Recomp Launcher | Preserve current preview/beta eligibility; label the selected release channel. |
| Dolphin | Preserve beta feed, manual executable selection, chosen path, AppData, and portable `User`/`portable.txt`; verify 7z extraction and prerequisites on a clean machine. |

For the first native release:

- Keep RexApps, Recommended, and Gaming sections; add search and filters for Installed, Updates, and Needs key.
- Give each installed app an **Open** action, with Install or Update as appropriate, and an optional **Open folder** action.
- Display installed/available version, edition, feed status, and last successful check separately.
- Use an explicit operation state machine: queued, downloading, verifying, waiting for app closure, installing, completed, failed, canceled, and restart required.
- Add clear progress, download size, retry, and safe cancellation. Cancellation is available during download and staging; do not terminate an installer mid-write simply because Cancel was clicked.
- Refresh providers asynchronously with bounded concurrency and timeouts. One unavailable feed must not block the rest of the catalog or window.
- Serialize installation mutations. Later, “Update selected” can queue approved operations with a preview of versions and edition changes.
- Cache the last catalog so offline launch is useful. Mark cached information as stale rather than claiming it is current.
- Preserve filters and window size. Support keyboard navigation, screen readers, high contrast, scaling, and long error messages.
- Provide a diagnostics page with redacted recent activity and a copyable support summary. Keep logs bounded and exclude keys, tokens, and signed download URLs.

### Required visual consistency across every RexApps surface

Full styling is a release requirement, not a later polish task. Apply one coherent RexApps design to every interface we control: main window and window chrome, navigation, settings, key management, search, dropdowns, context menus, tooltips, notifications, progress indicators, confirmations, warnings, errors, empty/offline states, migration/recovery dialogs, and any custom file-selection UI.

The installer and uninstaller must receive the same treatment on every page and popup, including upgrade, cancellation, running-app warnings, cleanup choices, failure, and completion screens. A themed main wizard with default-looking secondary message boxes does not meet this requirement. Replace app-owned standard message boxes with themed dialogs where necessary.

Use shared design specifications for navy backgrounds, blue accents, typography, icons, spacing, borders, focus indicators, and hover/pressed/disabled/error states. Preserve keyboard interaction, screen-reader labels, high contrast, readable contrast, and display scaling while applying the visual design.

Windows-controlled surfaces such as UAC and OS security prompts, system file pickers, and other vendors' installers remain controlled by Windows or their publisher. Do not imitate security prompts or promise to reskin them. Explicitly inventory these exceptions; use a themed in-app alternative for ordinary interactions where practical and accessible.

During the packaging prototype, prove that the selected installer technology can style both setup and uninstall, including their secondary dialogs. If Inno Setup cannot satisfy the required appearance, revisit the installer presentation approach before committing to it; preserve reliable install/uninstall behavior and the single-installer distribution goal.

Maintain a screen/dialog inventory and visually review every normal, warning, failure, and completion state. Test installation, upgrade, cancellation, and uninstallation as carefully as the main app. Include scaling and accessibility checks. Full visual consistency is required before the family pilot.

## 7. Reliability and maintainability

- Replace repetitive app-specific branches with typed catalog records and provider/installer adapters. Keep exceptional edition and data-preservation rules explicit.
- Use proper serializers and a YAML parser for feed metadata. Use version comparison appropriate to each provider, including prereleases and Brave's version format.
- Normalize and validate executable paths and installed identity. Avoid choosing an unrelated install from a loose display-name match. Do not silently assume an unknown edition is safe to replace.
- Stage downloads under unique operation directories. Check expected size and trusted hashes where supplied, and validate installer publisher signatures according to a documented provider policy. A hash retrieved with an artifact is not independent publisher authentication.
- Require validation for RexApps self-updates. Sign application and installer releases with a maintained Windows code-signing identity; signing is a release dependency and does not guarantee that Windows reputation prompts disappear immediately.
- For third-party packages lacking a signature or trusted digest, define the allowed source and verification limitations explicitly. Do not silently fall back from failed verification.
- Restrict archive extraction to the staging directory, reject paths that escape it, and validate expected contents before touching the installation.
- Ask running apps to close gracefully, then offer Retry or an explicit force-close choice. Avoid terminating all processes sharing a name when the selected executable can be identified.
- For archive installs, back up managed program files, replace using a tracked manifest, remove obsolete managed files, and restore on failure. Preserve user data through provider-specific exclusions. For vendor installers, handle documented exit/reboot codes and provide recovery guidance; do not promise rollback of changes outside our control.
- Record operation intent and checkpoints so an interrupted upgrade can be explained or recovered after restart.
- Pin build dependencies, generate an inventory of shipped dependencies/licenses, and automate builds on a clean Windows runner. Keep signing credentials outside the repository.

## 8. Migration sequence

1. Detect the legacy installation and its actual directory. Inventory known app paths and settings without modifying managed apps.
2. Coordinate shutdown with the existing `Local\RexApps` mutex and verify exit before changing binaries. Support an interactive manual close for legacy versions that cannot cooperate.
3. Install the native EXE and replace legacy shortcuts while retaining the installer identity.
4. On first native launch, import the three known legacy key files and `Dolphin.exe.path`. Validate the saved encrypted credential can be read back, and write a versioned migration marker so reruns are safe.
5. Retain legacy key files until migration succeeds. Offer cleanup of the known old plaintext copies after success; never delete the user's separately distributed originals or `RexApps Keys` folder.
6. Remove only known obsolete RexApps launchers/web assets after successful migration. Leave unrelated files alone. Keep the previous release available for recovery without silently downgrading data formats.
7. Rewrite README, PATH-MAP, and project rules to describe the actual new workflow, storage locations, supported systems, private feeds, build process, and recovery steps.

## 9. Delivery stages and exit criteria

| Stage | Deliverable | Must pass before continuing |
| --- | --- | --- |
| 1. Packaging prototype | Minimal themed WPF window, bundled EXE, updated setup | Install on a clean Windows VM; desktop, Start Menu, direct EXE, and post-install launch work without script associations, console, browser, or preinstalled .NET. Second launch focuses the window. |
| 2. Core catalog | Typed providers, detection, async refresh, native app cards | All current apps represented; fixture-based tests cover versions, editions, unavailable feeds, and stale cache. |
| 3. Keys and migration | Key UI, protected storage, legacy importer | Separate import works; missing/rejected/offline states differ; migration is repeatable; secrets stay out of UI diagnostics and package inputs. |
| 4. Install engine | Download, verification, extraction, installer adapters, progress | Corruption, interruption, missing space, running apps, failed installers, and preserved data exercised in disposable test environments. |
| 5. Upgrade and release | Self-update through Setup, signing, automated packaging, rewritten docs | 1.1/1.2 upgrade plus native-to-native update pass; wrong/failed update does not strand the app; artifact contents and shortcuts audited. |
| 6. Family pilot | Release candidate on representative recipient PCs | Fresh install and existing install both succeed, separately delivered keys work, and launch/update issues are resolved before general release. |

Priorities: ship reliable executable launch, feature parity, key separation, migration, and safe updates first. Add bulk operations and richer convenience features after the core release is stable. A private-key distribution backend is a separate workstream and should be completed before broad distribution of private GitHub access.

## 10. Release acceptance checklist

- [ ] Recipient downloads one setup EXE and gets a Desktop icon targeting `RexApps.exe`.
- [ ] Broken or absent script associations do not affect startup; no runtime scripts are installed.
- [ ] Fresh user profile without Node, Python, developer tools, or separately installed .NET can launch.
- [ ] Works from a path with spaces and a non-ASCII Windows username; UI remains usable at 100%, 150%, and 200% scaling.
- [ ] No keys in public artifacts; private apps accept separately supplied keys; public apps work without them.
- [ ] Invalid/expired credentials and offline services produce distinct, actionable messages.
- [ ] Upgrade preserves keys, remembered paths, installed app editions, sign-ins, and documents.
- [ ] Failed downloads, incorrect packages, rate limits, disk-full conditions, and denied UAC are handled without false success.
- [ ] App closure, canceled downloads, interrupted archive replacement, and update restart have tested recovery paths.
- [ ] Actual installed shortcuts, EXE metadata, installer appearance, uninstall behavior, and clean-machine launch are inspected.
- [ ] Every RexApps-owned menu, popup, dialog, and installer/uninstaller state follows the approved theme; Windows/vendor-controlled exceptions are documented.
- [ ] No GitHub release is published until the candidate is validated; the implementation task should produce reviewable local artifacts first.

## References

- [Microsoft: single-file deployment](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/) — bundling, self-contained deployment, native extraction, and resource constraints.
- [Microsoft: .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy) — .NET 10 LTS and runtime maintenance requirements.

Remaining implementation decisions: exact supported Windows versions/architectures, availability of a code-signing identity, and whether private GitHub downloads move behind a per-recipient key service in the first public release. These do not block the initial native packaging prototype.
